using System;
using System.Reflection;

/// <summary>
/// Finds another mod's class by its full name. Harmony's TypeByName lists every class of every loaded file, which freezes the Quest
/// for half a second or more; asking each file for the one name is quick.
/// </summary>
internal static class QuestTypes
{
	internal static Type Find(string fullName)
	{
		foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
		{
			Type type = assembly.GetType(fullName, false);
			if (type != null)
				return type;
		}
		return null;
	}
}
