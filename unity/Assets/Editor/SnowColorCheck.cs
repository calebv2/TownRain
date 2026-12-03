using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class SnowColorCheck
{
    public static void Run()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = Color.black;
        QualitySettings.pixelLightCount = 4;
        var camera = new GameObject().AddComponent<Camera>();
        camera.transform.position = Vector3.up * 4;
        camera.transform.rotation = Quaternion.Euler(90, 0, 0);
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.black;
        camera.orthographic = true;
        camera.orthographicSize = 2;
        camera.targetTexture = new RenderTexture(64, 64, 24);
        camera.renderingPath = RenderingPath.Forward;
        var plane = GameObject.CreatePrimitive(PrimitiveType.Plane);
        var mesh = plane.GetComponent<MeshFilter>().mesh;
        mesh.colors = Array.ConvertAll(mesh.vertices, v => Color.white);
        var material = new Material(AssetDatabase.LoadAssetAtPath<Shader>("Assets/ScreenSnow.shader"));
        plane.GetComponent<Renderer>().sharedMaterial = material;
        var light = new GameObject().AddComponent<Light>();
        light.type = LightType.Point;
        light.renderMode = LightRenderMode.ForcePixel;
        light.transform.position = Vector3.up * 2;
        light.intensity = 2;
        light.range = 8;
        foreach (var mode in new[] {0, 1})
        {
            material.SetFloat("_Flake", mode);
            light.enabled = false;
            var dark = Sample(camera);
            light.enabled = true;
            light.color = new Color(1,.25f,.05f);
            var warm = Sample(camera);
            light.color = new Color(.05f,.25f,1);
            var cool = Sample(camera);
            Debug.Log("Snow test mode " + mode + " dark " + dark + " warm " + warm + " cool " + cool);
            if (warm.r < warm.b + .05f || cool.b < cool.r + .05f || warm.r < dark.r + .05f)
                throw new Exception("Snow lighting failed");
        }
    }

    static Color Sample(Camera camera)
    {
        camera.Render();
        RenderTexture.active = camera.targetTexture;
        var t = new Texture2D(1,1);
        t.ReadPixels(new Rect(32,32,1,1),0,0);
        t.Apply();
        return t.GetPixel(0,0);
    }
}
