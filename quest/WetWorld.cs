using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppAlta.Woodcutting;
using MelonLoader;
using UnityEngine;
using UnityEngine.Rendering;

internal sealed class WetWorld
{
	private sealed class Surface
	{
		internal Renderer Renderer;

		internal bool Exposed;

		internal bool Whole;

		internal int[] Slots;

		internal int[] ColorIds;

		internal int[] GlossIds;

		internal Color[] BaseColors;

		internal float[] BaseGloss;

		internal float Applied;
	}

	private struct Eave
	{
		internal Vector3 Edge;

		internal Vector3 Ground;

		internal Vector3 Normal;
	}

	private struct Landing
	{
		internal Vector3 Point;

		internal Vector3 Normal;

		internal float Time;
	}

	private const float Radius = 40f;

	private const float ForgetRadius = 55f;

	private const float ScanSeconds = 3f;

	private const float SoakSeconds = 75f;

	private const float DrySeconds = 480f;

	private const float SnowDrySeconds = 120f;

	private const float Darkest = 0.62f;

	private const float WetGloss = 0.6f;

	private const float DripRange = 22f;

	private static readonly string[] ColorNames = new string[2] { "_Color", "_BaseColor" };

	private static readonly string[] GlossNames = new string[2] { "_Glossiness", "_Smoothness" };

	private readonly Shader shader;

	private readonly Dictionary<int, Surface> surfaces = new Dictionary<int, Surface>();

	private readonly List<Surface> active = new List<Surface>();

	private readonly Il2CppReferenceArray<Collider> nearby = new Il2CppReferenceArray<Collider>(512L);

	private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();

	private readonly HashSet<int> trees = new HashSet<int>();

	private readonly List<Vector3> canopy = new List<Vector3>();

	private readonly List<Eave> eaves = new List<Eave>();

	private readonly List<Landing> landings = new List<Landing>(64);

	private readonly Dictionary<string, int> census = new Dictionary<string, int>();

	private readonly System.Random random = new System.Random();

	private readonly MelonLogger.Instance log;

	private GameObject body;

	private ParticleSystem drips;

	private ParticleSystem rings;

	private Material material;

	private readonly List<Mesh> meshes = new List<Mesh>();

	private float wetness;

	private float nextScan;

	private float dripBudget;

	private float eaveBudget;

	private int cursor;

	private int found;

	private int looked;

	private bool findTrees;

	/// <summary>Darkening the ground changes the settings of every piece near the player, which costs draw calls. Off unless asked for.</summary>
	internal bool Darken;

	private bool censusLogged;

	internal float Wetness => wetness;

	internal WetWorld(Shader shader, MelonLogger.Instance log)
	{
		this.shader = shader;
		this.log = log;
	}

	internal void Update(Camera view, float rain, bool snowing, bool sheltered, bool dripsAllowed)
	{
		float num = Mathf.Min(Time.deltaTime, 0.1f);
		if (rain > 0.01f)
		{
			wetness = Mathf.Min(1f, wetness + num * rain / 75f);
		}
		else
		{
			wetness = Mathf.Max(0f, wetness - num / (snowing ? 120f : 480f));
		}
		if ((bool)view)
		{
			Vector3 position = view.transform.position;
			if (wetness > 0f && looked >= found && Time.unscaledTime >= nextScan && !sheltered)
			{
				nextScan = Time.unscaledTime + ScanSeconds;
				findTrees = rain <= 0.01f && dripsAllowed;
				looked = 0;
				found = (findTrees || Darken) ? Physics.OverlapSphereNonAlloc(position, Darken ? Radius : DripRange, nearby, -5, QueryTriggerInteraction.Ignore) : 0;
			}
			Scan();
			ApplySome(position);
			UpdateDrips(view, position, rain, sheltered || !dripsAllowed);
			if (wetness <= 0f && active.Count == 0 && (surfaces.Count > 0 || trees.Count > 0))
			{
				surfaces.Clear();
				trees.Clear();
				canopy.Clear();
			}
		}
	}

	internal void ClearEaves()
	{
		eaves.Clear();
	}

	internal void AddEave(Vector3 edge, Vector3 ground, Vector3 normal)
	{
		if (eaves.Count < 200)
		{
			eaves.Add(new Eave
			{
				Edge = edge,
				Ground = ground,
				Normal = normal
			});
		}
	}

