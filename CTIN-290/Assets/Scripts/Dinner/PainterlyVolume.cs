using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Dinner
{
    /// The painterly look as a Volume override (Add Override > Dinner > Painterly): each scene's Global Volume has
    /// it, on the DinnerLook profile. Its sliders reach the Painterly shader through PainterlyLook, and the
    /// "Painterly" renderer feature runs that shader over the finished picture, after post-processing and before
    /// the HUD. (In a file of its own: Unity finds a ScriptableObject's script by the file's name.)
    [Serializable, VolumeComponentMenu("Dinner/Painterly")]
    public sealed class PainterlyVolume : VolumeComponent
    {
        [Tooltip("How much of the painted picture shows. 0 turns it off.")]
        public ClampedFloatParameter intensity = new ClampedFloatParameter(0f, 0f, 1f);
        [Tooltip("Brush size, in pixels at 1080p: bigger is looser and more painted (and slower to draw).")]
        public ClampedFloatParameter brush = new ClampedFloatParameter(6f, 1f, 10f);
        [Tooltip("Wobbly, hand-drawn edges and the streaks a brush leaves.")]
        public ClampedFloatParameter strokes = new ClampedFloatParameter(0.6f, 0f, 1f);
        [Tooltip("How cleanly the strokes break along edges.")]
        public ClampedFloatParameter sharpness = new ClampedFloatParameter(8f, 1f, 18f);
        [Tooltip("How readily a patch counts as uneven: higher keeps more detail.")]
        public ClampedFloatParameter hardness = new ClampedFloatParameter(8f, 1f, 100f);
        [Tooltip("The weave of the canvas.")]
        public ClampedFloatParameter canvas = new ClampedFloatParameter(0.4f, 0f, 1f);
        [Tooltip("Ink outlines round the shapes of things: silhouettes and creases, as in a drawing.")]
        public ClampedFloatParameter outline = new ClampedFloatParameter(0.75f, 0f, 1f);
        [Tooltip("Ink darkening along sharp edges.")]
        public ClampedFloatParameter ink = new ClampedFloatParameter(0.3f, 0f, 1f);
        [Tooltip("Colour: 1 is unchanged.")]
        public ClampedFloatParameter saturation = new ClampedFloatParameter(1.1f, 0f, 2f);
    }
}
