using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// Makes the weather materials. The headset draws both eyes in one pass; shaders from a bundle may not be told so,
/// and then only appear in one eye, so the material asks for that version itself.
/// </summary>
internal static class StereoKeyword
{
	private const string Keyword = "STEREO_MULTIVIEW_ON";

	internal static Material Make(Shader shader)
	{
		Material material = new Material(shader);
		if (XRSettings.stereoRenderingMode == XRSettings.StereoRenderingMode.SinglePassMultiview)
		{
			material.EnableKeyword(Keyword);
		}
		return material;
	}
}
