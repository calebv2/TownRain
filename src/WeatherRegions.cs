using System;
using System.Collections.Generic;
using Alta.Chunks;
using Alta.FriendLocation;
using UnityEngine;

internal sealed class WeatherRegions
{
    readonly List<Bounds> excluded = new List<Bounds>();
    float refreshAt;
    Vector3 lastPosition;

    internal static bool IsExcluded(ChunkRegion region, string identifier, string objectName)
    {
        return region == ChunkRegion.caves || region == ChunkRegion.combatTrials ||
            HasRestrictedName(identifier) || HasRestrictedName(objectName);
    }

    static bool HasRestrictedName(string value)
    {
        if (string.IsNullOrEmpty(value)) return false;
        return value.StartsWith("Trial ", StringComparison.OrdinalIgnoreCase) ||
            value.IndexOf(" Trial", StringComparison.OrdinalIgnoreCase) >= 0 ||
            value.StartsWith("Cave Layer", StringComparison.OrdinalIgnoreCase);
    }

    internal static bool IsExcluded(LocationChunk chunk)
    {
        return chunk && (IsCaveLayer(chunk) ||
            IsExcluded(chunk.ChunkRegion, chunk.ChunkIdentifier, chunk.name));
    }

    static bool IsCaveLayer(LocationChunk chunk)
    {
        return chunk is CaveLayerChunk;
    }

    internal bool Update(Vector3 position, LocationChunk occupied)
    {
        return UpdateRegions(position, occupied) | OnSnowPeak(position);
    }

    internal bool UpdateRegions(Vector3 position, LocationChunk occupied)
    {
        if (Time.unscaledTime >= refreshAt || (position - lastPosition).sqrMagnitude > 24f * 24f)
        {
            refreshAt = Time.unscaledTime + 0.75f;
            lastPosition = position;
            excluded.Clear();
            var scan = new Bounds(position, new Vector3(380f, 220f, 380f));
            foreach (var chunk in LocationChunkHelper.GetAllContaining(scan))
                if (IsExcluded(chunk)) excluded.Add(chunk.Bounds);
        }

        // Position lookup covers teleports before the player entity changes chunks.
        return Contains(position) ||
            IsExcluded(LocationChunkHelper.GetBestContaining(position)) ||
            (IsExcluded(occupied) && occupied.Bounds.Contains(position));
    }

    // The Winter Town add-on builds a snowy summit village with its own snowfall,
    // so rain (and its sound and wet surfaces) never shows up there.
    static GameObject snowPeak;
    static float snowPeakCheckAt;

    internal static bool OnSnowPeak(Vector3 position)
    {
        if (position.y < 700f || position.x < -1450f || position.x > -1050f || position.z < 760f || position.z > 1150f) return false;
        if (!snowPeak && Time.unscaledTime >= snowPeakCheckAt)
        {
            snowPeakCheckAt = Time.unscaledTime + 10f;
            snowPeak = GameObject.Find("Winter Town - summit village");
        }
        return snowPeak;
    }

    internal bool Contains(Vector3 position)
    {
        foreach (var bounds in excluded)
            if (bounds.Contains(position)) return true;
        return false;
    }

    internal bool Crosses(Vector3 from, Vector3 to)
    {
        if (excluded.Count == 0) return false;
        Vector3 path = to - from;
        var ray = new Ray(from, path.normalized);
        foreach (var bounds in excluded)
            if (bounds.Contains(from) || bounds.Contains(to) ||
                (bounds.IntersectRay(ray, out float distance) && distance <= path.magnitude))
                return true;
        return false;
    }

    internal void Reset()
    {
        excluded.Clear();
        refreshAt = 0;
    }
}