	private void Scan()
	{
		int num = Mathf.Min(found, looked + 24);
		while (looked < num)
		{
			Collider collider = nearby[looked++];
			if (!collider)
			{
				continue;
			}
			Rigidbody attachedRigidbody = collider.attachedRigidbody;
			if ((bool)attachedRigidbody && !attachedRigidbody.isKinematic)
			{
				continue;
			}
			if (findTrees)
			{
				FindCanopy(collider);
			}
			if (!Darken)
			{
				continue;
			}
			MeshRenderer component = collider.GetComponent<MeshRenderer>();
			if (!component && (bool)collider.transform.parent)
			{
				component = collider.transform.parent.GetComponent<MeshRenderer>();
			}
			if ((bool)component && !surfaces.ContainsKey(component.GetInstanceID()))
			{
				Surface surface = Inspect(component, collider);
				surfaces[component.GetInstanceID()] = surface;
				if (surface.Exposed)
				{
					active.Add(surface);
				}
			}
		}
		if (!censusLogged && surfaces.Count >= 150)
		{
			censusLogged = true;
			log.Msg("Wet surfaces: " + active.Count + " of " + surfaces.Count + " nearby renderers take wetness. Shaders: " + string.Join(", ", from p in census.OrderByDescending((KeyValuePair<string, int> p) => p.Value).Take(10)
				select p.Key + " x" + p.Value));
			log.Msg("Tree drips: " + trees.Count + " trees, " + canopy.Count + " canopy points.");
		}
	}

	private Surface Inspect(Renderer renderer, Collider collider)
	{
		Surface surface = new Surface
		{
			Renderer = renderer
		};
		if (!renderer.enabled || renderer.HasPropertyBlock())
		{
			return surface;
		}
		Bounds bounds = renderer.bounds;
		if (bounds.size.x < 8f && bounds.size.z < 8f)
		{
			RaycastHit[] array = Physics.RaycastAll(new Vector3(bounds.center.x, bounds.max.y + 0.05f, bounds.center.z), Vector3.up, 80f, -5, QueryTriggerInteraction.Ignore);
			for (int i = 0; i < array.Length; i++)
			{
				RaycastHit raycastHit = array[i];
				if (!(raycastHit.collider == collider))
				{
					Rigidbody rigidbody = raycastHit.rigidbody;
					if (!rigidbody || rigidbody.isKinematic)
					{
						return surface;
					}
				}
			}
		}
		Material[] sharedMaterials = renderer.sharedMaterials;
		List<int> list = new List<int>();
		List<int> list2 = new List<int>();
		List<int> list3 = new List<int>();
		List<Color> list4 = new List<Color>();
		List<float> list5 = new List<float>();
		for (int j = 0; j < sharedMaterials.Length; j++)
		{
			Material material = sharedMaterials[j];
			if (!material || material.renderQueue > 2500)
			{
				continue;
			}
			string text = (material.shader ? material.shader.name : "?");
			int num = -1;
			int num2 = -1;
			string[] colorNames = ColorNames;
			foreach (string name in colorNames)
			{
				if (material.HasProperty(name))
				{
					num = Shader.PropertyToID(name);
					break;
				}
			}
			colorNames = GlossNames;
			foreach (string name2 in colorNames)
			{
				if (material.HasProperty(name2))
				{
					num2 = Shader.PropertyToID(name2);
					break;
				}
			}
			census.TryGetValue(text + ((num < 0) ? " (no colour)" : ""), out var value);
			census[text + ((num < 0) ? " (no colour)" : "")] = value + 1;
			if (num >= 0)
			{
				list.Add(j);
				list2.Add(num);
				list3.Add(num2);
				list4.Add(material.GetColor(num));
				list5.Add((num2 < 0) ? 0f : material.GetFloat(num2));
			}
		}
		if (list.Count == 0)
		{
			return surface;
		}
		surface.Exposed = true;
		surface.Whole = sharedMaterials.Length == 1;
		surface.Slots = list.ToArray();
		surface.ColorIds = list2.ToArray();
		surface.GlossIds = list3.ToArray();
		surface.BaseColors = list4.ToArray();
		surface.BaseGloss = list5.ToArray();
		return surface;
	}

