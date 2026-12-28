using System;
using Il2CppInterop.Runtime;
using UnityEngine;

/// <summary>One particle to emit. The Quest game lost the property methods of EmitParams but still has its fields.</summary>
internal struct WeatherParticle
{
	internal Vector3 position;

	internal Vector3 velocity;

	internal Vector3 rotation3D;

	internal Vector3 angularVelocity3D;

	internal float startLifetime;

	internal float startSize;

	internal Color startColor;

	private const uint Turned = 2u;

	public static implicit operator ParticleSystem.EmitParams(WeatherParticle particle)
	{
		ParticleSystem.EmitParams native = default(ParticleSystem.EmitParams);
		bool turned = particle.rotation3D != Vector3.zero || particle.angularVelocity3D != Vector3.zero;
		native.m_Particle.m_Position = particle.position;
		native.m_PositionSet = true;
		native.m_Particle.m_Velocity = particle.velocity;
		native.m_VelocitySet = true;
		native.m_Particle.m_StartLifetime = particle.startLifetime;
		native.m_Particle.m_Lifetime = particle.startLifetime;
		native.m_StartLifetimeSet = true;
		native.m_Particle.m_StartSize = new Vector3(particle.startSize, particle.startSize, particle.startSize);
		native.m_StartSizeSet = true;
		native.m_Particle.m_StartColor = (Color32)particle.startColor;
		native.m_StartColorSet = true;
		native.m_Particle.m_Rotation = particle.rotation3D * ((float)Math.PI / 180f);
		native.m_RotationSet = true;
		native.m_Particle.m_AngularVelocity = particle.angularVelocity3D * ((float)Math.PI / 180f);
		native.m_AngularVelocitySet = true;
		native.m_Particle.m_Flags = turned ? Turned : 0u;
		return native;
	}
}

/// <summary>Particle settings the game's wrappers lost. The engine's own calls are used where it kept them, else the effect goes without.</summary>
internal static unsafe class ParticleModules
{
	internal static void Plain(ParticleSystem system, int cap, float gravity)
	{
		system.loop = true;
		system.simulationSpace = ParticleSystemSimulationSpace.World;
		system.maxParticles = cap;
		system.gravityModifier = gravity;
		system.emission.enabled = false;
		ParticleSystem.ShapeModule shape = system.shape;
		Switch("ShapeModule", shape.Pointer, on: false);
	}

	/// <summary>Grows each particle from a small part of its size to all of it, and fades it out.</summary>
	internal static void GrowAndFade(ParticleSystem system, float from)
	{
		ParticleSystem.SizeOverLifetimeModule size = system.sizeOverLifetime;
		IntPtr setSize = IL2CPP.il2cpp_resolve_icall("UnityEngine.ParticleSystem/SizeOverLifetimeModule::set_size_Injected");
		if (setSize != IntPtr.Zero && Switch("SizeOverLifetimeModule", size.Pointer, on: true))
		{
			ParticleSystem.MinMaxCurve curve = new ParticleSystem.MinMaxCurve(1f);
			curve.m_Mode = ParticleSystemCurveMode.Curve;
			curve.m_CurveMultiplier = 1f;
			curve.m_CurveMax = AnimationCurve.Linear(0f, from, 1f, 1f);
			((delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)setSize)(IL2CPP.il2cpp_object_unbox(size.Pointer), IL2CPP.il2cpp_object_unbox(curve.Pointer));
		}
		ParticleSystem.ColorOverLifetimeModule colour = system.colorOverLifetime;
		if (Switch("ColorOverLifetimeModule", colour.Pointer, on: true))
		{
			Gradient gradient = new Gradient();
			gradient.SetKeys(new GradientColorKey[2]
			{
				new GradientColorKey(Color.white, 0f),
				new GradientColorKey(Color.white, 1f)
			}, new GradientAlphaKey[2]
			{
				new GradientAlphaKey(1f, 0f),
				new GradientAlphaKey(0f, 1f)
			});
			colour.color = gradient;
		}
	}

	private static bool Switch(string module, IntPtr boxed, bool on)
	{
		IntPtr call = IL2CPP.il2cpp_resolve_icall("UnityEngine.ParticleSystem/" + module + "::set_enabled_Injected");
		if (call == IntPtr.Zero)
		{
			return false;
		}
		((delegate* unmanaged[Cdecl]<IntPtr, byte, void>)call)(IL2CPP.il2cpp_object_unbox(boxed), (byte)(on ? 1u : 0u));
		return true;
	}
}
