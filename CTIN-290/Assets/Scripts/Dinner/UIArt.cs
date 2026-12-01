using System;
using System.Collections.Generic;
using UnityEngine;

namespace Dinner
{
    /// The UI kit's drawn pieces, after the art sheet: the notebook-paper cards (a coloured header band, ruled
    /// lines, a red double margin, a torn bottom edge), the pan with its thermometer that hangs under the heat
    /// gauge, and its flame. Drawn here in code from signed-distance shapes, in the kit's colours, each once and
    /// cached, at twice the size it's shown so it stays crisp. The lettering on them is live text (UIKit), and the
    /// plain rounded pieces (keys, buttons, the gauge, sliders) are UIKit panels.
    public static class UIArt
    {
        // the kit's palette, picked off the art sheet
        public static readonly Color Paper = Hex(0xFDD47E);
        public static readonly Color Rule = Hex(0x93BFB0);      // the dashed lines
        public static readonly Color Margin = Hex(0xEF4B3C);    // the red double margin
        public static readonly Color Edge = Hex(0xF1F1F1);      // a card's pale border and torn bottom; key caps
        public static readonly Color Blue = Hex(0x29A9E0);      // Serve's band
        public static readonly Color Red = Hex(0xC1272D);       // the sides' bands, the E key, the gauge's target
        public static readonly Color Green = Hex(0x22B573);     // Settings, buttons, slider handles
        public static readonly Color Letter = Hex(0xF2F2F2);    // the lettering's fill...
        public static readonly Color Outline = Hex(0x8B5E34);   // ... and its brown outline
        public static readonly Color KeyLetter = Hex(0xC8B094); // the letter on a key cap
        public static readonly Color Gauge = Hex(0x808080);
        public static readonly Color GaugeRim = Hex(0xA39389);
        public static readonly Color Track = Hex(0xFDD480);
        public static readonly Color TrackShine = Hex(0xFFF1C6);
        public static readonly Color Orange = Hex(0xFBB03B);
        public static readonly Color Dark = Hex(0x333333);
        public static readonly Color Black = Hex(0x1A1A1A);
        public static readonly Color Writing = Hex(0x5B3A1E);   // ink on the paper

        public static Color Hex(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);

        const float Scale = 2f;   // texture pixels per canvas unit
        static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();

        // ------------------------------------------------------------------ notebook paper
        /// A sheet of notebook paper `size` canvas units: a `band`-coloured header `bandHeight` tall across its top,
        /// with `gap` of clear space above it (for a title that sticks up out of the band), ruled lines, the red
        /// margin and a torn bottom. `seed` varies the tear so two cards side by side don't match.
        public static Sprite Card(Vector2 size, Color band, float bandHeight, float gap = 0f, int seed = 1, bool rules = true)
        {
            string key = "card " + size + band + bandHeight + " " + gap + " " + seed + rules;
            if (Cache.TryGetValue(key, out var cached) && cached != null) return cached;

            int w = Mathf.CeilToInt(size.x * Scale), h = Mathf.CeilToInt(size.y * Scale);
            var s = new Sheet(w, h);
            const float k = Scale;
            float top = gap * k, bandBottom = top + bandHeight * k;
            float r = Mathf.Min(22f * k, w * 0.1f);
            float side = 3.5f * k;   // the pale edge either side of the paper
            var tear = Tear(w, h - 13f * k, 10f * k, seed);
            float TearAt(float x) => tear[Mathf.Clamp((int)x, 0, w - 1)];

            var all = new Rect(0, 0, w, h);
            // the pale card under it all, round-cornered
            s.Draw(p => Box(p, new Vector2(w * 0.5f, (top + h) * 0.5f), new Vector2(w * 0.5f, (h - top) * 0.5f), r), Edge, all);
            // the paper, from under the band down to the tear
            var paperC = new Vector2(w * 0.5f, (bandBottom + h) * 0.5f);
            var paperHalf = new Vector2(w * 0.5f - side, (h - bandBottom) * 0.5f);
            float PaperSdf(Vector2 p) => Mathf.Max(Box(p, paperC, paperHalf, 0f), p.y - TearAt(p.x));
            s.Draw(PaperSdf, Paper, all);
            if (rules)
            {
                // dashed rules every 52 units, starting 38 under the band
                float dash = 12f * k, thick = 3.4f * k;
                for (float y = bandBottom + 38f * k; y < h - 26f * k; y += 52f * k)
                {
                    float yy = y;
                    s.Draw(p =>
                    {
                        float lx = Mathf.Repeat(p.x - 4f * k, dash * 2f) - dash * 0.5f;
                        return Mathf.Max(Box(new Vector2(lx, p.y), new Vector2(0f, yy), new Vector2(dash * 0.5f, thick * 0.5f), 0f), PaperSdf(p));
                    }, new Color(Rule.r, Rule.g, Rule.b, 0.95f), new Rect(0, yy - thick, w, thick * 2f));
                }
                // the red double margin, down the left
                foreach (float fx in new[] { 0.064f, 0.086f })
                {
                    float x = w * fx, half = Mathf.Max(1.2f * k, w * 0.0028f);
                    s.Draw(p => Mathf.Max(Mathf.Abs(p.x - x) - half, PaperSdf(p)), Margin, new Rect(x - half - 2f, bandBottom, half * 2f + 4f, h - bandBottom));
                }
            }
            // the header band, rounded across the top only
            if (bandHeight > 0f)
            {
                var bandC = new Vector2(w * 0.5f, (top + bandBottom) * 0.5f);
                var bandHalf = new Vector2(w * 0.5f, (bandBottom - top) * 0.5f + 0.5f);
                s.Draw(p => Box(p, bandC, bandHalf, p.y < bandC.y ? r : 0f), band, new Rect(0, top, w, bandBottom - top + 2f));
            }
            return Cache[key] = s.Sprite("Card", new Vector2(0.5f, 0.5f));
        }

