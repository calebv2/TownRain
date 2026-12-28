using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

internal sealed class SnowProjection
{
	internal delegate bool Probe(float x, float z, float height, out RaycastHit hit);

	private sealed class Tile
	{
		internal Vector3[] FlakeLanes;

		internal Mesh Mesh;

		internal GameObject Object;

		internal int Resolution;

		internal float Built;

		internal void Release()
		{
			if ((bool)Object)
			{
				Object.SetActive(value: false);
				UnityEngine.Object.Destroy(Object);
			}
			if ((bool)Mesh)
			{
				UnityEngine.Object.Destroy(Mesh);
			}
		}
	}

	private struct Job
	{
		internal Vector2Int Key;

		internal int Cells;
	}

	private readonly int Width;

	private readonly bool distant;

	private readonly SnowProjection horizon;

	private const int Radius = 4;

	private const int Budget = 48;

	private const int Fine = 48;

	private const int Coarse = 8;

	private readonly Probe probe;

	private readonly Material material;

	private readonly GameObject root;

	private readonly Dictionary<Vector2Int, Tile> cache = new Dictionary<Vector2Int, Tile>();

	private readonly Queue<Job> jobs = new Queue<Job>();

	private readonly List<Vector2Int> expired = new List<Vector2Int>();

	private readonly Dictionary<Collider, bool> allowed = new Dictionary<Collider, bool>(ByPointer<Collider>.Instance);

	private Vector2Int center;

	private bool scheduled;

	private float nextRefresh;

	private int cursor;

	private readonly Vector3[] points = new Vector3[(Fine + 1) * (Fine + 1)];

	private readonly Vector3[] normals = new Vector3[(Fine + 1) * (Fine + 1)];

	private readonly List<int> indices = new List<int>(24576);

	private readonly byte[] uses = new byte[(Fine + 1) * (Fine + 1)];

	private readonly byte[] possible = new byte[(Fine + 1) * (Fine + 1)];

	private const float Stale = 480f;

	internal float Coverage;

	internal float Brightness = 1f;

	internal SnowProjection(Shader shader, int layer, Probe probe, bool distant = false)
	{
		this.probe = probe;
		this.distant = distant;
		Width = (distant ? 96 : 32);
		if (!distant)
		{
			horizon = new SnowProjection(shader, layer, probe, distant: true);
		}
		material = StereoKeyword.Make(shader);
		material.renderQueue = 2994;
		root = new GameObject(distant ? "TownRain distant snow tiles" : "TownRain snow tiles")
		{
			layer = layer
		};
	}

	private static int Ring(Vector2Int a, Vector2Int b)
	{
		return Mathf.Max(Mathf.Abs(a.x - b.x), Mathf.Abs(a.y - b.y));
	}

	private void Schedule(Vector2Int at)
	{
		center = at;
		scheduled = true;
		jobs.Clear();
		cursor = 0;
		allowed.Clear();
		expired.Clear();
		foreach (KeyValuePair<Vector2Int, Tile> item in cache)
		{
			int num = Ring(item.Key, at);
			if (num > Radius + 1)
			{
				expired.Add(item.Key);
			}
			else if ((bool)item.Value.Object)
			{
				item.Value.Object.SetActive(num <= Radius);
			}
		}
		foreach (Vector2Int item2 in expired)
		{
			cache[item2].Release();
			cache.Remove(item2);
		}
		for (int i = 0; i <= Radius; i++)
		{
			for (int j = -i; j <= i; j++)
			{
				for (int k = -i; k <= i; k++)
				{
					if (Mathf.Max(Mathf.Abs(k), Mathf.Abs(j)) == i)
					{
						Vector2Int key = new Vector2Int(at.x + k, at.y + j);
						Tile value;
						bool num2 = cache.TryGetValue(key, out value);
						bool flag = num2 && Time.unscaledTime - value.Built > (value.Mesh ? 480f : 12f);
						if (!num2 || (flag && (i > 1 || value.Resolution == 8)) || (i > 2 && value.Resolution > 8))
						{
							jobs.Enqueue(new Job
							{
								Key = key,
								Cells = 8
							});
						}
					}
				}
			}
			if (distant || (i != 1 && i != 2))
			{
				continue;
			}
			int num3 = i - 1;
			for (int l = -num3; l <= num3; l++)
			{
				for (int m = -num3; m <= num3; m++)
				{
					if (Mathf.Max(Mathf.Abs(m), Mathf.Abs(l)) == num3)
					{
						Vector2Int key2 = new Vector2Int(at.x + m, at.y + l);
						if (!cache.TryGetValue(key2, out var value2) || value2.Resolution < Fine || Time.unscaledTime - value2.Built > (value2.Mesh ? 480f : 12f))
						{
							jobs.Enqueue(new Job
							{
								Key = key2,
								Cells = Fine
							});
						}
					}
				}
			}
		}
		nextRefresh = Time.unscaledTime + 15f;
	}

