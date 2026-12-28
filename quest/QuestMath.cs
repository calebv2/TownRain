// On Quest every UnityEngine.Vector3/Quaternion/Mathf operator is a call through the IL2CPP runtime that also boxes its result.
// These plain C# copies have the same names, layout and results, so mod code keeps its maths in managed code.
// They convert to and from the Unity types by themselves. Use the Unity type for hook parameters, typeof() lookups and ref/out game calls.
global using Vector2 = QuestMath.Vector2;
global using Vector3 = QuestMath.Vector3;
global using Quaternion = QuestMath.Quaternion;
global using Mathf = QuestMath.Mathf;
global using Color = QuestMath.Color;
global using Color32 = QuestMath.Color32;
global using static QuestMath.NativeArrays;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using U2 = UnityEngine.Vector2;
using U3 = UnityEngine.Vector3;
using UQ = UnityEngine.Quaternion;
using UC = UnityEngine.Color;
using UC32 = UnityEngine.Color32;

namespace QuestMath;

public static class Mathf
{
	public const float PI = (float)Math.PI;
	public const float Infinity = float.PositiveInfinity;
	public const float NegativeInfinity = float.NegativeInfinity;
	public const float Deg2Rad = (float)Math.PI / 180f;
	public const float Rad2Deg = 57.29578f;
	public const float Epsilon = 1.401298E-45f;

	public static float Sin(float f) => MathF.Sin(f);
	public static float Cos(float f) => MathF.Cos(f);
	public static float Tan(float f) => MathF.Tan(f);
	public static float Asin(float f) => MathF.Asin(f);
	public static float Acos(float f) => MathF.Acos(f);
	public static float Atan(float f) => MathF.Atan(f);
	public static float Atan2(float y, float x) => MathF.Atan2(y, x);
	public static float Sqrt(float f) => MathF.Sqrt(f);
	public static float Pow(float f, float p) => MathF.Pow(f, p);
	public static float Exp(float f) => MathF.Exp(f);
	public static float Log(float f) => MathF.Log(f);
	public static float Log(float f, float p) => MathF.Log(f, p);
	public static float Log10(float f) => MathF.Log10(f);
	public static float Abs(float f) => MathF.Abs(f);
	public static int Abs(int f) => Math.Abs(f);
	public static float Ceil(float f) => MathF.Ceiling(f);
	public static float Floor(float f) => MathF.Floor(f);
	public static float Round(float f) => MathF.Round(f);
	public static int CeilToInt(float f) => (int)MathF.Ceiling(f);
	public static int FloorToInt(float f) => (int)MathF.Floor(f);
	public static int RoundToInt(float f) => (int)MathF.Round(f);
	public static float Sign(float f) => (f >= 0f) ? 1f : (-1f);
	public static float Min(float a, float b) => (a < b) ? a : b;
	public static int Min(int a, int b) => (a < b) ? a : b;
	public static float Max(float a, float b) => (a > b) ? a : b;
	public static int Max(int a, int b) => (a > b) ? a : b;

	public static int Min(int a, int b, int c) => Min(Min(a, b), c);
	public static int Max(int a, int b, int c) => Max(Max(a, b), c);

	public static float Min(params float[] values)
	{
		float result = (values.Length == 0) ? 0f : values[0];
		foreach (float value in values) if (value < result) result = value;
		return result;
	}

	public static float Max(params float[] values)
	{
		float result = (values.Length == 0) ? 0f : values[0];
		foreach (float value in values) if (value > result) result = value;
		return result;
	}

	public static float Clamp(float value, float min, float max) => (value < min) ? min : ((value > max) ? max : value);
	public static int Clamp(int value, int min, int max) => (value < min) ? min : ((value > max) ? max : value);
	public static float Clamp01(float value) => (value < 0f) ? 0f : ((value > 1f) ? 1f : value);
	public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
	public static float LerpUnclamped(float a, float b, float t) => a + (b - a) * t;
	public static float InverseLerp(float a, float b, float value) => (a != b) ? Clamp01((value - a) / (b - a)) : 0f;
	public static float Repeat(float t, float length) => Clamp(t - Floor(t / length) * length, 0f, length);

	public static float PingPong(float t, float length)
	{
		t = Repeat(t, length * 2f);
		return length - Abs(t - length);
	}

	public static float DeltaAngle(float current, float target)
	{
		float num = Repeat(target - current, 360f);
		return (num > 180f) ? (num - 360f) : num;
	}

