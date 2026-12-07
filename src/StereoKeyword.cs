#if !QUEST
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

// ATT renders the headset single-pass instanced, but shaders loaded from TownRain's asset bundle keep
// their non-stereo version there, so nothing draws in the headset. TownRain's shaders enable stereo
// instancing themselves when TOWNRAIN_STEREO is on; this turns it on only while a headset camera renders.
internal static class StereoKeyword
{
    const string Keyword = "TOWNRAIN_STEREO";
    // Each entry is a camera that rendered and the keyword state to restore after it.
    static readonly List<KeyValuePair<Camera, bool>> cameraStates = new List<KeyValuePair<Camera, bool>>();
    static int stateFrame = -1;
    static bool active;

    internal static void BeforeCamera(Camera camera)
    {
        if (!camera) return;
        // A camera can cull without rendering, which leaves its entry behind. Start each frame empty.
        if (stateFrame != Time.frameCount)
        {
            stateFrame = Time.frameCount;
            cameraStates.Clear();
        }
        cameraStates.Add(new KeyValuePair<Camera, bool>(camera, active));
        Set(camera.stereoEnabled && XRSettings.enabled &&
            XRSettings.stereoRenderingMode == XRSettings.StereoRenderingMode.SinglePassInstanced);
    }

    internal static void AfterCamera(Camera camera)
    {
        for (int i = cameraStates.Count - 1; i >= 0; i--)
        {
            if (cameraStates[i].Key != camera) continue;
            bool previous = cameraStates[i].Value;
            cameraStates.RemoveRange(i, cameraStates.Count - i);
            Set(previous);
            return;
        }
    }

    internal static void Reset()
    {
        cameraStates.Clear();
        Set(false);
    }

    static void Set(bool on)
    {
        if (active == on) return;
        active = on;
        if (on) Shader.EnableKeyword(Keyword);
        else Shader.DisableKeyword(Keyword);
    }
}
#endif