	internal void Draw(Camera view, Light daylight = null)
	{
		if (!view)
		{
			Hide();
			return;
		}
		Vector3 position = view.transform.position;
		if (horizon != null)
		{
			int num = Mathf.FloorToInt(position.x / (float)Width);
			int num2 = Mathf.FloorToInt(position.z / (float)Width);
			horizon.material.SetVector("_SnowNearRect", new Vector4((num - Radius) * Width, (num2 - Radius) * Width, (num + Radius + 1) * Width, (num2 + Radius + 1) * Width));
			horizon.Coverage = Coverage;
			horizon.Brightness = Brightness;
			horizon.Draw(view, daylight);
		}
		Vector2Int vector2Int = new Vector2Int(Mathf.FloorToInt(position.x / (float)Width), Mathf.FloorToInt(position.z / (float)Width));
		if (!scheduled || vector2Int != center || (jobs.Count == 0 && Time.unscaledTime >= nextRefresh))
		{
			Schedule(vector2Int);
		}
		if (jobs.Count > 0)
		{
			Scan(jobs.Peek(), position.y);
		}
		if (Coverage <= 0.001f)
		{
			Hide();
			return;
		}
		if (!root.activeSelf)
		{
			root.SetActive(value: true);
		}
		Light sun = (daylight ? daylight : RenderSettings.sun);
		material.SetFloat("_Coverage", Coverage);
		material.SetFloat("_Brightness", Brightness);
		material.SetFloat("_Opacity", Mathf.Lerp(0.72f, 1f, SnowLight.Daylight(sun)));
	}

	private void Scan(Job job, float height)
	{
		int num = job.Cells + 1;
		int num2 = num * num;
		float num3 = (float)Width / (float)job.Cells;
		float num4 = 0.025f + num3 * 0.03f;
		int num5 = Mathf.Min(cursor + (distant ? 16 : Budget), num2);
		while (cursor < num5)
		{
			float x = (float)(job.Key.x * Width) + (float)(cursor % num) * num3;
			float z = (float)(job.Key.y * Width) + (float)(cursor / num) * num3;
			normals[cursor] = Vector3.zero;
			points[cursor] = new Vector3(x, height, z);
			if (probe(x, z, height, out var hit) && !hit.rigidbody && !(hit.normal.y < 0.38f))
			{
				Collider collider = hit.collider;
				if (!allowed.TryGetValue(collider, out var value))
				{
					value = !collider.GetComponentInParent<Animator>();
					allowed[collider] = value;
				}
				if (value)
				{
					normals[cursor] = hit.normal;
					points[cursor] = hit.point + Vector3.up * num4;
				}
			}
			cursor++;
		}
		if (cursor >= num2)
		{
			Tile value2 = Build(job, num, num3);
			if (cache.TryGetValue(job.Key, out var value3))
			{
				value3.Release();
			}
			cache[job.Key] = value2;
			jobs.Dequeue();
			cursor = 0;
		}
	}