	private void ApplySome(Vector3 head)
	{
		int num = Mathf.Min(active.Count, 90);
		for (int i = 0; i < num; i++)
		{
			if (active.Count <= 0)
			{
				break;
			}
			if (cursor >= active.Count)
			{
				cursor = 0;
			}
			Surface surface = active[cursor];
			Renderer renderer = surface.Renderer;
			if (!renderer)
			{
				active.RemoveAt(cursor);
				continue;
			}
			bool num2 = (renderer.bounds.ClosestPoint(head) - head).sqrMagnitude > 3025f;
			float num3 = (num2 ? 0f : wetness);
			if (Mathf.Abs(num3 - surface.Applied) >= 0.025f || (num3 == 0f && surface.Applied > 0f))
			{
				Apply(surface, num3);
			}
			if (num2 && surface.Applied == 0f)
			{
				active.RemoveAt(cursor);
				surfaces.Remove(renderer.GetInstanceID());
			}
			else
			{
				cursor++;
			}
		}
	}

	private void Apply(Surface surface, float amount)
	{
		Renderer renderer = surface.Renderer;
		bool whole = surface.Whole;
		for (int i = 0; i < surface.Slots.Length; i++)
		{
			if (amount <= 0f)
			{
				if (whole)
				{
					renderer.SetPropertyBlock(null);
				}
				else
				{
					renderer.SetPropertyBlock(null, surface.Slots[i]);
				}
				continue;
			}
			block.Clear();
			Color color = surface.BaseColors[i];
			float num = Mathf.Lerp(1f, 0.62f, amount);
			block.SetColor(surface.ColorIds[i], new Color(color.r * num, color.g * num, color.b * num, color.a));
			if (surface.GlossIds[i] >= 0)
			{
				float a = surface.BaseGloss[i];
				block.SetFloat(surface.GlossIds[i], Mathf.Lerp(a, Mathf.Max(a, 0.6f), amount));
			}
			if (whole)
			{
				renderer.SetPropertyBlock(block);
			}
			else
			{
				renderer.SetPropertyBlock(block, surface.Slots[i]);
			}
		}
		surface.Applied = amount;
	}

	private void FindCanopy(Collider collider)
	{
		WoodcutTree componentInParent = collider.GetComponentInParent<WoodcutTree>();
		if (!componentInParent || !trees.Add(componentInParent.GetInstanceID()))
		{
			return;
		}
		float y = componentInParent.transform.position.y;
		int count = canopy.Count;
		Stack<WoodcutTree.MapNode> stack = new Stack<WoodcutTree.MapNode>();
		if (componentInParent.Root != null)
		{
			stack.Push(componentInParent.Root);
		}
		while (stack.Count > 0 && canopy.Count - count < 24)
		{
			WoodcutTree.MapNode mapNode = stack.Pop();
			foreach (TreeAttachment attachment in mapNode.Attachments)
			{
				if ((bool)attachment && attachment.transform.position.y > y + 2f)
				{
					canopy.Add(attachment.transform.position);
				}
			}
			foreach (var child in mapNode.Children)
			{
				stack.Push(child.Value);
			}
		}
		if (canopy.Count > count)
		{
			return;
		}
		Collider[] componentsInChildren = componentInParent.GetComponentsInChildren<Collider>();
		if (componentsInChildren.Length == 0)
		{
			return;
		}
		Bounds bounds = componentsInChildren[0].bounds;
		Collider[] array = componentsInChildren;
		foreach (Collider collider2 in array)
		{
			bounds.Encapsulate(collider2.bounds);
		}
		if (!(bounds.size.y < 4f))
		{
			for (int j = 0; j < 6; j++)
			{
				canopy.Add(new Vector3(bounds.center.x, bounds.max.y - Mathf.Min(2f, bounds.size.y * 0.3f), bounds.center.z));
			}
		}
	}

