using System;
#if QUEST
using Il2Cpp;
#endif
using System.Collections.Generic;
#if QUEST
using Il2CppAlta.Character;
#else
using Alta.Character;
#endif
#if QUEST
using Il2CppAlta.Networking;
#else
using Alta.Networking;
#endif
#if QUEST
using Il2CppAlta.Networking.Scripts.Player;
#else
using Alta.Networking.Scripts.Player;
#endif
#if QUEST
using Il2CppAlta.Serialization;
#else
using Alta.Serialization;
#endif
using HarmonyLib;
using MelonLoader;
using UnityEngine;
#if !QUEST
using Alta.Console;
#endif

[assembly: HarmonyDontPatchAll]
#if !QUEST
internal static class StormHost
{
    internal static void Initialize()
    {
        var settings = MelonPreferences.CreateCategory("TownRainSchedule");
        StormChannel.SnowChance = settings.CreateEntry("SnowChancePercent", 55);
        StormChannel.FirstStormWait = new WeatherRange(settings, "FirstStormWait", 300, 900, 86400);
        StormChannel.ClearPeriod = new WeatherRange(settings, "BetweenStorms", 720, 2400, 86400);
        StormChannel.CloudBuild = new WeatherRange(settings, "CloudBuild", 25, 65, StormChannel.MaxStormSeconds);
        StormChannel.RainLength = new WeatherRange(settings, "RainLength", 240, StormChannel.MaxRainSeconds, StormChannel.MaxRainSeconds);
        StormChannel.SnowLength = new WeatherRange(settings, "SnowLength", 720, StormChannel.MaxSnowSeconds, StormChannel.MaxSnowSeconds);
        StormChannel.Clearing = new WeatherRange(settings, "Clearing", 15, 45, StormChannel.MaxStormSeconds);
        CommandService.CommandCollection.ProcessModule(typeof(TownWeatherCommands), typeof(StormHost).Assembly);
    }

    internal static void Shutdown()
    {
        CommandService.CommandCollection.Unload(typeof(StormHost).Assembly);
        StormChannel.ResetHost();
    }
}

[Module("townweather", "Manage shared server weather")]
[ServerOnly]
[WithPermissionOnly("server_owner")]
public static class TownWeatherCommands
{
    [Command("clear", "End the active rain or snow storm now.")]
    public static string Clear()
    {
        return StormChannel.ClearManual()
            ? "Storm ended. The automatic weather schedule will resume after the clear period."
            : "The weather is already clear.";
    }

    [Command("status", "Show when the next storm starts or how long the active storm has left.")]
    public static string Status()
    {
        return StormChannel.DescribeSchedule();
    }

    [Command("start", "Start rain for up to 15 minutes or snow for up to 60 minutes, including buildup and clearing.")]
    public static string Start(string weather, int minutes)
    {
        int kind;
        if (string.Equals(weather, "rain", StringComparison.OrdinalIgnoreCase)) kind = StormChannel.Rain;
        else if (string.Equals(weather, "snow", StringComparison.OrdinalIgnoreCase)) kind = StormChannel.Snow;
        else throw new CommandException("Use townweather start rain <minutes> or townweather start snow <minutes>.");

        int maxMinutes = (kind == StormChannel.Snow ? StormChannel.MaxSnowSeconds : StormChannel.MaxRainSeconds) / 60;
        if (minutes < 1 || minutes > maxMinutes)
            throw new CommandException($"{weather.ToLowerInvariant()} duration must be between 1 and {maxMinutes} minutes.");

        int cloudSeconds = StormChannel.StartManual(kind, minutes * 60);
        return $"{weather.ToLowerInvariant()} storm scheduled for {minutes} min total. Precipitation begins after {cloudSeconds}s of cloud buildup.";
    }
}

internal sealed class WeatherRange
{
    readonly int limit;
    readonly MelonPreferences_Entry<int> minimum, maximum;

    internal WeatherRange(MelonPreferences_Category settings, string name, int min, int max, int limit)
    {
        this.limit = limit;
        minimum = settings.CreateEntry(name + "MinSeconds", min);
        maximum = settings.CreateEntry(name + "MaxSeconds", max);
    }

    internal int Pick(System.Random random, int upperBound = int.MaxValue, int lowerBound = 1)
    {
        int ceiling = Math.Min(limit, upperBound);
        int low = Mathf.Clamp(Math.Min(minimum.Value, maximum.Value), lowerBound, ceiling);
        int high = Mathf.Clamp(Math.Max(minimum.Value, maximum.Value), low, ceiling);
        return random.Next(low, high + 1);
    }
}
#endif

