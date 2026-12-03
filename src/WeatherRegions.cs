using System;
using System.Collections.Generic;
#if QUEST
using Il2CppAlta.Chunks;
#else
using Alta.Chunks;
#endif
#if QUEST
using Il2CppAlta.FriendLocation;
#else
using Alta.FriendLocation;
#endif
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
#if QUEST
        return chunk.TryCast<CaveLayerChunk>() != null;
#else
        return chunk is CaveLayerChunk;
#endif
    }

    internal bool Update(Vector3 position, LocationChunk occupied)
    {
        if (Time.unscaledTime >= refreshAt || (position - lastPosition).sqrMagnitude > 24f * 24f)
        {
            refreshAt = Time.unscaledTime + 0.75f;
            lastPosition = position;
            excluded.Clear();
            var scan = new Bounds(position, new Vector3(380f, 220f, 380f));
#if QUEST
            var chunks = LocationChunkHelper.GetAllContaining(scan).GetEnumerator();
            var cursor = chunks.Cast<Il2CppSystem.Collections.IEnumerator>();
            try
            {
                while (cursor.MoveNext())
                {
                    var chunk = chunks.Current;
                    if (IsExcluded(chunk)) excluded.Add(chunk.Bounds);
                }
            }
            finally { chunks.TryCast<Il2CppSystem.IDisposable>()?.Dispose(); }
#else
            foreach (var chunk in LocationChunkHelper.GetAllContaining(scan))
                if (IsExcluded(chunk)) excluded.Add(chunk.Bounds);
#endif
        }

        // Position lookup covers teleports before the player entity changes chunks.
        return Contains(position) ||
            IsExcluded(LocationChunkHelper.GetBestContaining(position)) ||
            (IsExcluded(occupied) && occupied.Bounds.Contains(position));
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