	public static float LerpAngle(float a, float b, float t)
	{
		float num = Repeat(b - a, 360f);
		if (num > 180f) num -= 360f;
		return a + num * Clamp01(t);
	}

	public static float MoveTowards(float current, float target, float maxDelta) => (Abs(target - current) <= maxDelta) ? target : (current + Sign(target - current) * maxDelta);

	public static float MoveTowardsAngle(float current, float target, float maxDelta)
	{
		float num = DeltaAngle(current, target);
		if (0f - maxDelta < num && num < maxDelta) return target;
		return MoveTowards(current, current + num, maxDelta);
	}

	public static float SmoothStep(float from, float to, float t)
	{
		t = Clamp01(t);
		t = -2f * t * t * t + 3f * t * t;
		return to * t + from * (1f - t);
	}

	public static bool Approximately(float a, float b) => Abs(b - a) < Max(1E-06f * Max(Abs(a), Abs(b)), Epsilon * 8f);

	public static float SmoothDamp(float current, float target, ref float velocity, float smoothTime) => SmoothDamp(current, target, ref velocity, smoothTime, Infinity, UnityEngine.Time.deltaTime);
	public static float SmoothDamp(float current, float target, ref float velocity, float smoothTime, float maxSpeed) => SmoothDamp(current, target, ref velocity, smoothTime, maxSpeed, UnityEngine.Time.deltaTime);

	public static float SmoothDamp(float current, float target, ref float velocity, float smoothTime, float maxSpeed, float deltaTime)
	{
		smoothTime = Max(0.0001f, smoothTime);
		float omega = 2f / smoothTime;
		float x = omega * deltaTime;
		float exp = 1f / (1f + x + 0.48f * x * x + 0.235f * x * x * x);
		float limit = maxSpeed * smoothTime;
		float change = Clamp(current - target, 0f - limit, limit);
		float reached = current - change;
		float temp = (velocity + omega * change) * deltaTime;
		velocity = (velocity - omega * temp) * exp;
		float result = reached + (change + temp) * exp;
		if (target - current > 0f == result > target)
		{
			result = target;
			velocity = (result - target) / deltaTime;
		}
		return result;
	}

	public static float PerlinNoise(float x, float y) => UnityEngine.Mathf.PerlinNoise(x, y);
}

[StructLayout(LayoutKind.Sequential)]
public struct Vector2 : IEquatable<Vector2>
{
	public float x;
	public float y;

	public Vector2(float x, float y) { this.x = x; this.y = y; }

	public static Vector2 zero => default;
	public static Vector2 one => new Vector2(1f, 1f);
	public static Vector2 up => new Vector2(0f, 1f);
	public static Vector2 down => new Vector2(0f, -1f);
	public static Vector2 right => new Vector2(1f, 0f);
	public static Vector2 left => new Vector2(-1f, 0f);

	public float this[int index]
	{
		get => (index == 0) ? x : y;
		set { if (index == 0) x = value; else y = value; }
	}

	public float sqrMagnitude => x * x + y * y;
	public float magnitude => MathF.Sqrt(x * x + y * y);

	public Vector2 normalized
	{
		get
		{
			float m = magnitude;
			return (m > 1E-05f) ? new Vector2(x / m, y / m) : default;
		}
	}

	public void Normalize() => this = normalized;
	public void Set(float newX, float newY) { x = newX; y = newY; }