        /// A plain sheet of the paper with its pale border, no band or tear: for the dialogue box and centre card.
        public static Sprite PlainPaper()
        {
            const string key = "plain";
            if (Cache.TryGetValue(key, out var cached) && cached != null) return cached;
            // drawn small and 9-sliced: its corners and border stay put at any size
            int n = 160; const float k = Scale;
            var s = new Sheet(n, n);
            float r = 24f * k, edge = 4f * k;
            var c = new Vector2(n * 0.5f, n * 0.5f);
            s.Draw(p => Box(p, c, c, r), Edge, new Rect(0, 0, n, n));
            s.Draw(p => Box(p, c, c - new Vector2(edge, edge), r - edge), Paper, new Rect(0, 0, n, n));
            float b = r + 2f;
            return Cache[key] = s.Sprite("Paper", new Vector2(0.5f, 0.5f), new Vector4(b, b, b, b));
        }

        /// The paper's ragged bottom: per pixel column, how far down (from the top) the paper reaches. Pale spikes of
        /// varying height poke up into it from `baseY`, up to `amp` tall.
        static float[] Tear(int w, float baseY, float amp, int seed)
        {
            var rnd = new System.Random(seed * 7919 + 13);
            var xs = new List<float>(); var ys = new List<float>();
            float x = 0f; bool peak = false;
            while (x < w + 20f)
            {
                xs.Add(x);
                ys.Add(peak ? baseY - amp * (0.25f + 0.75f * (float)rnd.NextDouble()) : baseY + amp * 0.15f * (float)rnd.NextDouble());
                x += w * (0.022f + 0.03f * (float)rnd.NextDouble());
                peak = !peak;
            }
            var t = new float[w];
            int j = 0;
            for (int px = 0; px < w; px++)
            {
                while (j < xs.Count - 2 && xs[j + 1] < px) j++;
                float f = Mathf.InverseLerp(xs[j], xs[j + 1], px);
                t[px] = Mathf.Lerp(ys[j], ys[j + 1], f);
            }
            return t;
        }

