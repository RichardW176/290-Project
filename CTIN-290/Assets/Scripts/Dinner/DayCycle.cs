using UnityEngine;
using UnityEngine.Rendering;

namespace Dinner
{
    /// Morning to night, keyed by the hour: the sun's angle, colour and strength, the sky, the ambient light,
    /// and the kitchen's lamps. The sun comes in through the cutaway's open side in the morning and swings
    /// round behind the walls by evening, so the room darkens on its own as it sets; after dusk a dim blue
    /// moon takes over and the lamps carry the kitchen.
    public class DayCycle
    {
        struct Key
        {
            public float Hour, Elevation, Yaw, Sun, Exposure, Lamps;
            public Color SunColor, Sky, Equator, Ground, Tint, Window;   // Window: HDR glow of the view outside the window
        }

        static Key K(float hour, float elevation, float yaw, Color sunColor, float sun, Color sky, Color equator, Color ground, Color tint, float exposure, float lamps, Color window)
            => new Key { Hour = hour, Elevation = elevation, Yaw = yaw, SunColor = sunColor, Sun = sun, Sky = sky, Equator = equator, Ground = ground, Tint = tint, Exposure = exposure, Lamps = lamps, Window = window };

        static Color C(float r, float g, float b) => new Color(r, g, b);

        //   hour  elev  yaw   sun colour             sun    ambient sky / equator / ground                            sky tint               exposure lamps  window glow
        static readonly Key[] Keys =
        {
            K(7.0f,   8f,  60f, C(1f, 0.70f, 0.50f),  0.60f, C(0.55f, 0.58f, 0.72f), C(0.62f, 0.52f, 0.48f), C(0.22f, 0.19f, 0.17f), C(0.60f, 0.55f, 0.60f), 0.70f, 0.40f, C(3f, 2.2f, 1.6f)),     // dawn
            K(9.0f,  24f,  75f, C(1f, 0.90f, 0.76f),  1.05f, C(0.64f, 0.72f, 0.86f), C(0.66f, 0.62f, 0.56f), C(0.26f, 0.23f, 0.20f), C(0.50f, 0.50f, 0.50f), 1.10f, 0.00f, C(8f, 7.6f, 6f)),       // morning
            K(12.5f, 55f, 100f, C(1f, 0.98f, 0.94f),  1.30f, C(0.70f, 0.78f, 0.92f), C(0.72f, 0.71f, 0.67f), C(0.30f, 0.27f, 0.24f), C(0.45f, 0.50f, 0.60f), 1.30f, 0.00f, C(10f, 10f, 9.5f)),     // midday
            K(16.0f, 32f, 125f, C(1f, 0.90f, 0.72f),  1.15f, C(0.66f, 0.70f, 0.84f), C(0.72f, 0.64f, 0.54f), C(0.28f, 0.24f, 0.20f), C(0.50f, 0.50f, 0.50f), 1.15f, 0.00f, C(9f, 7.6f, 4.5f)),     // afternoon
            K(18.5f, 10f, 145f, C(1f, 0.62f, 0.36f),  0.80f, C(0.56f, 0.50f, 0.62f), C(0.70f, 0.48f, 0.38f), C(0.22f, 0.16f, 0.13f), C(0.70f, 0.45f, 0.40f), 0.80f, 0.45f, C(6f, 3f, 1.2f)),        // sunset
            K(20.0f, 24f, 120f, C(0.55f, 0.60f, 0.88f), 0.30f, C(0.26f, 0.29f, 0.45f), C(0.30f, 0.27f, 0.34f), C(0.10f, 0.09f, 0.10f), C(0.30f, 0.32f, 0.50f), 0.35f, 0.90f, C(0.35f, 0.4f, 0.8f)), // dusk: the moon
            K(22.5f, 40f, 100f, C(0.45f, 0.52f, 0.85f), 0.16f, C(0.13f, 0.16f, 0.28f), C(0.15f, 0.15f, 0.21f), C(0.06f, 0.05f, 0.06f), C(0.20f, 0.24f, 0.40f), 0.18f, 1.00f, C(0.08f, 0.1f, 0.22f)), // night
        };

        readonly Light _sun, _table, _hood;
        readonly Material _sky;
        readonly System.Collections.Generic.List<Material> _windows = new System.Collections.Generic.List<Material>();
        Key _now;
        bool _started;