	private void UpdateDrips(Camera view, Vector3 head, float rain, bool hidden)
	{
		if (hidden)
		{
			if ((bool)body && body.activeSelf)
			{
				body.SetActive(value: false);
			}
			landings.Clear();
			return;
		}
		if ((bool)body && !body.activeSelf)
		{
			body.SetActive(value: true);
		}
		float num = ((rain > 0.01f) ? 0f : Mathf.Pow(wetness, 1.5f));
		if (num > 0.01f && !body)
		{
			CreateDrips(view);
		}
		if (!body)
		{
			return;
		}
		float num2 = Mathf.Min(Time.deltaTime, 0.1f);
		dripBudget += num2 * num * Mathf.Min(45f, (float)canopy.Count * 0.6f);
		eaveBudget += num2 * num * Mathf.Min(18f, (float)eaves.Count * 0.8f);
		while (dripBudget >= 1f && canopy.Count > 0)
		{
			dripBudget -= 1f;
			Vector3 vector = canopy[random.Next(canopy.Count)];
			if (!((vector - head).sqrMagnitude > 484f))
			{
				float f = (float)random.NextDouble() * (float)Math.PI * 2f;
				float num3 = Mathf.Sqrt((float)random.NextDouble()) * 1.6f;
				Vector3 start = vector + new Vector3(Mathf.Cos(f) * num3, -0.3f - (float)random.NextDouble() * 0.6f, Mathf.Sin(f) * num3);
				Drop(start, 0.2f);
			}
		}
		dripBudget = Mathf.Min(dripBudget, 4f);
		while (eaveBudget >= 1f && eaves.Count > 0)
		{
			eaveBudget -= 1f;
			Eave eave = eaves[random.Next(eaves.Count)];
			if (!((eave.Edge - head).sqrMagnitude > 484f))
			{
				Drop(eave.Edge + new Vector3((float)random.NextDouble() - 0.5f, 0f, (float)random.NextDouble() - 0.5f) * 0.4f, 0.5f);
			}
		}
		eaveBudget = Mathf.Min(eaveBudget, 4f);
		for (int num4 = landings.Count - 1; num4 >= 0; num4--)
		{
			if (!(landings[num4].Time > Time.time))
			{
				Landing landing = landings[num4];
				landings.RemoveAt(num4);
				rings.Emit(new WeatherParticle
				{
					position = landing.Point + landing.Normal * 0.01f,
					rotation3D = Quaternion.FromToRotation(Vector3.up, landing.Normal).eulerAngles,
					velocity = Vector3.zero,
					startSize = 0.1f + (float)random.NextDouble() * 0.06f,
					startLifetime = 0.35f,
					startColor = new Color(0.75f, 0.86f, 0.94f, 0.55f)
				}, 1);
			}
		}
		if (wetness <= 0f && landings.Count == 0 && (bool)body)
		{
			DestroyDrips();
		}
	}

	private void Drop(Vector3 start, float speed)
	{
		if (Physics.Raycast(start, Vector3.down, out var hitInfo, 30f, -5, QueryTriggerInteraction.Ignore) && !(hitInfo.distance < 0.4f))
		{
			float num = Mathf.Max(1f, 0f - Physics.gravity.y);
			float num2 = (0f - speed + Mathf.Sqrt(speed * speed + 2f * num * hitInfo.distance)) / num;
			drips.Emit(new WeatherParticle
			{
				position = start,
				velocity = Vector3.down * speed,
				startLifetime = num2,
				startSize = 0.05f + (float)random.NextDouble() * 0.03f,
				startColor = new Color(0.8f, 0.9f, 1f, 0.8f)
			}, 1);
			if (landings.Count < 64)
			{
				landings.Add(new Landing
				{
					Point = hitInfo.point,
					Normal = hitInfo.normal,
					Time = Time.time + num2
				});
			}
		}
	}

	private void CreateDrips(Camera view)
	{
		if (!shader || !shader.isSupported)
		{
			return;
		}
		int layer = 0;
		for (int i = 0; i < 32; i++)
		{
			if ((view.cullingMask & (1 << i)) != 0)
			{
				layer = i;
				break;
			}
		}
		body = new GameObject("TownRain wet world")
		{
			layer = layer
		};
		material = StereoKeyword.Make(shader);
		drips = Particles("Tree and eave drips", DropMesh(), 96, layer, gravity: true);
		rings = Particles("Drip rings", RingMesh(), 64, layer, gravity: false);
		ParticleModules.GrowAndFade(rings, 0.15f);
	}

