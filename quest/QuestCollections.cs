using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using Il2CppInterop.Runtime.Runtime;

namespace QuestMath;

internal static class QuestCollections
{
	internal static IEnumerable<T> Managed<T>(this Il2CppSystem.Collections.Generic.IEnumerable<T> source) => QuestEnumerator.Walk(source);

	internal static IEnumerable<T> Managed<T>(this Il2CppSystem.Collections.Generic.List<T> source)
	{
		for (int i = 0; source != null && i < source.Count; i++)
			yield return source[i];
	}

	internal static Il2CppSystem.Collections.Generic.List<T> NativeList<T>(this IEnumerable<T> source)
	{
		var items = new Il2CppSystem.Collections.Generic.List<T>();
		foreach (T item in source)
			items.Add(item);
		return items;
	}

	internal static bool Same(Il2CppObjectBase a, Il2CppObjectBase b) => (a?.Pointer ?? IntPtr.Zero) == (b?.Pointer ?? IntPtr.Zero);

	/// <summary>Runs the game's parameterless constructor (the generated one is missing on some types).</summary>
	internal static unsafe T Create<T>() where T : Il2CppObjectBase
	{
		IntPtr type = Il2CppClassPointerStore<T>.NativeClassPtr;
		IntPtr value = IL2CPP.il2cpp_object_new(type);
		IntPtr error = IntPtr.Zero;
		IL2CPP.il2cpp_runtime_invoke(IL2CPP.il2cpp_class_get_method_from_name(type, ".ctor", 0), value, null, ref error);
		Il2CppInterop.Runtime.Il2CppException.RaiseExceptionIfNecessary(error);
		return Il2CppObjectPool.Get<T>(value);
	}
}

/// <summary>Compares game objects by the object they point at; the same one can arrive in two different wrappers.</summary>
internal sealed class ByPointer<T> : IEqualityComparer<T> where T : Il2CppObjectBase
{
	internal static readonly ByPointer<T> Instance = new ByPointer<T>();

	public bool Equals(T a, T b) => QuestCollections.Same(a, b);

	public int GetHashCode(T value) => value.Pointer.GetHashCode();
}
