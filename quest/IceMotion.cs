using Il2CppAlta.Character;
using HarmonyLib;
using UnityEngine;

[HarmonyPatch(typeof(SmoothLocomotion), "ApplyMovement")]
internal static class IceMotion
{
	internal static TownRainTest Owner;

	private static Vector3 glide;

	private static Vector3 lastPosition;

	private static bool skating;

	private static void Prefix(SmoothLocomotion __instance, ref UnityEngine.Vector3 __0, bool __1)
	{
		if (!__1 || Owner == null || !Owner.AnyIce)
		{
			return;
		}
		PlayerCharacter playerCharacter = PlayerController.Current?.TryCast<PlayerCharacter>();
		if (!playerCharacter || !playerCharacter.IsLocalPlayer || playerCharacter.SmoothLocomotion != __instance)
		{
			return;
		}
		Vector3 position = __instance.Position;
		if (!playerCharacter.IsAlive || playerCharacter.IsDowned || !Owner.StandingOnIce(position))
		{
			skating = false;
			return;
		}
		float num = Mathf.Min(Time.deltaTime, 0.05f);
		if (!(num <= 0f))
		{
			Vector3 vector = new Vector3(__0.x, 0f, __0.z) / num;
			if (!skating || (position - lastPosition).sqrMagnitude > 1f)
			{
				glide = vector;
			}
			lastPosition = position;
			skating = true;
			glide = Vector3.MoveTowards(glide, Vector3.ClampMagnitude(vector, 4f), ((vector.sqrMagnitude > 0.01f) ? 2.6f : 1.35f) * num);
			glide = Vector3.ClampMagnitude(glide, 4f);
			__0.x = glide.x * num;
			__0.z = glide.z * num;
		}
	}
}