	public static float Dot(Vector2 a, Vector2 b) => a.x * b.x + a.y * b.y;
	public static float Distance(Vector2 a, Vector2 b) => (a - b).magnitude;
	public static Vector2 Scale(Vector2 a, Vector2 b) => new Vector2(a.x * b.x, a.y * b.y);
	public static Vector2 LerpUnclamped(Vector2 a, Vector2 b, float t) => new Vector2(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t);
	public static Vector2 Lerp(Vector2 a, Vector2 b, float t) => LerpUnclamped(a, b, Mathf.Clamp01(t));
	public static Vector2 Min(Vector2 a, Vector2 b) => new Vector2(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y));
	public static Vector2 Max(Vector2 a, Vector2 b) => new Vector2(Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
	public static Vector2 Perpendicular(Vector2 a) => new Vector2(0f - a.y, a.x);
	public static Vector2 ClampMagnitude(Vector2 v, float max) => (v.sqrMagnitude > max * max) ? v.normalized * max : v;

	public static Vector2 operator +(Vector2 a, Vector2 b) => new Vector2(a.x + b.x, a.y + b.y);
	public static Vector2 operator -(Vector2 a, Vector2 b) => new Vector2(a.x - b.x, a.y - b.y);
	public static Vector2 operator -(Vector2 a) => new Vector2(0f - a.x, 0f - a.y);
	public static Vector2 operator *(Vector2 a, Vector2 b) => new Vector2(a.x * b.x, a.y * b.y);
	public static Vector2 operator *(Vector2 a, float d) => new Vector2(a.x * d, a.y * d);
	public static Vector2 operator *(float d, Vector2 a) => new Vector2(a.x * d, a.y * d);
	public static Vector2 operator /(Vector2 a, float d) => new Vector2(a.x / d, a.y / d);
	public static bool operator ==(Vector2 a, Vector2 b) => (a - b).sqrMagnitude < 9.9999994E-11f;
	public static bool operator !=(Vector2 a, Vector2 b) => !(a == b);

	public static implicit operator U2(Vector2 v) => Unsafe.As<Vector2, U2>(ref v);
	public static implicit operator Vector2(U2 v) => Unsafe.As<U2, Vector2>(ref v);
	public static implicit operator Vector3(Vector2 v) => new Vector3(v.x, v.y, 0f);
	public static implicit operator Vector2(Vector3 v) => new Vector2(v.x, v.y);

	public bool Equals(Vector2 other) => x == other.x && y == other.y;
	public override bool Equals(object other) => other is Vector2 v && Equals(v);
	public override int GetHashCode() => x.GetHashCode() ^ (y.GetHashCode() << 2);
	public override string ToString() => string.Format(CultureInfo.InvariantCulture, "({0:F1}, {1:F1})", x, y);
	public string ToString(string format) => "(" + x.ToString(format, CultureInfo.InvariantCulture) + ", " + y.ToString(format, CultureInfo.InvariantCulture) + ")";
}

[StructLayout(LayoutKind.Sequential)]
public struct Vector3 : IEquatable<Vector3>
{
	public float x;
	public float y;
	public float z;

	public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
	public Vector3(float x, float y) { this.x = x; this.y = y; z = 0f; }

	public static Vector3 zero => default;
	public static Vector3 one => new Vector3(1f, 1f, 1f);
	public static Vector3 up => new Vector3(0f, 1f, 0f);
	public static Vector3 down => new Vector3(0f, -1f, 0f);
	public static Vector3 left => new Vector3(-1f, 0f, 0f);
	public static Vector3 right => new Vector3(1f, 0f, 0f);
	public static Vector3 forward => new Vector3(0f, 0f, 1f);
	public static Vector3 back => new Vector3(0f, 0f, -1f);
	public static Vector3 positiveInfinity => new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
	public static Vector3 negativeInfinity => new Vector3(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);

	public float this[int index]
	{
		get => index switch { 0 => x, 1 => y, 2 => z, _ => throw new IndexOutOfRangeException("Invalid Vector3 index!") };
		set
		{
			switch (index)
			{
			case 0: x = value; break;
			case 1: y = value; break;
			case 2: z = value; break;
			default: throw new IndexOutOfRangeException("Invalid Vector3 index!");
			}
		}
	}

	public float sqrMagnitude => x * x + y * y + z * z;
	public float magnitude => MathF.Sqrt(x * x + y * y + z * z);

	public Vector3 normalized
	{
		get
		{
			float m = magnitude;
			return (m > 1E-05f) ? new Vector3(x / m, y / m, z / m) : default;
		}
	}

	public void Normalize() => this = normalized;
	public void Set(float newX, float newY, float newZ) { x = newX; y = newY; z = newZ; }
	public void Scale(Vector3 s) { x *= s.x; y *= s.y; z *= s.z; }

	public static Vector3 Normalize(Vector3 v) => v.normalized;
	public static float Magnitude(Vector3 v) => v.magnitude;
	public static float SqrMagnitude(Vector3 v) => v.sqrMagnitude;
	public static float Dot(Vector3 a, Vector3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
	public static Vector3 Cross(Vector3 a, Vector3 b) => new Vector3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
	public static float Distance(Vector3 a, Vector3 b) => (a - b).magnitude;
	public static Vector3 Scale(Vector3 a, Vector3 b) => new Vector3(a.x * b.x, a.y * b.y, a.z * b.z);
	public static Vector3 LerpUnclamped(Vector3 a, Vector3 b, float t) => new Vector3(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, a.z + (b.z - a.z) * t);
	public static Vector3 Lerp(Vector3 a, Vector3 b, float t) => LerpUnclamped(a, b, Mathf.Clamp01(t));
	public static Vector3 Slerp(Vector3 a, Vector3 b, float t) => U3.Slerp(a, b, t);
	public static Vector3 RotateTowards(Vector3 a, Vector3 b, float radians, float magnitude) => U3.RotateTowards(a, b, radians, magnitude);
	public static Vector3 Min(Vector3 a, Vector3 b) => new Vector3(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Min(a.z, b.z));
	public static Vector3 Max(Vector3 a, Vector3 b) => new Vector3(Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y), Mathf.Max(a.z, b.z));
	public static Vector3 ClampMagnitude(Vector3 v, float max) => (v.sqrMagnitude > max * max) ? v.normalized * max : v;

