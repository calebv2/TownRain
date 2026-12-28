using System;
using System.Collections.Generic;
using MelonLoader;
using UnityEngine;

internal sealed class StormSound
{
	private struct Strike
	{
		internal int Index;

		internal float Time;

		internal Vector3 Point;

		internal bool Target;

		internal bool Warned;

		internal bool Heard;

		internal bool Grounded;

		internal float Second;

		internal float Third;
	}

	private struct Rumble
	{
		internal float Due;

		internal float Volume;

		internal int Effect;
	}

	private const float SoundSpeed = 340f;

	private const float WarningSeconds = 1.15f;

	private const float Visible = 1.1f;

	private WeatherPlayback playback;

	private GameObject sources;

	private bool audioReported;

	private LightningBolt bolt;

	private Light flashLight;

	private float nextProbe;

	private float underCover;

	private bool covered;

	private int previousStrike;

	private readonly List<Strike> strikes = new List<Strike>();

	private readonly List<Rumble> rumbles = new List<Rumble>();

	private int generationSalt;

	internal Light FlashLight => flashLight;

	internal float Flash { get; private set; }

	internal bool Active => playback != null;

	internal void Begin(float age, float buildup, StormPattern pattern)
	{
		End();
		sources = new GameObject("Storm ambience");
		playback = new WeatherPlayback();
		audioReported = false;
		previousStrike = pattern.StrikeAt(age - buildup - 1f);
		nextProbe = 0f;
		underCover = 0f;
	}

	internal static bool HasRoof(Vector3 head)
	{
		RaycastHit[] array = Physics.RaycastAll(head + Vector3.up * 120f, Vector3.down, 119.4f, -5, QueryTriggerInteraction.Ignore);
		for (int i = 0; i < array.Length; i++)
		{
			RaycastHit raycastHit = array[i];
			Rigidbody rigidbody = raycastHit.rigidbody;
			if (!rigidbody || (rigidbody.isKinematic && raycastHit.point.y > head.y + 1f))
			{
				return true;
			}
		}
		return false;
	}

	internal static Vector3 StrikePoint(Vector3 anchor, int generation, int strike)
	{
		System.Random random = new System.Random(generation * 37 + strike * 739);
		float f = (float)random.NextDouble() * (float)Math.PI * 2f;
		float num = Mathf.Sqrt(Mathf.Lerp(19600f, 1690000f, (float)random.NextDouble()));
		return anchor + new Vector3(Mathf.Cos(f) * num, 0f, Mathf.Sin(f) * num);
	}

	private void Add(int index, float time, Vector3 point, bool target)
	{
		foreach (Strike strike in strikes)
		{
			if (strike.Index == index)
			{
				return;
			}
		}
		System.Random random = new System.Random(index * 131 + 7);
		float num = 0.055f + (float)random.NextDouble() * 0.06f;
		float third = ((random.NextDouble() < 0.6) ? (num + 0.07f + (float)random.NextDouble() * 0.1f) : (-1f));
		strikes.Add(new Strike
		{
			Index = index,
			Time = time,
			Point = point,
			Target = target,
			Second = num,
			Third = third
		});
	}

	private static float Strokes(in Strike strike, float t, out float leader)
	{
		leader = ((t < 0f) ? 0f : Mathf.Exp((0f - t) * 9f));
		if (t < 0f)
		{
			return 0f;
		}
		float num = Mathf.SmoothStep(0f, 1f, t / 0.025f) * Mathf.Exp((0f - Mathf.Max(0f, t - 0.025f)) * 26f);
		if (t >= strike.Second)
		{
			num = Mathf.Max(num, 0.85f * Mathf.Exp((0f - (t - strike.Second)) * 30f));
		}
		if (strike.Third > 0f && t >= strike.Third)
		{
			num = Mathf.Max(num, 0.7f * Mathf.Exp((0f - (t - strike.Third)) * 30f));
		}
		return num + 0.12f * Mathf.Exp((0f - t) * 3.5f);
	}

	internal void Tick(Camera view, Material clouds, Shader shader, int layer, float age, float buildup, float strength, StormPattern pattern, StormChannel channel, Vector3 anchor, int generation, float flashLevel, float ambienceVolume)
	{
		if (!sources || !view)
		{
			return;
		}
		if (!audioReported && (playback.OutputReady || playback.Error != null))
		{
			audioReported = true;
			if (playback.Error != null)
			{
				MelonLogger.Warning(playback.Error);
			}
			else
			{
				MelonLogger.Msg("Town Rain connected to the default audio output.");
			}
		}
		playback.Alive();
		float unscaledTime = Time.unscaledTime;
		Vector3 position = view.transform.position;
		if (unscaledTime >= nextProbe)
		{
			nextProbe = unscaledTime + 0.24f;
			covered = HasRoof(position);
		}
		underCover = Mathf.MoveTowards(underCover, covered ? 1 : 0, Time.unscaledDeltaTime * 1.8f);
		float num = Mathf.Clamp01((age - buildup) / 2f) * strength * Mathf.Clamp01(ambienceVolume);
		playback.Outside = num * Mathf.Lerp(0.64f, 0.18f, underCover);
		playback.Shelter = num * underCover * 0.74f;
		float num2 = unscaledTime - age;
		if ((bool)channel && channel.SupportsLightning)
		{
			while (channel.Strikes.Count > 0)
			{
				StormChannel.StrikeNotice strikeNotice = channel.Strikes.Dequeue();
				Add(strikeNotice.Index, strikeNotice.Time, strikeNotice.Point, strikeNotice.Target);
			}
		}
		else
		{
			int num3 = pattern.StrikeAt(age - buildup);
			if (num3 > previousStrike)
			{
				previousStrike = num3;
				if (strength >= 0.5f)
				{
					Vector3 point = StrikePoint(anchor, generation, num3);
					point.y = position.y;
					Add(num3, num2 + buildup + pattern.StrikeTime(num3), point, target: false);
				}
			}
		}
		UpdateLightning(view, clouds, shader, layer, unscaledTime, position, strength, flashLevel);
		for (int num4 = rumbles.Count - 1; num4 >= 0; num4--)
		{
			if (!(unscaledTime < rumbles[num4].Due))
			{
				playback.Play(rumbles[num4].Effect, rumbles[num4].Volume);
				rumbles.RemoveAt(num4);
			}
		}
	}

