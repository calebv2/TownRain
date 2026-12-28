using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

internal sealed class LightningBolt
{
	private sealed class Branch
	{
		internal Vector3[] World;

		internal Vector3[] Drawn;

		internal LineRenderer Core;

		internal LineRenderer Glow;

		internal float Weight;

		internal bool LeaderOnly;
	}

	private readonly GameObject root;

	private readonly Material material;

	private readonly List<Branch> branches = new List<Branch>();

	private int built = int.MinValue;

	private Vector3 ground;

	private Vector3 top;

	internal Vector3 Top => top;

	internal LightningBolt(Transform parent, Shader shader)
	{
		root = new GameObject("TownRain lightning bolt");
		root.transform.SetParent(parent, worldPositionStays: false);
		material = StereoKeyword.Make(shader);
		material.renderQueue = 3005;
		material.SetFloat("_Bolt", 1f);
		material.SetFloat("_SrcBlend", 5f);
		material.SetFloat("_DstBlend", 1f);
		material.SetColor("_Tint", Color.white);
	}

	internal void Build(int seed, Vector3 groundPoint)
	{
		if (built == seed && ground == groundPoint)
		{
			return;
		}
		built = seed;
		ground = groundPoint;
		System.Random random = new System.Random(seed * 7919 + 17);
		float y = Mathf.Lerp(250f, 340f, Unit());
		top = ground + new Vector3((Unit() - 0.5f) * 120f, y, (Unit() - 0.5f) * 120f);
		int num = 0;
		Vector3[] array = Jagged(random, top, ground, 6, 0.16f);
		Use(num++, array, 1f, leaderOnly: false);
		int num2 = 2 + random.Next(3);
		for (int i = 0; i < num2; i++)
		{
			int num3 = (int)((float)array.Length * Mathf.Lerp(0.12f, 0.62f, Unit()));
			Vector3 vector = array[num3];
			float num4 = vector.y - ground.y;
			Vector3 normalized = (array[Math.Min(array.Length - 1, num3 + 4)] - vector).normalized;
			Vector3 normalized2 = new Vector3(Unit() - 0.5f, 0f, Unit() - 0.5f).normalized;
			Vector3 vector2 = vector + (normalized * 0.6f + normalized2 * 0.75f + Vector3.down * 0.35f).normalized * num4 * Mathf.Lerp(0.28f, 0.5f, Unit());
			Vector3[] array2 = Jagged(random, vector, vector2, 4, 0.2f);
			Use(num++, array2, Mathf.Lerp(0.35f, 0.6f, Unit()), leaderOnly: true);
			if (i == 0)
			{
				int num5 = array2.Length / 2;
				Vector3 to = array2[num5] + (vector2 - vector).normalized * num4 * 0.16f + normalized2 * num4 * 0.1f + Vector3.down * num4 * 0.08f;
				Use(num++, Jagged(random, array2[num5], to, 3, 0.22f), 0.25f, leaderOnly: true);
			}
		}
		for (int j = num; j < branches.Count; j++)
		{
			branches[j].Core.enabled = false;
			branches[j].Glow.enabled = false;
			branches[j].World = null;
		}
		float Unit()
		{
			return (float)random.NextDouble();
		}
	}

	private static Vector3[] Jagged(System.Random random, Vector3 from, Vector3 to, int levels, float roughness)
	{
		int num = (1 << levels) + 1;
		Vector3[] array = new Vector3[num];
		array[0] = from;
		array[num - 1] = to;
		float num2 = Vector3.Distance(from, to) * roughness;
		int num3 = num - 1;
		while (num3 > 1)
		{
			for (int i = num3 / 2; i < num; i += num3)
			{
				Vector3 vector = (array[i - num3 / 2] + array[i + num3 / 2]) * 0.5f;
				array[i] = vector + new Vector3((float)random.NextDouble() - 0.5f, ((float)random.NextDouble() - 0.5f) * 0.4f, (float)random.NextDouble() - 0.5f) * (2f * num2);
			}
			num3 /= 2;
			num2 *= 0.56f;
		}
		return array;
	}

