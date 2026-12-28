using System;
using UnityEngine;
using UnityEngine.Rendering;

internal sealed class GpuSnow
{
	internal delegate bool Region(Vector3 point);

	private const int Flakes = 3600;

	private const int MapSide = 128;

	private const int RaysPerFrame = 64;

	internal const float FadeStart = 18f;

	internal const float FadeEnd = 30f;

	private const float Cell = 0.5f;

	private const float BoxWidth = 64f;

	private const float BoxHeight = 30f;

	private const float BelowHead = 12f;

	private const float FlakeSize = 0.09f;

	private const float SpotSeconds = 2.5f;

	private const float FallSpeed = 1.7f;

	private const float Recenter = 8f;

	private const float RefreshSeconds = 20f;

	private readonly Mesh mesh;

	private readonly Material material;

	private readonly GameObject body;

	private readonly ShelterMap map;

	private Vector3 drift;

	private Vector3 wind;

	internal GpuSnow(Shader shader, Transform parent, int layer, Region excluded)
	{
		mesh = BuildMesh();
		map = new ShelterMap(MapSide, Cell, RaysPerFrame, Recenter, RefreshSeconds, (Vector3 p) => excluded(p), "TownRain snow shelter");
		material = StereoKeyword.Make(shader);
		material.SetTexture("_SnowMap", map.Texture);
		material.SetVector("_SnowBox", new Vector4(64f, 30f, 12f, 0.09f));
		material.SetVector("_SnowMapRect", map.Rect);
		material.SetVector("_SnowFade", new Vector4(18f, 30f, 0f, 0f));
		material.SetVector("_SnowLanding", new Vector4(1.7f, 2.5f, 0f, 0f));
		body = new GameObject("TownRain GPU snowfall")
		{
			layer = layer
		};
		body.transform.SetParent(parent, worldPositionStays: false);
		body.AddComponent<MeshFilter>().sharedMesh = mesh;
		MeshRenderer meshRenderer = body.AddComponent<MeshRenderer>();
		meshRenderer.sharedMaterial = material;
		meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
		meshRenderer.receiveShadows = false;
		meshRenderer.allowOcclusionWhenDynamic = false;
		meshRenderer.lightProbeUsage = LightProbeUsage.Off;
		meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
	}

	private static Mesh BuildMesh()
	{
		System.Random random = new System.Random(9133);
		Vector3[] array = new Vector3[Flakes * 4];
		Vector3[] array2 = new Vector3[Flakes * 4];
		Color32[] array3 = new Color32[Flakes * 4];
		Vector2[] array4 = new Vector2[Flakes * 4];
		int[] array5 = new int[Flakes * 6];
		Vector2[] array6 = new Vector2[4]
		{
			new Vector2(-1f, -1f),
			new Vector2(1f, -1f),
			new Vector2(1f, 1f),
			new Vector2(-1f, 1f)
		};
		for (int i = 0; i < Flakes; i++)
		{
			Vector3 vector = new Vector3((float)random.NextDouble(), (float)random.NextDouble(), (float)random.NextDouble());
			float num = (float)random.NextDouble();
			Vector3 vector2 = new Vector3(0.12f + 0.38f * num * (float)random.NextDouble(), 0.6f + 1.4f * (float)random.NextDouble(), 0f);
			Color32 color = new Color32((byte)(num * 255f), (byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256));
			for (int j = 0; j < 4; j++)
			{
				int num2 = i * 4 + j;
				array[num2] = vector;
				array2[num2] = vector2;
				array3[num2] = color;
				array4[num2] = array6[j];
			}
			int num3 = i * 6;
			int num4 = (array5[num3] = i * 4);
			array5[num3 + 1] = num4 + 1;
			array5[num3 + 2] = num4 + 2;
			array5[num3 + 3] = num4;
			array5[num3 + 4] = num4 + 2;
			array5[num3 + 5] = num4 + 3;
		}
		Mesh obj = new Mesh();
		obj.name = "TownRain snowflakes";
		obj.vertices = array.Native();
		obj.normals = array2.Native();
		obj.colors32 = array3.Native();
		obj.uv = array4.Native();
		obj.triangles = array5.Native();
		obj.bounds = new Bounds(Vector3.zero, Vector3.one * 100000f);
		obj.UploadMeshData(markNoLongerReadable: true);
		return obj;
	}

	internal void Update(Camera view, float density, Vector3 windTarget, Color tint)
	{
		if (!view)
		{
			body.SetActive(value: false);
			return;
		}
		Vector3 position = view.transform.position;
		if (map.Scan(position))
		{
			material.SetVector("_SnowMapRect", map.Rect);
		}
		float num = Mathf.Min(Time.deltaTime, 0.1f);
		wind = Vector3.MoveTowards(wind, windTarget, num * 0.6f);
		drift += new Vector3(wind.x, 1.7f, wind.z) * num;
		bool flag = density > 0.002f && map.Ready;
		if (body.activeSelf != flag)
		{
			body.SetActive(flag);
		}
		if (flag)
		{
			material.SetVector("_SnowCenter", (UnityEngine.Vector3)position);
			material.SetVector("_SnowDrift", (UnityEngine.Vector3)drift);
			material.SetVector("_SnowFade", new Vector4(18f, 30f, Mathf.Clamp01(density) * 1.1f, 1f));
			material.SetColor("_SnowTint", tint);
		}
	}

	internal void Destroy()
	{
		if ((bool)body)
		{
			UnityEngine.Object.Destroy(body);
		}
		if ((bool)mesh)
		{
			UnityEngine.Object.Destroy(mesh);
		}
		if ((bool)material)
		{
			UnityEngine.Object.Destroy(material);
		}
		map.Destroy();
	}
}
