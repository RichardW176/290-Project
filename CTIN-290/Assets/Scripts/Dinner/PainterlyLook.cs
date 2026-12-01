using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Dinner
{
    /// Hands the Painterly override's values (from whichever Volumes the camera is in) to the shader as globals,
    /// before each camera draws: in play mode and in the Editor's views alike.
    public static class PainterlyLook
    {
        static bool _hooked;
        static readonly int Intensity = Shader.PropertyToID("_PainterlyIntensity"), Radius = Shader.PropertyToID("_PainterlyRadius"),
            Sharpness = Shader.PropertyToID("_PainterlySharpness"), Hardness = Shader.PropertyToID("_PainterlyHardness"),
            Paper = Shader.PropertyToID("_PainterlyPaper"), Ink = Shader.PropertyToID("_PainterlyInk"), Saturation = Shader.PropertyToID("_PainterlySaturation"),
            Strokes = Shader.PropertyToID("_PainterlyStrokes"), Outline = Shader.PropertyToID("_PainterlyOutline");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook()
        {
            if (_hooked) return;
            _hooked = true;
            RenderPipelineManager.beginCameraRendering += BeforeCamera;
        }

#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
        static void HookInEditor() => Hook();
#endif

        static void BeforeCamera(ScriptableRenderContext context, Camera camera)
        {
            var stack = VolumeManager.instance.stack;
            var p = stack != null ? stack.GetComponent<PainterlyVolume>() : null;
            if (p == null || !p.active) { Shader.SetGlobalFloat(Intensity, 0f); return; }
            Shader.SetGlobalFloat(Intensity, p.intensity.value);
            Shader.SetGlobalFloat(Radius, p.brush.value);
            Shader.SetGlobalFloat(Sharpness, p.sharpness.value);
            Shader.SetGlobalFloat(Hardness, p.hardness.value);
            Shader.SetGlobalFloat(Paper, p.canvas.value);
            Shader.SetGlobalFloat(Ink, p.ink.value);
            Shader.SetGlobalFloat(Saturation, p.saturation.value);
            Shader.SetGlobalFloat(Strokes, p.strokes.value);
            Shader.SetGlobalFloat(Outline, p.outline.value);
        }
    }
}