	private void Use(int index, Vector3[] points, float weight, bool leaderOnly)
	{
		while (branches.Count <= index)
		{
			Branch item = new Branch
			{
				Core = Line("Core"),
				Glow = Line("Glow")
			};
			branches.Add(item);
		}
		Branch branch = branches[index];
		branch.World = points;
		branch.Weight = weight;
		branch.LeaderOnly = leaderOnly;
		if (branch.Drawn == null || branch.Drawn.Length != points.Length)
		{
			branch.Drawn = new Vector3[points.Length];
		}
		LineRenderer core = branch.Core;
		int positionCount = (branch.Glow.positionCount = points.Length);
		core.positionCount = positionCount;
		AnimationCurve widthCurve = (leaderOnly ? AnimationCurve.Linear(0f, 1f, 1f, 0.25f) : AnimationCurve.Linear(0f, 0.8f, 1f, 1f));
		branch.Core.widthCurve = widthCurve;
		branch.Glow.widthCurve = widthCurve;
	}

	private LineRenderer Line(string name)
	{
		GameObject gameObject = new GameObject(name);
		gameObject.transform.SetParent(root.transform, worldPositionStays: false);
		LineRenderer lineRenderer = gameObject.AddComponent<LineRenderer>();
		lineRenderer.useWorldSpace = true;
		lineRenderer.sharedMaterial = material;
		lineRenderer.textureMode = LineTextureMode.Stretch;
		lineRenderer.numCapVertices = 0;
		lineRenderer.numCornerVertices = 1;
		lineRenderer.shadowCastingMode = ShadowCastingMode.Off;
		lineRenderer.receiveShadows = false;
		lineRenderer.allowOcclusionWhenDynamic = false;
		lineRenderer.enabled = false;
		return lineRenderer;
	}

	internal void Show(Camera view, int layer, float brightness, float leader)
	{
		Vector3 position = view.transform.position;
		float b = Mathf.Max(Vector3.Distance(position, ground), Vector3.Distance(position, top));
		float num = Mathf.Min(1f, view.farClipPlane * 0.9f / Mathf.Max(1f, b));
		float num2 = Vector3.Distance(position, (ground + top) * 0.5f) * num;
		float num3 = Mathf.Max(0.3f, num2 * 0.0021f);
		foreach (Branch branch in branches)
		{
			if (branch.World == null)
			{
				continue;
			}
			float num4 = brightness * branch.Weight * (branch.LeaderOnly ? leader : 1f);
			bool flag = num4 > 0.01f;
			LineRenderer core = branch.Core;
			bool enabled = (branch.Glow.enabled = flag);
			core.enabled = enabled;
			if (flag)
			{
				for (int i = 0; i < branch.World.Length; i++)
				{
					branch.Drawn[i] = position + (branch.World[i] - position) * num;
				}
				var drawn = branch.Drawn.Native();
				branch.Core.SetPositions(drawn);
				branch.Glow.SetPositions(drawn);
				GameObject gameObject = branch.Core.gameObject;
				int layer2 = (branch.Glow.gameObject.layer = layer);
				gameObject.layer = layer2;
				branch.Core.widthMultiplier = num3 * Mathf.Lerp(0.55f, 1f, branch.Weight);
				branch.Glow.widthMultiplier = num3 * 8f * Mathf.Lerp(0.6f, 1f, branch.Weight);
				Color color = new Color(0.86f, 0.9f, 1f, Mathf.Clamp01(num4));
				Color color2 = new Color(0.5f, 0.6f, 1f, Mathf.Clamp01(num4 * 0.32f));
				LineRenderer core2 = branch.Core;
				Color startColor = (branch.Core.endColor = color);
				core2.startColor = startColor;
				LineRenderer glow = branch.Glow;
				startColor = (branch.Glow.endColor = color2);
				glow.startColor = startColor;
			}
		}
	}

	internal void Hide()
	{
		foreach (Branch branch in branches)
		{
			branch.Core.enabled = false;
			branch.Glow.enabled = false;
		}
	}

	internal void Destroy()
	{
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