	public static Vector3 Project(Vector3 v, Vector3 onNormal)
	{
		float d = Dot(onNormal, onNormal);
		return (d < Mathf.Epsilon) ? default : onNormal * (Dot(v, onNormal) / d);
	}

	public static Vector3 ProjectOnPlane(Vector3 v, Vector3 planeNormal)
	{
		float d = Dot(planeNormal, planeNormal);
		return (d < Mathf.Epsilon) ? v : v - planeNormal * (Dot(v, planeNormal) / d);
	}

	public static Vector3 Reflect(Vector3 v, Vector3 normal) => v - normal * (2f * Dot(normal, v));

	public static float Angle(Vector3 from, Vector3 to)
	{
		float d = MathF.Sqrt(from.sqrMagnitude * to.sqrMagnitude);
		return (d < 1E-15f) ? 0f : MathF.Acos(Mathf.Clamp(Dot(from, to) / d, -1f, 1f)) * 57.29578f;
	}

	public static float SignedAngle(Vector3 from, Vector3 to, Vector3 axis) => Angle(from, to) * Mathf.Sign(Dot(axis, Cross(from, to)));

	public static Vector3 MoveTowards(Vector3 current, Vector3 target, float maxDelta)
	{
		Vector3 to = target - current;
		float sqr = to.sqrMagnitude;
		if (sqr == 0f || (maxDelta >= 0f && sqr <= maxDelta * maxDelta)) return target;
		return current + to * (maxDelta / MathF.Sqrt(sqr));
	}

	public static Vector3 SmoothDamp(Vector3 current, Vector3 target, ref Vector3 velocity, float smoothTime) => SmoothDamp(current, target, ref velocity, smoothTime, float.PositiveInfinity, UnityEngine.Time.deltaTime);

	public static Vector3 SmoothDamp(Vector3 current, Vector3 target, ref Vector3 velocity, float smoothTime, float maxSpeed, float deltaTime)
	{
		U3 v = velocity;
		Vector3 result = U3.SmoothDamp(current, target, ref v, smoothTime, maxSpeed, deltaTime);
		velocity = v;
		return result;
	}

	public static Vector3 operator +(Vector3 a, Vector3 b) => new Vector3(a.x + b.x, a.y + b.y, a.z + b.z);
	public static Vector3 operator +(Vector3 a, U3 b) => new Vector3(a.x + b.x, a.y + b.y, a.z + b.z);
	public static Vector3 operator +(U3 a, Vector3 b) => new Vector3(a.x + b.x, a.y + b.y, a.z + b.z);
	public static Vector3 operator -(Vector3 a, Vector3 b) => new Vector3(a.x - b.x, a.y - b.y, a.z - b.z);
	public static Vector3 operator -(Vector3 a, U3 b) => new Vector3(a.x - b.x, a.y - b.y, a.z - b.z);
	public static Vector3 operator -(U3 a, Vector3 b) => new Vector3(a.x - b.x, a.y - b.y, a.z - b.z);
	public static Vector3 operator -(Vector3 a) => new Vector3(0f - a.x, 0f - a.y, 0f - a.z);
	public static Vector3 operator *(Vector3 a, float d) => new Vector3(a.x * d, a.y * d, a.z * d);
	public static Vector3 operator *(float d, Vector3 a) => new Vector3(a.x * d, a.y * d, a.z * d);
	public static Vector3 operator /(Vector3 a, float d) => new Vector3(a.x / d, a.y / d, a.z / d);
	public static Vector3 operator *(UQ q, Vector3 v) => (Quaternion)q * v;
	public static bool operator ==(Vector3 a, Vector3 b) => (a - b).sqrMagnitude < 9.9999994E-11f;
	public static bool operator !=(Vector3 a, Vector3 b) => !(a == b);
	public static bool operator ==(Vector3 a, U3 b) => (a - b).sqrMagnitude < 9.9999994E-11f;
	public static bool operator !=(Vector3 a, U3 b) => !(a == b);
	public static bool operator ==(U3 a, Vector3 b) => (a - b).sqrMagnitude < 9.9999994E-11f;
	public static bool operator !=(U3 a, Vector3 b) => !(a == b);