	private Tile Build(Job job, int side, float spacing)
	{
		Tile tile = new Tile
		{
			Resolution = job.Cells,
			Built = Time.unscaledTime
		};
		int num = side * side;
		indices.Clear();
		Array.Clear(uses, 0, num);
		Array.Clear(possible, 0, num);
		for (int i = 0; i < job.Cells; i++)
		{
			for (int j = 0; j < job.Cells; j++)
			{
				int num2 = i * side + j;
				int num3 = num2 + 1;
				int num4 = num2 + side;
				int num5 = num4 + 1;
				if (Mathf.Abs(points[num2].y - points[num5].y) < Mathf.Abs(points[num3].y - points[num4].y))
				{
					Add(num2, num4, num5);
					Add(num2, num5, num3);
				}
				else
				{
					Add(num2, num4, num3);
					Add(num3, num4, num5);
				}
			}
		}
		if (indices.Count == 0)
		{
			return tile;
		}
		if (distant)
		{
			tile.FlakeLanes = new Vector3[12];
			for (int k = 0; k < tile.FlakeLanes.Length; k++)
			{
				tile.FlakeLanes[k] = points[indices[k * indices.Count / tile.FlakeLanes.Length]];
			}
		}
		Vector3[] array = new Vector3[num];
		Vector3[] array2 = new Vector3[num];
		Color32[] array3 = new Color32[num];
		Vector3 vector = new Vector3(job.Key.x * Width, 0f, job.Key.y * Width);
		for (int l = 0; l < num; l++)
		{
			array[l] = points[l] - vector;
			array2[l] = normals[l];
			array3[l] = new Color32(byte.MaxValue, byte.MaxValue, byte.MaxValue, (byte)((uses[l] >= possible[l]) ? 255u : 0u));
		}
		tile.Mesh = new Mesh
		{
			name = "TownRain snow tile"
		};
		tile.Mesh.vertices = array.Native();
		tile.Mesh.normals = array2.Native();
		tile.Mesh.colors32 = array3.Native();
		tile.Mesh.triangles = indices.Native();
		tile.Mesh.UploadMeshData(markNoLongerReadable: true);
		tile.Object = new GameObject("Settled snow")
		{
			layer = root.layer
		};
		tile.Object.transform.SetParent(root.transform, worldPositionStays: false);
		tile.Object.transform.localPosition = vector;
		tile.Object.AddComponent<MeshFilter>().sharedMesh = tile.Mesh;
		MeshRenderer meshRenderer = tile.Object.AddComponent<MeshRenderer>();
		meshRenderer.sharedMaterial = material;
		meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
		meshRenderer.receiveShadows = true;
		return tile;
		void Add(int a, int b, int c)
		{
			possible[a]++;
			possible[b]++;
			possible[c]++;
			if (normals[a].y != 0f && normals[b].y != 0f && normals[c].y != 0f)
			{
				Vector3 vector2 = points[b] - points[a];
				Vector3 vector3 = points[c] - points[a];
				float num6 = 0.12f + spacing * 0.19f;
				if (!(Mathf.Abs(Vector3.Dot(normals[a], vector2)) > num6) && !(Mathf.Abs(Vector3.Dot(normals[a], vector3)) > num6) && !(Mathf.Abs(Vector3.Dot(normals[b], vector3 - vector2)) > num6))
				{
					indices.Add(a);
					indices.Add(b);
					indices.Add(c);
					uses[a]++;
					uses[b]++;
					uses[c]++;
				}
			}
		}
	}

	internal bool TryDistantFlake(Vector3 head, float width, System.Random rng, out Vector3 point)
	{
		point = Vector3.zero;
		float num = ((float)rng.NextDouble() - 0.5f) * width * 3f;
		float num2 = ((float)rng.NextDouble() - 0.5f) * width * 3f;
		Vector2Int key = new Vector2Int(Mathf.FloorToInt((head.x + num) / (float)horizon.Width), Mathf.FloorToInt((head.z + num2) / (float)horizon.Width));
		if (!horizon.cache.TryGetValue(key, out var value) || value.FlakeLanes == null)
		{
			return false;
		}
		point = value.FlakeLanes[rng.Next(value.FlakeLanes.Length)];
		float num3 = Mathf.Max(Mathf.Abs(point.x - head.x), Mathf.Abs(point.z - head.z));
		if (num3 > width * 0.5f)
		{
			return num3 <= width * 1.5f;
		}
		return false;
	}

	internal void Hide()
	{
		horizon?.Hide();
		if ((bool)root && root.activeSelf)
		{
			root.SetActive(value: false);
		}
	}

	internal void Destroy()
	{
		Hide();
		horizon?.Destroy();
		foreach (Tile value in cache.Values)
		{
			value.Release();
		}
		if ((bool)root)
		{
			UnityEngine.Object.Destroy(root);
		}
		if ((bool)material)
		{
			UnityEngine.Object.Destroy(material);
		}
	}
}