#if QUEST
internal sealed class StormChannel
#else
internal sealed class StormChannel : MonoBehaviour
#endif
{
    const EntityMessageType Wire = (EntityMessageType)242;
    const EntityMessageType IceWire = (EntityMessageType)243;
    bool iceProtocol;
    internal bool SupportsIce => iceProtocol;
    int initialCold;
    internal const int MaxCold = 1800;
    internal static float ColdAt(int initial, int kind, float age, int cloud)
    {
        age = Mathf.Max(0f, age);
        return Mathf.Clamp(initial + (kind == Snow ? Mathf.Max(0f, age - cloud) : -age * 5f), 0f, MaxCold);
    }
    internal float Cold => ColdAt(initialCold, weather, Time.unscaledTime - startTime, buildupSeconds);
    internal const int Clear = 0, Rain = 1, Snow = 2;
    internal const int MaxStormSeconds = 5400;
    const int MaxAgeTicks = MaxStormSeconds * 100;
    PlayerCharacter actor;

    internal void Bind(PlayerCharacter player)
    {
        actor = player;
#if QUEST
        receiver = (SerializeMethod)new System.Action<IPlayer, Stream>(ReceiveClient);
        iceReceiver = (SerializeMethod)new System.Action<IPlayer, Stream>(ReceiveIceClient);
        actor.Entity.MessageHandler.SetHandler(IceWire, iceReceiver);
        actor.Entity.MessageHandler.SetHandler(Wire, receiver);
#else
        if (TownRainTest.IsDedicatedHost)
        {
            actor.Entity.MessageHandler.SetHandler(Wire, ReceiveHost);
            actor.Entity.MessageHandler.SetHandler(IceWire, ReceiveIceHost);
        }
        else
        {
            actor.Entity.MessageHandler.SetHandler(Wire, ReceiveClient);
            actor.Entity.MessageHandler.SetHandler(IceWire, ReceiveIceClient);
        }
#endif
    }

#if !QUEST
    static readonly HashSet<StormChannel> listeners = new HashSet<StormChannel>();
    static readonly System.Random schedule = new System.Random();
    static int hostGeneration = schedule.Next(1, 65000);
    internal const int MaxRainSeconds = 15 * 60;
    internal const int MaxSnowSeconds = 60 * 60;
    static int hostWeather, hostInitialCold;
    internal static float HostCold => ColdAt(hostInitialCold,hostWeather,Time.realtimeSinceStartup-started,buildup);
    internal static void CollectIceObservers(List<Vector3> positions)
    {
        foreach (var channel in listeners)
            if (channel && channel.actor) positions.Add(channel.actor.RealFeetPosition);
    }
    internal static MelonPreferences_Entry<int> SnowChance;
    static int buildup, steady, clearing;
    internal static WeatherRange FirstStormWait, ClearPeriod, CloudBuild, RainLength, SnowLength, Clearing;
    static float started, nextChange;
    static bool scheduled, hasOrigin;
    static Vector3 hostOrigin;
    void OnDestroy() { listeners.Remove(this); }

    internal static void ResetHost()
    {
        SnowEncounters.Reset();
        listeners.Clear(); hostGeneration=schedule.Next(1, 65000); hostWeather=Clear; hostInitialCold=0;
        scheduled=false; hasOrigin=false; buildup=steady=clearing=0;
    }

    static void ChooseOrigin(StormChannel channel)
    {
        if (hostWeather == Clear || hasOrigin || !channel || !channel.actor) return;
        hostOrigin=channel.actor.RealFeetPosition;
        hasOrigin=true;
    }

    internal static void HostTick()
    {
        float now=Time.realtimeSinceStartup;
        if (!scheduled)
        {
            scheduled = true;
            nextChange = now + FirstStormWait.Pick(schedule);
        }
        SnowEncounters.Tick(hostWeather == Snow && now >= started+buildup && now < nextChange-clearing, hostGeneration, now);
        if (now < nextChange) return;

        if (hostWeather == Clear)
        {
            int kind = schedule.Next(100) < Mathf.Clamp(SnowChance.Value, 0, 100) ? Snow : Rain;
            var duration = kind == Snow ? SnowLength : RainLength;
            BeginStorm(kind, duration.Pick(schedule, lowerBound: 3), now, manual: false);
        }
        else
        {
            EndStorm(now);
        }
    }

    internal static string DescribeSchedule()
    {
        if (!scheduled) return "The automatic weather timer is initializing.";
        float now = Time.realtimeSinceStartup;
        int remaining = Math.Max(0, (int)Math.Ceiling(nextChange - now));
        string time = FormatTime(remaining);
        if (hostWeather == Clear) return $"Clear skies. Next storm buildup in {time}.";
        string kind = hostWeather == Snow ? "Snow" : "Rain";
        float precipitationWait = started + buildup - now;
        if (precipitationWait > 0)
            return $"{kind} storm building. Precipitation starts in {FormatTime((int)Math.Ceiling(precipitationWait))}. Storm ends in {time}.";
        return $"{kind}{(remaining <= clearing ? " tapering off" : " falling")}. Storm ends in {time}.";
    }

    static string FormatTime(int seconds) => $"{seconds / 60}m {seconds % 60:00}s";

    internal static int StartManual(int kind, int seconds)
    {
        BeginStorm(kind, seconds, Time.realtimeSinceStartup, manual: true);
        return buildup;
    }

    internal static bool ClearManual()
    {
        if (hostWeather == Clear) return false;
        EndStorm(Time.realtimeSinceStartup);
        return true;
    }

    static void EndStorm(float now)
    {
        hostInitialCold = Mathf.RoundToInt(ColdAt(hostInitialCold, hostWeather, now-started, buildup));
        hostWeather = Clear;
        buildup = steady = clearing = 0;
        nextChange = now + ClearPeriod.Pick(schedule);
        PublishChange(now);
    }

    static void BeginStorm(int kind, int total, float now, bool manual)
    {
        scheduled = true;
        hostInitialCold = Mathf.RoundToInt(ColdAt(hostInitialCold, hostWeather, now-started, buildup));
        hostWeather = kind;
        buildup = CloudBuild.Pick(schedule, manual ? total / 4 : total - 2);
        int remaining = total - buildup;
        clearing = Clearing.Pick(schedule, manual ? total / 5 : remaining - 1);
        steady = remaining - clearing;
        nextChange = now + total;
        PublishChange(now);
    }

    static void PublishChange(float now)
    {
        started=now; hostGeneration=hostGeneration%65000+1; hasOrigin=false; hostOrigin=Vector3.zero;
        foreach (var channel in listeners)
            if (channel && channel.actor && channel.actor.NetworkPlayer != null)
            {
                ChooseOrigin(channel);
                channel.Reply();
            }
    }

    void ReceiveIceHost(IPlayer sender, Stream stream) => AcceptHello(sender, stream, true);
    void ReceiveHost(IPlayer sender, Stream stream) => AcceptHello(sender, stream, false);
    void AcceptHello(IPlayer sender, Stream stream, bool withIce)
    {
        if (!stream.IsReadingOnServerNonLocalTest() || sender == null || !ReferenceEquals(sender, actor.NetworkPlayer)) return;
        iceProtocol = withIce;
        listeners.Add(this);
        ChooseOrigin(this);
        Reply();
    }
    void Reply()
    {
        int id=hostGeneration, state=hostWeather;
        int build=buildup, hold=steady, fade=clearing;
        int age=hostWeather!=Clear ? Mathf.Clamp(Mathf.RoundToInt((Time.realtimeSinceStartup-started)*100),0,(build+hold+fade)*100) : 0;
        int x=Mathf.Clamp(Mathf.RoundToInt(hostOrigin.x),-100000,100000);
        int y=Mathf.Clamp(Mathf.RoundToInt(hostOrigin.y),-100000,100000);
        int z=Mathf.Clamp(Mathf.RoundToInt(hostOrigin.z),-100000,100000);
        int cold = hostInitialCold;
        if (iceProtocol && hostWeather == Clear)
            age = Mathf.RoundToInt(Mathf.Clamp(Time.realtimeSinceStartup-started, 0, MaxStormSeconds)*100f);
        InternalMessage.SendToPlayers(actor.Entity,iceProtocol ? IceWire : Wire,(_,s)=>{
            Transfer(s,ref id,ref state,ref age,ref x,ref y,ref z,ref build,ref hold,ref fade);
            if (iceProtocol) s.SerializeInteger(ref cold,0,MaxCold);
        },
            NetworkEntity.SyncChannel,new IPlayer[]{actor.NetworkPlayer});
    }
#endif

    internal int buildupSeconds, steadySeconds, clearingSeconds;
    internal int Duration => buildupSeconds + steadySeconds + clearingSeconds;
    internal bool connected;
    internal int weather;
    internal bool active => weather != Clear;
    internal int generation;
    internal Vector3 origin;
    internal float startTime;
    float nextHello;
    int probes;
#if QUEST
    static readonly SerializeMethod Empty = (SerializeMethod)new System.Action<IPlayer, Stream>((_, stream) => {});
    SerializeMethod receiver, iceReceiver;
    internal static StormChannel Local { get; private set; }
    public static implicit operator bool(StormChannel value) => value != null;

    internal static void PollLocal()
    {
        var player = PlayerController.Current?.TryCast<PlayerCharacter>();
        if (!player || !player.IsLocalPlayer || player.Entity == null || !player.Entity.IsSendingMessages)
        {
            Local = null;
            return;
        }
        if (Local == null || Local.actor.Pointer != player.Pointer)
        {
            Local = new StormChannel();
            Local.Bind(player);
        }
        Local.Update();
    }
#else
    internal static StormChannel Local => PlayerController.Current ? PlayerController.Current.GetComponent<StormChannel>() : null;
#endif
    void Update()
    {
#if !QUEST
        if (TownRainTest.IsDedicatedHost) return;
#endif
        if (!actor || !actor.IsLocalPlayer || !actor.Entity.IsSendingMessages || NetworkSceneManager.IsServer ||
            Time.realtimeSinceStartup<nextHello) return;
        var wire = (connected ? iceProtocol : probes % 2 == 0) ? IceWire : Wire;
        nextHello=Time.realtimeSinceStartup+(connected?8f:(++probes<=3?2f:60f));
#if QUEST
        InternalMessage.SendToServer(actor.Entity.Cast<INetworkEntity>(), wire, Empty, NetworkEntity.SyncChannel);
#else
        InternalMessage.SendToServer(actor.Entity, wire, (_,stream)=>{}, NetworkEntity.SyncChannel);
#endif
    }
    void ReceiveIceClient(IPlayer sender, Stream stream) => ReadWeather(sender,stream,true);
    void ReceiveClient(IPlayer sender, Stream stream) => ReadWeather(sender,stream,false);
    void ReadWeather(IPlayer sender, Stream stream, bool withIce)
    {
#if QUEST
        if (!stream.IsReading || NetworkSceneManager.IsServer || !actor || !actor.IsLocalPlayer) return;
#else
        if (!stream.IsReadingOnRemoteClient() || !actor.IsLocalPlayer) return;
#endif
        int id=0,state=0,age=0,x=0,y=0,z=0,build=0,hold=0,fade=0;
        Transfer(stream,ref id,ref state,ref age,ref x,ref y,ref z,ref build,ref hold,ref fade);
        iceProtocol = withIce;
        initialCold = 0;
        if (withIce) stream.SerializeInteger(ref initialCold,0,MaxCold);
        float stamp=Time.unscaledTime-age*0.01f;
        if (!connected || id!=generation || Mathf.Abs(stamp-startTime)>0.4f) startTime=stamp;
        buildupSeconds=build; steadySeconds=hold; clearingSeconds=fade;
        connected=true; generation=id; weather=state; origin=new Vector3(x,y,z);
    }

    static void Transfer(Stream s,ref int id,ref int state,ref int age,ref int x,ref int y,ref int z,ref int build,ref int hold,ref int fade)
    {
        s.SerializeInteger(ref id,0,65000);s.SerializeInteger(ref state,0,2);s.SerializeInteger(ref age,0,MaxAgeTicks);
        s.SerializeInteger(ref x,-100000,100000);s.SerializeInteger(ref y,-100000,100000);s.SerializeInteger(ref z,-100000,100000);
        s.SerializeInteger(ref build, 0, MaxStormSeconds);
        s.SerializeInteger(ref hold, 0, MaxStormSeconds);
        s.SerializeInteger(ref fade, 0, MaxStormSeconds);
    }
}
#if !QUEST
[HarmonyPatch(typeof(PlayerController), nameof(PlayerController.Initialize))]
internal static class StormHooks
{
    static void Postfix(PlayerController __instance)
    {
        var actor=__instance as PlayerCharacter;
        if (!actor) return;
        var channel=actor.GetComponent<StormChannel>() ?? actor.gameObject.AddComponent<StormChannel>();
        channel.Bind(actor);
    }
}


#endif
