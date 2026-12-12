using UnityEngine;
using Object = UnityEngine.Object;

// A map of the highest surface above each cell around the viewer, built a few rays per frame.
// GPU snow and GPU rain hide particles that have passed below it, so nothing falls under roofs
// or into no-weather areas. Red and green hold the height in 1/256 m above Rect.w; blue marks
// cells that are inside a no-weather area.
internal sealed class ShelterMap
{
    internal delegate bool Region(Vector3 point);
    const float MapRange = 256f;
    readonly Region excluded;
    readonly int side, raysPerFrame;
    readonly float cell, recenter, refreshSeconds;
    readonly Color[] pending;
    int cursor = -1;
    Vector3 pendingCenter, builtCenter;
    float pendingBase, lastBuilt;

    internal Texture2D Texture { get; }
    // origin x, origin z, 1/size, base height
    internal Vector4 Rect { get; private set; } = new Vector4(0, 0, 0, -100000f);
    internal bool Ready { get; private set; }

    internal ShelterMap(int side, float cell, int raysPerFrame, float recenter, float refreshSeconds, Region excluded, string name)
    {
        this.side = side; this.cell = cell; this.raysPerFrame = raysPerFrame;
        this.recenter = recenter; this.refreshSeconds = refreshSeconds; this.excluded = excluded;
        pending = new Color[side * side];
        Texture = new Texture2D(side, side, TextureFormat.RGBA32, false, true)
            { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = name };
    }

    // Returns true on the frame a newly built map is applied.
    internal bool Scan(Vector3 head)
    {
        if (cursor < 0)
        {
            float moved = new Vector2(head.x - builtCenter.x, head.z - builtCenter.z).magnitude;
            if (Ready && moved < recenter && Time.unscaledTime - lastBuilt < refreshSeconds) return false;
            pendingCenter = new Vector3(Mathf.Floor(head.x / cell) * cell, head.y, Mathf.Floor(head.z / cell) * cell);
            pendingBase = head.y - MapRange * 0.5f;
            cursor = 0;
        }
        float originX = pendingCenter.x - side * cell * 0.5f, originZ = pendingCenter.z - side * cell * 0.5f;
        int end = Mathf.Min(cursor + raysPerFrame, pending.Length);
        for (; cursor < end; cursor++)
        {
            float x = originX + (cursor % side + 0.5f) * cell, z = originZ + (cursor / side + 0.5f) * cell;
            pending[cursor] = Sample(x, z);
        }
        if (cursor < pending.Length) return false;
        Texture.SetPixels(pending);
        Texture.Apply(false, false);
        Rect = new Vector4(originX, originZ, 1f / (side * cell), pendingBase);
        builtCenter = pendingCenter; lastBuilt = Time.unscaledTime; Ready = true; cursor = -1;
        return true;
    }

    Color Sample(float x, float z)
    {
        if (!Physics.Raycast(new Vector3(x, pendingCenter.y + 512f, z), Vector3.down, out var hit, 768f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            return new Color(0, 0, 0, 1);
        if (excluded(hit.point)) return new Color(1, 1, 1, 1);
        // Carried and moving objects should not leave a dry column behind them.
        if (hit.rigidbody && !hit.rigidbody.isKinematic) return new Color(0, 0, 0, 1);
        int height = Mathf.Clamp(Mathf.RoundToInt((hit.point.y - pendingBase) * 256f), 0, 65535);
        return new Color((height >> 8) / 255f, (height & 255) / 255f, 0, 1);
    }

    internal void Destroy()
    {
        if (Texture) Object.Destroy(Texture);
    }
}