	public static implicit operator U3(Vector3 v) => Unsafe.As<Vector3, U3>(ref v);
	public static implicit operator Vector3(U3 v) => Unsafe.As<U3, Vector3>(ref v);

	public bool Equals(Vector3 other) => x == other.x && y == other.y && z == other.z;
	public override bool Equals(object other) => other is Vector3 v && Equals(v);
	public override int GetHashCode() => x.GetHashCode() ^ (y.GetHashCode() << 2) ^ (z.GetHashCode() >> 2);
	public override string ToString() => string.Format(CultureInfo.InvariantCulture, "({0:F1}, {1:F1}, {2:F1})", x, y, z);
	public string ToString(string format) => "(" + x.ToString(format, CultureInfo.InvariantCulture) + ", " + y.ToString(format, CultureInfo.InvariantCulture) + ", " + z.ToString(format, CultureInfo.InvariantCulture) + ")";
}

[StructLayout(LayoutKind.Sequential)]
public struct Quaternion : IEquatable<Quaternion>
{
	public float x;
	public float y;
	public float z;
	public float w;

	public Quaternion(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; }

	public static Quaternion identity => new Quaternion(0f, 0f, 0f, 1f);

	public Vector3 eulerAngles => ((UQ)this).eulerAngles;

	public Quaternion normalized
	{
		get
		{
			float m = MathF.Sqrt(Dot(this, this));
			return (m < Mathf.Epsilon) ? identity : new Quaternion(x / m, y / m, z / m, w / m);
		}
	}

	public void Normalize() => this = normalized;
	public static Quaternion Normalize(Quaternion q) => q.normalized;

	public static float Dot(Quaternion a, Quaternion b) => a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w;

	public static float Angle(Quaternion a, Quaternion b)
	{
		float d = Mathf.Min(MathF.Abs(Dot(a, b)), 1f);
		return (d > 0.999999f) ? 0f : MathF.Acos(d) * 2f * 57.29578f;
	}

	public static Quaternion Inverse(Quaternion q)
	{
		float n = Dot(q, q);
		return (n == 0f) ? q : new Quaternion((0f - q.x) / n, (0f - q.y) / n, (0f - q.z) / n, q.w / n);
	}

	public static Quaternion Euler(Vector3 e) => Euler(e.x, e.y, e.z);

	public static Quaternion Euler(float x, float y, float z)
	{
		const float half = (float)Math.PI / 360f;
		float sx = MathF.Sin(x * half), cx = MathF.Cos(x * half);
		float sy = MathF.Sin(y * half), cy = MathF.Cos(y * half);
		float sz = MathF.Sin(z * half), cz = MathF.Cos(z * half);
		return new Quaternion(
			cy * sx * cz + sy * cx * sz,
			sy * cx * cz - cy * sx * sz,
			cy * cx * sz - sy * sx * cz,
			cy * cx * cz + sy * sx * sz);
	}

	public static Quaternion AngleAxis(float angle, Vector3 axis)
	{
		float m = axis.magnitude;
		if (m < 1E-06f) return identity;
		float half = angle * ((float)Math.PI / 360f);
		float s = MathF.Sin(half) / m;
		return new Quaternion(axis.x * s, axis.y * s, axis.z * s, MathF.Cos(half));
	}

	public void ToAngleAxis(out float angle, out Vector3 axis)
	{
		((UQ)this).ToAngleAxis(out angle, out U3 a);
		axis = a;
	}

	public static Quaternion FromToRotation(Vector3 from, Vector3 to) => UQ.FromToRotation(from, to);
	public static Quaternion LookRotation(Vector3 forward) => LookRotation(forward, Vector3.up);

