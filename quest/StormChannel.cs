using System;
using System.Collections.Generic;
using Il2CppAlta.Character;
using Il2CppAlta.Networking;
using Il2CppAlta.Networking.Scripts.Player;
using Il2CppAlta.Serialization;
using UnityEngine;

/// <summary>Asks the server for the shared weather on the local player's entity and keeps the answer.</summary>
internal sealed class StormChannel
{
	internal struct StrikeNotice
	{
		internal int Index;

		internal float Time;

		internal Vector3 Point;

		internal bool Target;
	}

	private const EntityMessageType Wire = (EntityMessageType)242;

	private const EntityMessageType IceWire = (EntityMessageType)243;

	private const EntityMessageType LightningWire = (EntityMessageType)244;

	private const EntityMessageType StrikeWire = (EntityMessageType)245;

	internal const int MaxStrikeIndex = 4095;

	private bool iceProtocol;

	private bool lightningProtocol;

	internal readonly Queue<StrikeNotice> Strikes = new Queue<StrikeNotice>();

	private int initialCold;

	internal const int MaxCold = 1800;

	internal const int Clear = 0;

	internal const int Rain = 1;

	internal const int Snow = 2;

	internal const int MaxStormSeconds = 5400;

	private const int MaxAgeTicks = 540000;

	private PlayerCharacter actor;

	internal int buildupSeconds;

	internal int steadySeconds;

	internal int clearingSeconds;

	internal bool connected;

	internal int weather;

	internal int generation;

	internal Vector3 origin;

	internal float startTime;

	private float nextHello;

	private int probes;

	private static readonly SerializeMethod Empty = (SerializeMethod)(Action<IPlayer, Il2CppAlta.Serialization.Stream>)((_, _) => { });

	private static float nextLook;

	private SerializeMethod receiver;

	private SerializeMethod iceReceiver;

	private SerializeMethod lightningReceiver;

	private SerializeMethod strikeReceiver;

	internal static StormChannel Local { get; private set; }

	internal bool SupportsIce => iceProtocol;

	internal bool SupportsLightning => lightningProtocol;

	internal float Cold => ColdAt(initialCold, weather, Time.unscaledTime - startTime, buildupSeconds);

	internal int Duration => buildupSeconds + steadySeconds + clearingSeconds;

	internal bool active => weather != 0;

	public static implicit operator bool(StormChannel channel)
	{
		return channel != null;
	}

	internal static void PollLocal()
	{
		if (Time.unscaledTime < nextLook)
		{
			return;
		}
		nextLook = Time.unscaledTime + 0.25f;
		PlayerCharacter player = PlayerController.Current?.TryCast<PlayerCharacter>();
		if (!player || !player.IsLocalPlayer || !player.Entity || !player.Entity.IsSendingMessages)
		{
			Local = null;
			return;
		}
		if (Local == null || !QuestCollections.Same(Local.actor, player))
		{
			Local = new StormChannel();
			Local.Bind(player);
		}
		Local.Update();
	}

	internal static float ColdAt(int initial, int kind, float age, int cloud)
	{
		age = Mathf.Max(0f, age);
		return Mathf.Clamp((float)initial + ((kind == 2) ? Mathf.Max(0f, age - (float)cloud) : ((0f - age) * 5f)), 0f, 1800f);
	}

	private void Bind(PlayerCharacter player)
	{
		actor = player;
		receiver = (SerializeMethod)(Action<IPlayer, Il2CppAlta.Serialization.Stream>)ReceiveClient;
		iceReceiver = (SerializeMethod)(Action<IPlayer, Il2CppAlta.Serialization.Stream>)ReceiveIceClient;
		lightningReceiver = (SerializeMethod)(Action<IPlayer, Il2CppAlta.Serialization.Stream>)ReceiveLightningClient;
		strikeReceiver = (SerializeMethod)(Action<IPlayer, Il2CppAlta.Serialization.Stream>)ReceiveStrike;
		actor.Entity.MessageHandler.SetHandler(Wire, receiver);
		actor.Entity.MessageHandler.SetHandler(IceWire, iceReceiver);
		actor.Entity.MessageHandler.SetHandler(LightningWire, lightningReceiver);
		actor.Entity.MessageHandler.SetHandler(StrikeWire, strikeReceiver);
	}

