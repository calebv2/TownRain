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
        var lightning = MelonPreferences.CreateCategory("TownRainLightning");
        StormChannel.StrikePlayers = lightning.CreateEntry("LightningStrikesPlayers", true,
            description: "Let lightning occasionally hit players who stand outdoors during rain. Players get a crackle warning about a second before.");
        StormChannel.PlayerStrikeChance = lightning.CreateEntry("PlayerStrikeChance", 1f / 150f,
            description: "Chance from 0 to 1 that a lightning strike targets an exposed player running TownRain. 0.0067 is about 1 in 150 strikes.");
        StormChannel.PlayerStrikeDamage = lightning.CreateEntry("PlayerStrikeDamage", 35f,
            description: "Damage from a direct hit, in percent of the player's maximum health. A strike always leaves the player alive.");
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

    [Command("forecast", "Current weather and the next three storms as JSON, for the Discord bot and the dashboard.")]
    public static string Forecast()
    {
        return StormChannel.ForecastJson();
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
    // Lightning hello and reply carry the ice payload. Strikes are only sent to clients that said hello on it.
    const EntityMessageType LightningWire = (EntityMessageType)244;
    const EntityMessageType StrikeWire = (EntityMessageType)245;
    internal const int MaxStrikeIndex = 4095;
    bool iceProtocol, lightningProtocol;
    internal bool SupportsIce => iceProtocol;
    internal bool SupportsLightning => lightningProtocol;

    internal struct StrikeNotice
    {
        internal int Index;
        internal float Time;
        internal Vector3 Point;
        internal bool Target;
    }
    // Server-chosen strikes for the current storm, newest last. The weather client consumes them.
    internal readonly Queue<StrikeNotice> Strikes = new Queue<StrikeNotice>();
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
        lightningReceiver = (SerializeMethod)new System.Action<IPlayer, Stream>(ReceiveLightningClient);
        strikeReceiver = (SerializeMethod)new System.Action<IPlayer, Stream>(ReceiveStrike);
        actor.Entity.MessageHandler.SetHandler(IceWire, iceReceiver);
        actor.Entity.MessageHandler.SetHandler(Wire, receiver);
        actor.Entity.MessageHandler.SetHandler(LightningWire, lightningReceiver);
        actor.Entity.MessageHandler.SetHandler(StrikeWire, strikeReceiver);
#else
        if (TownRainTest.IsDedicatedHost)
        {
            actor.Entity.MessageHandler.SetHandler(Wire, ReceiveHost);
            actor.Entity.MessageHandler.SetHandler(IceWire, ReceiveIceHost);
            actor.Entity.MessageHandler.SetHandler(LightningWire, ReceiveLightningHost);
        }
        else
        {
            actor.Entity.MessageHandler.SetHandler(Wire, ReceiveClient);
            actor.Entity.MessageHandler.SetHandler(IceWire, ReceiveIceClient);
            actor.Entity.MessageHandler.SetHandler(LightningWire, ReceiveLightningClient);
            actor.Entity.MessageHandler.SetHandler(StrikeWire, ReceiveStrike);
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
        hostPattern = null; hits.Clear();
        listeners.Clear(); hostGeneration=schedule.Next(1, 65000); hostWeather=Clear; hostInitialCold=0;
        plan.Clear(); forecastPattern = null; nextForecastWrite = 0; scheduledOnce = false;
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
            plan.Clear();
            FillPlan();
            nextChange = now + plan[0].GapBefore;
        }
        if (now >= nextForecastWrite) WriteForecast(now);
        SnowEncounters.Tick(hostWeather == Snow && now >= started+buildup && now < nextChange-clearing, hostGeneration, now);
        HostLightning(now);
        if (now < nextChange) return;

        if (hostWeather == Clear)
        {
            FillPlan();
            var next = plan[0];
            plan.RemoveAt(0);
            FillPlan();
            BeginStorm(next.Kind, next.Seconds, now, manual: false);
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
        if (hostWeather == Clear) return plan.Count > 0
            ? $"Clear skies. Next: {Name(plan[0].Kind)} for about {(plan[0].Seconds + 59) / 60} min, buildup in {time}."
            : $"Clear skies. Next storm buildup in {time}.";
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
        FillPlan();
        nextChange = now + plan[0].GapBefore;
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

    // Upcoming storms are rolled ahead of time so the forecast can name them. The first entry's gap is
    // the clear time before it; when a storm is running, that gap starts when the storm ends.
    struct PlannedStorm { internal int Kind, Seconds, GapBefore; }
    const int PlannedAhead = 3;
    static readonly List<PlannedStorm> plan = new List<PlannedStorm>();
    static StormPattern forecastPattern;
    static int forecastGeneration;
    static float nextForecastWrite;

    static void FillPlan()
    {
        while (plan.Count < PlannedAhead)
        {
            int kind = schedule.Next(100) < Mathf.Clamp(SnowChance.Value, 0, 100) ? Snow : Rain;
            var duration = kind == Snow ? SnowLength : RainLength;
            int gap = !scheduledOnce ? FirstStormWait.Pick(schedule) : ClearPeriod.Pick(schedule);
            scheduledOnce = true;
            plan.Add(new PlannedStorm { Kind = kind, Seconds = duration.Pick(schedule, lowerBound: 3), GapBefore = gap });
        }
    }
    static bool scheduledOnce;

    static string Name(int kind) => kind == Snow ? "snow" : kind == Rain ? "rain" : "clear";

    internal static string ForecastJson()
    {
        float now = Time.realtimeSinceStartup;
        if (!scheduled) return "{\"version\":1,\"ready\":false}";
        var invariant = System.Globalization.CultureInfo.InvariantCulture;
        int change = Math.Max(0, (int)Math.Ceiling(nextChange - now));
        string phase = "clear";
        float intensity = 0f;
        int precipitationIn = 0, thunder = 0;
        if (hostWeather != Clear)
        {
            if (forecastPattern == null || forecastGeneration != hostGeneration)
            {
                forecastPattern = new StormPattern(hostGeneration, hostWeather == Snow, steady + clearing, steady);
                forecastGeneration = hostGeneration;
            }
            float precipitation = now - started - buildup;
            if (precipitation < 0) { phase = "building"; precipitationIn = (int)Math.Ceiling(-precipitation); }
            else
            {
                phase = change <= clearing ? "tapering" : "falling";
                forecastPattern.Evaluate(precipitation, out intensity, out _);
            }
            if (hostWeather == Rain) thunder = Math.Max(0, Math.Min(forecastPattern.StrikeCount, MaxStrikeIndex + 1) - Math.Max(0, forecastPattern.StrikeAt(Math.Max(0f, precipitation)) + 1));
        }
        int cold = Mathf.RoundToInt(HostCold);
        var json = new System.Text.StringBuilder(512);
        json.Append("{\"version\":1,\"ready\":true");
        json.Append(",\"time\":").Append(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        json.Append(",\"weather\":\"").Append(Name(hostWeather)).Append('"');
        json.Append(",\"phase\":\"").Append(phase).Append('"');
        json.Append(",\"changeIn\":").Append(change);
        json.Append(",\"precipitationIn\":").Append(precipitationIn);
        json.Append(",\"intensity\":").Append(intensity.ToString("0.00", invariant));
        json.Append(",\"thunderLeft\":").Append(thunder);
        json.Append(",\"cold\":").Append(cold);
        json.Append(",\"pondsFrozen\":").Append(cold >= 110 ? "true" : "false");
        json.Append(",\"upcoming\":[");
        long at = change;
        for (int i = 0; i < plan.Count; i++)
        {
            if (i > 0) at += plan[i - 1].Seconds + plan[i].GapBefore;
            else if (hostWeather != Clear) at += plan[0].GapBefore;
            if (i > 0) json.Append(',');
            json.Append("{\"weather\":\"").Append(Name(plan[i].Kind)).Append("\",\"startsIn\":").Append(at)
                .Append(",\"minutes\":").Append((plan[i].Seconds + 59) / 60).Append('}');
        }
        json.Append("]}");
        return json.ToString();
    }

    static void WriteForecast(float now)
    {
        nextForecastWrite = now + 15f;
        try
        {
            string folder = System.IO.Path.Combine(MelonLoader.Utils.MelonEnvironment.UserDataDirectory, "TownRain");
            System.IO.Directory.CreateDirectory(folder);
            string path = System.IO.Path.Combine(folder, "forecast.json"), temp = path + ".tmp";
            System.IO.File.WriteAllText(temp, ForecastJson());
            if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
            System.IO.File.Move(temp, path);
        }
        catch (Exception error)
        {
            nextForecastWrite = now + 300f;
            MelonLogger.Warning("Could not write the weather forecast file: " + error.Message);
        }
    }

    static void PublishChange(float now)
    {
        nextForecastWrite = 0;
        started=now; hostGeneration=hostGeneration%65000+1; hasOrigin=false; hostOrigin=Vector3.zero;
        foreach (var channel in listeners)
            if (channel && channel.actor && channel.actor.NetworkPlayer != null)
            {
                ChooseOrigin(channel);
                channel.Reply();
            }
    }

    void ReceiveLightningHost(IPlayer sender, Stream stream) => AcceptHello(sender, stream, true, true);
    void ReceiveIceHost(IPlayer sender, Stream stream) => AcceptHello(sender, stream, true, false);
    void ReceiveHost(IPlayer sender, Stream stream) => AcceptHello(sender, stream, false, false);
    void AcceptHello(IPlayer sender, Stream stream, bool withIce, bool withLightning)
    {
        if (!stream.IsReadingOnServerNonLocalTest() || sender == null || !ReferenceEquals(sender, actor.NetworkPlayer)) return;
        iceProtocol = withIce;
        lightningProtocol = withLightning;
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
        InternalMessage.SendToPlayers(actor.Entity,lightningProtocol ? LightningWire : iceProtocol ? IceWire : Wire,(_,s)=>{
            Transfer(s,ref id,ref state,ref age,ref x,ref y,ref z,ref build,ref hold,ref fade);
            if (iceProtocol) s.SerializeInteger(ref cold,0,MaxCold);
        },
            NetworkEntity.SyncChannel,new IPlayer[]{actor.NetworkPlayer});
    }

    // Lightning is decided here so every player sees the same bolts and only the server deals damage.
    internal static MelonPreferences_Entry<bool> StrikePlayers;
    internal static MelonPreferences_Entry<float> PlayerStrikeChance, PlayerStrikeDamage;
    const float StrikeLead = 1.25f, StrikeNear = 140f, StrikeFar = 1300f, DodgeRadius = 3f;
    static readonly Alta.Impact.DamageData LightningDamage = new Alta.Impact.DamageData(Alta.Impact.DamageSource.Fire);
    static readonly System.Random sky = new System.Random();
    static readonly List<StormChannel> observers = new List<StormChannel>();
    static StormPattern hostPattern;
    static int patternGeneration, nextStrike;
    struct PendingHit { internal StormChannel Target; internal Vector3 Point; internal float Time; }
    static readonly List<PendingHit> hits = new List<PendingHit>();

    static void HostLightning(float now)
    {
        if (hostWeather != Rain) { hostPattern = null; hits.Clear(); return; }
        if (hostPattern == null || patternGeneration != hostGeneration)
        {
            hostPattern = new StormPattern(hostGeneration, false, steady + clearing, steady);
            patternGeneration = hostGeneration;
            nextStrike = hostPattern.StrikeAt(now - started - buildup + StrikeLead) + 1;
            hits.Clear();
        }
        float precipitation = now - started - buildup;
        while (nextStrike < hostPattern.StrikeCount && nextStrike <= MaxStrikeIndex &&
               hostPattern.StrikeTime(nextStrike) - StrikeLead <= precipitation)
        {
            Announce(nextStrike, started + buildup + hostPattern.StrikeTime(nextStrike));
            nextStrike++;
        }
        for (int i = hits.Count - 1; i >= 0; i--)
        {
            if (now < hits[i].Time) continue;
            Hit(hits[i]);
            hits.RemoveAt(i);
        }
    }

    static void Announce(int index, float when)
    {
        observers.Clear();
        foreach (var channel in listeners)
            if (channel && channel.lightningProtocol && channel.actor && channel.actor.NetworkPlayer != null) observers.Add(channel);
        if (observers.Count == 0) return;
        StormChannel victim = null;
        if (StrikePlayers.Value && sky.NextDouble() < Mathf.Clamp01(PlayerStrikeChance.Value))
        {
            int start = sky.Next(observers.Count);
            for (int i = 0; i < observers.Count && !victim; i++)
                if (CanBeStruck(observers[(start + i) % observers.Count])) victim = observers[(start + i) % observers.Count];
        }
        Vector3 point = victim ? victim.actor.RealFeetPosition : RandomGround(observers[sky.Next(observers.Count)].actor.RealFeetPosition);
        int age = Mathf.Clamp(Mathf.RoundToInt((when - started) * 100f), 0, MaxAgeTicks);
        int id = hostGeneration, x = Coordinate(point.x), y = Coordinate(point.y), z = Coordinate(point.z);
        foreach (var channel in observers)
        {
            int target = channel == victim ? 1 : 0, strike = index;
            InternalMessage.SendToPlayers(channel.actor.Entity, StrikeWire,
                (_, s) => TransferStrike(s, ref id, ref strike, ref age, ref x, ref y, ref z, ref target),
                NetworkEntity.SyncChannel, new IPlayer[] { channel.actor.NetworkPlayer });
        }
        if (victim)
        {
            hits.Add(new PendingHit { Target = victim, Point = point, Time = when });
            MelonLogger.Msg("Lightning will strike near " + victim.actor.name + " in " + (when - Time.realtimeSinceStartup).ToString("F1") + " s.");
        }
    }

    static int Coordinate(float value) => Mathf.Clamp(Mathf.RoundToInt(value), -100000, 100000);

    static Vector3 RandomGround(Vector3 center)
    {
        for (int attempt = 0; ; attempt++)
        {
            // Uniform over the ring between StrikeNear and StrikeFar, so strikes spread across the map.
            float angle = (float)sky.NextDouble() * Mathf.PI * 2f;
            float radius = Mathf.Sqrt(Mathf.Lerp(StrikeNear * StrikeNear, StrikeFar * StrikeFar, (float)sky.NextDouble()));
            var point = center + new Vector3(Mathf.Cos(angle) * radius, 0, Mathf.Sin(angle) * radius);
            bool crowded = false;
            foreach (var channel in observers)
                if (channel.actor && HorizontalDistance(channel.actor.RealFeetPosition, point) < 60f) crowded = true;
            if (crowded && attempt < 6) continue;
            if (Physics.Raycast(point + Vector3.up * 900f, Vector3.down, out var ground, 1800f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) point.y = ground.point.y;
            return point;
        }
    }

    static float HorizontalDistance(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

    // Same test as the client roof sound: anything solid overhead counts as cover.
    static bool CanBeStruck(StormChannel channel)
    {
        var player = channel ? channel.actor : null;
        if (!player || !player.IsAlive || player.Entity == null || player.Entity.IsBeingDestroyed) return false;
        var health = player.Health;
        if (!health || health.Health <= 1f) return false;
        Vector3 feet = player.RealFeetPosition, head = feet + Vector3.up * 1.7f;
        if (WeatherRegions.IsExcluded(Alta.Chunks.LocationChunkHelper.GetBestContaining(feet))) return false;
        return !StormSound.HasRoof(head);
    }

    static void Hit(PendingHit hit)
    {
        var player = hit.Target ? hit.Target.actor : null;
        if (!player || !CanBeStruck(hit.Target)) return;
        if (HorizontalDistance(player.RealFeetPosition, hit.Point) > DodgeRadius)
        {
            MelonLogger.Msg("Lightning missed " + player.name + ".");
            return;
        }
        var health = player.Health;
        float damage = Mathf.Clamp(PlayerStrikeDamage.Value, 0f, 100f) / 100f * health.MaxHealth * Alta.Impact.ImpactHit.DamageMultiplier;
        damage = Mathf.Min(damage, health.Health - 1f);
        if (damage <= 0f) return;
        health.ReceiveDamage(damage, 0f, LightningDamage);
        MelonLogger.Msg("Lightning struck " + player.name + " for " + damage.ToString("F1") + " damage.");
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
    SerializeMethod receiver, iceReceiver, lightningReceiver, strikeReceiver;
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
        EntityMessageType wire;
        if (connected) wire = lightningProtocol ? LightningWire : iceProtocol ? IceWire : Wire;
        else wire = probes % 3 == 0 ? LightningWire : probes % 3 == 1 ? IceWire : Wire;
        nextHello=Time.realtimeSinceStartup+(connected?8f:(++probes<=3?2f:60f));
#if QUEST
        InternalMessage.SendToServer(actor.Entity.Cast<INetworkEntity>(), wire, Empty, NetworkEntity.SyncChannel);
#else
        InternalMessage.SendToServer(actor.Entity, wire, (_,stream)=>{}, NetworkEntity.SyncChannel);
#endif
    }
    void ReceiveLightningClient(IPlayer sender, Stream stream) => ReadWeather(sender,stream,true,true);
    void ReceiveIceClient(IPlayer sender, Stream stream) => ReadWeather(sender,stream,true,false);
    void ReceiveClient(IPlayer sender, Stream stream) => ReadWeather(sender,stream,false,false);
    bool ReadingOnClient(Stream stream)
    {
#if QUEST
        return stream.IsReading && !NetworkSceneManager.IsServer && actor && actor.IsLocalPlayer;
#else
        return stream.IsReadingOnRemoteClient() && actor.IsLocalPlayer;
#endif
    }
    void ReceiveStrike(IPlayer sender, Stream stream)
    {
        if (!ReadingOnClient(stream)) return;
        int id=0,index=0,age=0,x=0,y=0,z=0,target=0;
        TransferStrike(stream,ref id,ref index,ref age,ref x,ref y,ref z,ref target);
        if (!connected || id != generation) return;
        Strikes.Enqueue(new StrikeNotice { Index=index, Time=startTime+age*0.01f, Point=new Vector3(x,y,z), Target=target==1 });
        while (Strikes.Count > 16) Strikes.Dequeue();
    }
    void ReadWeather(IPlayer sender, Stream stream, bool withIce, bool withLightning)
    {
        if (!ReadingOnClient(stream)) return;
        lightningProtocol = withLightning;
        int id=0,state=0,age=0,x=0,y=0,z=0,build=0,hold=0,fade=0;
        Transfer(stream,ref id,ref state,ref age,ref x,ref y,ref z,ref build,ref hold,ref fade);
        iceProtocol = withIce;
        initialCold = 0;
        if (withIce) stream.SerializeInteger(ref initialCold,0,MaxCold);
        float stamp=Time.unscaledTime-age*0.01f;
        if (!connected || id!=generation || Mathf.Abs(stamp-startTime)>0.4f) startTime=stamp;
        buildupSeconds=build; steadySeconds=hold; clearingSeconds=fade;
        if (generation != id) Strikes.Clear();
        connected=true; generation=id; weather=state; origin=new Vector3(x,y,z);
    }

    static void TransferStrike(Stream s,ref int id,ref int index,ref int age,ref int x,ref int y,ref int z,ref int target)
    {
        s.SerializeInteger(ref id,0,65000);s.SerializeInteger(ref index,0,MaxStrikeIndex);s.SerializeInteger(ref age,0,MaxAgeTicks);
        s.SerializeInteger(ref x,-100000,100000);s.SerializeInteger(ref y,-100000,100000);s.SerializeInteger(ref z,-100000,100000);
        s.SerializeInteger(ref target,0,1);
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