	public static Quaternion LookRotation(Vector3 forward, Vector3 up)
	{
		Vector3 f = forward.normalized;
		Vector3 r = Vector3.Cross(up, f);
		// Zero or parallel input has special rules in Unity: let Unity decide those.
		if (f.sqrMagnitude < 0.5f || r.sqrMagnitude < 1E-08f * up.sqrMagnitude || up.sqrMagnitude < 1E-10f) return UQ.LookRotation(forward, up);
		r = r / r.magnitude;
		Vector3 u = Vector3.Cross(f, r);
		float trace = r.x + u.y + f.z;
		if (trace > 0f)
		{
			float s = MathF.Sqrt(trace + 1f) * 2f;
			return new Quaternion((u.z - f.y) / s, (f.x - r.z) / s, (r.y - u.x) / s, 0.25f * s);
		}
		if (r.x > u.y && r.x > f.z)
		{
			float s = MathF.Sqrt(1f + r.x - u.y - f.z) * 2f;
			return new Quaternion(0.25f * s, (u.x + r.y) / s, (f.x + r.z) / s, (u.z - f.y) / s);
		}
		if (u.y > f.z)
		{
			float s = MathF.Sqrt(1f + u.y - r.x - f.z) * 2f;
			return new Quaternion((u.x + r.y) / s, 0.25f * s, (f.y + u.z) / s, (f.x - r.z) / s);
		}
		else
		{
			float s = MathF.Sqrt(1f + f.z - r.x - u.y) * 2f;
			return new Quaternion((f.x + r.z) / s, (f.y + u.z) / s, 0.25f * s, (r.y - u.x) / s);
		}
	}

	public static Quaternion Slerp(Quaternion a, Quaternion b, float t) => SlerpUnclamped(a, b, Mathf.Clamp01(t));

	public static Quaternion SlerpUnclamped(Quaternion a, Quaternion b, float t)
	{
		float d = Dot(a, b);
		if (d < 0f)
		{
			d = 0f - d;
			b = new Quaternion(0f - b.x, 0f - b.y, 0f - b.z, 0f - b.w);
		}
		float wa, wb;
		if (d > 0.9995f)
		{
			wa = 1f - t;
			wb = t;
		}
		else
		{
			float angle = MathF.Acos(d);
			float s = 1f / MathF.Sin(angle);
			wa = MathF.Sin((1f - t) * angle) * s;
			wb = MathF.Sin(t * angle) * s;
		}
		return new Quaternion(a.x * wa + b.x * wb, a.y * wa + b.y * wb, a.z * wa + b.z * wb, a.w * wa + b.w * wb).normalized;
	}

	public static Quaternion Lerp(Quaternion a, Quaternion b, float t)
	{
		t = Mathf.Clamp01(t);
		float wb = (Dot(a, b) < 0f) ? (0f - t) : t;
		float wa = 1f - t;
		return new Quaternion(a.x * wa + b.x * wb, a.y * wa + b.y * wb, a.z * wa + b.z * wb, a.w * wa + b.w * wb).normalized;
	}

	public static Quaternion RotateTowards(Quaternion from, Quaternion to, float maxDegrees)
	{
		float angle = Angle(from, to);
		return (angle == 0f) ? to : SlerpUnclamped(from, to, Mathf.Min(1f, maxDegrees / angle));
	}

	public static Quaternion operator *(Quaternion a, Quaternion b) => new Quaternion(
		a.w * b.x + a.x * b.w + a.y * b.z - a.z * b.y,
		a.w * b.y + a.y * b.w + a.z * b.x - a.x * b.z,
		a.w * b.z + a.z * b.w + a.x * b.y - a.y * b.x,
		a.w * b.w - a.x * b.x - a.y * b.y - a.z * b.z);

	public static Quaternion operator *(Quaternion a, UQ b) => a * (Quaternion)b;
	public static Quaternion operator *(UQ a, Quaternion b) => (Quaternion)a * b;

	public static Vector3 operator *(Quaternion q, Vector3 v)
	{
		float x2 = q.x * 2f, y2 = q.y * 2f, z2 = q.z * 2f;
		float xx = q.x * x2, yy = q.y * y2, zz = q.z * z2;
		float xy = q.x * y2, xz = q.x * z2, yz = q.y * z2;
		float wx = q.w * x2, wy = q.w * y2, wz = q.w * z2;
		return new Vector3(
			(1f - (yy + zz)) * v.x + (xy - wz) * v.y + (xz + wy) * v.z,
			(xy + wz) * v.x + (1f - (xx + zz)) * v.y + (yz - wx) * v.z,
			(xz - wy) * v.x + (yz + wx) * v.y + (1f - (xx + yy)) * v.z);
	}

	public static Vector3 operator *(Quaternion q, U3 v) => q * (Vector3)v;
	public static bool operator ==(Quaternion a, Quaternion b) => Dot(a, b) > 0.999999f;
	public static bool operator !=(Quaternion a, Quaternion b) => !(a == b);

