using System;
using System.Collections.Generic;
using Il2CppAlta.Chunks;
using Il2CppAlta.FriendLocation;
using UnityEngine;

internal sealed class WeatherRegions
{
	private readonly List<Bounds> excluded = new List<Bounds>();

	private float refreshAt;

	private float checkAt;

	private bool inside;

	private Vector3 lastPosition;

	private static GameObject snowPeak;

	private static float snowPeakCheckAt;

	internal static bool IsExcluded(ChunkRegion region, string identifier, string objectName)
	{
		if (region != ChunkRegion.caves && region != ChunkRegion.combatTrials && !HasRestrictedName(identifier))
		{
			return HasRestrictedName(objectName);
		}
		return true;
	}

	private static bool HasRestrictedName(string value)
	{
		if (string.IsNullOrEmpty(value))
		{
			return false;
		}
		if (!value.StartsWith("Trial ", StringComparison.OrdinalIgnoreCase) && value.IndexOf(" Trial", StringComparison.OrdinalIgnoreCase) < 0)
		{
			return value.StartsWith("Cave Layer", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	internal static bool IsExcluded(LocationChunk chunk)
	{
		if ((bool)chunk)
		{
			if (!IsCaveLayer(chunk))
			{
				return IsExcluded(chunk.ChunkRegion, chunk.ChunkIdentifier, chunk.name);
			}
			return true;
		}
		return false;
	}

	private static bool IsCaveLayer(LocationChunk chunk)
	{
		return chunk.TryCast<CaveLayerChunk>() != null;
	}

	// An area's kind does not change, and asking about every area nearby (names, types, other mods) took a while each time.
	private readonly Dictionary<IntPtr, bool> known = new Dictionary<IntPtr, bool>();

	private float forgetAt;

	private bool Known(LocationChunk chunk)
	{
		if (!chunk)
		{
			return false;
		}
		if (Time.unscaledTime >= forgetAt)
		{
			forgetAt = Time.unscaledTime + 20f;
			known.Clear();
		}
		if (!known.TryGetValue(chunk.Pointer, out var value))
		{
			known[chunk.Pointer] = value = IsExcluded(chunk);
		}
		return value;
	}

	private bool UpdateRegions(Vector3 position, LocationChunk occupied)
	{
		if (Time.unscaledTime >= refreshAt || (position - lastPosition).sqrMagnitude > 576f)
		{
			refreshAt = Time.unscaledTime + 0.75f;
			lastPosition = position;
			excluded.Clear();
			boxes.Clear();
			foreach (LocationChunk item in LocationChunkHelper.GetAllContaining(new Bounds(position, new Vector3(380f, 220f, 380f))).Managed())
			{
				if (Known(item))
				{
					Bounds bounds = item.Bounds;
					excluded.Add(bounds);
					Vector3 min = bounds.min, max = bounds.max;
					boxes.Add(new Box { x0 = min.x, y0 = min.y, z0 = min.z, x1 = max.x, y1 = max.y, z1 = max.z });
				}
			}
		}
		if (!Contains(position) && !Known(LocationChunkHelper.GetBestContaining(position, null)))
		{
			if (Known(occupied))
			{
				return occupied.Bounds.Contains(position);
			}
			return false;
		}
		return true;
	}

	internal bool Contains(Vector3 position)
	{
		foreach (Box box in boxes)
		{
			if (position.x >= box.x0 && position.x <= box.x1 && position.y >= box.y0 && position.y <= box.y1 && position.z >= box.z0 && position.z <= box.z1)
			{
				return true;
			}
		}
		return false;
	}

	internal bool Crosses(Vector3 from, Vector3 to)
	{
		if (excluded.Count == 0)
		{
			return false;
		}
		// Plain numbers: asking the game about every box for every drop was half of the rain's cost on the headset.
		foreach (Box box in boxes)
		{
			float near = 0f, far = 1f;
			if (Slab(from.x, to.x, box.x0, box.x1, ref near, ref far) && Slab(from.y, to.y, box.y0, box.y1, ref near, ref far) && Slab(from.z, to.z, box.z0, box.z1, ref near, ref far))
			{
				return true;
			}
		}
		return false;
	}

	private struct Box { internal float x0, y0, z0, x1, y1, z1; }

	private readonly List<Box> boxes = new List<Box>();

	// Does the piece of the line from a to b still inside the earlier slabs also pass through this one?
	private static bool Slab(float a, float b, float low, float high, ref float near, ref float far)
	{
		float d = b - a;
		if (d == 0f)
		{
			return a >= low && a <= high;
		}
		float t0 = (low - a) / d, t1 = (high - a) / d;
		if (t0 > t1)
		{
			(t0, t1) = (t1, t0);
		}
		near = Math.Max(near, t0);
		far = Math.Min(far, t1);
		return near <= far;
	}

	internal void Reset()
	{
		excluded.Clear();
		boxes.Clear();
		refreshAt = 0f;
		checkAt = 0f;
	}

	internal static bool OnSnowPeak(Vector3 position)
	{
		if (!(position.y < 700f) && !(position.x < -1450f) && !(position.x > -1050f) && !(position.z < 760f) && !(position.z > 1150f))
		{
			if (!snowPeak && !(Time.unscaledTime < snowPeakCheckAt))
			{
				snowPeakCheckAt = Time.unscaledTime + 10f;
				snowPeak = GameObject.Find("Winter Town - summit village");
			}
			return snowPeak;
		}
		return false;
	}

	internal bool Update(Vector3 position, LocationChunk occupied)
	{
		if (Time.unscaledTime >= checkAt)
		{
			checkAt = Time.unscaledTime + 0.25f;
			inside = UpdateRegions(position, occupied) | OnSnowPeak(position);
		}
		return inside;
	}
}