        // ------------------------------------------------------------------ the gauge's pan and its flame
        /// The pan under the heat gauge, a thermometer standing in it: 104 x 76 canvas units. The sprite's pivot is
        /// the thermometer's top, so placing it puts the needle where the gauge reads.
        public static Sprite PanThermometer()
        {
            const string key = "pan";
            if (Cache.TryGetValue(key, out var cached) && cached != null) return cached;
            const float k = Scale;
            int w = Mathf.CeilToInt(104f * k), h = Mathf.CeilToInt(76f * k);
            var s = new Sheet(w, h);
            var all = new Rect(0, 0, w, h);
            float cx = 74f * k;            // the thermometer and the middle of the pan
            float rimY = 52f * k;
            var rimR = new Vector2(29f * k, 7.5f * k);
            var stroke = Hex(0x4D4D4D);
            float o = 2.2f * k;            // outline width
            // the handle out to the left: a grey grip on a dark neck
            var gripA = new Vector2(3.5f * k, 50f * k); var gripB = new Vector2(40f * k, 52f * k);
            s.Draw(p => Segment(p, gripA, gripB) - 4.2f * k, stroke, all);
            s.Draw(p => Segment(p, gripA, gripB) - 4.2f * k + o, Hex(0xA6A6A6), all);
            var neckB = new Vector2(cx - rimR.x + 3f * k, 55f * k);
            s.Draw(p => Segment(p, gripB, neckB) - 3.4f * k, Dark, all);
            // the pan: a deep dark body under a grey rim
            float Body(Vector2 p) => Mathf.Max(Ellipse(p, new Vector2(cx, rimY), new Vector2(rimR.x, 20f * k)), rimY - p.y);
            float Rim(Vector2 p) => Ellipse(p, new Vector2(cx, rimY), rimR);
            s.Draw(p => Mathf.Min(Body(p), Rim(p)) - o, stroke, all);
            s.Draw(p => Body(p), Dark, all);
            s.Draw(p => Rim(p), Gauge, all);
            s.Draw(p => Ellipse(p, new Vector2(cx, rimY + 1.2f * k), rimR - new Vector2(5f * k, 2.4f * k)), Hex(0x6B6B6B), all);
            // the thermometer standing up out of it
            var tTop = new Vector2(cx, 4.5f * k); var tBot = new Vector2(cx, rimY - 2f * k);
            s.Draw(p => Segment(p, tTop, tBot) - 4.6f * k, Black, all);
            s.Draw(p => Segment(p, tTop, tBot) - 4.6f * k + o, Edge, all);
            return Cache[key] = s.Sprite("PanThermometer", new Vector2(cx / w, 1f - 2.5f * k / h));
        }

        /// A flame: red outside, orange, a pale core. 36 x 46 canvas units, pivot at its base.
        public static Sprite Flame()
        {
            const string key = "flame";
            if (Cache.TryGetValue(key, out var cached) && cached != null) return cached;
            const float k = Scale;
            int w = Mathf.CeilToInt(36f * k), h = Mathf.CeilToInt(46f * k);
            var s = new Sheet(w, h);
            var all = new Rect(0, 0, w, h);
            s.Draw(FlameShape(new Vector2(w * 0.5f, h - 3f * k), 16f * k, 40f * k, 0.9f), new Color(Red.r, Red.g, Red.b, 0.92f), all);
            s.Draw(FlameShape(new Vector2(w * 0.52f, h - 4f * k), 11.5f * k, 27f * k, -0.7f), Hex(0xF7931E), all);
            s.Draw(FlameShape(new Vector2(w * 0.5f, h - 5f * k), 7f * k, 15f * k, 0.5f), Hex(0xFCC566), all);
            return Cache[key] = s.Sprite("Flame", new Vector2(0.5f, 3f * k / h));
        }

        /// A teardrop flame standing on `baseCentre` (y down), `halfWidth` wide at its belly, `height` tall, its tip
        /// leaning by `lean` (-1..1).
        static Func<Vector2, float> FlameShape(Vector2 baseCentre, float halfWidth, float height, float lean)
        {
            var pts = new Vector2[48];
            for (int i = 0; i < pts.Length; i++)
            {
                float t = i / (float)pts.Length * Mathf.PI * 2f;
                // the classic drop: tip at t=0, round at the bottom
                float x = Mathf.Sin(t) * Mathf.Pow(Mathf.Abs(Mathf.Sin(t * 0.5f)), 1.1f);
                float y = Mathf.Cos(t);                  // 1 at the tip, -1 at the bottom
                float up = (y + 1f) * 0.5f;              // 0 at the base, 1 at the tip
                x += lean * 0.22f * up * up;             // the tip leans
                x += 0.08f * Mathf.Sin(up * 9f) * up;    // and flickers
                pts[i] = new Vector2(baseCentre.x + x * halfWidth, baseCentre.y - up * height);
            }
            return p => Polygon(p, pts);
        }

        // ------------------------------------------------------------------ shapes (signed distance, pixels, y down)
        static float Box(Vector2 p, Vector2 c, Vector2 half, float r)
        {
            float qx = Mathf.Abs(p.x - c.x) - half.x + r, qy = Mathf.Abs(p.y - c.y) - half.y + r;
            return new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
        }