	public static bool operator ==(Quaternion a, UQ b) => a == (Quaternion)b;
	public static bool operator !=(Quaternion a, UQ b) => !(a == (Quaternion)b);
	public static bool operator ==(UQ a, Quaternion b) => (Quaternion)a == b;
	public static bool operator !=(UQ a, Quaternion b) => !((Quaternion)a == b);

	public static implicit operator UQ(Quaternion q) => Unsafe.As<Quaternion, UQ>(ref q);
	public static implicit operator Quaternion(UQ q) => Unsafe.As<UQ, Quaternion>(ref q);

	public bool Equals(Quaternion o) => x == o.x && y == o.y && z == o.z && w == o.w;
	public override bool Equals(object other) => other is Quaternion q && Equals(q);
	public override int GetHashCode() => x.GetHashCode() ^ (y.GetHashCode() << 2) ^ (z.GetHashCode() >> 2) ^ (w.GetHashCode() >> 1);
	public override string ToString() => string.Format(CultureInfo.InvariantCulture, "({0:F1}, {1:F1}, {2:F1}, {3:F1})", x, y, z, w);
}

[StructLayout(LayoutKind.Sequential)]
public struct Color : IEquatable<Color>
{
	public float r;
	public float g;
	public float b;
	public float a;

	public Color(float r, float g, float b, float a) { this.r = r; this.g = g; this.b = b; this.a = a; }
	public Color(float r, float g, float b) { this.r = r; this.g = g; this.b = b; a = 1f; }

	public static Color white => new Color(1f, 1f, 1f, 1f);
	public static Color black => new Color(0f, 0f, 0f, 1f);
	public static Color clear => default;
	public static Color red => new Color(1f, 0f, 0f, 1f);
	public static Color green => new Color(0f, 1f, 0f, 1f);
	public static Color blue => new Color(0f, 0f, 1f, 1f);
	public static Color cyan => new Color(0f, 1f, 1f, 1f);
	public static Color yellow => new Color(1f, 0.92156863f, 0.015686275f, 1f);
	public static Color gray => new Color(0.5f, 0.5f, 0.5f, 1f);
	public static Color grey => gray;

	public float grayscale => 0.299f * r + 0.587f * g + 0.114f * b;
	public float maxColorComponent => Mathf.Max(Mathf.Max(r, g), b);
	public Color linear => ((UC)this).linear;
	public Color gamma => ((UC)this).gamma;

	public static Color LerpUnclamped(Color a, Color b, float t) => new Color(a.r + (b.r - a.r) * t, a.g + (b.g - a.g) * t, a.b + (b.b - a.b) * t, a.a + (b.a - a.a) * t);
	public static Color Lerp(Color a, Color b, float t) => LerpUnclamped(a, b, Mathf.Clamp01(t));
	public static Color HSVToRGB(float h, float s, float v) => UC.HSVToRGB(h, s, v);
	public static void RGBToHSV(Color c, out float h, out float s, out float v) => UC.RGBToHSV(c, out h, out s, out v);

	public static Color operator +(Color a, Color b) => new Color(a.r + b.r, a.g + b.g, a.b + b.b, a.a + b.a);
	public static Color operator -(Color a, Color b) => new Color(a.r - b.r, a.g - b.g, a.b - b.b, a.a - b.a);
	public static Color operator *(Color a, Color b) => new Color(a.r * b.r, a.g * b.g, a.b * b.b, a.a * b.a);
	public static Color operator *(Color a, float d) => new Color(a.r * d, a.g * d, a.b * d, a.a * d);
	public static Color operator *(float d, Color a) => a * d;
	public static Color operator /(Color a, float d) => new Color(a.r / d, a.g / d, a.b / d, a.a / d);
	public static bool operator ==(Color a, Color b)
	{
		Color d = a - b;
		return d.r * d.r + d.g * d.g + d.b * d.b + d.a * d.a < 9.9999994E-11f;
	}
	public static bool operator !=(Color a, Color b) => !(a == b);

	public static implicit operator UC(Color c) => Unsafe.As<Color, UC>(ref c);
	public static implicit operator Color(UC c) => Unsafe.As<UC, Color>(ref c);
	public static implicit operator Color(Color32 c) => new Color(c.r / 255f, c.g / 255f, c.b / 255f, c.a / 255f);

