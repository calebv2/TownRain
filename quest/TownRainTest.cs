using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Il2CppAlta.Character;
using Il2CppAlta.Chunks;
using HarmonyLib;
using MelonLoader;
using UnityEngine;
using UnityEngine.Rendering;

public sealed class TownRainTest : MelonMod
{
	private sealed class PondSurface
	{
		internal MeshRenderer Source;

		internal Mesh Mesh;

		internal int Slot;

		internal int Cursor;

		internal Bounds Bounds;

		internal GameObject Sheet;

		internal MeshCollider Collider;

		internal Mesh CollisionMesh;

		internal int LastStep = -1;

		internal bool[] Inside;

		internal Material Ice;

		internal Texture2D Shore;

		internal int Side;

		internal Color[] Samples;

		internal float[] Heights;
	}

	private sealed class SurfaceField
	{
		internal readonly Vector3[] Lanes = new Vector3[16384];

		internal readonly Vector3[] Normals = new Vector3[16384];

		internal readonly byte[] WindPaths = new byte[16384];

		internal readonly List<Vector3> Vertices = new List<Vector3>();

		internal readonly List<Color> Colors = new List<Color>();

		internal readonly List<int> Triangles = new List<int>();

		internal readonly List<Vector3[]> Pools = new List<Vector3[]>();

		internal readonly List<Eave> Eaves = new List<Eave>();

		internal Vector3 Center;

		internal int Cursor;

		internal int Count;

		internal SurfaceField(Vector3 center)
		{
			Center = center;
		}
	}

	private struct Impact
	{
		public Vector3 point;

		public Vector3 normal;

		public float time;
	}

	private struct Eave
	{
		internal Vector3 Edge;

		internal Vector3 Ground;

		internal Vector3 Normal;

		internal float FallSeconds;
	}

	private sealed class SurfaceResidue
	{
		internal MeshRenderer Renderer;

		internal Mesh Mesh;

		internal Material Material;

		internal Texture Texture;

		internal float Started;

		internal float Duration;

		internal Color Tint;

		internal Vector3[] Full;

		internal Vector3[] Centers;

		internal Vector3[] Current;

		internal bool Update(float now, bool sheltered, float ice)
		{
			if (!Renderer)
			{
				return false;
			}
			Renderer.enabled = !sheltered;
			Started += Time.unscaledDeltaTime * ice;
			float num = 1f - Mathf.SmoothStep(0f, 1f, (now - Started) / Duration);
			if (num <= 0.001f)
			{
				return false;
			}
			Material.SetFloat("_Ice", ice);
			Material.SetColor("_Tint", new Color(Tint.r, Tint.g, Tint.b, Tint.a * num));
			if (Full != null)
			{
				for (int i = 0; i < Full.Length; i++)
				{
					Current[i] = Vector3.Lerp(Centers[i], Full[i], num);
				}
				Mesh.SetVertices(Current.Native(), 0, Current.Length, MeshUpdateFlags.DontRecalculateBounds);
			}
			return true;
		}

		internal void Destroy()
		{
			if ((bool)Renderer)
			{
				UnityEngine.Object.Destroy(Renderer.gameObject);
			}
			UnityEngine.Object.Destroy(Mesh);
			UnityEngine.Object.Destroy(Material);
			if ((bool)Texture)
			{
				UnityEngine.Object.Destroy(Texture);
			}
		}
	}

	private Camera.CameraCallback beforeCamera;

	private Camera.CameraCallback afterCamera;

	private static Camera foundView;

	private static float nextView;

	// Rays cast for the rain this frame; looking for roofs, eaves and puddles is spread over frames by it.
	private int casts;

	private int windChecks;

	private readonly List<PondSurface> ponds = new List<PondSurface>();

	private readonly List<Vector3> observers = new List<Vector3>();

	private MeshRenderer[] pondCandidates;

	private int candidateCursor;

	private float nextPondSearch;

	private Vector3 lastPondSearch;

	private const int Side = 128;

	private const float Width = 200f;

	private const float Height = 18f;

	private const float Speed = 17f;

	private const float SnowSpeed = 2.4f;

	// The PC draws rain out to 136 m. A headset gets the same rain around the player, thinner and up to 72 m, with the haze moved in to meet it.
	private const float RainFull = 36f;

	private const float RainReach = 72f;

	private const float RainShare = 0.55f;

	// The smaller ring of rain follows the player sooner: after 16 m instead of 24 m.
	private const float RainMove = 256f;

	private const int RaysPerFrame = 64;

	private const float Rate = 10200f;

	private const float FadeStart = 40f;

	private const float FadeEnd = 88f;

	private const float Resample = 24f;

	private const float CandidateScale = 1.1680521f;

	private readonly System.Random random = new System.Random();

	private readonly List<Mesh> meshes = new List<Mesh>();

	private SurfaceField field;

	private SurfaceField pendingField;

	private float dropBudget;

	private float rippleBudget;

	private GameObject root;

	private Material material;

	private ParticleSystem drops;

	private ParticleSystem ripples;

	private ParticleSystem splashes;

	private readonly Queue<Impact> impacts = new Queue<Impact>(300);

	private Mesh puddleMesh;

	private Vector3[] wetVertices;

	private float wetStart;

	private float nextGrowth;

	private float rainDose;

	private const float FillSeconds = 55f;

	private Shader weatherShader;

	// The bundled shaders did not load, so only what a plain game material can draw is drawn.
	private bool plain;

	private Shader snowScreenShader;

	private Shader snowFallShader;

	private GpuSnow gpuSnow;

	private Color snowTint = Color.white;

	private bool ready;

	private bool rainStarted;

	private StormChannel shared;

	private readonly WeatherRegions weatherRegions = new WeatherRegions();

	private bool weatherSheltered;

	private int sharedGeneration = -1;

	private bool sharedRain;

	private StormSound sound;

	private MelonPreferences_Entry<float> flash;

	private MelonPreferences_Entry<float> rainVolume;

	private MelonPreferences_Entry<float> snowBrightness;

	private MelonPreferences_Entry<bool> gpuSnowfall;

	private MelonPreferences_Entry<bool> wetSurfaces;

	private WetWorld wetWorld;

	private Camera wetView;

	private float wetRain;

	private float nextWetView;

	private Vector3 strikeAnchor;

	private int pattern;

	private StormPattern stormPattern;

	private float recession = 1f;

	private MeshRenderer puddleRenderer;

	private bool snow;

	private Mesh nativeSnowflakes;

	private Camera weatherView;

	private bool skyHidden;

	private Transform clouds;

	private Transform stormShell;

	private MeshRenderer cloudRenderer;

	private MeshRenderer stormRenderer;

	private Material stormMaterial;

	private Light daylight;

	private float cloudBuildSeconds;

	private const int CoverageBins = 96;

	private readonly float[] skyArea = new float[97];

	private float stormStart;

	private float nextLightLookup;

	private float stormStrength;

	private Material cloudMaterial;

	private Material waterMaterial;

	private Material flakeMaterial;

	private Texture2D waterTexture;

	private const int Solids = -5;

	private const float GustSpeed = 5.5f;

	private static readonly Vector3[] EaveDirections = new Vector3[4]
	{
		Vector3.right,
		Vector3.left,
		Vector3.forward,
		Vector3.back
	};

	private ParticleSystem runoff;

	private ParticleSystem leaves;

	private float runoffBudget;

	private float leafBudget;

	private MeshRenderer curtain;

	private Material curtainMaterial;

	private const float HazeNear = 62f;

	private const float HazeFar = 320f;

	private const float SnowHazeNear = 38f;

	private const float SnowHazeFar = 150f;

	private float hazeFar = 320f;

	private Transform hazeRings;

	private MeshRenderer hazeRenderer;

	private bool hazeWanted;

	private Material hazeMaterial;

	private Texture2D hazeTexture;

	private float hazeLight = 1f;

	private readonly List<SurfaceResidue> residue = new List<SurfaceResidue>();

	private SnowProjection snowProjection;

	private SnowProjection meltingSnow;

	private float meltStarted;

	private float meltCoverage;

	private Camera snowView;

	private readonly List<Impact> runoffArrivals = new List<Impact>(32);

	private SurfaceField rainSpare;

	private int rainMisses;

	private int rainWait;

	private Vector2[] rainUv;

	private Color[] rainTint;

	private int[] rainIds;

	private Color[] rainBefore;

	private Color[] rainAfter;

	private Material rainBoundSky;

	private Material rainLastSky;

	private float rainCloudiness;

	private float rainDay;

	private Material rainBlend;

	private Shader rainBlendShader;

	private Cubemap rainBanks;

	private Texture rainSource;

	private Texture rainWritten;

	private RenderTexture rainTarget;

	private RenderTexture rainFace;

	private int rainStep;

	private int rainFrame;

	private int rainOwn;

	private bool rainDirect;

	private bool rainSkyActive;

	private bool rainSkyNoted;

	private bool rainReadyNoted;

	private bool rainSkyMiss;

	private Material rainGlareSky;

	private Color rainDiscBefore;

	private Color rainDiscAfter;

	private Vector4 rainHaloBefore;

	private Vector4 rainHaloAfter;

	private Camera rainCamera;

	private Light rainSun;

	private Light rainCandidate;

	private readonly List<Func<UnityEngine.Vector3, float>> rainDepths = new List<Func<UnityEngine.Vector3, float>>();

	private float rainHollowAt;

	private bool rainHollowLooked;

	private FieldInfo rainHollowDepth;

	private MethodInfo rainHollowFind;

	private bool rainIsSun;

	private bool rainAmbient;

	private bool rainGlobal;

	private bool rainLightingNoted;

	private bool rainLightingFault;

	private float rainSunBefore;

	private float rainSunAfter;

	private Color rainAmbientBefore;

	private Color rainAmbientAfter;

	private Color rainGlobalBefore;

	private Color rainGlobalAfter;

	private List<Vector3[]> pools => field.Pools;

	private float SnowBrightness
	{
		get
		{
			if (snowBrightness != null)
			{
				return Mathf.Clamp(snowBrightness.Value, 0.3f, 1.5f);
			}
			return 1f;
		}
	}

	internal bool AnyIce => ponds.Count != 0;