        /// `windows`: the glowing planes behind the kitchen's windows (the view outside); their glow follows the sky.
        public DayCycle(Light sun, Light tableLamp, Light hoodLamp, System.Collections.Generic.IEnumerable<Renderer> windows = null)
        {
            _sun = sun; _table = tableLamp; _hood = hoodLamp;
            if (windows != null)
                foreach (var r in windows) { var m = r.material; m.EnableKeyword("_EMISSION"); _windows.Add(m); }   // per-renderer copies
            if (RenderSettings.skybox != null)
            {
                _sky = new Material(RenderSettings.skybox);   // a copy, so the project's skybox asset is never touched
                RenderSettings.skybox = _sky;
            }
            RenderSettings.ambientMode = AmbientMode.Trilight;   // the skybox's baked ambient wouldn't follow the time of day
            RenderSettings.sun = _sun;
        }

        /// `hour` of the day (fractional). The light eases toward it, so a jump in the clock is a quick
        /// change rather than a cut. `pastLast`: the evening is over, the stove light goes down.
        public void Update(float hour, float dt, bool pastLast)
        {
            var target = Sample(hour);
            _now = _started ? Lerp(_now, target, 1f - Mathf.Exp(-dt * 1.2f)) : target;
            _started = true;

            _sun.transform.rotation = Quaternion.Euler(_now.Elevation, _now.Yaw, 0f);
            _sun.color = _now.SunColor;
            _sun.intensity = _now.Sun;
            RenderSettings.ambientSkyColor = _now.Sky;
            RenderSettings.ambientEquatorColor = _now.Equator;
            RenderSettings.ambientGroundColor = _now.Ground;
            RenderSettings.reflectionIntensity = Mathf.Lerp(0.3f, 1f, Mathf.InverseLerp(0.2f, 1.1f, _now.Exposure));
            if (_sky != null)
            {
                if (_sky.HasProperty("_Exposure")) _sky.SetFloat("_Exposure", _now.Exposure);
                if (_sky.HasProperty("_SkyTint")) _sky.SetColor("_SkyTint", _now.Tint);
            }
            foreach (var m in _windows) m.SetColor("_EmissionColor", _now.Window);
            // the lamps come on warm: by night the kitchen is tungsten-orange against the blue outside
            _table.intensity = Mathf.Lerp(0.5f, 2.4f, _now.Lamps);
            _table.color = Color.Lerp(new Color(1f, 0.86f, 0.68f), new Color(1f, 0.7f, 0.42f), _now.Lamps);
            _hood.intensity = pastLast ? 0.4f : Mathf.Lerp(0.8f, 1.35f, _now.Lamps);
            _hood.color = Color.Lerp(new Color(1f, 0.97f, 0.92f), new Color(1f, 0.76f, 0.5f), _now.Lamps);
        }

        /// A word for the time of day, for the round cards.
        public static string Part(float hour)
            => hour < 11.5f ? "Morning" : hour < 17f ? "Afternoon" : hour < 20.5f ? "Evening" : "Night";

        static Key Sample(float hour)
        {
            if (hour <= Keys[0].Hour) return Keys[0];
            for (int i = 1; i < Keys.Length; i++)
                if (hour <= Keys[i].Hour) return Lerp(Keys[i - 1], Keys[i], Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(Keys[i - 1].Hour, Keys[i].Hour, hour)));
            return Keys[Keys.Length - 1];
        }

        static Key Lerp(Key a, Key b, float t) => new Key
        {
            Hour = Mathf.Lerp(a.Hour, b.Hour, t),
            Elevation = Mathf.Lerp(a.Elevation, b.Elevation, t),
            Yaw = Mathf.LerpAngle(a.Yaw, b.Yaw, t),
            Sun = Mathf.Lerp(a.Sun, b.Sun, t),
            Exposure = Mathf.Lerp(a.Exposure, b.Exposure, t),
            Lamps = Mathf.Lerp(a.Lamps, b.Lamps, t),
            SunColor = Color.Lerp(a.SunColor, b.SunColor, t),
            Sky = Color.Lerp(a.Sky, b.Sky, t),
            Equator = Color.Lerp(a.Equator, b.Equator, t),
            Ground = Color.Lerp(a.Ground, b.Ground, t),
            Tint = Color.Lerp(a.Tint, b.Tint, t),
            Window = Color.Lerp(a.Window, b.Window, t),
        };
    }
}
