using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;

/// <summary>
/// Walks a game collection. List, HashSet and Dictionary hand out struct enumerators; the generated interface wrappers call those
/// through the boxed object instead of the struct inside it ("Collection was modified" on the first step), so step them here.
/// </summary>
internal static unsafe class QuestEnumerator
{
	internal static IEnumerable<T> Walk<T>(Il2CppSystem.Collections.Generic.IEnumerable<T> source)
	{
		if (source == null)
			yield break;

		var iterator = source.GetEnumerator();
		IntPtr type = IL2CPP.il2cpp_object_get_class(iterator.Pointer);
		if (!IL2CPP.il2cpp_class_is_valuetype(type))
		{
			var cursor = iterator.Cast<Il2CppSystem.Collections.IEnumerator>();
			try
			{
				while (cursor.MoveNext())
					yield return iterator.Current;
			}
			finally
			{
				iterator.TryCast<Il2CppSystem.IDisposable>()?.Dispose();
			}
			yield break;
		}

		IntPtr step = Method(type, "MoveNext"), current = Method(type, "get_Current");
		while (Step(iterator.Pointer, step))
		{
			T item = Read<T>(iterator.Pointer, current);
			yield return item;
		}
		GC.KeepAlive(iterator);
	}

	private static IntPtr Method(IntPtr type, string name)
	{
		IntPtr method = IL2CPP.il2cpp_class_get_method_from_name(type, name, 0);
		return method != IntPtr.Zero ? method : throw new MissingMethodException(name);
	}

	private static bool Step(IntPtr boxed, IntPtr method) => *(bool*)IL2CPP.il2cpp_object_unbox(Invoke(boxed, method));

	private static T Read<T>(IntPtr boxed, IntPtr method) => IL2CPP.PointerToValueGeneric<T>(Invoke(boxed, method), false, true);

	private static IntPtr Invoke(IntPtr boxed, IntPtr method)
	{
		IntPtr error = IntPtr.Zero;
		IntPtr result = IL2CPP.il2cpp_runtime_invoke(method, IL2CPP.il2cpp_object_unbox(boxed), null, ref error);
		Il2CppException.RaiseExceptionIfNecessary(error);
		return result;
	}
}