	private void Update()
	{
		if ((bool)actor && actor.IsLocalPlayer && actor.Entity.IsSendingMessages && !NetworkSceneManager.IsServer && !(Time.realtimeSinceStartup < nextHello))
		{
			EntityMessageType messageType = ((!connected) ? ((probes % 3 == 0) ? ((EntityMessageType)244) : ((probes % 3 == 1) ? ((EntityMessageType)243) : ((EntityMessageType)242))) : (lightningProtocol ? ((EntityMessageType)244) : (iceProtocol ? ((EntityMessageType)243) : ((EntityMessageType)242))));
			nextHello = Time.realtimeSinceStartup + (connected ? 8f : ((++probes <= 3) ? 2f : 60f));
			InternalMessage.SendToServer(actor.Entity.Cast<INetworkEntity>(), messageType, Empty, NetworkEntity.SyncChannel);
		}
	}

	private void ReceiveLightningClient(IPlayer sender, Il2CppAlta.Serialization.Stream stream)
	{
		ReadWeather(sender, stream, withIce: true, withLightning: true);
	}

	private void ReceiveIceClient(IPlayer sender, Il2CppAlta.Serialization.Stream stream)
	{
		ReadWeather(sender, stream, withIce: true, withLightning: false);
	}

	private void ReceiveClient(IPlayer sender, Il2CppAlta.Serialization.Stream stream)
	{
		ReadWeather(sender, stream, withIce: false, withLightning: false);
	}

	private bool ReadingOnClient(Il2CppAlta.Serialization.Stream stream)
	{
		if (stream.IsReadingOnRemoteClient())
		{
			return (bool)actor && actor.IsLocalPlayer;
		}
		return false;
	}

	private void ReceiveStrike(IPlayer sender, Il2CppAlta.Serialization.Stream stream)
	{
		if (!ReadingOnClient(stream))
		{
			return;
		}
		int id = 0;
		int index = 0;
		int age = 0;
		int x = 0;
		int y = 0;
		int z = 0;
		int target = 0;
		TransferStrike(stream, ref id, ref index, ref age, ref x, ref y, ref z, ref target);
		if (connected && id == generation)
		{
			Strikes.Enqueue(new StrikeNotice
			{
				Index = index,
				Time = startTime + (float)age * 0.01f,
				Point = new Vector3(x, y, z),
				Target = (target == 1)
			});
			while (Strikes.Count > 16)
			{
				Strikes.Dequeue();
			}
		}
	}

	private void ReadWeather(IPlayer sender, Il2CppAlta.Serialization.Stream stream, bool withIce, bool withLightning)
	{
		if (ReadingOnClient(stream))
		{
			lightningProtocol = withLightning;
			int id = 0;
			int state = 0;
			int age = 0;
			int x = 0;
			int y = 0;
			int z = 0;
			int build = 0;
			int hold = 0;
			int fade = 0;
			Transfer(stream, ref id, ref state, ref age, ref x, ref y, ref z, ref build, ref hold, ref fade);
			iceProtocol = withIce;
			initialCold = 0;
			if (withIce)
			{
				stream.SerializeInteger(ref initialCold, 0, 1800);
			}
			float num = Time.unscaledTime - (float)age * 0.01f;
			if (!connected || id != generation || Mathf.Abs(num - startTime) > 0.4f)
			{
				startTime = num;
			}
			buildupSeconds = build;
			steadySeconds = hold;
			clearingSeconds = fade;
			if (generation != id)
			{
				Strikes.Clear();
			}
			connected = true;
			generation = id;
			weather = state;
			origin = new Vector3(x, y, z);
		}
	}

	private static void TransferStrike(Il2CppAlta.Serialization.Stream s, ref int id, ref int index, ref int age, ref int x, ref int y, ref int z, ref int target)
	{
		s.SerializeInteger(ref id, 0, 65000);
		s.SerializeInteger(ref index, 0, 4095);
		s.SerializeInteger(ref age, 0, 540000);
		s.SerializeInteger(ref x, -100000, 100000);
		s.SerializeInteger(ref y, -100000, 100000);
		s.SerializeInteger(ref z, -100000, 100000);
		s.SerializeInteger(ref target, 0, 1);
	}

	private static void Transfer(Il2CppAlta.Serialization.Stream s, ref int id, ref int state, ref int age, ref int x, ref int y, ref int z, ref int build, ref int hold, ref int fade)
	{
		s.SerializeInteger(ref id, 0, 65000);
		s.SerializeInteger(ref state, 0, 2);
		s.SerializeInteger(ref age, 0, 540000);
		s.SerializeInteger(ref x, -100000, 100000);
		s.SerializeInteger(ref y, -100000, 100000);
		s.SerializeInteger(ref z, -100000, 100000);
		s.SerializeInteger(ref build, 0, 5400);
		s.SerializeInteger(ref hold, 0, 5400);
		s.SerializeInteger(ref fade, 0, 5400);
	}
}
