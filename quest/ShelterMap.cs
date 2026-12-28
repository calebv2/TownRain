using UnityEngine;

internal sealed class ShelterMap
{
	internal delegate bool Region(Vector3 point);

	private const float MapRange = 256f;

	private readonly Region excluded;

	private readonly int side;

	private readonly int raysPerFrame;

	private readonly float cell;

	private readonly float recenter;

	private readonly float refreshSeconds;

	private readonly Color[] pending;

	private int cursor = -1;

	private Vector3 pendingCenter;

	private Vector3 builtCenter;

	private float pendingBase;

	private float lastBuilt;

	internal Texture2D Texture { get; }

	internal Vector4 Rect { get; private set; } = new Vector4(0f, 0f, 0f, -100000f);

	internal bool Ready { get; private set; }

	internal ShelterMap(int side, float cell, int raysPerFrame, float recenter, float refreshSeconds, Region excluded, string name)
	{
		this.side = side;
		this.cell = cell;
		this.raysPerFrame = raysPerFrame;
		this.recenter = recenter;
		this.refreshSeconds = refreshSeconds;
		this.excluded = excluded;
		pending = new Color[side * side];
		Texture = new Texture2D(side, side, TextureFormat.RGBA32, mipChain: false, linear: true)
		{
			filterMode = FilterMode.Point,
			wrapMode = TextureWrapMode.Clamp,
			name = name
		};
	}

	internal bool Scan(Vector3 head)
	{
		if (cursor < 0)
		{
			float magnitude = new Vector2(head.x - builtCenter.x, head.z - builtCenter.z).magnitude;
			if (Ready && magnitude < recenter && Time.unscaledTime - lastBuilt < refreshSeconds)
			{
				return false;
			}
			pendingCenter = new Vector3(Mathf.Floor(head.x / cell) * cell, head.y, Mathf.Floor(head.z / cell) * cell);
			pendingBase = head.y - 128f;
			cursor = 0;
		}
		float num = pendingCenter.x - (float)side * cell * 0.5f;
		float num2 = pendingCenter.z - (float)side * cell * 0.5f;
		int num3 = Mathf.Min(cursor + raysPerFrame, pending.Length);
		while (cursor < num3)
		{
			float x = num + ((float)(cursor % side) + 0.5f) * cell;
			float z = num2 + ((float)(cursor / side) + 0.5f) * cell;
			pending[cursor] = Sample(x, z);
			cursor++;
		}
		if (cursor < pending.Length)
		{
			return false;
		}
		Texture.SetPixels(pending.Native());
		Texture.Apply(updateMipmaps: false, makeNoLongerReadable: false);
		Rect = new Vector4(num, num2, 1f / ((float)side * cell), pendingBase);
		builtCenter = pendingCenter;
		lastBuilt = Time.unscaledTime;
		Ready = true;
		cursor = -1;
		return true;
	}

	private Color Sample(float x, float z)
	{
		if (!Physics.Raycast(new Vector3(x, pendingCenter.y + 512f, z), Vector3.down, out var hitInfo, 768f, -5, QueryTriggerInteraction.Ignore))
		{
			return new Color(0f, 0f, 0f, 1f);
		}
		if (excluded(hitInfo.point))
		{
			return new Color(1f, 1f, 1f, 1f);
		}
		if ((bool)hitInfo.rigidbody && !hitInfo.rigidbody.isKinematic)
		{
			return new Color(0f, 0f, 0f, 1f);
		}
		int num = Mathf.Clamp(Mathf.RoundToInt((hitInfo.point.y - pendingBase) * 256f), 0, 65535);
		return new Color((float)(num >> 8) / 255f, (float)(num & 0xFF) / 255f, 0f, 1f);
	}

	internal void Destroy()
	{
		if ((bool)Texture)
		{
			Object.Destroy(Texture);
		}
	}
}