        static float Ellipse(Vector2 p, Vector2 c, Vector2 radii)
        {
            var q = new Vector2((p.x - c.x) / radii.x, (p.y - c.y) / radii.y);
            float len = q.magnitude;
            if (len < 1e-5f) return -Mathf.Min(radii.x, radii.y);
            // distance along the gradient: good enough for an antialiased edge
            var grad = new Vector2(q.x / radii.x, q.y / radii.y) / len;
            return (len - 1f) / Mathf.Max(1e-5f, grad.magnitude);
        }

        static float Segment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 pa = p - a, ba = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(pa, ba) / Vector2.Dot(ba, ba));
            return (pa - ba * t).magnitude;
        }

        static float Polygon(Vector2 p, Vector2[] v)
        {
            float d = Vector2.Dot(p - v[0], p - v[0]);
            float sign = 1f;
            for (int i = 0, j = v.Length - 1; i < v.Length; j = i, i++)
            {
                Vector2 e = v[j] - v[i], w = p - v[i];
                Vector2 b = w - e * Mathf.Clamp01(Vector2.Dot(w, e) / Vector2.Dot(e, e));
                d = Mathf.Min(d, Vector2.Dot(b, b));
                bool c1 = p.y >= v[i].y, c2 = p.y < v[j].y, c3 = e.x * w.y > e.y * w.x;
                if ((c1 && c2 && c3) || (!c1 && !c2 && !c3)) sign = -sign;
            }
            return sign * Mathf.Sqrt(d);
        }

        /// A raster to draw shapes on: each shape is a signed distance in pixels (negative inside, y measured down
        /// from the top like the art), antialiased and laid over what's already there.
        sealed class Sheet
        {
            readonly int _w, _h;
            readonly Color[] _px;

            public Sheet(int w, int h) { _w = w; _h = h; _px = new Color[w * h]; }

            public void Draw(Func<Vector2, float> sdf, Color c, Rect bounds)
            {
                int x0 = Mathf.Max(0, Mathf.FloorToInt(bounds.xMin) - 2), x1 = Mathf.Min(_w, Mathf.CeilToInt(bounds.xMax) + 2);
                int y0 = Mathf.Max(0, Mathf.FloorToInt(bounds.yMin) - 2), y1 = Mathf.Min(_h, Mathf.CeilToInt(bounds.yMax) + 2);
                for (int y = y0; y < y1; y++)
                    for (int x = x0; x < x1; x++)
                    {
                        float a = Mathf.Clamp01(0.5f - sdf(new Vector2(x + 0.5f, y + 0.5f))) * c.a;
                        if (a <= 0f) continue;
                        int i = (_h - 1 - y) * _w + x;   // texture rows run bottom-up
                        var d = _px[i];
                        float outA = a + d.a * (1f - a);
                        _px[i] = new Color((c.r * a + d.r * d.a * (1f - a)) / outA, (c.g * a + d.g * d.a * (1f - a)) / outA, (c.b * a + d.b * d.a * (1f - a)) / outA, outA);
                    }
            }

            public Sprite Sprite(string name, Vector2 pivot, Vector4 border = default)
            {
                // bleed each edge pixel's colour into its clear neighbours, so bilinear filtering doesn't fringe dark
                for (int i = 0; i < _px.Length; i++)
                {
                    if (_px[i].a > 0f) continue;
                    int x = i % _w, y = i / _w;
                    for (int n = 0; n < 4; n++)
                    {
                        int nx = x + (n == 0 ? 1 : n == 1 ? -1 : 0), ny = y + (n == 2 ? 1 : n == 3 ? -1 : 0);
                        if (nx < 0 || ny < 0 || nx >= _w || ny >= _h) continue;
                        var q = _px[ny * _w + nx];
                        if (q.a > 0f) { _px[i] = new Color(q.r, q.g, q.b, 0f); break; }
                    }
                }
                var t = new Texture2D(_w, _h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "UIArt " + name };
                t.SetPixels(_px);
                t.Apply(false, true);
                return UnityEngine.Sprite.Create(t, new Rect(0, 0, _w, _h), pivot, 100f * Scale, 0, SpriteMeshType.FullRect, border);
            }
        }
    }
}