	private ParticleSystem Particles(string name, Mesh mesh, int cap, int layer, bool gravity)
	{
		GameObject gameObject = new GameObject(name);
		gameObject.layer = layer;
		gameObject.transform.SetParent(body.transform, worldPositionStays: false);
		ParticleSystem particleSystem = gameObject.AddComponent<ParticleSystem>();
		particleSystem.Stop(withChildren: true, ParticleSystemStopBehavior.StopEmittingAndClear);
		ParticleModules.Plain(particleSystem, cap, gravity ? 1f : 0f);
		ParticleSystemRenderer component = particleSystem.GetComponent<ParticleSystemRenderer>();
		component.renderMode = ParticleSystemRenderMode.Mesh;
		component.mesh = mesh;
		component.alignment = ParticleSystemRenderSpace.World;
		component.sharedMaterial = material;
		component.shadowCastingMode = ShadowCastingMode.Off;
		component.receiveShadows = false;
		particleSystem.Play();
		return particleSystem;
	}

	private Mesh DropMesh()
	{
		Vector3[] v = new Vector3[6]
		{
			new Vector3(0f, -0.5f, 0f),
			new Vector3(0.28f, -0.2f, 0f),
			new Vector3(0f, -0.2f, 0.28f),
			new Vector3(-0.28f, -0.2f, 0f),
			new Vector3(0f, -0.2f, -0.28f),
			new Vector3(0f, 0.6f, 0f)
		};
		Color[] c = new Color[6]
		{
			new Color(0.9f, 0.96f, 1f),
			new Color(0.7f, 0.82f, 0.92f),
			new Color(0.85f, 0.92f, 1f),
			new Color(0.62f, 0.75f, 0.86f),
			new Color(0.8f, 0.9f, 0.98f),
			new Color(0.95f, 0.98f, 1f, 0.6f)
		};
		int[] t = new int[24]
		{
			0, 2, 1, 0, 3, 2, 0, 4, 3, 0,
			1, 4, 5, 1, 2, 5, 2, 3, 5, 3,
			4, 5, 4, 1
		};
		return Build(v, c, t);
	}

	private Mesh RingMesh()
	{
		Vector3[] array = new Vector3[24];
		Color[] array2 = new Color[24];
		int[] array3 = new int[72];
		for (int i = 0; i < 12; i++)
		{
			float f = (float)i * (float)Math.PI / 6f;
			Vector3 vector = new Vector3(Mathf.Cos(f), 0f, Mathf.Sin(f));
			int num = 2 * i;
			int num2 = (num + 2) % 24;
			array[num] = vector * 0.5f;
			array[num + 1] = vector * 0.42f;
			array2[num] = (array2[num + 1] = Color.white);
			int num3 = i * 6;
			array3[num3] = num;
			array3[num3 + 1] = num + 1;
			array3[num3 + 2] = num2;
			array3[num3 + 3] = num2;
			array3[num3 + 4] = num + 1;
			array3[num3 + 5] = num2 + 1;
		}
		return Build(array, array2, array3);
	}

	private Mesh Build(Vector3[] v, Color[] c, int[] t)
	{
		Mesh mesh = new Mesh
		{
			vertices = v.Native(),
			colors = c.Native(),
			triangles = t.Native()
		};
		mesh.RecalculateBounds();
		meshes.Add(mesh);
		return mesh;
	}

	private void DestroyDrips()
	{
		if ((bool)body)
		{
			UnityEngine.Object.Destroy(body);
		}
		if ((bool)material)
		{
			UnityEngine.Object.Destroy(material);
		}
		foreach (Mesh mesh in meshes)
		{
			if ((bool)mesh)
			{
				UnityEngine.Object.Destroy(mesh);
			}
		}
		meshes.Clear();
		body = null;
		material = null;
		drips = null;
		rings = null;
		landings.Clear();
		eaves.Clear();
		dripBudget = (eaveBudget = 0f);
	}

	internal void Dispose()
	{
		foreach (Surface item in active)
		{
			if ((bool)item.Renderer && item.Applied > 0f)
			{
				Apply(item, 0f);
			}
		}
		active.Clear();
		surfaces.Clear();
		trees.Clear();
		canopy.Clear();
		found = (looked = 0);
		DestroyDrips();
		wetness = 0f;
	}
}
