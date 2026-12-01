using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// Projects the existing exposure grid onto the visible opaque surface in each view.
internal sealed class SnowProjection
{
    const CameraEvent Stage = CameraEvent.BeforeForwardAlpha;
    static readonly int Left = Shader.PropertyToID("_SnowInverseLeft");
    static readonly int Right = Shader.PropertyToID("_SnowInverseRight");
    readonly Material overlay;
    readonly Mesh screen;
    readonly Texture2D surfaceHeights;
    readonly Dictionary<Camera, CommandBuffer> views = new Dictionary<Camera, CommandBuffer>();
    readonly List<Camera> removed = new List<Camera>();
    static readonly Dictionary<Camera, DepthRequest> depthRequests = new Dictionary<Camera, DepthRequest>();
    int requestedFrame = -99;
    bool logged;
    Camera playerView;
#if QUEST
    readonly Camera.CameraCallback callback;
#endif
    internal float Coverage;

    sealed class DepthRequest
    {
        internal int Owners;
        internal bool AddedDepth;
    }

    internal SnowProjection(Shader shader, Vector3 minimum, float spacing, int side,
        Vector3[] points, Collider[] surfaces)
    {
        surfaceHeights = new Texture2D(side,side,TextureFormat.RGBAFloat,false,true)
        {
            filterMode=FilterMode.Point, wrapMode=TextureWrapMode.Clamp
        };
        var pixels = new Color[points.Length];
        for (int i=0;i<points.Length;i++)
            pixels[i]=new Color(points[i].y, surfaces[i] ? 1f : 0f, 0f, 0f);
        surfaceHeights.SetPixels(pixels);
        surfaceHeights.Apply(false,true);
        overlay = new Material(shader) { enableInstancing = true };
        overlay.SetTexture("_SnowHeights",surfaceHeights);
        overlay.SetVector("_SnowGrid",new Vector4(minimum.x,minimum.z,spacing,side));
        screen = new Mesh { name = "Town Rain screen snow triangle" };
        screen.vertices = new[] { new Vector3(-1,-1,0), new Vector3(-1,3,0), new Vector3(3,-1,0) };
        screen.triangles = new[] { 0,1,2 };
#if QUEST
        callback = (Camera.CameraCallback)new System.Action<Camera>(Prepare);
        Camera.onPreCull += callback;
#else
        Camera.onPreCull += Prepare;
#endif
    }

    internal void Draw(Camera view)
    {
        if (Coverage <= 0.001f || !view) return;
        requestedFrame = Time.frameCount;
        playerView = view;
        removed.Clear();
        foreach (var camera in views.Keys)
            if (!camera || !camera.isActiveAndEnabled) removed.Add(camera);
        foreach (var camera in removed) Detach(camera);
        var sun = RenderSettings.sun;
        float day = sun ? Mathf.InverseLerp(-0.12f,0.55f,-sun.transform.forward.y) : 1f;
        overlay.SetVector("_SnowLight",sun ? -sun.transform.forward : new Vector3(-0.34f,0.82f,0.45f));
        overlay.SetColor("_Tint",new Color(Mathf.Lerp(0.39f,0.86f,day),
            Mathf.Lerp(0.48f,0.91f,day),Mathf.Lerp(0.61f,0.97f,day),Coverage));
    }

    void Prepare(Camera camera)
    {
        if (requestedFrame != Time.frameCount || camera.cameraType != CameraType.Game ||
            (camera != playerView && !camera.stereoEnabled &&
             camera.clearFlags != CameraClearFlags.Skybox && camera.clearFlags != CameraClearFlags.SolidColor))
        {
            Detach(camera);
            return;
        }

        if (!views.TryGetValue(camera,out var commands))
        {
            commands=new CommandBuffer { name="Town Rain snow coating (screen-space)" };
            views.Add(camera,commands);
            camera.AddCommandBuffer(Stage,commands);
            if (!depthRequests.TryGetValue(camera,out var request))
            {
                request=new DepthRequest { AddedDepth=(camera.depthTextureMode & DepthTextureMode.Depth)==0 };
                depthRequests.Add(camera,request);
            }
            request.Owners++;
        }
        camera.depthTextureMode |= DepthTextureMode.Depth;
        commands.Clear();
        var left = InverseViewProjection(camera,Camera.StereoscopicEye.Left);
        var right = camera.stereoEnabled ? InverseViewProjection(camera,Camera.StereoscopicEye.Right) : left;
        if (camera.stereoActiveEye == Camera.MonoOrStereoscopicEye.Right) left=right;
        var properties = propertyBlock;
        properties.SetMatrix(Left,left);
        properties.SetMatrix(Right,right);
        commands.DrawMesh(screen,Matrix4x4.identity,overlay,0,0,properties);
        if (!logged)
        {
            logged=true;
            MelonLoader.MelonLogger.Msg("Town Rain snow coating uses a single screen pass per view.");
        }
    }

    readonly MaterialPropertyBlock propertyBlock = new MaterialPropertyBlock();

    static Matrix4x4 InverseViewProjection(Camera camera, Camera.StereoscopicEye eye)
    {
        var view = camera.stereoEnabled ? camera.GetStereoViewMatrix(eye) : camera.worldToCameraMatrix;
        var projection = camera.stereoEnabled ? camera.GetStereoProjectionMatrix(eye) : camera.projectionMatrix;
        return (GL.GetGPUProjectionMatrix(projection,true)*view).inverse;
    }

    void Detach(Camera camera)
    {
        if (!views.TryGetValue(camera,out var commands)) return;
        if (camera) camera.RemoveCommandBuffer(Stage,commands);
        commands.Release();
        views.Remove(camera);
        var request=depthRequests[camera];
        if (--request.Owners == 0)
        {
            if (camera && request.AddedDepth) camera.depthTextureMode &= ~DepthTextureMode.Depth;
            depthRequests.Remove(camera);
        }
    }

    internal void Destroy()
    {
#if QUEST
        Camera.onPreCull -= callback;
#else
        Camera.onPreCull -= Prepare;
#endif
        removed.Clear();
        removed.AddRange(views.Keys);
        foreach (var camera in removed) Detach(camera);
        Object.Destroy(surfaceHeights);
        Object.Destroy(screen);
        Object.Destroy(overlay);
    }
}