	private static int PondSide(Bounds bounds)
	{
		return Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(bounds.size.x, bounds.size.z) / 1.5f), 24, 64);
	}

	private void ClearPondIce()
	{
		foreach (PondSurface pond in ponds)
		{
			ReleasePond(pond);
		}
		ponds.Clear();
		pondCandidates = null;
		nextPondSearch = 0f;
	}

	private static void ReleasePond(PondSurface pond)
	{
		if ((bool)pond.Sheet)
		{
			pond.Sheet.SetActive(value: false);
			UnityEngine.Object.Destroy(pond.Sheet);
		}
		if ((bool)pond.CollisionMesh)
		{
			UnityEngine.Object.Destroy(pond.CollisionMesh);
		}
		if ((bool)pond.Ice)
		{
			UnityEngine.Object.Destroy(pond.Ice);
		}
		if ((bool)pond.Shore)
		{
			UnityEngine.Object.Destroy(pond.Shore);
		}
	}

	private void RegisterPond(MeshRenderer source, Vector3 head)
	{
		if (!source || !source.enabled || source.bounds.SqrDistance(head) > 14400f)
		{
			return;
		}
		foreach (PondSurface pond in ponds)
		{
			if (pond.Source == source)
			{
				return;
			}
		}
		MeshFilter component = source.GetComponent<MeshFilter>();
		if (!component || !component.sharedMesh)
		{
			return;
		}
		Bounds bounds = source.bounds;
		if (Mathf.Min(bounds.size.x, bounds.size.z) < 1f || bounds.size.y > 1.5f)
		{
			return;
		}
		Material[] sharedMaterials = source.sharedMaterials;
		for (int i = 0; i < sharedMaterials.Length && i < component.sharedMesh.subMeshCount; i++)
		{
			Material material = sharedMaterials[i];
			if (!material || !material.shader)
			{
				continue;
			}
			string text = (material.name + " " + material.shader.name).ToLowerInvariant();
			string text2 = source.name.ToLowerInvariant();
			if (((text2.StartsWith("lake ") && float.TryParse(text2.Substring(5), out var _)) || text.Contains("water")) && !text.Contains("waterfall") && (text2.Contains("pond") || text2.Contains("lake")))
			{
				Material material2 = StereoKeyword.Make(weatherShader);
				material2.renderQueue = Mathf.Max(3001, material.renderQueue + 1);
				material2.SetFloat("_Pond", 1f);
				material2.SetVector("_PondBounds", new Vector4(bounds.min.x, bounds.min.z, 1f / bounds.size.x, 1f / bounds.size.z));
				int num = PondSide(bounds);
				ponds.Add(new PondSurface
				{
					Source = source,
					Mesh = component.sharedMesh,
					Slot = i,
					Bounds = bounds,
					Ice = material2,
					Side = num,
					Samples = new Color[num * num]
				});
				break;
			}
		}
	}

	private void UpdatePondIce(float cold)
	{
		if (cold <= 35f || weatherSheltered || !weatherShader)
		{
			if (ponds.Count > 0 || pondCandidates != null)
			{
				ClearPondIce();
			}
			nextPondSearch = 0f;
			return;
		}
		Camera camera = ((bool)weatherView && weatherView.isActiveAndEnabled) ? weatherView : FindView();
		if (!camera)
		{
			return;
		}
		if (Time.unscaledTime >= nextPondSearch || ((Vector3)camera.transform.position - lastPondSearch).sqrMagnitude > 2025f)
		{
			observers.Clear();
			observers.Add(camera.transform.position);
			nextPondSearch = Time.unscaledTime + 30f;
			lastPondSearch = camera.transform.position;
			if (observers.Count > 0 && pondCandidates == null)
			{
				pondCandidates = UnityEngine.Object.FindObjectsOfType<MeshRenderer>();
				candidateCursor = 0;
			}
		}
		if (pondCandidates != null)
		{
			int num = Mathf.Min(pondCandidates.Length, candidateCursor + 96);
			while (candidateCursor < num)
			{
				MeshRenderer meshRenderer = pondCandidates[candidateCursor];
				if ((bool)meshRenderer && NearObserver(meshRenderer.bounds))
				{
					string text = meshRenderer.name.ToLowerInvariant();
					if (text.Contains("pond") || text.Contains("lake"))
					{
						foreach (Vector3 observer in observers)
						{
							RegisterPond(meshRenderer, observer);
						}
					}
				}
				candidateCursor++;
			}
			if (candidateCursor == pondCandidates.Length)
			{
				pondCandidates = null;
			}
		}
		int num2 = 24;
		for (int num3 = ponds.Count - 1; num3 >= 0; num3--)
		{
			PondSurface pondSurface = ponds[num3];
			if (!pondSurface.Source || !NearObserver(pondSurface.Bounds))
			{
				ReleasePond(pondSurface);
				ponds.RemoveAt(num3);
			}
			else
			{
				bool flag = pondSurface.Source.enabled && pondSurface.Source.gameObject.activeInHierarchy;
				if ((bool)pondSurface.Sheet && pondSurface.Sheet.activeSelf != flag)
				{
					pondSurface.Sheet.SetActive(flag);
				}
				if (flag)
				{
					int side = pondSurface.Side;
					int num4 = side * side;
					while (num2 > 0 && pondSurface.Cursor < num4)
					{
						num2--;
						int num5 = pondSurface.Cursor++;
						Bounds bounds = pondSurface.Bounds;
						Vector3 vector = new Vector3(bounds.min.x + ((float)(num5 % side) + 0.5f) * bounds.size.x / (float)side, bounds.center.y, bounds.min.z + ((float)(num5 / side) + 0.5f) * bounds.size.z / (float)side);
						bool flag2 = Physics.Raycast(vector + Vector3.up * 0.12f, Vector3.up, 256f, -5, QueryTriggerInteraction.Ignore);
						RaycastHit hitInfo;
						float num6 = (Physics.Raycast(vector - Vector3.up * 0.04f, Vector3.down, out hitInfo, 12f, -5, QueryTriggerInteraction.Ignore) ? hitInfo.m_Distance : 12f);
						RaycastHit hitInfo2;
						bool flag3 = !Physics.Raycast(vector + Vector3.up * 40f, Vector3.down, out hitInfo2, 80f, -5, QueryTriggerInteraction.Ignore) || IsIceCollider(hitInfo2.collider) || hitInfo2.point.y < vector.y - 0.03f;
						pondSurface.Samples[num5] = new Color(Mathf.Clamp01(num6 / 6f), flag2 ? 0f : 1f, flag3 ? 1f : 0f, 1f);
					}
					if (pondSurface.Cursor >= num4)
					{
						if ((bool)shared && shared.SupportsIce)
						{
							UpdateSheet(pondSurface, Mathf.Clamp01((cold - 35f) / 1765f));
						}
						{
							if (!pondSurface.Shore)
							{
								pondSurface.Shore = new Texture2D(side, side, TextureFormat.RGBA32, mipChain: false, linear: true);
								pondSurface.Shore.wrapMode = TextureWrapMode.Clamp;
								pondSurface.Shore.SetPixels(pondSurface.Samples.Native());
								pondSurface.Shore.Apply(updateMipmaps: false, makeNoLongerReadable: true);
								pondSurface.Ice.mainTexture = pondSurface.Shore;
							}
							pondSurface.Ice.SetFloat("_Ice", Mathf.Clamp01((cold - 35f) / 1765f));
							if (!plain)
							{
								Graphics.DrawMesh(pondSurface.Mesh, pondSurface.Source.localToWorldMatrix, pondSurface.Ice, pondSurface.Source.gameObject.layer, camera, pondSurface.Slot, null, ShadowCastingMode.Off, receiveShadows: false);
							}
						}
					}
				}
			}
		}
	}

	private bool NearObserver(Bounds bounds)
	{
		foreach (Vector3 observer in observers)
		{
			if (bounds.SqrDistance(observer) <= 18225f)
			{
				return true;
			}
		}
		return false;
	}

	private static float Cross(Vector2 a, Vector2 b)
	{
		return a.x * b.y - a.y * b.x;
	}

	private static bool[] Footprint(PondSurface pond)
	{
		int side = pond.Side;
		int num = side + 1;
		bool[] array = new bool[num * num];
		float[] array2 = new float[num * num];
		Bounds bounds = pond.Bounds;
		for (int i = 0; i < array2.Length; i++)
		{
			array2[i] = bounds.center.y;
		}
		pond.Heights = array2;
		if (!pond.Mesh.isReadable)
		{
			for (int j = 0; j < side; j++)
			{
				for (int k = 0; k < side; k++)
				{
					if (!(pond.Samples[j * side + k].b < 0.5f))
					{
						int num2 = j * num + k;
						int num3 = num2 + 1;
						bool flag;
						array[num2 + num] = (flag = (array[num2 + num + 1] = true));
						array[num3] = (flag = flag);
						array[num2] = flag;
					}
				}
			}
			return array;
		}
		Vector3[] vertices = pond.Mesh.vertices.Managed();
		int[] triangles = pond.Mesh.GetTriangles(pond.Slot).Managed();
		Vector2[] array3 = new Vector2[vertices.Length];
		float[] array4 = new float[vertices.Length];
		for (int l = 0; l < vertices.Length; l++)
		{
			Vector3 vector = pond.Source.localToWorldMatrix.MultiplyPoint3x4(vertices[l]);
			array3[l] = new Vector2((vector.x - bounds.min.x) * (float)side / bounds.size.x, (vector.z - bounds.min.z) * (float)side / bounds.size.z);
			array4[l] = vector.y;
		}
		for (int m = 0; m + 2 < triangles.Length; m += 3)
		{
			Vector2 vector2 = array3[triangles[m]];
			Vector2 vector3 = array3[triangles[m + 1]];
			Vector2 vector4 = array3[triangles[m + 2]];
			float num4 = Cross(vector3 - vector2, vector4 - vector2);
			if (Mathf.Abs(num4) < 1E-05f)
			{
				continue;
			}
			int num5 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(vector2.x, Mathf.Min(vector3.x, vector4.x))));
			int num6 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(vector2.y, Mathf.Min(vector3.y, vector4.y))));
			int num7 = Mathf.Min(side, Mathf.CeilToInt(Mathf.Max(vector2.x, Mathf.Max(vector3.x, vector4.x))));
			int num8 = Mathf.Min(side, Mathf.CeilToInt(Mathf.Max(vector2.y, Mathf.Max(vector3.y, vector4.y))));
			for (int n = num6; n <= num8; n++)
			{
				for (int num9 = num5; num9 <= num7; num9++)
				{
					Vector2 vector5 = new Vector2(num9, n);
					float num10 = Cross(vector5 - vector2, vector4 - vector2) / num4;
					float num11 = Cross(vector3 - vector2, vector5 - vector2) / num4;
					if (!(num10 < -1E-05f) && !(num11 < -1E-05f) && !(num10 + num11 > 1.00001f))
					{
						array[n * num + num9] = true;
						array2[n * num + num9] = array4[triangles[m]] + (array4[triangles[m + 1]] - array4[triangles[m]]) * num10 + (array4[triangles[m + 2]] - array4[triangles[m]]) * num11;
					}
				}
			}
		}
		return array;
	}

	private static bool CellFrozen(PondSurface pond, int x, int z, float freeze)
	{
		int side = pond.Side;
		Color color = pond.Samples[z * side + x];
		if (color.g < 0.5f)
		{
			return false;
		}
		float a = color.r;
		for (int i = -1; i <= 1; i++)
		{
			for (int j = -1; j <= 1; j++)
			{
				a = Mathf.Min(a, pond.Samples[Mathf.Clamp(z + i, 0, side - 1) * side + Mathf.Clamp(x + j, 0, side - 1)].r);
			}
		}
		float num = (float)Mathf.Min(Mathf.Min(x, side - 1 - x), Mathf.Min(z, side - 1 - z)) / (float)side;
		Bounds bounds = pond.Bounds;
		float num2 = bounds.min.x + ((float)x + 0.5f) * bounds.size.x / (float)side;
		float num3 = bounds.min.z + ((float)z + 0.5f) * bounds.size.z / (float)side;
		float num4 = Mathf.Min(a, Mathf.Clamp01(num * 4f)) * 0.86f + 0.025f * Mathf.Sin(num2 * 0.63f + num3 * 0.41f);
		if (freeze >= 0.03f)
		{
			return freeze > num4 - 0.03f;
		}
		return false;
	}

	private static void UpdateSheet(PondSurface pond, float freeze)
	{
		int num = Mathf.FloorToInt(freeze * 40f);
		if (pond.LastStep == num)
		{
			return;
		}
		pond.LastStep = num;
		if (pond.Inside == null)
		{
			pond.Inside = Footprint(pond);
		}
		float freeze2 = Mathf.Min(1f, (float)(num + 1) / 40f);
		int side = pond.Side;
		int num2 = side + 1;
		List<Vector3> list = new List<Vector3>();
		List<int> list2 = new List<int>();
		Bounds bounds = pond.Bounds;
		float num3 = bounds.size.x / (float)side;
		float num4 = bounds.size.z / (float)side;
		float[] heights = pond.Heights;
		int[] array = new int[4];
		Vector3[] array2 = new Vector3[4]
		{
			Vector3.zero,
			Vector3.forward * num4,
			new Vector3(num3, 0f, num4),
			Vector3.right * num3
		};
		for (int i = 0; i < side; i++)
		{
			for (int j = 0; j < side; j++)
			{
				int num5 = (array[0] = i * num2 + j);
				array[1] = num5 + num2;
				array[2] = num5 + num2 + 1;
				array[3] = num5 + 1;
				float num6 = 0f;
				int num7 = 0;
				int[] array3 = array;
				foreach (int num8 in array3)
				{
					if (pond.Inside[num8])
					{
						num6 += heights[num8];
						num7++;
					}
				}
				if (num7 != 0 && CellFrozen(pond, j, i, freeze2))
				{
					num6 /= (float)num7;
					Vector3 vector = new Vector3(bounds.min.x + (float)j * num3, 0f, bounds.min.z + (float)i * num4);
					int count = list.Count;
					for (int l = 0; l < 4; l++)
					{
						int num9 = array[l];
						Vector3 item = vector + array2[l];
						item.y = (pond.Inside[num9] ? heights[num9] : num6) + 0.015f;
						list.Add(item);
					}
					list2.Add(count);
					list2.Add(count + 1);
					list2.Add(count + 2);
					list2.Add(count);
					list2.Add(count + 2);
					list2.Add(count + 3);
				}
			}
		}
		if ((bool)pond.Collider)
		{
			pond.Collider.sharedMesh = null;
		}
		if ((bool)pond.CollisionMesh)
		{
			UnityEngine.Object.Destroy(pond.CollisionMesh);
		}
		pond.CollisionMesh = null;
		if (list.Count != 0)
		{
			if (!pond.Sheet)
			{
				pond.Sheet = new GameObject("TownRain solid pond ice");
				pond.Collider = pond.Sheet.AddComponent<MeshCollider>();
			}
			Mesh mesh = new Mesh
			{
				name = "TownRain frozen pond cells"
			};
			mesh.vertices = list.Native();
			mesh.triangles = list2.Native();
			pond.CollisionMesh = mesh;
			pond.Collider.sharedMesh = mesh;
		}
	}

	private bool IsIceCollider(Collider collider)
	{
		foreach (PondSurface pond in ponds)
		{
			if ((bool)pond.Collider && collider == pond.Collider)
			{
				return true;
			}
		}
		return false;
	}

	internal bool StandingOnIce(Vector3 feet)
	{
		if (ponds.Count == 0 || !Physics.Raycast(feet + Vector3.up * 0.14f, Vector3.down, out var hitInfo, 0.26f, -5, QueryTriggerInteraction.Ignore))
		{
			return false;
		}
		return IsIceCollider(hitInfo.collider);
	}

	private float Unit()
	{
		return (float)random.NextDouble();
	}

	// Big bundles load reliably from a file only.
	private static AssetBundle LoadBundle(string resource)
	{
		string path = Path.Combine(Application.temporaryCachePath, resource + "-1.12.11.bundle");
		using (Stream stream = typeof(TownRainTest).Assembly.GetManifestResourceStream(resource))
		{
			if (stream == null)
			{
				return null;
			}
			using FileStream output = File.Create(path);
			stream.CopyTo(output);
		}
		return AssetBundle.LoadFromFile(path);
	}

	private static Shader LoadShader(AssetBundle bundle, string name)
	{
		Shader shader = bundle.LoadAsset(name, Il2CppType.Of<Shader>())?.TryCast<Shader>();
		if ((bool)shader)
		{
			shader.hideFlags = HideFlags.DontUnloadUnusedAsset;
		}
		return shader;
	}

	public override void OnInitializeMelon()
	{
		AssetBundle assetBundle = LoadBundle("TownRain.StereoShader");
		if ((bool)assetBundle)
		{
			weatherShader = LoadShader(assetBundle, "Assets/StereoWeather.shader");
			snowScreenShader = LoadShader(assetBundle, "Assets/ScreenSnow.shader");
			snowFallShader = LoadShader(assetBundle, "Assets/SnowFall.shader");
			assetBundle.Unload(unloadAllLoadedObjects: false);
		}
		if (!weatherShader || !weatherShader.isSupported)
		{
			plain = true;
			weatherShader = Shader.Find("Sprites/Default");
			base.LoggerInstance.Msg("Weather shaders do not run here. Rain uses a plain game material, without clouds, haze or pond ice.");
		}
		base.HarmonyInstance.PatchAll(typeof(TownRainTest).Assembly);
		sound = new StormSound();
		nativeSnowflakes = FindNativeSnowflakes();
		MelonPreferences_Category melonPreferences_Category = MelonPreferences.CreateCategory("TownRain");
		flash = melonPreferences_Category.CreateEntry("CloudFlashStrength", 0.45f);
		snowBrightness = melonPreferences_Category.CreateEntry("SnowBrightness", 1f, null, "Brightness of falling and settled snow, from 0.3 (dim) to 1.5. 1 is the default.");
		gpuSnowfall = melonPreferences_Category.CreateEntry("GpuSnowfall", default_value: true, null, "Draw falling snow on the graphics card. Set to false to use the older particle snow.");
		wetSurfaces = melonPreferences_Category.CreateEntry("WetSurfaces", default_value: false, null, "Darken exposed ground, roofs and rocks while they are wet. Costs frame rate on a headset.");
		wetWorld = new WetWorld(weatherShader, base.LoggerInstance);
		rainVolume = melonPreferences_Category.CreateEntry("RainAmbienceVolume", 0.16f, null, "Rain and roof patter volume from 0 (muted) to 1 (full).");
		beforeCamera = (Action<Camera>)PrepareSky;
		afterCamera = (Action<Camera>)SkyCameraDone;
		Camera.onPreCull = Il2CppSystem.Delegate.Combine(Camera.onPreCull, beforeCamera)?.Cast<Camera.CameraCallback>();
		Camera.onPostRender = Il2CppSystem.Delegate.Combine(Camera.onPostRender, afterCamera)?.Cast<Camera.CameraCallback>();
		base.LoggerInstance.Msg("TownRain 1.12.11 initialized as a weather client. Waiting for server weather.");
	}

	public override void OnLateInitializeMelon()
	{
		RainWarm(this);
		try
		{
			HouseSkyWeather.Install(base.HarmonyInstance);
		}
		catch (Exception ex)
		{
			base.LoggerInstance.Warning("House sky integration could not start: " + ex.Message);
		}
	}

	private static Camera FindView()
	{
		if (Time.unscaledTime >= nextView || !foundView || !foundView.isActiveAndEnabled)
		{
			nextView = Time.unscaledTime + 1f;
			foundView = SearchView();
		}
		return foundView;
	}

	private static Camera SearchView()
	{
		Camera main = Camera.main;
		if ((bool)main && main.isActiveAndEnabled && main.stereoEnabled)
		{
			return main;
		}
		Camera camera = null;
		Camera[] allCameras = Camera.allCameras;
		foreach (Camera camera2 in allCameras)
		{
			if (camera2.isActiveAndEnabled && camera2.cameraType == CameraType.Game)
			{
				if (camera2.stereoEnabled)
				{
					return camera2;
				}
				if (!camera2.targetTexture && (!camera || camera2.depth < camera.depth))
				{
					camera = camera2;
				}
			}
		}
		if ((bool)main && main.isActiveAndEnabled)
		{
			return main;
		}
		return camera;
	}

	private void SyncSharedStorm()
	{
		StormChannel local = StormChannel.Local;
		if (shared != local || (sharedRain && !local))
		{
			if (sharedRain)
			{
				StopRain();
			}
			ClearSurfaceResidue();
			weatherRegions.Reset();
			sharedRain = false;
			sharedGeneration = -1;
			shared = local;
		}
		if (!local || !local.connected)
		{
			return;
		}
		Camera camera = (((bool)weatherView && weatherView.isActiveAndEnabled) ? weatherView : FindView());
		if (!camera)
		{
			return;
		}
		PlayerCharacter playerCharacter = PlayerController.Current?.TryCast<PlayerCharacter>();
		Vector3 position = (((bool)playerCharacter && (bool)playerCharacter.Head) ? (playerCharacter.RealFeetPosition + Vector3.up * 0.4f) : camera.transform.position);
		LocationChunk occupied = (playerCharacter ? (playerCharacter.Entity?.Chunk?.TryCast<LocationChunk>()) : null);
		bool flag = weatherRegions.Update(position, occupied);
		if (flag != weatherSheltered)
		{
			weatherSheltered = flag;
			base.LoggerInstance.Msg(flag ? "Weather suppressed in mines, combat trials or on the snow peak." : "Outdoor weather view restored.");
		}
		if (weatherSheltered)
		{
			if (sharedRain)
			{
				StopRain();
			}
			sharedRain = false;
			return;
		}
		if (!local.active)
		{
			if (sharedRain)
			{
				StopRain(keepSound: false, leaveResidue: true);
			}
			sharedRain = false;
			sharedGeneration = local.generation;
			return;
		}
		cloudBuildSeconds = local.buildupSeconds;
		if (!sharedRain || sharedGeneration != local.generation || !root)
		{
			snow = local.weather == 2;
			bool flag2 = sharedRain && sharedGeneration == local.generation;
			Begin(camera, flag2, !flag2);
			if (!root)
			{
				return;
			}
			sharedRain = true;
			sharedGeneration = local.generation;
			pattern = local.generation;
			strikeAnchor = local.origin;
			stormPattern = new StormPattern(pattern, snow, (float)local.Duration - cloudBuildSeconds, local.steadySeconds);
			if (!snow && sound != null && !sound.Active)
			{
				sound.Begin(Time.unscaledTime - local.startTime, cloudBuildSeconds, stormPattern);
			}
			sound?.SetGeneration(pattern);
			base.LoggerInstance.Msg("Shared storm " + pattern + " joined at " + (Time.unscaledTime - local.startTime).ToString("F1") + " seconds.");
		}
		stormStart = local.startTime;
	}

	public override void OnUpdate()
	{
		RainRestoreLighting(this);
		StormChannel.PollLocal();
		casts = (windChecks = 0);
		IceMotion.Owner = this;
		SyncSharedStorm();
		float num = (((bool)shared && shared.connected) ? shared.Cold : 0f);
		UpdatePondIce(num);
		UpdateSurfaceResidue();
		UpdateWetWorld();
		if (weatherSheltered || !root || !shared || !shared.active)
		{
			return;
		}
		float num2 = Time.unscaledTime - stormStart;
		recession = Mathf.Clamp01(((float)shared.Duration - num2) / (float)shared.clearingSeconds);
		float num3 = num2 - cloudBuildSeconds;
		stormPattern.Evaluate(num3, out var intensity, out var dose);
		if (!snow && sound != null)
		{
			sound.Tick(weatherView, cloudMaterial, weatherShader, root.layer, num2, cloudBuildSeconds, recession, stormPattern, shared, strikeAnchor, pattern, flash.Value, rainVolume.Value * Mathf.Lerp(0.55f, 1f, intensity));
		}
		if ((bool)stormMaterial)
		{
			UpdateStormLighting();
		}
		UpdateRainCurtain(num2, intensity);
		if (gpuSnow != null)
		{
			UpdateSnowCover(num3, stormPattern);
			UpdateGpuSnow(num2, num3, intensity);
			return;
		}
		RefreshSurfaces();
		if (snow)
		{
			UpdateSnowCover(num3, stormPattern);
		}
		if ((bool)waterMaterial)
		{
			waterMaterial.SetFloat("_Ice", Mathf.Clamp01(num / 110f));
		}
		SurfaceField surfaceField = RainEmission(this);
		if (surfaceField == null || surfaceField.Count == 0)
		{
			return;
		}
		if (!snow && !rainStarted)
		{
			if (Time.unscaledTime - stormStart < cloudBuildSeconds)
			{
				return;
			}
			rainStarted = true;
			wetStart = Time.time + 1.0588236f - Mathf.Max(0f, num2 - cloudBuildSeconds);
			base.LoggerInstance.Msg("Overcast reached. Rain started.");
		}
		if (snow && num2 < cloudBuildSeconds)
		{
			return;
		}
		float num4 = Mathf.Min(Time.deltaTime, 0.05f);
		float num5 = (snow ? 2.4f : 17f);
		float rate = (snow ? 420f : (Rate * RainShare)) * RainIntensity(intensity, snow) * CandidateScale;
		Vector3 position;
		Vector3 viewer = (position = weatherView.transform.position);
		viewer = RainAnchor(surfaceField.Center, viewer, snow);
		rate = RainScaledRate(rate, snow, surfaceField.Count, surfaceField.Cursor, surfaceField.Lanes.Length);
		float num6 = Mathf.Clamp01(((float)shared.Duration - num2 - 18f / num5) / Mathf.Max(1f, (float)shared.clearingSeconds - 18f / num5));
		if (!snow)
		{
			wetRain = intensity * num6;
		}
		dropBudget += rate * num6 * num4;
		float num7 = stormPattern.GustAt(num3) * recession * (snow ? 0.7f : 1f);
		int num8 = (int)dropBudget;
		dropBudget -= num8;
		WeatherParticle emitParams = new WeatherParticle
		{
			startLifetime = 18f / num5
		};
		for (int i = 0; i < num8; i++)
		{
			int num9 = random.Next(surfaceField.Count);
			Vector3 vector = surfaceField.Lanes[num9];
			bool flag = false;
			float num10 = (snow ? 18f : RainFull);
			float num11 = (snow ? 40f : RainReach);
			float num12 = Mathf.Sqrt(HorizontalDistanceSquared(vector, viewer));
			if (num12 > num11 || (num12 > num10 && Unit() > 1f - Mathf.SmoothStep(0f, 1f, (num12 - num10) / (num11 - num10))))
			{
				continue;
			}
			float num13 = RainHeight(position, vector, snow);
			if (num13 <= 0f)
			{
				continue;
			}
			Vector3 vector2 = ((!(num13 > 24f) && !flag && num7 > 0.05f && Unit() < num7) ? SafeWind(surfaceField, num9) : Vector3.zero);
			emitParams.velocity = Vector3.down * RainSpeed(num5, num13) + vector2;
			emitParams.position = vector + Vector3.up * RainStart(num13) - vector2 * emitParams.startLifetime;
			if (weatherRegions.Crosses(emitParams.position, vector))
			{
				continue;
			}
			emitParams.rotation3D = ((vector2 == Vector3.zero) ? Vector3.zero : Quaternion.FromToRotation(Vector3.up, -emitParams.velocity.normalized).eulerAngles);
			emitParams.startSize = Mathf.Lerp(0.11f, 0.23f, Unit());
			emitParams.startColor = new Color(0.83f, 0.93f, 1f, Mathf.Lerp(0.57f, 0.84f, Unit()));
			if (snow)
			{
				emitParams.startSize = Mathf.Lerp(0.045f, 0.105f, Mathf.Pow(Unit(), 1.6f));
				if ((bool)nativeSnowflakes)
				{
					emitParams.startSize /= Mathf.Max(0.01f, nativeSnowflakes.bounds.size.magnitude);
				}
				emitParams.startColor = new Color(0.94f, 0.97f, 1f, Mathf.Lerp(0.67f, 0.99f, Unit()));
				emitParams.rotation3D = new Vector3(Unit() * 180f, Unit() * 180f, Unit() * 180f);
				emitParams.angularVelocity3D = new Vector3(25f, 40f, 12f);
			}
			drops.Emit(emitParams, 1);
			if (!snow && (bool)weatherView && impacts.Count < 300 && HorizontalDistanceSquared(vector, position) < 225f && surfaceField.Normals[num9].y > 0.4f && Unit() < 0.6f)
			{
				impacts.Enqueue(new Impact
				{
					point = vector,
					normal = surfaceField.Normals[num9],
					time = Time.time + emitParams.startLifetime
				});
			}
		}
		if (snow)
		{
			return;
		}
		EmitRunoff(num4, intensity * num6);
		EmitLeaves(num4, num7);
		while (impacts.Count > 0 && impacts.Peek().time <= Time.time)
		{
			EmitSplash(impacts.Dequeue());
		}
		if (Time.time < wetStart)
		{
			return;
		}
		stormPattern.Evaluate(num3 - 1.0588236f, out dose, out rainDose);
		if ((bool)puddleRenderer && !puddleRenderer.enabled)
		{
			GrowPuddles();
			puddleRenderer.enabled = true;
		}
		if ((bool)puddleMesh && Time.time >= nextGrowth)
		{
			GrowPuddles();
		}
		if (!(num >= 110f))
		{
			rippleBudget += (1f - num / 110f) * (float)pools.Count * 1.8f * num4 * recession * intensity;
			while (rippleBudget >= 1f)
			{
				rippleBudget -= 1f;
				Vector3[] array = pools[random.Next(pools.Count)];
				int num14 = random.Next(1, array.Length);
				Vector3 b = Vector3.Lerp(array[num14], array[num14 % (array.Length - 1) + 1], Unit());
				WeatherParticle emitParams2 = default(WeatherParticle);
				float num15 = PuddleScale(rainDose);
				emitParams2.position = Vector3.Lerp(array[0], b, Mathf.Sqrt(Unit()) * num15 * 0.45f) + Vector3.up * 0.008f;
				emitParams2.velocity = Vector3.zero;
				emitParams2.startLifetime = 0.48f + Unit() * 0.25f;
				emitParams2.startSize = (0.06f + Unit() * 0.07f) * num15;
				emitParams2.startColor = new Color(0.72f, 0.86f, 0.94f, 0.6f);
				ripples.Emit(emitParams2, 1);
			}
		}
	}

	private void EmitSplash(Impact hit)
	{
		WeatherParticle emitParams = new WeatherParticle
		{
			position = hit.point + hit.normal * 0.012f,
			rotation3D = (Quaternion.FromToRotation(Vector3.up, hit.normal) * Quaternion.Euler(0f, Unit() * 360f, 0f)).eulerAngles,
			velocity = Vector3.zero,
			startSize = RainCrownSize(Mathf.Lerp(0.13f, 0.24f, Unit()), this, hit.point),
			startLifetime = Mathf.Lerp(0.18f, 0.29f, Unit()),
			startColor = new Color(0.78f, 0.9f, 1f, 0.88f)
		};
		splashes.Emit(emitParams, 1);
	}

	private void Begin(Camera view, bool keepSound, bool leaveResidue)
	{
		StopRain(keepSound, leaveResidue);
		Shader shader = weatherShader;
		if (!shader || !shader.isSupported)
		{
			return;
		}
		weatherView = view;
		field = new SurfaceField(view.transform.position);
		root = new GameObject("Town Rain Test");
		root.layer = VisibleLayer(view);
		material = StereoKeyword.Make(shader);
		base.LoggerInstance.Msg("Weather view " + view.name + ", stereo=" + view.stereoEnabled + ", eyes=" + view.stereoTargetEye.ToString() + ", layer=" + root.layer);
		CreateClouds(view);
		CreateStormLighting(view);
		if (snow && (bool)snowFallShader && snowFallShader.isSupported && (gpuSnowfall == null || gpuSnowfall.Value))
		{
			gpuSnow = new GpuSnow(snowFallShader, root.transform, root.layer, weatherRegions.Contains);
			CreateHaze(snowy: true);
			base.LoggerInstance.Msg("GPU snowfall active.");
			return;
		}
		drops = MakeParticles(snow ? "Snowflakes" : "Faceted rain", (!snow) ? RainStreak(DropMesh()) : (nativeSnowflakes ? nativeSnowflakes : SnowflakeMesh()), snow ? 3600 : 6200);
		if (snow)
		{
			if ((bool)snowScreenShader && snowScreenShader.isSupported)
			{
				flakeMaterial = StereoKeyword.Make(snowScreenShader);
				flakeMaterial.SetFloat("_Flake", 1f);
				ParticleSystemRenderer component = drops.GetComponent<ParticleSystemRenderer>();
				component.sharedMaterial = flakeMaterial;
				component.receiveShadows = true;
			}
			CreateHaze(snowy: true);
			base.LoggerInstance.Msg("Sampling exposed surfaces for snow.");
		}
		else
		{
			CreateRainExtras();
			splashes = MakeParticles("Ground impact crowns", RainImpactMesh(SplashMesh()), 160);
			ConfigureImpact(splashes);
			ripples = MakeParticles("Puddle rings", RainRingMesh(RingMesh()), 120);
			ConfigureImpact(ripples);
			base.LoggerInstance.Msg("Sampling roofs and exposed surfaces. Rain reach 72 m, rooftop clearance 18 m.");
		}
	}

	private static void ConfigureImpact(ParticleSystem system)
	{
		ParticleModules.GrowAndFade(system, 0.12f);
	}

	private static int VisibleLayer(Camera view)
	{
		for (int i = 0; i < 32; i++)
		{
			if ((view.cullingMask & (1 << i)) != 0)
			{
				return i;
			}
		}
		return 0;
	}

	private void PrepareSky(Camera camera)
	{
		RainBeforeSky(this, camera);
		RainApplyLighting(this, camera);
		if (!clouds)
		{
			return;
		}
		bool flag = camera.cameraType == CameraType.Game && (camera == weatherView || camera.stereoEnabled);
		ShowSky(flag);
		skyHidden = !flag;
		if (flag)
		{
			clouds.position = camera.transform.position;
			clouds.rotation = Quaternion.Euler(0f, Time.time * 0.18f, 0f);
			clouds.localScale = Vector3.one * Mathf.Clamp(camera.farClipPlane * 0.4f, 1f, 100f);
			clouds.gameObject.layer = VisibleLayer(camera);
			if ((bool)hazeRings)
			{
				hazeRings.position = camera.transform.position;
				hazeRings.localScale = Vector3.one * Mathf.Min(1f, camera.farClipPlane * 0.9f / hazeFar);
				hazeRings.gameObject.layer = clouds.gameObject.layer;
			}
			if ((bool)stormShell)
			{
				stormShell.position = clouds.position;
				stormShell.localScale = clouds.localScale;
				stormShell.gameObject.layer = clouds.gameObject.layer;
			}
		}
	}

	private void ShowSky(bool show)
	{
		if ((bool)cloudRenderer)
		{
			cloudRenderer.enabled = show;
		}
		if ((bool)stormRenderer)
		{
			stormRenderer.enabled = show;
		}
		if ((bool)hazeRenderer)
		{
			hazeRenderer.enabled = show && hazeWanted;
		}
	}

	private void SkyCameraDone(Camera camera)
	{
		RainEndLighting(this, camera);
		if (skyHidden)
		{
			skyHidden = false;
			ShowSky(show: true);
		}
	}

	private void CreateStormLighting(Camera view)
	{
		stormMaterial = new Material(material);
		stormStart = Time.unscaledTime;
		nextLightLookup = 0f;
		stormStrength = 0f;
		PrepareSky(view);
	}

	private void UpdateStormLighting()
	{
		float unscaledTime = Time.unscaledTime;
		if (unscaledTime >= nextLightLookup)
		{
			nextLightLookup = unscaledTime + 4f;
			daylight = RenderSettings.sun;
			if (!daylight)
			{
				Light[] array = UnityEngine.Object.FindObjectsOfType<Light>();
				foreach (Light light in array)
				{
					if (light.type == LightType.Directional && light.isActiveAndEnabled && light != sound?.FlashLight && (!daylight || light.intensity > daylight.intensity))
					{
						daylight = light;
					}
				}
			}
		}
		float num = 1f;
		if ((bool)daylight)
		{
			float num2 = Mathf.InverseLerp(-0.06f, 0.25f, 0f - daylight.transform.forward.y);
			num = (daylight.isActiveAndEnabled ? (Mathf.Clamp01(daylight.intensity / 0.55f) * num2) : 0f);
		}
		float b = ((QualitySettings.activeColorSpace == ColorSpace.Linear) ? 0.84f : 0.62f);
		float num3 = Mathf.Min(recession, Mathf.Clamp01((unscaledTime - stormStart) / cloudBuildSeconds));
		cloudMaterial.SetFloat("_CloudFront", num3);
		float num4 = num3 * 96f;
		int num5 = (int)num4;
		float num6 = (rainCloudiness = Mathf.Lerp(skyArea[num5], skyArea[Math.Min(num5 + 1, 96)], num4 - (float)num5));
		RainDrive(this, num);
		if (snow)
		{
			num = SnowLight.Daylight(daylight);
			cloudMaterial.SetColor("_Tint", SnowLight.Clouds(num));
			if (!flakeMaterial)
			{
				material.SetColor("_Tint", SnowLight.Flakes(num));
			}
		}
		HouseSkyWeather.SetWeather(num6, snow, num);
		hazeLight = Mathf.Lerp(0.14f, 1f, num);
		float target = Mathf.Lerp(snow ? 0.015f : 0.12f, b, num) * num6 * (snow ? 0.55f : 1f);
		stormStrength = Mathf.MoveTowards(stormStrength, target, Time.unscaledDeltaTime * 0.6f);
		stormMaterial.SetColor("_Tint", new Color(0.008f, 0.014f, 0.025f, stormStrength * (1f - 0.52f * (sound?.Flash ?? 0f))));
		if (snow)
		{
			Color color = SnowLight.Flakes(num) * 0.9f * SnowBrightness;
			snowTint = new Color(color.r, color.g, color.b, 1f);
		}
	}

	private ParticleSystem MakeParticles(string name, Mesh mesh, int cap)
	{
		GameObject gameObject = new GameObject(name);
		gameObject.layer = root.layer;
		gameObject.transform.SetParent(root.transform, worldPositionStays: false);
		ParticleSystem particleSystem = gameObject.AddComponent<ParticleSystem>();
		particleSystem.Stop(withChildren: true, ParticleSystemStopBehavior.StopEmittingAndClear);
		ParticleModules.Plain(particleSystem, cap, 0f);
		ParticleSystemRenderer component = particleSystem.GetComponent<ParticleSystemRenderer>();
		component.enableGPUInstancing = false;
		component.renderMode = ParticleSystemRenderMode.Mesh;
		component.mesh = mesh;
		component.alignment = ParticleSystemRenderSpace.World;
		component.sharedMaterial = material;
		component.shadowCastingMode = ShadowCastingMode.Off;
		component.receiveShadows = false;
		particleSystem.Play();
		return particleSystem;
	}

	private bool SkyHit(float x, float z, float height, out RaycastHit hit)
	{
		casts++;
		if (Physics.Raycast(new Vector3(x, height + 512f, z), Vector3.down, out hit, 768f, -5, QueryTriggerInteraction.Ignore) && !weatherRegions.Contains(hit.m_Point))
		{
			if (ponds.Count != 0)
			{
				return !IsIceCollider(hit.collider);
			}
			return true;
		}
		return false;
	}

	private static float HorizontalDistanceSquared(Vector3 a, Vector3 b)
	{
		float num = a.x - b.x;
		float num2 = a.z - b.z;
		return num * num + num2 * num2;
	}

	private void RefreshSurfaces()
	{
		RainRefresh(this);
	}

	private void Sample()
	{
		if (!ready)
		{
			SampleField(field, RaysPerFrame);
			if (field.Cursor >= field.Lanes.Length)
			{
				FinishField();
			}
		}
	}

	private static uint CellHash(int x, int z, uint salt)
	{
		int num = (x * -1640531527) ^ (z * -2048144789) ^ (int)salt;
		int num2 = (num ^ (num >>> 16)) * 2146121005;
		return (uint)(num2 ^ (num2 >>> 15));
	}

	private void SampleField(SurfaceField target, int budget)
	{
		float num = 1.5625f;
		int num2 = Mathf.RoundToInt(target.Center.x / num) - 64;
		int num3 = Mathf.RoundToInt(target.Center.z / num) - 64;
		int steps = 0;
		for (; target.Cursor < target.Lanes.Length && casts < budget && steps < 1024; target.Cursor++, steps++)
		{
			int num5 = target.Cursor * 7919 % target.Lanes.Length;
			uint hash;
			float x;
			float z;
			if (!snow)
			{
				if (!RainCell(target.Center, num5, out hash, out x, out z))
				{
					continue;
				}
			}
			else
			{
				int num6 = num2 + num5 % 128;
				int num7 = num3 + num5 / 128;
				float num8 = (float)(num5 % 128) - 63.5f;
				float num9 = (float)(num5 / 128) - 63.5f;
				if (num8 * num8 + num9 * num9 > 4096f)
				{
					continue;
				}
				hash = CellHash(num6, num7, 37u);
				x = ((float)num6 + (float)(hash & 0x3FF) / 1024f) * num;
				z = ((float)num7 + (float)((hash >> 10) & 0x3FF) / 1024f) * num;
			}
			if (SkyHit(x, z, target.Center.y, out var hit) && !hit.rigidbody)
			{
				target.Normals[target.Count] = hit.m_Normal;
				target.Lanes[target.Count++] = hit.m_Point;
				float num10 = HorizontalDistanceSquared(hit.m_Point, target.Center);
				if (!snow && target.Eaves.Count < 32 && hit.m_Point.y > target.Center.y + 0.8f && num10 < 1764f)
				{
					SampleEave(target, hit);
				}
				if (!snow && !(num10 > 1600f) && target.Pools.Count < 48 && hash % 40 == 0 && hit.m_Normal.y > 0.997f)
				{
					TryPuddle(target, hit, new System.Random((int)hash));
				}
			}
		}
	}

	private void FinishField()
	{
		if (!RainRefreshPuddles(this))
		{
			List<Vector3> vertices = field.Vertices;
			if (vertices.Count > 0)
			{
				Mesh mesh = (puddleMesh = MeshData(vertices.ToArray(), field.Colors.ToArray(), field.Triangles.ToArray()));
				puddleMesh.MarkDynamic();
				wetVertices = vertices.ToArray();
				GameObject gameObject = new GameObject("Puddles");
				gameObject.layer = root.layer;
				gameObject.transform.SetParent(root.transform, worldPositionStays: false);
				gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
				Shader shader = weatherShader;
				MeshRenderer meshRenderer = (puddleRenderer = gameObject.AddComponent<MeshRenderer>());
				meshRenderer.enabled = false;
				if ((bool)shader && shader.isSupported)
				{
					waterTexture = new Texture2D(64, 64, TextureFormat.RGBA32, mipChain: false);
					waterTexture.wrapMode = TextureWrapMode.Clamp;
					Color[] array = new Color[4096];
					for (int i = 0; i < 64; i++)
					{
						for (int j = 0; j < 64; j++)
						{
							float num = ((float)j + 0.5f) / 32f - 1f;
							float num2 = ((float)i + 0.5f) / 32f - 1f;
							float num3 = Mathf.Clamp01((1f - Mathf.Sqrt(num * num + num2 * num2)) * 5f);
							array[i * 64 + j] = new Color(0.055f, 0.095f, 0.12f, 0.5f * num3);
						}
					}
					waterTexture.SetPixels(array.Native());
					waterTexture.Apply(updateMipmaps: false, makeNoLongerReadable: true);
					Vector2[] array2 = new Vector2[vertices.Count];
					for (int k = 0; k < array2.Length; k++)
					{
						int num4 = k % 11;
						float f = (float)(num4 - 1) * (float)Math.PI / 5f;
						array2[k] = new Vector2(0.5f, 0.5f) + ((num4 == 0) ? Vector2.zero : (new Vector2(Mathf.Cos(f), Mathf.Sin(f)) * 0.5f));
					}
					mesh.uv = array2.Native();
					Color[] array3 = new Color[vertices.Count];
					for (int l = 0; l < array3.Length; l++)
					{
						array3[l] = Color.white;
					}
					mesh.colors = array3.Native();
					waterMaterial = StereoKeyword.Make(shader);
					waterMaterial.mainTexture = waterTexture;
					waterMaterial.SetFloat("_Water", 1f);
					waterMaterial.renderQueue = 2997;
					meshRenderer.sharedMaterial = waterMaterial;
				}
				else
				{
					meshRenderer.sharedMaterial = material;
				}
			}
		}
		ready = true;
		base.LoggerInstance.Msg((snow ? "Snow active: " : "Rain field prepared: ") + field.Count + " paths, " + pools.Count + " puddles.");
	}

	private static float PuddleScale(float seconds)
	{
		return Mathf.Lerp(0.27f, 1f, Mathf.SmoothStep(0f, 1f, seconds / 55f));
	}

	private void GrowPuddles()
	{
		float t = PuddleScale(rainDose);
		int num = 0;
		foreach (Vector3[] pool in pools)
		{
			Vector3[] array = pool;
			foreach (Vector3 b in array)
			{
				wetVertices[num++] = Vector3.Lerp(pool[0], b, t);
			}
		}
		puddleMesh.SetVertices(wetVertices.Native(), 0, wetVertices.Length, MeshUpdateFlags.DontRecalculateBounds);
		nextGrowth = ((rainDose >= 55f) ? float.PositiveInfinity : (Time.time + 0.12f));
	}

	private Mesh SplashMesh()
	{
		Vector3[] array = new Vector3[25];
		Color[] array2 = new Color[25];
		List<int> list = new List<int>();
		for (int i = 0; i < 5; i++)
		{
			float f = (float)i * (float)Math.PI * 0.4f;
			Vector3 vector = new Vector3(Mathf.Cos(f), 0f, Mathf.Sin(f));
			Vector3 vector2 = new Vector3(0f - vector.z, 0f, vector.x);
			int num = i * 5;
			array[num] = vector * 0.12f - vector2 * 0.09f;
			array[num + 1] = vector * 0.12f + vector2 * 0.09f;
			array[num + 2] = vector * 0.32f - vector2 * 0.055f + Vector3.up * 0.16f;
			array[num + 3] = vector * 0.32f + vector2 * 0.055f + Vector3.up * 0.16f;
			array[num + 4] = vector * 0.49f + Vector3.up * (0.26f + 0.1f * (float)(i % 2));
			for (int j = 0; j < 5; j++)
			{
				array2[num + j] = Color.white;
			}
			list.AddRange(new int[9]
			{
				num,
				num + 1,
				num + 2,
				num + 1,
				num + 3,
				num + 2,
				num + 2,
				num + 3,
				num + 4
			});
		}
		return MeshData(array, array2, list.ToArray());
	}

	private void TryPuddle(SurfaceField target, RaycastHit hit, System.Random shape)
	{
		foreach (Vector3[] pool in target.Pools)
		{
			if ((pool[0] - hit.m_Point).sqrMagnitude < 0.7225f)
			{
				return;
			}
		}
		Vector3[] array = new Vector3[11]
		{
			hit.m_Point + Vector3.up * 0.012f,
			default(Vector3),
			default(Vector3),
			default(Vector3),
			default(Vector3),
			default(Vector3),
			default(Vector3),
			default(Vector3),
			default(Vector3),
			default(Vector3),
			default(Vector3)
		};
		float num = Mathf.Lerp(0.2f, 0.4f, (float)shape.NextDouble());
		float num2 = (float)shape.NextDouble() * 6.283f;
		for (int i = 0; i < 10; i++)
		{
			float f = (float)(i * 2) * (float)Math.PI / 10f;
			float num3 = Mathf.Cos(f) * num * (0.78f + (float)shape.NextDouble() * 0.22f);
			float num4 = Mathf.Sin(f) * num * (0.46f + (float)shape.NextDouble() * 0.14f);
			if (!SkyHit(hit.m_Point.x + num3 * Mathf.Cos(num2) - num4 * Mathf.Sin(num2), hit.m_Point.z + num3 * Mathf.Sin(num2) + num4 * Mathf.Cos(num2), target.Center.y, out var hit2) || hit2.collider != hit.collider || Mathf.Abs(hit2.m_Point.y - hit.m_Point.y) > 0.035f || hit2.m_Normal.y < 0.995f)
			{
				return;
			}
			array[i + 1] = hit2.m_Point + Vector3.up * 0.012f;
		}
		int count = target.Vertices.Count;
		target.Vertices.AddRange(array);
		target.Colors.Add(new Color(0.055f, 0.095f, 0.12f, 0.5f));
		for (int j = 0; j < 10; j++)
		{
			target.Colors.Add(Color.Lerp(new Color(0.08f, 0.12f, 0.14f, 0.38f), new Color(0.12f, 0.17f, 0.19f, 0.42f), (1f + Mathf.Cos(num2 + (float)j * 0.63f)) / 2f));
			target.Triangles.Add(count);
			target.Triangles.Add(count + 1 + (j + 1) % 10);
			target.Triangles.Add(count + 1 + j);
		}
		target.Pools.Add(array);
	}

	private void CreateClouds(Camera view)
	{
		if (RainUseNative(this))
		{
			return;
		}
		if (plain)
		{
			RainCoverage(skyArea);
			cloudMaterial = new Material(material) { hideFlags = HideFlags.DontUnloadUnusedAsset };
			return;
		}
		Vector3[] array = new Vector3[1680];
		Color[] array2 = new Color[array.Length];
		Vector2[] array3 = new Vector2[array.Length];
		Array.Clear(skyArea, 0, skyArea.Length);
		List<int> list = new List<int>();
		for (int i = 0; i <= 20; i++)
		{
			float num = Mathf.Lerp(-0.09f, (float)Math.PI / 2f, (float)i / 20f);
			for (int j = 0; j < 80; j++)
			{
				float f = (float)(j * 2) * (float)Math.PI / 80f;
				Vector3 vector = new Vector3(Mathf.Cos(f) * Mathf.Cos(num), Mathf.Sin(num), Mathf.Sin(f) * Mathf.Cos(num));
				int num2 = i * 80 + j;
				array[num2] = vector;
				float num3 = 2.3f / (0.4f + Mathf.Max(0f, vector.y));
				float num4 = vector.x * num3 + 38f;
				float num5 = vector.z * num3 + 71f;
				float num6 = 0.7f * Mathf.PerlinNoise(num4, num5) + 0.3f * Mathf.PerlinNoise(num4 * 2.7f, num5 * 2.7f);
				float num7 = Mathf.Clamp(0.5f + 0.24f * vector.x + (num6 - 0.5f) * 0.94f, 0.06f, 0.89f);
				array3[num2] = new Vector2(num7, 0f);
				if (i < 20 && num >= 0f)
				{
					float num8 = Mathf.Cos(num);
					for (int k = 0; k <= 96; k++)
					{
						skyArea[k] += num8 * Mathf.SmoothStep(0f, 1f, ((float)k / 96f - num7) / 0.1f);
					}
				}
				Color a = (snow ? new Color(0.39f, 0.43f, 0.48f) : new Color(0.19f, 0.23f, 0.29f));
				Color b = (snow ? new Color(0.75f, 0.78f, 0.8f) : new Color(0.54f, 0.58f, 0.62f));
				array2[num2] = Color.Lerp(a, b, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.2f, 0.8f, num6)));
				array2[num2].a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.09f, 0.09f, vector.y));
				if (i != 20)
				{
					int num9 = i * 80 + (j + 1) % 80;
					list.Add(num2);
					list.Add(num9);
					list.Add(num2 + 80);
					list.Add(num9);
					list.Add(num9 + 80);
					list.Add(num2 + 80);
				}
			}
		}
		float num10 = skyArea[96];
		for (int l = 0; l <= 96; l++)
		{
			skyArea[l] /= num10;
		}
		GameObject gameObject = new GameObject("Overcast sky");
		gameObject.layer = root.layer;
		clouds = gameObject.transform;
		clouds.SetParent(root.transform, worldPositionStays: false);
		clouds.position = view.transform.position;
		PrepareSky(view);
		Mesh mesh = MeshData(array, array2, list.ToArray());
		mesh.uv = array3.Native();
		gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
		cloudMaterial = new Material(material) { hideFlags = HideFlags.DontUnloadUnusedAsset };
		cloudMaterial.SetFloat("_Sky", 1f);
		cloudMaterial.renderQueue = 2990;
		MeshRenderer meshRenderer = gameObject.AddComponent<MeshRenderer>();
		meshRenderer.allowOcclusionWhenDynamic = false;
		meshRenderer.sharedMaterial = cloudMaterial;
		cloudRenderer = meshRenderer;
	}

	// Five shared corners instead of the thirty of the PC drop: the headset works every corner out on the processor.
	private Mesh DropMesh()
	{
		Vector3[] array = new Vector3[5];
		Color[] array2 = new Color[5];
		array[0] = Vector3.up * 0.95f;
		array[4] = Vector3.down * 0.5f;
		array2[0] = (array2[4] = new Color(0.8f, 0.88f, 0.93f));
		int[] array3 = new int[18];
		for (int i = 0; i < 3; i++)
		{
			float f = (float)i * (float)Math.PI * 2f / 3f;
			array[i + 1] = new Vector3(Mathf.Cos(f) * 0.12f, -0.24f, Mathf.Sin(f) * 0.12f);
			array2[i + 1] = Color.Lerp(new Color(0.48f, 0.68f, 0.79f), Color.white, (1f + Mathf.Cos(f)) / 2f);
			int num = i * 6;
			int num2 = (i + 1) % 3 + 1;
			array3[num] = 0;
			array3[num + 1] = num2;
			array3[num + 2] = i + 1;
			array3[num + 3] = 4;
			array3[num + 4] = i + 1;
			array3[num + 5] = num2;
		}
		return MeshData(array, array2, array3);
	}

	private Mesh RingMesh()
	{
		Vector3[] array = new Vector3[20];
		Color[] array2 = new Color[20];
		int[] array3 = new int[60];
		for (int i = 0; i < 10; i++)
		{
			float f = (float)i * (float)Math.PI / 5f;
			Vector3 vector = new Vector3(Mathf.Cos(f), 0f, Mathf.Sin(f));
			int num = 2 * i;
			int num2 = (num + 2) % 20;
			array[num] = vector * 0.5f;
			array[num + 1] = vector * 0.43f;
			array2[num] = (array2[num + 1] = Color.white);
			int num3 = i * 6;
			array3[num3] = num;
			array3[num3 + 1] = num + 1;
			array3[num3 + 2] = num2;
			array3[num3 + 3] = num2;
			array3[num3 + 4] = num + 1;
			array3[num3 + 5] = num2 + 1;
		}
		return MeshData(array, array2, array3);
	}

	private Mesh MeshData(Vector3[] positions, Color[] tint, int[] indices)
	{
		Mesh mesh = new Mesh();
		mesh.vertices = positions.Native();
		mesh.colors = tint.Native();
		mesh.triangles = indices.Native();
		mesh.RecalculateBounds();
		meshes.Add(mesh);
		return mesh;
	}

	private void DropPuddleSurface()
	{
		if ((bool)puddleRenderer)
		{
			puddleRenderer.enabled = false;
			UnityEngine.Object.Destroy(puddleRenderer.gameObject);
		}
		if ((bool)puddleMesh)
		{
			meshes.Remove(puddleMesh);
			UnityEngine.Object.Destroy(puddleMesh);
		}
		if ((bool)waterMaterial)
		{
			UnityEngine.Object.Destroy(waterMaterial);
		}
		if ((bool)waterTexture)
		{
			UnityEngine.Object.Destroy(waterTexture);
		}
		puddleRenderer = null;
		puddleMesh = null;
		wetVertices = null;
		waterMaterial = null;
		waterTexture = null;
		nextGrowth = 0f;
	}

	private void StopRain(bool keepSound = false, bool leaveResidue = false)
	{
		RainCloseSky(this);
		rainSpare = null;
		rainUv = null;
		rainTint = null;
		rainMisses = 0;
		rainWait = 0;
		if (!keepSound)
		{
			sound?.End();
		}
		HouseSkyWeather.SetWeather(0f, snow: false);
		if (leaveResidue)
		{
			RetireSurfaceCover();
		}
		if (leaveResidue && !snow && field != null && wetWorld != null)
		{
			wetWorld.ClearEaves();
			foreach (Eave eafe in field.Eaves)
			{
				wetWorld.AddEave(eafe.Edge, eafe.Ground, eafe.Normal);
			}
		}
		ResetRainExtras();
		if ((bool)root)
		{
			root.SetActive(value: false);
			UnityEngine.Object.Destroy(root);
		}
		if ((bool)stormMaterial)
		{
			UnityEngine.Object.Destroy(stormMaterial);
		}
		stormShell = null;
		stormMaterial = null;
		daylight = null;
		cloudRenderer = null;
		stormRenderer = null;
		if ((bool)material)
		{
			UnityEngine.Object.Destroy(material);
		}
		if ((bool)cloudMaterial)
		{
			UnityEngine.Object.Destroy(cloudMaterial);
		}
		if ((bool)flakeMaterial)
		{
			UnityEngine.Object.Destroy(flakeMaterial);
		}
		flakeMaterial = null;
		gpuSnow?.Destroy();
		gpuSnow = null;
		if ((bool)waterMaterial)
		{
			UnityEngine.Object.Destroy(waterMaterial);
		}
		if ((bool)waterTexture)
		{
			UnityEngine.Object.Destroy(waterTexture);
		}
		clouds = null;
		weatherView = null;
		foreach (Mesh mesh in meshes)
		{
			if ((bool)mesh)
			{
				UnityEngine.Object.Destroy(mesh);
			}
		}
		rainStarted = false;
		puddleRenderer = null;
		impacts.Clear();
		puddleMesh = null;
		wetVertices = null;
		splashes = null;
		meshes.Clear();
		root = null;
		material = null;
		field = null;
		pendingField = null;
		dropBudget = (rippleBudget = 0f);
		ready = false;
	}

	public override void OnSceneWasUnloaded(int index, string scene)
	{
		if (!root)
		{
			StopRain();
		}
	}

	public override void OnDeinitializeMelon()
	{
		Camera.onPreCull = Il2CppSystem.Delegate.Remove(Camera.onPreCull, beforeCamera)?.Cast<Camera.CameraCallback>();
		Camera.onPostRender = Il2CppSystem.Delegate.Remove(Camera.onPostRender, afterCamera)?.Cast<Camera.CameraCallback>();
		StopRain();
		RainDispose(this);
		IceMotion.Owner = null;
		ClearPondIce();
		ClearSurfaceResidue();
		HouseSkyWeather.Reset();
		sound?.Dispose();
		if ((bool)weatherShader)
		{
			UnityEngine.Object.Destroy(weatherShader);
		}
		if ((bool)snowScreenShader)
		{
			UnityEngine.Object.Destroy(snowScreenShader);
		}
		if ((bool)snowFallShader)
		{
			UnityEngine.Object.Destroy(snowFallShader);
		}
	}

	private Vector3 WindDirection()
	{
		float f = (float)(pattern % 1024) * 2.399963f;
		return new Vector3(Mathf.Cos(f), 0f, Mathf.Sin(f));
	}

	private Vector3 SafeWind(SurfaceField source, int lane)
	{
		Vector3 vector = WindDirection() * (snow ? 0.66f : 5.5f);
		if (source.WindPaths[lane] == 0)
		{
			if (++windChecks > 12)
			{
				return Vector3.zero;
			}
			Vector3 vector2 = source.Lanes[lane] + Vector3.up * RainWindTip(0.15f, snow);
			Vector3 vector3 = Vector3.up * RainWindRise(18f, snow) - vector * (18f / (snow ? 2.4f : 17f));
			bool flag = Physics.Raycast(vector2 + vector3, -vector3.normalized, vector3.magnitude, -5, QueryTriggerInteraction.Ignore) || Physics.Raycast(vector2, vector3.normalized, vector3.magnitude, -5, QueryTriggerInteraction.Ignore);
			source.WindPaths[lane] = (byte)(flag ? 1u : 2u);
		}
		if (source.WindPaths[lane] != 2)
		{
			return Vector3.zero;
		}
		return vector;
	}

	private void CreateRainExtras()
	{
		runoff = MakeParticles("Roof runoff", DropMesh(), 48);
		Mesh mesh = MeshData(new Vector3[4]
		{
			new Vector3(-0.5f, 0f, 0f),
			new Vector3(0f, 0f, 0.23f),
			new Vector3(0.55f, 0f, 0f),
			new Vector3(0f, 0.08f, -0.23f)
		}, new Color[4]
		{
			new Color(0.44f, 0.36f, 0.18f),
			new Color(0.52f, 0.43f, 0.23f),
			new Color(0.33f, 0.27f, 0.13f),
			new Color(0.57f, 0.48f, 0.26f)
		}, new int[6] { 0, 1, 3, 1, 2, 3 });
		leaves = MakeParticles("Gust leaves", mesh, 24);
		ConfigureImpact(leaves);
	}

	private void CreateHaze(bool snowy = false)
	{
		if (plain)
		{
			return;
		}
		hazeTexture = new Texture2D(64, 64, TextureFormat.RGBA32, mipChain: false)
		{
			wrapMode = TextureWrapMode.Repeat
		};
		Color[] array = new Color[4096];
		System.Random random = new System.Random(snowy ? 5821 : 4417);
		if (snowy)
		{
			for (int i = 0; i < array.Length; i++)
			{
				array[i] = new Color(1f, 1f, 1f, 0.62f);
			}
			for (int j = 0; j < 90; j++)
			{
				int num = random.Next(64);
				int num2 = random.Next(64);
				float num3 = 1.2f + 2.4f * (float)random.NextDouble();
				float num4 = 0.25f + 0.35f * (float)random.NextDouble();
				for (int k = -4; k <= 4; k++)
				{
					for (int l = -4; l <= 4; l++)
					{
						float num5 = 1f - Mathf.Sqrt(l * l + k * k) / num3;
						if (!(num5 <= 0f))
						{
							int num6 = ((num2 + k) & 0x3F) * 64 + ((num + l) & 0x3F);
							array[num6].a = Mathf.Min(1f, array[num6].a + num4 * num5 * num5);
						}
					}
				}
			}
		}
		else
		{
			for (int m = 0; m < 64; m++)
			{
				float num7 = 0.35f + 0.65f * (float)random.NextDouble();
				float num8 = (float)random.NextDouble() * 64f;
				float num9 = 10f + (float)random.NextDouble() * 30f;
				for (int n = 0; n < 64; n++)
				{
					float num10 = Mathf.Repeat((float)n + num8, 64f) / num9;
					float num11 = ((num10 < 1f) ? Mathf.Sin(num10 * (float)Math.PI) : 0f);
					array[n * 64 + m] = new Color(1f, 1f, 1f, 0.55f + 0.45f * num7 * num11);
				}
			}
		}
		hazeTexture.SetPixels(array.Native());
		hazeTexture.Apply(updateMipmaps: false, makeNoLongerReadable: true);
		float num12 = (snowy ? SnowHazeNear : HazeNear);
		hazeFar = (snowy ? 150f : 320f);
		List<Vector3> list = new List<Vector3>();
		List<Color> list2 = new List<Color>();
		List<Vector2> list3 = new List<Vector2>();
		List<int> list4 = new List<int>();
		float[] array2 = new float[4] { -45f, -6f, 70f, 170f };
		Color color = (snowy ? new Color(0.8f, 0.83f, 0.88f) : new Color(0.42f, 0.48f, 0.55f));
		object obj;
		if (!snowy)
		{
			obj = new float[2] { num12, hazeFar };
		}
		else
		{
			obj = new float[3] { 0f, 75f, 0f };
			((float[])obj)[0] = num12;
			((float[])obj)[2] = hazeFar;
		}
		float[] array3 = (float[])obj;
		foreach (float num14 in array3)
		{
			float num15 = ((!snowy) ? ((num14 == num12) ? 0.14f : 0.26f) : ((num14 == hazeFar) ? 0.3f : 0.11f));
			float[] array4 = new float[4]
			{
				0f,
				num15,
				num15 * 0.75f,
				0f
			};
			float num16 = Mathf.Round(num14 * 2f * (float)Math.PI / (snowy ? 18f : 26f));
			float num17 = ((num14 == hazeFar) ? 75f : 38f);
			int count = list.Count;
			for (int num18 = 0; num18 < array2.Length; num18++)
			{
				for (int num19 = 0; num19 <= 64; num19++)
				{
					float f = (float)num19 * 2f * (float)Math.PI / 64f;
					list.Add(new Vector3(Mathf.Cos(f) * num14, array2[num18], Mathf.Sin(f) * num14));
					list2.Add(new Color(color.r, color.g, color.b, array4[num18]));
					list3.Add(new Vector2((float)num19 * num16 / 64f, array2[num18] / num17));
					if (num18 != 0 && num19 != 0)
					{
						int num20 = count + num18 * 65 + num19;
						list4.AddRange(new int[6]
						{
							num20 - 64 - 2,
							num20 - 64 - 1,
							num20 - 1,
							num20 - 1,
							num20 - 64 - 1,
							num20
						});
					}
				}
			}
		}
		Mesh mesh = MeshData(list.ToArray(), list2.ToArray(), list4.ToArray());
		mesh.uv = list3.Native();
		mesh.bounds = new Bounds(Vector3.zero, Vector3.one * (hazeFar * 2f + 400f));
		GameObject gameObject = new GameObject(snowy ? "Snow haze to the horizon" : "Rain haze to the horizon");
		gameObject.layer = root.layer;
		hazeRings = gameObject.transform;
		hazeRings.SetParent(root.transform, worldPositionStays: false);
		gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
		MeshRenderer meshRenderer = gameObject.AddComponent<MeshRenderer>();
		meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
		meshRenderer.receiveShadows = false;
		meshRenderer.allowOcclusionWhenDynamic = false;
		hazeMaterial = new Material(material)
		{
			renderQueue = 2992,
			mainTexture = hazeTexture
		};
		hazeMaterial.SetVector("_Scroll", snowy ? new Vector4(0.004f, 0.035f, 0f, 0f) : new Vector4(0f, 17f / 38f, 0f, 0f));
		hazeMaterial.SetColor("_Tint", Color.clear);
		meshRenderer.sharedMaterial = hazeMaterial;
		meshRenderer.enabled = false;
		hazeRenderer = meshRenderer;
	}

	private void UpdateRainCurtain(float age, float intensity)
	{
		float num = age - cloudBuildSeconds;
		if ((bool)hazeMaterial)
		{
			float num2 = Mathf.SmoothStep(0f, 1f, (num + 4f) / 14f) * recession * Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(intensity));
			float num3 = hazeLight * (1f + 0.8f * (sound?.Flash ?? 0f));
			hazeMaterial.SetColor("_Tint", new Color(num3, num3, num3, num2));
			hazeWanted = num2 > 0.005f;
			hazeRenderer.enabled = hazeWanted;
		}
	}

	private void UpdateCurtainBand(float age, float ahead, float intensity)
	{
		float num = Mathf.SmoothStep(0f, 1f, (age / cloudBuildSeconds - 0.52f) * 3f) * recession;
		num *= 1f - Mathf.SmoothStep(0f, 1f, (ahead - 38f) / 36f);
		Vector3 vector = WindDirection();
		Vector3 vector2 = strikeAnchor + Vector3.up * 29f + vector * Mathf.Lerp(-280f, 125f, Mathf.Clamp01((ahead + cloudBuildSeconds) / (cloudBuildSeconds + 68f)));
		curtain.transform.SetPositionAndRotation(vector2, Quaternion.LookRotation(vector, Vector3.up));
		float magnitude = (vector2 - weatherView.transform.position).magnitude;
		num *= Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(45f, 100f, magnitude));
		curtainMaterial.SetColor("_Tint", new Color(1f, 1f, 1f, num * Mathf.Clamp01(intensity)));
		curtain.enabled = num > 0.005f;
	}

	private void UpdateGpuSnow(float age, float precipitationAge, float intensity)
	{
		float num = Mathf.Clamp01(((float)shared.Duration - age - 4f) / Mathf.Max(1f, (float)shared.clearingSeconds - 4f));
		float num2 = Mathf.SmoothStep(0f, 1f, precipitationAge / 10f);
		float num3 = stormPattern.GustAt(precipitationAge) * recession;
		Vector3 windTarget = WindDirection() * (0.3f + 1.2f * num3);
		gpuSnow.Update(weatherView, intensity * num * num2, windTarget, snowTint);
	}

	private void SampleEave(SurfaceField target, RaycastHit rooftop)
	{
		Vector3[] eaveDirections = EaveDirections;
		foreach (Vector3 vector in eaveDirections)
		{
			Vector3 b = rooftop.m_Point + vector * 1.35f;
			if (!SkyHit(b.x, b.z, target.Center.y, out var hit) || (bool)hit.rigidbody || rooftop.m_Point.y - hit.m_Point.y < 1.25f || rooftop.m_Point.y - hit.m_Point.y > 9f || hit.m_Normal.y < 0.62f)
			{
				continue;
			}
			Vector3 point = rooftop.m_Point;
			for (int j = 0; j < 4; j++)
			{
				Vector3 vector2 = Vector3.Lerp(point, b, 0.5f);
				if (SkyHit(vector2.x, vector2.z, target.Center.y, out var hit2) && hit2.collider == rooftop.collider && hit2.m_Point.y > hit.m_Point.y + 1.1f)
				{
					point = hit2.m_Point;
				}
				else
				{
					b = vector2;
				}
			}
			Vector3 vector3 = point + vector * 0.19f - Vector3.up * 0.04f;
			if (!Physics.Raycast(vector3, Vector3.down, out var hitInfo, 9f, -5, QueryTriggerInteraction.Ignore) || hitInfo.collider != hit.collider || hitInfo.m_Distance < 1.1f)
			{
				continue;
			}
			bool flag = false;
			foreach (Eave eafe in target.Eaves)
			{
				if ((eafe.Edge - vector3).sqrMagnitude < 0.85f)
				{
					flag = true;
					break;
				}
			}
			if (!flag)
			{
				target.Eaves.Add(new Eave
				{
					Edge = vector3,
					Ground = hitInfo.m_Point,
					Normal = hitInfo.m_Normal,
					FallSeconds = (hitInfo.m_Distance - 0.06f) / 10f
				});
				break;
			}
		}
	}

	private void EmitRunoff(float dt, float intensity)
	{
		List<Eave> eaves = field.Eaves;
		runoffBudget += dt * Mathf.Min(28f, (float)eaves.Count * 1.15f) * intensity;
		while (eaves.Count > 0 && runoffBudget >= 1f)
		{
			runoffBudget -= 1f;
			Eave eave = eaves[random.Next(eaves.Count)];
			if (!((eave.Edge - weatherView.transform.position).sqrMagnitude > 900f) && !weatherRegions.Crosses(eave.Edge, eave.Ground))
			{
				WeatherParticle emitParams = new WeatherParticle
				{
					position = eave.Edge,
					velocity = Vector3.down * 10f,
					startLifetime = eave.FallSeconds,
					startSize = Mathf.Lerp(0.09f, 0.14f, Unit()),
					startColor = new Color(0.77f, 0.87f, 0.96f, 0.8f)
				};
				runoff.Emit(emitParams, 1);
				runoffArrivals.Add(new Impact
				{
					point = eave.Ground,
					normal = eave.Normal,
					time = Time.time + eave.FallSeconds
				});
			}
		}
		for (int num = runoffArrivals.Count - 1; num >= 0; num--)
		{
			if (!(runoffArrivals[num].time > Time.time))
			{
				EmitSplash(runoffArrivals[num]);
				runoffArrivals.RemoveAt(num);
			}
		}
	}

	private void EmitLeaves(float dt, float gust)
	{
		leafBudget += dt * gust * 11f;
		while (leafBudget >= 1f)
		{
			leafBudget -= 1f;
			if (field.Count == 0)
			{
				break;
			}
			Vector3 vector = field.Lanes[random.Next(field.Count)];
			if (!((vector - weatherView.transform.position).sqrMagnitude > 841f) && !(Mathf.Abs(vector.y - weatherView.transform.position.y) > 2.6f))
			{
				Vector3 vector2 = vector + Vector3.up * (0.32f + Unit() * 0.43f);
				Vector3 vector3 = WindDirection();
				Vector3 vector4 = vector2 + vector3 * 4.2f;
				Vector3 vector5 = Vector3.Lerp(vector2, vector4, 0.5f);
				if (!weatherRegions.Crosses(vector2, vector4) && !Physics.Raycast(vector2, vector3, 4.2f, -5, QueryTriggerInteraction.Ignore) && SkyHit(vector4.x, vector4.z, vector2.y, out var hit) && !(hit.m_Point.y > vector4.y - 0.12f) && SkyHit(vector5.x, vector5.z, vector2.y, out var hit2) && !(hit2.m_Point.y > vector5.y - 0.12f))
				{
					leaves.Emit(new WeatherParticle
					{
						position = vector2,
						velocity = vector3 * 4.5f,
						startLifetime = 0.9333333f,
						startSize = 0.12f + Unit() * 0.12f,
						startColor = new Color(0.75f, 0.82f, 0.75f, 0.83f),
						rotation3D = new Vector3(Unit() * 180f, Unit() * 360f, Unit() * 120f),
						angularVelocity3D = new Vector3(212f, 0f, 126f)
					}, 1);
				}
			}
		}
	}

	private Mesh FindNativeSnowflakes()
	{
		GameObject gameObject = Resources.Load("network prefabs/SnowfallEffect", Il2CppType.Of<GameObject>())?.TryCast<GameObject>();
		if (!gameObject)
		{
			return null;
		}
		ParticleSystemRenderer[] componentsInChildren = gameObject.GetComponentsInChildren<ParticleSystemRenderer>(includeInactive: true);
		foreach (ParticleSystemRenderer particleSystemRenderer in componentsInChildren)
		{
			if (!(particleSystemRenderer.gameObject.name != "PS_Snowfall") && (bool)particleSystemRenderer.mesh)
			{
				base.LoggerInstance.Msg("Using ATT's built-in PS_Snowfall mesh.");
				return particleSystemRenderer.mesh;
			}
		}
		return null;
	}

	private Mesh SnowflakeMesh()
	{
		List<Vector3> list = new List<Vector3>(72);
		List<Color> list2 = new List<Color>(72);
		List<int> list3 = new List<int>(108);
		for (int i = 0; i < 2; i++)
		{
			for (int j = 0; j < 6; j++)
			{
				float num = (float)j * (float)Math.PI / 3f;
				Quaternion quaternion = Quaternion.Euler((float)i * 90f, 0f, num * 57.29578f);
				int count = list.Count;
				list.Add(quaternion * new Vector3(-0.1f, 0f, 0f));
				list.Add(quaternion * new Vector3(0.1f, 0f, 0f));
				list.Add(quaternion * new Vector3(0.13f, 0.24f, 0f));
				list.Add(quaternion * new Vector3(0f, 0.5f, 0f));
				list.Add(quaternion * new Vector3(-0.13f, 0.24f, 0f));
				for (int k = 0; k < 5; k++)
				{
					list2.Add(new Color(0.91f, 0.96f, 1f, (k == 3) ? 0.69f : 1f));
				}
				list3.AddRange(new int[9]
				{
					count,
					count + 1,
					count + 2,
					count,
					count + 2,
					count + 4,
					count + 4,
					count + 2,
					count + 3
				});
			}
		}
		return MeshData(list.ToArray(), list2.ToArray(), list3.ToArray());
	}

	private void UpdateSnowCover(float age, StormPattern storm)
	{
		if ((bool)snowScreenShader && snowScreenShader.isSupported)
		{
			if (snowProjection == null)
			{
				snowProjection = new SnowProjection(snowScreenShader, root.layer, SkyHit);
			}
			snowView = weatherView;
			storm.Evaluate(age, out var _, out var dose);
			snowProjection.Coverage = Mathf.SmoothStep(0f, 1f, dose / 38f);
			snowProjection.Brightness = SnowBrightness;
			snowProjection.Draw(weatherView, daylight);
		}
	}

	private void RetireSurfaceCover()
	{
		if ((bool)puddleRenderer && puddleRenderer.enabled && (bool)waterMaterial)
		{
			Vector3[] array = new Vector3[wetVertices.Length];
			int num = 0;
			foreach (Vector3[] pool in pools)
			{
				Vector3[] array2 = pool;
				for (int i = 0; i < array2.Length; i++)
				{
					_ = ref array2[i];
					array[num++] = pool[0];
				}
			}
			Retire(new SurfaceResidue
			{
				Renderer = puddleRenderer,
				Mesh = puddleMesh,
				Material = waterMaterial,
				Texture = waterTexture,
				Full = (Vector3[])wetVertices.Clone(),
				Current = wetVertices,
				Centers = array,
				Duration = 150f + (shared ? (shared.Cold / 5f) : 0f)
			});
			waterMaterial = null;
			waterTexture = null;
		}
		if (snowProjection != null && snowProjection.Coverage > 0.001f)
		{
			meltingSnow?.Destroy();
			meltingSnow = snowProjection;
			meltCoverage = snowProjection.Coverage;
			meltStarted = Time.unscaledTime;
			snowProjection = null;
		}
	}

	private void Retire(SurfaceResidue item)
	{
		meshes.Remove(item.Mesh);
		item.Renderer.transform.SetParent(null, worldPositionStays: true);
		item.Started = Time.unscaledTime;
		item.Tint = (item.Material.HasProperty("_Tint") ? (Color)item.Material.GetColor("_Tint") : Color.white);
		residue.Add(item);
	}

	private void UpdateSurfaceResidue()
	{
		if (meltingSnow != null)
		{
			meltingSnow.Coverage = meltCoverage * (1f - Mathf.SmoothStep(0f, 1f, (Time.unscaledTime - meltStarted) / 240f));
			if (meltingSnow.Coverage <= 0.001f)
			{
				meltingSnow.Destroy();
				meltingSnow = null;
			}
			else if (weatherSheltered)
			{
				meltingSnow.Hide();
			}
			else
			{
				meltingSnow.Draw(((bool)snowView && snowView.isActiveAndEnabled) ? snowView : FindView(), daylight);
			}
		}
		for (int num = residue.Count - 1; num >= 0; num--)
		{
			if (!residue[num].Update(Time.unscaledTime, weatherSheltered, shared ? Mathf.Clamp01(shared.Cold / 110f) : 0f))
			{
				residue[num].Destroy();
				residue.RemoveAt(num);
			}
		}
	}

	private void ClearSurfaceResidue()
	{
		wetWorld?.Dispose();
		foreach (SurfaceResidue item in residue)
		{
			item.Destroy();
		}
		residue.Clear();
		meltingSnow?.Destroy();
		meltingSnow = null;
	}

	private void UpdateWetWorld()
	{
		if (wetWorld == null)
		{
			return;
		}
		wetWorld.Darken = wetSurfaces != null && wetSurfaces.Value;
		if (Time.unscaledTime >= nextWetView || !wetView || !wetView.isActiveAndEnabled)
		{
			wetView = (((bool)weatherView && weatherView.isActiveAndEnabled) ? weatherView : FindView());
			nextWetView = Time.unscaledTime + 2f;
		}
		bool flag = (bool)root && snow && (bool)shared && shared.active;
		wetWorld.Update(wetView, wetRain, flag, weatherSheltered, !flag);
		wetRain = 0f;
	}

	private void ResetRainExtras()
	{
		if ((bool)curtainMaterial)
		{
			UnityEngine.Object.Destroy(curtainMaterial);
		}
		if ((bool)hazeMaterial)
		{
			UnityEngine.Object.Destroy(hazeMaterial);
		}
		if ((bool)hazeTexture)
		{
			UnityEngine.Object.Destroy(hazeTexture);
		}
		hazeMaterial = null;
		hazeTexture = null;
		hazeRings = null;
		hazeRenderer = null;
		hazeWanted = false;
		snowProjection?.Destroy();
		snowProjection = null;
		curtain = null;
		curtainMaterial = null;
		runoffArrivals.Clear();
		runoffBudget = (leafBudget = 0f);
	}

	private static bool RainReturned(Vector3 old, Vector3 next, Vector3 head, bool snow)
	{
		if (snow || Math.Abs(next.y - old.y) > 1.5f || Math.Abs(head.y - old.y) > 1.5f)
		{
			return false;
		}
		float num = next.x - old.x;
		float num2 = next.z - old.z;
		float num3 = head.x - old.x;
		float num4 = head.z - old.z;
		float num5 = num * num + num2 * num2;
		if (num5 > RainMove && num5 <= 361f)
		{
			return num3 * num3 + num4 * num4 <= 144f;
		}
		return false;
	}

	private static bool RainTravel(Vector3 a, Vector3 b)
	{
		float num = a.x - b.x;
		float num2 = a.z - b.z;
		float num3 = a.y - b.y;
		if (!(num * num + num2 * num2 > 6400f) && !(num3 > 24f))
		{
			return num3 < -24f;
		}
		return true;
	}

	private static void RainReset(SurfaceField f, Vector3 center)
	{
		f.Center = center;
		f.Cursor = 0;
		f.Count = 0;
		Array.Clear(f.WindPaths, 0, f.WindPaths.Length);
		Array.Clear(f.Lanes, 0, f.Lanes.Length);
		Array.Clear(f.Normals, 0, f.Normals.Length);
		f.Pools.Clear();
		f.Vertices.Clear();
		f.Colors.Clear();
		f.Triangles.Clear();
		f.Eaves.Clear();
	}

	private static void RainRefresh(TownRainTest instance)
	{
		Vector3 position = instance.weatherView.transform.position;
		if (!instance.ready)
		{
			if (RainTravel(instance.field.Center, position))
			{
				RainReset(instance.field, position);
			}
			instance.Sample();
		}
		if (instance.ready && instance.pendingField == null)
		{
			Vector3 center = instance.field.Center;
			if (HorizontalDistanceSquared(position, center) > (instance.snow ? 576f : RainMove) || RainTravel(center, position))
			{
				SurfaceField surfaceField = instance.rainSpare;
				if (instance.rainMisses > 0 && surfaceField != null)
				{
					if (HorizontalDistanceSquared(position, surfaceField.Center) > 16f || Math.Abs(position.y - surfaceField.Center.y) > 4f)
					{
						instance.rainMisses = (instance.rainWait = 0);
					}
					else if (instance.rainWait > 0)
					{
						instance.rainWait--;
						return;
					}
				}
				instance.rainSpare = null;
				if (surfaceField == null)
				{
					surfaceField = new SurfaceField(position);
				}
				else
				{
					RainReset(surfaceField, position);
				}
				instance.pendingField = surfaceField;
			}
			else if (instance.rainMisses > 0)
			{
				instance.rainMisses = (instance.rainWait = 0);
			}
		}
		SurfaceField surfaceField2 = instance.pendingField;
		if (surfaceField2 == null)
		{
			return;
		}
		if (RainTravel(surfaceField2.Center, position))
		{
			RainReset(surfaceField2, position);
			instance.rainMisses = (instance.rainWait = 0);
		}
		else if (RainReturned(instance.field.Center, surfaceField2.Center, position, instance.snow))
		{
			instance.rainSpare = surfaceField2;
			instance.pendingField = null;
			instance.rainMisses = (instance.rainWait = 0);
			return;
		}
		instance.SampleField(surfaceField2, RaysPerFrame);
		if (surfaceField2.Cursor != surfaceField2.Lanes.Length)
		{
			return;
		}
		instance.pendingField = null;
		if (surfaceField2.Count <= 0)
		{
			instance.rainSpare = surfaceField2;
			if (instance.rainMisses < 2)
			{
				instance.rainMisses++;
			}
			if (instance.rainMisses >= 2)
			{
				instance.rainWait = 64;
			}
		}
		else
		{
			instance.rainMisses = (instance.rainWait = 0);
			instance.rainSpare = instance.field;
			instance.field = surfaceField2;
			instance.FinishField();
		}
	}

	private static bool RainRefreshPuddles(TownRainTest instance)
	{
		SurfaceField surfaceField = instance.field;
		Mesh mesh = instance.puddleMesh;
		MeshRenderer meshRenderer = instance.puddleRenderer;
		Material material = instance.waterMaterial;
		Shader shader = instance.weatherShader;
		if (!mesh || !meshRenderer || !material || !shader || !shader.isSupported || !instance.waterTexture || surfaceField.Vertices.Count == 0 || material.shader != shader || material.mainTexture != instance.waterTexture || meshRenderer.sharedMaterial != material || !instance.root || meshRenderer.transform.parent != instance.root.transform)
		{
			instance.DropPuddleSurface();
			return false;
		}
		MeshFilter component = meshRenderer.GetComponent<MeshFilter>();
		if (!component || component.sharedMesh != mesh)
		{
			instance.DropPuddleSurface();
			return false;
		}
		meshRenderer.enabled = false;
		int count = surfaceField.Vertices.Count;
		if (instance.wetVertices == null || instance.wetVertices.Length != count)
		{
			instance.wetVertices = new Vector3[count];
		}
		surfaceField.Vertices.CopyTo(instance.wetVertices);
		mesh.Clear(keepVertexLayout: false);
		mesh.vertices = surfaceField.Vertices.Native();
		mesh.triangles = surfaceField.Triangles.Native();
		mesh.RecalculateBounds();
		if (instance.rainUv == null || instance.rainUv.Length != count)
		{
			instance.rainUv = new Vector2[count];
			instance.rainTint = new Color[count];
			for (int i = 0; i < count; i++)
			{
				int num = i % 11;
				float f = (float)(num - 1) * (float)Math.PI / 5f;
				instance.rainUv[i] = new Vector2(0.5f, 0.5f) + ((num == 0) ? Vector2.zero : (new Vector2(Mathf.Cos(f), Mathf.Sin(f)) * 0.5f));
				instance.rainTint[i] = Color.white;
			}
		}
		mesh.uv = instance.rainUv.Native();
		mesh.colors = instance.rainTint.Native();
		instance.nextGrowth = 0f;
		return true;
	}

	private static int[] RainIds()
	{
		return new int[8]
		{
			Shader.PropertyToID("_ColorTop"),
			Shader.PropertyToID("_ColorMid"),
			Shader.PropertyToID("_ColorBot"),
			Shader.PropertyToID("_CloudColor"),
			Shader.PropertyToID("_SunColor"),
			Shader.PropertyToID("_CloudsIntensity"),
			Shader.PropertyToID("_CloudsInterference"),
			Shader.PropertyToID("_DaySkyMap")
		};
	}

	private static void RainLoadBanks(TownRainTest t)
	{
		if ((bool)t.rainBanks && (bool)t.rainBlendShader)
		{
			return;
		}
		AssetBundle assetBundle = LoadBundle("TownRain.NativeClouds126");
		if (!assetBundle)
		{
			throw new InvalidDataException("Cloud asset could not load");
		}
		try
		{
			t.rainBanks = assetBundle.LoadAsset("assets/stormbanks126.cubemap", Il2CppType.Of<Cubemap>())?.TryCast<Cubemap>();
			if ((bool)t.rainBanks)
			{
				t.rainBanks.hideFlags = HideFlags.DontUnloadUnusedAsset;
			}
			t.rainBlendShader = LoadShader(assetBundle, "assets/nativestormblend.shader");
		}
		finally
		{
			assetBundle.Unload(unloadAllLoadedObjects: false);
		}
		if (!t.rainBanks || !t.rainBlendShader)
		{
			throw new InvalidDataException("Cloud resources unavailable");
		}
	}

	private static void RainWarm(TownRainTest t)
	{
		try
		{
			RainLoadBanks(t);
		}
		catch (Exception ex)
		{
			MelonLogger.Warning("TOWNRAIN_WORLD_SKY preload failed " + ex.Message);
		}
	}

	private static void RainDropBuffers(TownRainTest t)
	{
		if ((bool)t.rainBlend)
		{
			UnityEngine.Object.Destroy(t.rainBlend);
		}
		if ((bool)t.rainTarget)
		{
			t.rainTarget.Release();
			UnityEngine.Object.Destroy(t.rainTarget);
		}
		if ((bool)t.rainFace)
		{
			t.rainFace.Release();
			UnityEngine.Object.Destroy(t.rainFace);
		}
		t.rainTarget = null;
		t.rainFace = null;
		t.rainBlend = null;
		t.rainStep = -1;
	}

	private static void RainDispose(TownRainTest t)
	{
		RainDetach(t);
		if ((bool)t.rainBanks)
		{
			UnityEngine.Object.Destroy(t.rainBanks);
		}
		if ((bool)t.rainBlendShader)
		{
			UnityEngine.Object.Destroy(t.rainBlendShader);
		}
		t.rainBanks = null;
		t.rainBlendShader = null;
	}

	private static bool RainGpu(TownRainTest t)
	{
		if (!t.rainBlendShader.isSupported || SystemInfo.copyTextureSupport == CopyTextureSupport.None)
		{
			return false;
		}
		t.rainBlend = new Material(t.rainBlendShader);
		t.rainBlend.hideFlags = HideFlags.HideAndDontSave;
		t.rainBlend.SetTexture("_ClearDay", t.rainSource);
		t.rainBlend.SetTexture("_RainBanks", t.rainBanks);
		int width = t.rainBanks.width;
		t.rainTarget = new RenderTexture(width, width, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
		t.rainTarget.dimension = TextureDimension.Cube;
		t.rainTarget.hideFlags = HideFlags.HideAndDontSave;
		t.rainTarget.name = "TownRain storm sky";
		t.rainTarget.useMipMap = true;
		t.rainTarget.autoGenerateMips = false;
		t.rainTarget.filterMode = FilterMode.Trilinear;
		t.rainTarget.wrapMode = TextureWrapMode.Clamp;
		t.rainFace = new RenderTexture(width, width, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
		t.rainFace.hideFlags = HideFlags.HideAndDontSave;
		if (t.rainTarget.Create())
		{
			return t.rainFace.Create();
		}
		return false;
	}

	private static void RainBake(TownRainTest t, int step)
	{
		RenderTexture active = RenderTexture.active;
		try
		{
			t.rainBlend.SetFloat("_Amount", (float)step / 48f);
			for (int i = 0; i < 6; i++)
			{
				t.rainBlend.SetFloat("_Face", i);
				Graphics.Blit(Texture2D.blackTexture, t.rainFace, t.rainBlend, 0);
				Graphics.CopyTexture(t.rainFace, 0, 0, t.rainTarget, i, 0);
			}
			t.rainTarget.GenerateMips();
		}
		finally
		{
			RenderTexture.active = active;
		}
	}

	private static void RainBindMap(TownRainTest t, Material sky, int step)
	{
		if (t.rainStep == step && (t.rainDirect || ((bool)t.rainTarget && t.rainTarget.IsCreated())))
		{
			return;
		}
		if (!t.rainDirect)
		{
			try
			{
				if (!t.rainTarget || !t.rainTarget.IsCreated() || !t.rainFace || !t.rainFace.IsCreated())
				{
					RainDropBuffers(t);
					if (!RainGpu(t))
					{
						throw new InvalidOperationException("Cube blending unavailable");
					}
				}
				RainBake(t, step);
			}
			catch (Exception ex)
			{
				t.rainDirect = true;
				MelonLogger.Warning("TOWNRAIN_WORLD_SKY direct cloud mask fallback " + ex.Message);
			}
		}
		Texture texture = ((!t.rainDirect) ? t.rainTarget : ((step >= 12) ? t.rainBanks : t.rainSource));
		if (!QuestCollections.Same(t.rainWritten, texture))
		{
			sky.SetTexture(t.rainIds[7], texture);
			t.rainWritten = texture;
		}
		if (sky.GetTexture(t.rainIds[7]) != texture)
		{
			throw new InvalidOperationException("Day sky map binding failed");
		}
		t.rainStep = step;
	}

	private static Color RainStormColor(Color c, int slot, float amount, float day, float flash)
	{
		float num = Mathf.Clamp01(day);
		float num2 = Mathf.Clamp01(flash);
		Color b = slot switch
		{
			0 => new Color(0.009f + 0.097f * num, 0.014f + 0.123f * num, 0.026f + 0.148f * num, c.a), 
			1 => new Color(0.013f + 0.177f * num, 0.02f + 0.211f * num, 0.036f + 0.242f * num, c.a), 
			2 => new Color(0.018f + 0.275f * num, 0.027f + 0.302f * num, 0.046f + 0.322f * num, c.a), 
			3 => new Color(0.158f + 0.492f * num, 0.182f + 0.519f * num, 0.227f + 0.524f * num, c.a), 
			_ => new Color(0.05f + 0.37f * num, 0.05f + 0.37f * num, 0.06f + 0.39f * num, c.a), 
		};
		if (slot != 4)
		{
			b.r += num2 * 0.13f;
			b.g += num2 * 0.15f;
			b.b += num2 * 0.18f;
		}
		return Color.Lerp(c, b, amount * ((slot == 2) ? 0.85f : 0.985f));
	}

	private static void RainGrade(TownRainTest t, Material sky, float amount, float day, float flash)
	{
		int[] array = t.rainIds;
		Color[] array2 = t.rainBefore;
		Color[] array3 = t.rainAfter;
		for (int i = 0; i < 7; i++)
		{
			int nameID = array[i];
			if (!sky.HasProperty(nameID))
			{
				continue;
			}
			bool flag = (t.rainOwn & (1 << i)) == 0;
			if (i < 5)
			{
				Color color = sky.GetColor(nameID);
				if (flag || color != array3[i])
				{
					array2[i] = color;
				}
				Color color2 = RainStormColor(array2[i], i, amount, day, flash);
				if (color2 != color)
				{
					sky.SetColor(nameID, color2);
				}
				array3[i] = color2;
			}
			else
			{
				float num = sky.GetFloat(nameID);
				if (flag || num != array3[i].r)
				{
					array2[i].r = num;
				}
				float num2 = Mathf.Lerp(array2[i].r, (i == 5) ? 1f : 0.16f, amount);
				if (num != num2)
				{
					sky.SetFloat(nameID, num2);
				}
				array3[i].r = num2;
			}
			t.rainOwn |= 1 << i;
		}
	}

	private static void RainDetach(TownRainTest t)
	{
		RainReleaseLighting(t);
		Material material = t.rainBoundSky;
		if ((bool)material)
		{
			int[] array = t.rainIds;
			if ((bool)t.rainWritten && material.HasProperty(array[7]) && material.GetTexture(array[7]) == t.rainWritten)
			{
				material.SetTexture(array[7], t.rainSource);
			}
			for (int i = 0; i < 7; i++)
			{
				if ((t.rainOwn & (1 << i)) == 0 || !material.HasProperty(array[i]))
				{
					continue;
				}
				if (i < 5)
				{
					if ((Color)material.GetColor(array[i]) == t.rainAfter[i])
					{
						material.SetColor(array[i], t.rainBefore[i]);
					}
				}
				else if (material.GetFloat(array[i]) == t.rainAfter[i].r)
				{
					material.SetFloat(array[i], t.rainBefore[i].r);
				}
			}
		}
		t.rainBoundSky = null;
		t.rainSource = null;
		t.rainWritten = null;
		t.rainOwn = 0;
		t.rainDirect = false;
		t.rainSkyNoted = false;
		t.rainReadyNoted = false;
		t.rainFrame = -1;
		RainDropBuffers(t);
	}

	private static void RainCoverage(float[] area)
	{
		if (area[96] == 1f)
		{
			return;
		}
		Array.Clear(area, 0, area.Length);
		for (int i = 0; i < 20; i++)
		{
			float num = Mathf.Lerp(-0.09f, (float)Math.PI / 2f, (float)i / 20f);
			if (num < 0f)
			{
				continue;
			}
			float num2 = Mathf.Cos(num);
			float num3 = 2.3f / (0.4f + Mathf.Max(0f, Mathf.Sin(num)));
			for (int j = 0; j < 80; j++)
			{
				float f = (float)(j * 2) * (float)Math.PI / 80f;
				float num4 = Mathf.Cos(f) * num2;
				float num5 = num4 * num3 + 38f;
				float num6 = Mathf.Sin(f) * num2 * num3 + 71f;
				float num7 = 0.7f * Mathf.PerlinNoise(num5, num6) + 0.3f * Mathf.PerlinNoise(num5 * 2.7f, num6 * 2.7f);
				float num8 = Mathf.Clamp(0.5f + 0.24f * num4 + (num7 - 0.5f) * 0.94f, 0.06f, 0.89f);
				for (int k = 0; k <= 96; k++)
				{
					area[k] += num2 * Mathf.SmoothStep(0f, 1f, ((float)k / 96f - num8) / 0.1f);
				}
			}
		}
		float num9 = area[96];
		for (int l = 0; l <= 96; l++)
		{
			area[l] /= num9;
		}
	}

	private static bool RainUseNative(TownRainTest t)
	{
		// Without the cloud pictures the rain gets the overcast dome that snow uses.
		if (t.snow || !t.rainBanks || !t.rainBlendShader)
		{
			return false;
		}
		RainCoverage(t.skyArea);
		t.cloudMaterial = new Material(t.material) { hideFlags = HideFlags.DontUnloadUnusedAsset }; // nothing in the game holds it, so the unused-asset sweep destroyed it
		t.cloudMaterial.SetFloat("_Sky", 1f);
		if (t.rainIds == null)
		{
			t.rainIds = RainIds();
			t.rainBefore = new Color[7];
			t.rainAfter = new Color[7];
		}
		t.rainFrame = -1;
		t.rainStep = -1;
		t.rainSkyActive = true;
		return true;
	}

	private static void RainCloseSky(TownRainTest t)
	{
		t.rainSkyActive = false;
		try
		{
			RainDetach(t);
		}
		catch (Exception ex)
		{
			MelonLogger.Warning("TOWNRAIN_WORLD_SKY restore error " + ex.Message);
		}
		t.rainCloudiness = 0f;
		t.rainSkyMiss = false;
		t.rainLastSky = null;
	}

	private static void RainDrive(TownRainTest t, float day)
	{
		if (!t.rainSkyActive || t.snow)
		{
			return;
		}
		try
		{
			t.rainDay = day;
			Material skybox = RenderSettings.skybox;
			if ((object)t.rainBoundSky != null && (skybox != t.rainBoundSky || !skybox || !t.root || t.weatherSheltered || !(t.rainCloudiness > 0.001f)))
			{
				RainDetach(t);
			}
			if (!skybox || !skybox.shader || !t.root || t.weatherSheltered || !(t.rainCloudiness > 0.001f))
			{
				return;
			}
			int nameID = t.rainIds[7];
			if (!t.rainBoundSky)
			{
				if (QuestCollections.Same(t.rainLastSky, skybox) && t.rainSkyMiss)
				{
					return;
				}
				t.rainLastSky = skybox;
				t.rainSkyMiss = false;
				if (skybox.shader.name != "Test/Skybox SinglePass" || !skybox.HasProperty(nameID))
				{
					t.rainSkyMiss = true;
					MelonLogger.Msg("TOWNRAIN_WORLD_SKY leaving alternate scene sky alone " + skybox.shader.name);
					return;
				}
				Texture texture = skybox.GetTexture(nameID);
				if (!texture || texture.dimension != TextureDimension.Cube)
				{
					return;
				}
				RainLoadBanks(t);
				t.rainSource = texture;
				t.rainBoundSky = skybox;
				t.rainStep = -1;
				t.rainFrame = -1;
			}
			if ((bool)t.rainWritten && skybox.GetTexture(nameID) != t.rainWritten)
			{
				RainDetach(t);
				t.rainSkyMiss = true;
				MelonLogger.Warning("TOWNRAIN_WORLD_SKY native cloud map replaced externally, released ownership.");
				return;
			}
			int num = Mathf.Clamp(Mathf.RoundToInt(t.rainCloudiness * 48f), 1, 48);
			RainBindMap(t, skybox, num);
			if (!t.rainSkyNoted && num >= 12)
			{
				t.rainSkyNoted = true;
				MelonLogger.Msg("TOWNRAIN_WORLD_SKY shared outdoor material bound. Native shader " + skybox.shader.name + " cloud map " + t.rainWritten.name);
			}
		}
		catch (Exception ex)
		{
			RainCloseSky(t);
			MelonLogger.Warning("TOWNRAIN_WORLD_SKY sky update stopped " + ex.Message);
		}
	}

	private static void RainBeforeSky(TownRainTest t, Camera camera)
	{
		if (!t.rainSkyActive || !t.rainBoundSky || !camera || camera.cameraType != CameraType.Game)
		{
			return;
		}
		try
		{
			int frameCount = Time.frameCount;
			if (t.rainFrame == frameCount)
			{
				return;
			}
			Material material = t.rainBoundSky;
			if (!(RenderSettings.skybox != material) && !(material.GetTexture(t.rainIds[7]) != t.rainWritten))
			{
				float num = ((t.sound == null) ? 0f : t.sound.Flash);
				RainGrade(t, material, t.rainCloudiness, t.rainDay, num);
				t.rainFrame = frameCount;
				if (!t.rainReadyNoted && t.rainStep == 48)
				{
					t.rainReadyNoted = true;
					MelonLogger.Msg("TOWNRAIN_WORLD_SKY overcast 48/48 verified, grade bits " + t.rainOwn + " direct " + t.rainDirect);
				}
			}
		}
		catch (Exception ex)
		{
			RainCloseSky(t);
			MelonLogger.Warning("TOWNRAIN_WORLD_SKY sky grade stopped " + ex.Message);
		}
	}

	private static Vector3 RainAnchor(Vector3 center, Vector3 viewer, bool snow)
	{
		if (snow)
		{
			return viewer;
		}
		return new Vector3((float)Math.Round(center.x / 1.5625f) * 1.5625f, center.y, (float)Math.Round(center.z / 1.5625f) * 1.5625f);
	}

	private static int RainSelect(Vector3 viewer, Vector3 old, Vector3 next, bool available, bool snow)
	{
		float num = old.x - viewer.x;
		float num2 = old.z - viewer.z;
		float num3 = num * num + num2 * num2;
		if (snow)
		{
			if (!available || !(num3 > 2025f))
			{
				return 0;
			}
			return 1;
		}
		bool flag = Math.Abs(old.y - viewer.y) > 24f;
		if (available && (num3 > 1024f || flag))
		{
			float num4 = next.x - viewer.x;
			float num5 = next.z - viewer.z;
			if (num4 * num4 + num5 * num5 <= 6400f && Math.Abs(next.y - viewer.y) <= 24f)
			{
				return 1;
			}
		}
		if (flag || !(num3 <= 6400f))
		{
			return -1;
		}
		return 0;
	}

	private static SurfaceField RainEmission(TownRainTest t)
	{
		SurfaceField surfaceField = t.field;
		SurfaceField surfaceField2 = t.pendingField;
		bool flag = surfaceField2 != null && surfaceField2.Count > 0;
		int num = RainSelect(t.weatherView.transform.position, surfaceField.Center, flag ? surfaceField2.Center : surfaceField.Center, flag, t.snow);
		if (num >= 0)
		{
			if (num != 0)
			{
				return surfaceField2;
			}
			return surfaceField;
		}
		return null;
	}

	private static float RainScaledRate(float rate, bool snow, int count, int cursor, int size)
	{
		if (snow)
		{
			return rate;
		}
		if (count <= 0 || cursor <= 0 || size <= 0)
		{
			return 0f;
		}
		return rate * Math.Min(0.82f * Math.Min(1f, (float)cursor / (float)size), (float)count / 12864f);
	}

	private static Mesh RainStreak(Mesh mesh)
	{
		Vector3[] vertices = mesh.vertices.Managed();
		Color[] colors = mesh.colors.Managed();
		Color32[] array = new Color32[vertices.Length];
		for (int i = 0; i < vertices.Length; i++)
		{
			vertices[i].x *= 0.68f;
			vertices[i].z *= 0.68f;
			Color color = Color.Lerp(colors[i], Color.white, 0.32f);
			color.a = 0.7f;
			if (vertices[i].y > 0f)
			{
				vertices[i].y = 1.95f;
				color.a = 0.13f;
			}
			array[i] = color;
		}
		mesh.vertices = vertices.Native();
		mesh.colors32 = array.Native();
		mesh.RecalculateBounds();
		return mesh;
	}

	private static float RainIntensity(float raw, bool snow)
	{
		if (snow || !(raw > 0f))
		{
			return raw;
		}
		return Math.Min(1.3f, 0.7f + 0.5f * raw);
	}

	// The forest hollow has its own light. Its mod is asked now and then how deep inside it the player is.
	private static bool RainHollow(TownRainTest t, Camera camera)
	{
		if (Time.unscaledTime >= t.rainHollowAt)
		{
			t.rainHollowAt = Time.unscaledTime + 5f;
			t.rainDepths.Clear();
			if (!t.rainHollowLooked)
			{
				t.rainHollowLooked = true;
				Type type = QuestTypes.Find("ForestRewrite.HollowAtmosphere");
				if (type != null)
				{
					t.rainHollowDepth = AccessTools.Field(type, "Depth");
					t.rainHollowFind = AccessTools.Method(typeof(TownRainTest), "FindAll").MakeGenericMethod(type);
				}
			}
			if (t.rainHollowDepth != null)
			{
				foreach (object target in (System.Collections.IEnumerable)t.rainHollowFind.Invoke(null, null))
				{
					if (t.rainHollowDepth.GetValue(target) is Func<UnityEngine.Vector3, float> func)
					{
						t.rainDepths.Add(func);
					}
				}
			}
		}
		Vector3 position = camera.transform.position;
		foreach (Func<UnityEngine.Vector3, float> depth in t.rainDepths)
		{
			if (depth(position) > 0f)
			{
				return true;
			}
		}
		return false;
	}

	private static List<T> FindAll<T>() where T : MonoBehaviour
	{
		List<T> list = new List<T>();
		foreach (T item in UnityEngine.Object.FindObjectsOfType<T>())
		{
			list.Add(item);
		}
		return list;
	}

	private static Color RainRGB(Color c, float factor)
	{
		return new Color(c.r * factor, c.g * factor, c.b * factor, c.a);
	}

	private static void RainShadeSun(TownRainTest t, Material sky, float amount)
	{
		Vector4 vector = sky.GetVector("_SunVector");
		if (vector.y > 0.15f && vector.w > 0f && sky.HasProperty("_SunColor"))
		{
			float num = Mathf.Clamp01(amount) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.15f, 0.65f, vector.y));
			if (num > 0.0001f)
			{
				t.rainDiscBefore = sky.GetColor("_SunColor");
				t.rainDiscAfter = RainRGB(t.rainDiscBefore, 1f - 0.82f * num * num);
				t.rainHaloBefore = vector;
				vector.w *= 1f - 0.82f * num;
				t.rainHaloAfter = vector;
				t.rainGlareSky = sky;
				sky.SetColor("_SunColor", t.rainDiscAfter);
				sky.SetVector("_SunVector", vector);
			}
		}
	}

	private static void RainRestoreLighting(TownRainTest t)
	{
		if ((object)t.rainCamera == null)
		{
			return;
		}
		try
		{
			if ((bool)t.rainSun && t.rainSun.intensity == t.rainSunAfter)
			{
				t.rainSun.intensity = t.rainSunBefore;
			}
			if (t.rainAmbient && RenderSettings.ambientMode == AmbientMode.Flat && ((Color)RenderSettings.ambientLight).Equals(t.rainAmbientAfter))
			{
				RenderSettings.ambientLight = t.rainAmbientBefore;
			}
			if (t.rainGlobal && ((Color)Shader.GetGlobalColor("_ATTLocationAmbient")).Equals(t.rainGlobalAfter))
			{
				Shader.SetGlobalColor("_ATTLocationAmbient", t.rainGlobalBefore);
			}
			Material material = t.rainGlareSky;
			if ((bool)material)
			{
				if (((Color)material.GetColor("_SunColor")).Equals(t.rainDiscAfter))
				{
					material.SetColor("_SunColor", t.rainDiscBefore);
				}
				Vector4 vector = material.GetVector("_SunVector");
				if (vector.w == t.rainHaloAfter.w)
				{
					vector.w = t.rainHaloBefore.w;
					material.SetVector("_SunVector", vector);
				}
			}
		}
		catch (Exception ex)
		{
			t.rainLightingFault = true;
			MelonLogger.Warning("TOWNRAIN_DOWNPOUR restore stopped " + ex.Message);
		}
		finally
		{
			t.rainGlareSky = null;
			t.rainAmbient = false;
			t.rainGlobal = false;
			t.rainSun = null;
			t.rainCamera = null;
		}
	}

	private static void RainEndLighting(TownRainTest t, Camera camera)
	{
		if (QuestCollections.Same(t.rainCamera, camera))
		{
			RainRestoreLighting(t);
		}
	}

	private static void RainReleaseLighting(TownRainTest t)
	{
		RainRestoreLighting(t);
		t.rainDepths.Clear();
		t.rainHollowAt = 0f;
		t.rainCandidate = null;
		t.rainLightingNoted = false;
		t.rainLightingFault = false;
	}

	private static void RainApplyLighting(TownRainTest t, Camera camera)
	{
		if (!t.rainSkyActive || t.snow || t.weatherSheltered || t.rainLightingFault || (object)t.rainCamera != null || !camera || camera.cameraType != CameraType.Game)
		{
			return;
		}
		try
		{
			Material material = t.rainBoundSky;
			Light light = t.daylight;
			if (!material || RenderSettings.skybox != material || !light || !light.isActiveAndEnabled || light.type != LightType.Directional || !(light.intensity > 0.01f))
			{
				return;
			}
			if (!QuestCollections.Same(light, t.rainCandidate))
			{
				t.rainCandidate = light;
				t.rainIsSun = string.Equals(light.name, "Sunlight", StringComparison.OrdinalIgnoreCase);
			}
			float num = Mathf.Clamp01(t.rainCloudiness) * Mathf.Clamp01(t.rainDay);
			if (!t.rainIsSun || !(num > 0.001f) || material.IsKeywordEnabled("_DISABLED") || (material.HasProperty("_Fade") && material.GetFloat("_Fade") >= 0.99f) || RainHollow(t, camera))
			{
				return;
			}
			t.rainCamera = camera;
			t.rainSun = light;
			t.rainSunBefore = light.intensity;
			t.rainSunAfter = t.rainSunBefore * (1f - 0.29f * num);
			light.intensity = t.rainSunAfter;
			if (RenderSettings.ambientMode == AmbientMode.Flat)
			{
				t.rainAmbientBefore = RenderSettings.ambientLight;
				t.rainAmbientAfter = RainRGB(t.rainAmbientBefore, 1f - 0.12f * num);
				t.rainAmbient = true;
				RenderSettings.ambientLight = t.rainAmbientAfter;
				if (Shader.GetGlobalFloat("_ATTLocationAmbientActive") > 0f)
				{
					t.rainGlobalBefore = Shader.GetGlobalColor("_ATTLocationAmbient");
					t.rainGlobalAfter = RainRGB(t.rainGlobalBefore, 1f - 0.24f * num);
					t.rainGlobal = true;
					Shader.SetGlobalColor("_ATTLocationAmbient", t.rainGlobalAfter);
				}
			}
			RainShadeSun(t, material, num);
			if (!t.rainLightingNoted && num > 0.05f)
			{
				t.rainLightingNoted = true;
				MelonLogger.Msg("TOWNRAIN_DOWNPOUR outdoor sun active. Full storm sun x0.71, flat ambient x0.88, location x0.76, daytime sun glare reduced. Flat=" + t.rainAmbient + " location=" + t.rainGlobal);
			}
		}
		catch (Exception ex)
		{
			RainRestoreLighting(t);
			t.rainLightingFault = true;
			MelonLogger.Warning("TOWNRAIN_DOWNPOUR keeping native lighting " + ex.Message);
		}
	}

	private static bool RainCell(Vector3 center, int index, out uint hash, out float x, out float z)
	{
		hash = 0u;
		x = 0f;
		z = 0f;
		if ((uint)index >= 16128u)
		{
			return false;
		}
		int num = (int)Math.Round(center.x / 1.5625f);
		int num2 = (int)Math.Round(center.z / 1.5625f);
		bool num3 = index >= 9216;
		int num4 = (num3 ? 48 : 96);
		int num5 = (num3 ? ((index - 9216) / 3) : index);
		int num6 = (num >> 1) + num5 % num4 - num4 / 2;
		int num7 = (num2 >> 1) + num5 / num4 - num4 / 2;
		int num8 = (int)(CellHash(num6, num7, 7901u) & 3);
		if (num3)
		{
			num8 = (num8 + 1 + (index - 9216) % 3) & 3;
		}
		int num9 = 2 * num6 + (num8 & 1);
		int num10 = 2 * num7 + (num8 >> 1);
		hash = CellHash(num9, num10, 37u);
		x = ((float)num9 + (float)(hash & 0x3FF) / 1024f) * 1.5625f;
		z = ((float)num10 + (float)((hash >> 10) & 0x3FF) / 1024f) * 1.5625f;
		float num11 = x - (float)num * 1.5625f;
		float num12 = z - (float)num2 * 1.5625f;
		float num13 = num11 * num11 + num12 * num12;
		if (!num3)
		{
			return num13 < (RainReach + 8f) * (RainReach + 8f);
		}
		if (num13 >= 5184f)
		{
			return false;
		}
		if (num13 <= 2116f)
		{
			return true;
		}
		float num14 = ((float)Math.Sqrt(num13) - 46f) / 26f;
		return (float)(CellHash(num9, num10, 1873u) & 0xFFFF) / 65536f >= num14 * num14 * (3f - 2f * num14);
	}

	private static float RainHeight(Vector3 head, Vector3 surface, bool snow)
	{
		if (snow)
		{
			return 18f;
		}
		float num = head.x - surface.x;
		float num2 = head.z - surface.z;
		float num3 = head.y - surface.y;
		if (num * num + num2 * num2 > 24964f || num3 > 84f || num3 < -60f)
		{
			return -1f;
		}
		return Math.Max(24f, 18f + num3);
	}

	private static float RainSpeed(float original, float height)
	{
		if (height != 18f)
		{
			return height * (17f / 18f);
		}
		return original;
	}

	private static float RainStart(float height)
	{
		if (height != 18f)
		{
			return height + 0.125f;
		}
		return 18.15f;
	}

	private static float RainWindRise(float original, bool snow)
	{
		if (!snow)
		{
			return 24f;
		}
		return original;
	}

	private static float RainWindTip(float original, bool snow)
	{
		if (!snow)
		{
			return 0.125f;
		}
		return original;
	}

	private static Mesh RainImpactMesh(Mesh mesh)
	{
		Vector3[] vertices = mesh.vertices.Managed();
		for (int i = 0; i < vertices.Length; i++)
		{
			vertices[i].x *= 1.22f;
			vertices[i].z *= 1.22f;
			vertices[i].y *= 1.55f;
		}
		mesh.vertices = vertices.Native();
		mesh.colors32 = mesh.colors32;
		mesh.RecalculateBounds();
		return mesh;
	}

	private static Mesh RainRingMesh(Mesh mesh)
	{
		mesh.colors32 = mesh.colors32;
		return mesh;
	}

	private static float RainCrownSize(float size, TownRainTest t, Vector3 point)
	{
		if (!t.weatherView)
		{
			return size;
		}
		Vector3 position = t.weatherView.transform.position;
		float num = position.x - point.x;
		float num2 = position.y - point.y;
		float num3 = position.z - point.z;
		float num4 = num * num + num2 * num2 + num3 * num3;
		if (num4 <= 144f)
		{
			return size;
		}
		return size * Math.Min(2.1f, 1f + ((float)Math.Sqrt(num4) - 12f) * 0.022f);
	}
}