	private void UpdateLightning(Camera view, Material clouds, Shader shader, int layer, float now, Vector3 head, float strength, float flashLevel)
	{
		float num = 0f;
		float leader = 0f;
		int num2 = -1;
		for (int num3 = strikes.Count - 1; num3 >= 0; num3--)
		{
			Strike strike = strikes[num3];
			float num4 = now - strike.Time;
			if (num4 > 2.1f)
			{
				strikes.RemoveAt(num3);
			}
			else
			{
				if (strike.Target && !strike.Warned && num4 >= -1.15f)
				{
					strike.Warned = true;
					if (num4 < 0.2f)
					{
						playback.Play(1, 0.55f);
					}
				}
				if (num4 >= 0f && !strike.Grounded)
				{
					strike.Grounded = true;
					if (Physics.Raycast(new Vector3(strike.Point.x, Mathf.Max(strike.Point.y, head.y) + 600f, strike.Point.z), Vector3.down, out var hitInfo, 1400f, -5, QueryTriggerInteraction.Ignore) && !strike.Target)
					{
						strike.Point = hitInfo.point;
					}
				}
				if (num4 >= 0f && !strike.Heard)
				{
					strike.Heard = true;
					float num5 = Vector3.Distance(head, strike.Point);
					if (num4 < 1.5f)
					{
						float b = num5 / 340f - num4;
						float num6 = Mathf.Lerp(0.95f, 0.58f, underCover);
						rumbles.Add(new Rumble
						{
							Due = now + Mathf.Max(0f, b),
							Effect = 0,
							Volume = Mathf.Clamp(1f - num5 / 1600f, 0.3f, 1f) * num6
						});
						if (num5 < 160f)
						{
							rumbles.Add(new Rumble
							{
								Due = now + Mathf.Max(0f, b),
								Effect = 2,
								Volume = Mathf.Lerp(0.9f, 0.3f, num5 / 160f) * num6
							});
						}
					}
				}
				strikes[num3] = strike;
				if (!(num4 < 0f) && !(num4 > 1.1f))
				{
					float num7 = Strokes(in strike, num4, out var leader2);
					float num8 = Mathf.Lerp(1f, 0.4f, Mathf.InverseLerp(200f, 1400f, Vector3.Distance(head, strike.Point)));
					num7 *= num8;
					if (num7 > num)
					{
						num = num7;
						leader = leader2;
						num2 = num3;
					}
				}
			}
		}
		Flash = Mathf.Clamp01(flashLevel) * Mathf.Clamp01(num) * Mathf.Max(strength, 0.35f);
		if (!clouds)
		{
			return;
		}
		clouds.SetFloat("_Lightning", Flash * 2.5f);
		if (num2 < 0)
		{
			bolt?.Hide();
			if ((bool)flashLight)
			{
				flashLight.enabled = false;
			}
			return;
		}
		Strike strike2 = strikes[num2];
		if (bolt == null)
		{
			bolt = new LightningBolt(sources.transform, shader);
		}
		bolt.Build(generationSalt + strike2.Index, strike2.Point);
		clouds.SetVector("_LightningDir", (UnityEngine.Vector3)(bolt.Top - head).normalized);
		bolt.Show(view, layer, Mathf.Clamp01(num * 1.3f) * Mathf.Max(strength, 0.5f), leader);
		if (!flashLight)
		{
			GameObject gameObject = new GameObject("TownRain lightning flash");
			gameObject.transform.SetParent(sources.transform, worldPositionStays: false);
			flashLight = gameObject.AddComponent<Light>();
			flashLight.type = LightType.Directional;
			flashLight.color = new Color(0.78f, 0.85f, 1f);
			flashLight.shadows = LightShadows.None;
			flashLight.renderMode = LightRenderMode.ForceVertex;
		}
		flashLight.transform.rotation = Quaternion.LookRotation((strike2.Point - bolt.Top).normalized * 0.4f + (head - bolt.Top).normalized * 0.6f);
		flashLight.intensity = Flash * 1.4f;
		flashLight.enabled = Flash > 0.02f;
	}

	internal void SetGeneration(int generation)
	{
		if (generationSalt != generation * 5003)
		{
			generationSalt = generation * 5003;
			strikes.Clear();
			rumbles.Clear();
		}
	}

	internal void End()
	{
		bolt?.Destroy();
		bolt = null;
		if ((bool)sources)
		{
			sources.SetActive(value: false);
			UnityEngine.Object.Destroy(sources);
		}
		sources = null;
		flashLight = null;
		Flash = 0f;
		strikes.Clear();
		rumbles.Clear();
		playback?.Dispose();
		playback = null;
	}

	internal void Dispose()
	{
		End();
	}
}