	public bool Equals(Color o) => r == o.r && g == o.g && b == o.b && a == o.a;
	public override bool Equals(object other) => other is Color c && Equals(c);
	public override int GetHashCode() => HashCode.Combine(r, g, b, a);
	public override string ToString() => string.Format(CultureInfo.InvariantCulture, "RGBA({0:F3}, {1:F3}, {2:F3}, {3:F3})", r, g, b, a);
}

[StructLayout(LayoutKind.Sequential)]
public struct Color32
{
	public byte r;
	public byte g;
	public byte b;
	public byte a;

	public Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; }

	public static Color32 LerpUnclamped(Color32 a, Color32 b, float t) => new Color32((byte)(a.r + (b.r - a.r) * t), (byte)(a.g + (b.g - a.g) * t), (byte)(a.b + (b.b - a.b) * t), (byte)(a.a + (b.a - a.a) * t));
	public static Color32 Lerp(Color32 a, Color32 b, float t) => LerpUnclamped(a, b, Mathf.Clamp01(t));

	public static implicit operator UC32(Color32 c) => Unsafe.As<Color32, UC32>(ref c);
	public static implicit operator Color32(UC32 c) => Unsafe.As<UC32, Color32>(ref c);
	public static implicit operator Color32(Color c) => new Color32(Channel(c.r), Channel(c.g), Channel(c.b), Channel(c.a));

	private static byte Channel(float v) => (byte)MathF.Round(Mathf.Clamp01(v) * 255f);
	public override string ToString() => "RGBA(" + r + ", " + g + ", " + b + ", " + a + ")";
}

internal static class NativeArrays
{
	private static unsafe Il2CppStructArray<TUnity> Copy<TManaged, TUnity>(ReadOnlySpan<TManaged> source) where TManaged : unmanaged where TUnity : unmanaged
	{
		var result = new Il2CppStructArray<TUnity>((long)source.Length);
		if (source.Length > 0)
		{
			// The elements start after the IL2CPP array header: object (2 pointers), bounds, length.
			var target = new Span<TManaged>((byte*)result.Pointer + 4 * IntPtr.Size, source.Length);
			source.CopyTo(target);
		}
		return result;
	}

	private static unsafe TManaged[] Back<TManaged, TUnity>(Il2CppStructArray<TUnity> source) where TManaged : unmanaged where TUnity : unmanaged
	{
		if (source == null) return Array.Empty<TManaged>();
		return new ReadOnlySpan<TManaged>((byte*)source.Pointer + 4 * IntPtr.Size, source.Length).ToArray();
	}

	internal static Il2CppStructArray<U3> Native(this Vector3[] source) => Copy<Vector3, U3>(source);
	internal static Il2CppStructArray<U3> Native(this List<Vector3> source) => Copy<Vector3, U3>(CollectionsMarshal.AsSpan(source));
	internal static Il2CppStructArray<U2> Native(this Vector2[] source) => Copy<Vector2, U2>(source);
	internal static Il2CppStructArray<U2> Native(this List<Vector2> source) => Copy<Vector2, U2>(CollectionsMarshal.AsSpan(source));
	internal static Il2CppStructArray<int> Native(this int[] source) => Copy<int, int>(source);
	internal static Il2CppStructArray<int> Native(this List<int> source) => Copy<int, int>(CollectionsMarshal.AsSpan(source));
	internal static Il2CppStructArray<UC> Native(this Color[] source) => Copy<Color, UC>(source);
	internal static Il2CppStructArray<UC> Native(this List<Color> source) => Copy<Color, UC>(CollectionsMarshal.AsSpan(source));
	internal static Il2CppStructArray<UC32> Native(this Color32[] source) => Copy<Color32, UC32>(source);
	internal static Il2CppStructArray<UC32> Native(this List<Color32> source) => Copy<Color32, UC32>(CollectionsMarshal.AsSpan(source));
	internal static Il2CppStructArray<float> Native(this float[] source) => Copy<float, float>(source);
	internal static Vector3[] Managed(this Il2CppStructArray<U3> source) => Back<Vector3, U3>(source);
	internal static Vector2[] Managed(this Il2CppStructArray<U2> source) => Back<Vector2, U2>(source);
	internal static Color[] Managed(this Il2CppStructArray<UC> source) => Back<Color, UC>(source);
	internal static Color32[] Managed(this Il2CppStructArray<UC32> source) => Back<Color32, UC32>(source);
	internal static int[] Managed(this Il2CppStructArray<int> source) => Back<int, int>(source);
}
