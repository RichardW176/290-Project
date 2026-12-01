using System.Collections.Generic;
using UnityEngine;

namespace Dinner
{
    /// The stove effects: the flame (with the smoke curling off it), the spitting oil and its steam, and the black
    /// smoke of something burning. The first two kitchens place them by hand (StoveFlame, SizzlingOilSplatter,
    /// BlackSmoke); a kitchen that doesn't gets the black smoke at the pan, where Level 1 has it. Every kitchen gets
    /// steam rising off the steaks, made from the flame's own smoke puffs. They run off the steak: the flame and its
    /// smoke with the burner (bigger on high), the oil and the steam while steaks sizzle, the black smoke only while
    /// something's burning. With these in, the steak's own plain particles stand down.
    public class StoveVfx : MonoBehaviour
    {
        class Group
        {
            public readonly List<ParticleSystem> Systems = new List<ParticleSystem>();
            public readonly List<float> Rates = new List<float>();
            public void Add(ParticleSystem ps) { Systems.Add(ps); Rates.Add(ps.emission.rateOverTimeMultiplier); }
        }

        const string Flame = "StoveFlame", Oil = "SizzlingOilSplatter", Burning = "BlackSmoke";

        // where the black smoke goes when it's put in, from the pan's centre: where Level 1 has it (all the kitchens
        // are the same scale)
        static readonly Vector3 BurningAt = new Vector3(0.007f, -0.2f, -0.132f);

        readonly Group _flame = new Group(), _oil = new Group(), _smoke = new Group();
        SteakCooking _steak;

        /// `flame`: where the steam's puffs come from if the scene has no flame; `smoke`: the black smoke, put in if
        /// the scene has none of its own (either may be null).
        public static StoveVfx Attach(SteakCooking steak, Vector3 panCenter, GameObject flame = null, GameObject smoke = null)
        {
            var fx = steak.gameObject.AddComponent<StoveVfx>();
            fx._steak = steak;
            var found = new Dictionary<string, GameObject>();
            foreach (var root in steak.gameObject.scene.GetRootGameObjects())
                if (root.name == Flame || root.name == Oil || root.name == Burning) found[root.name] = root;
            // a kitchen that places none of its own (the later ones: an electric hob, seen from above, where a gas
            // flame and flying oil streaks would only clutter the pan) gets just the burning smoke
            if (found.Count == 0) Spawn(found, Burning, smoke, panCenter + BurningAt, Quaternion.Euler(270f, 0f, 0f));
            // steam off the steaks in the effects' own look: the flame's smoke puffs (the scene's, or the prefab's),
            // made over (Steamy) and rising off the pan. The steak's plain white steam is off.
            var source = found.TryGetValue(Flame, out var flameRoot) ? flameRoot : flame;
            if (source != null)
                foreach (var ps in source.GetComponentsInChildren<ParticleSystem>(true))
                    if (ps.name == "Smoke")
                    {
                        var copy = Instantiate(ps.gameObject, panCenter + new Vector3(0f, 0.03f, 0f), Quaternion.Euler(270f, 0f, 0f));
                        copy.name = "PanSmoke";
                        copy.SetActive(true);
                        Steamy(copy);
                        found["PanSmoke"] = copy;
                        break;
                    }
            // and the burner's own puffs made over the same way (after the copy above is taken): as they come they
            // hung over the stove like brown rocks in the kitchen's warm light
            if (flameRoot != null)
                foreach (var ps in flameRoot.GetComponentsInChildren<ParticleSystem>(true))
                    if (ps.name == "Smoke") Steamy(ps.gameObject);
            // sorted by which effect they belong to, not their names: the flame's own "Smoke" is the smoke you
            // see over a hot pan, not the burning kind
            foreach (var kv in found)
                foreach (var ps in kv.Value.GetComponentsInChildren<ParticleSystem>(true))
                {
                    if (kv.Key == Burning) fx._smoke.Add(ps);
                    else if (kv.Key == Flame) fx._flame.Add(ps);
                    else fx._oil.Add(ps);
                }
            steak.UseOwnParticles(found.Count == 0);   // the plain fallback, only where there are no effects at all
            fx.LateUpdate();   // off before the first frame draws, not after
            return fx;
        }

        /// The burner's smoke puffs made over for the pan: a third the size, pale (the prefab's colours darken over
        /// their life and the kitchen's warm light made them read as brown rocks), lit just enough to keep their facets.
        static void Steamy(GameObject smoke)
        {
            var ps = smoke.GetComponent<ParticleSystem>();
            var main = ps.main;
            main.startSizeMultiplier *= 0.35f;
            main.startColor = Color.white;
            var col = ps.colorOverLifetime;
            if (col.enabled)
            {
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.98f, 0.95f), 0f), new GradientColorKey(new Color(0.9f, 0.9f, 0.9f), 1f) },
                          new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
                col.color = g;
            }
            var r = smoke.GetComponent<ParticleSystemRenderer>();
            if (r != null && r.sharedMaterial != null)
            {
                var m = new Material(r.sharedMaterial) { name = "PanSmoke (pale)" };
                if (m.HasProperty("Emission_")) m.SetFloat("Emission_", 0.35f);
                if (m.HasProperty("RimEmission_")) m.SetFloat("RimEmission_", 0.7f);
                r.sharedMaterial = m;
            }
        }

        static void Spawn(Dictionary<string, GameObject> found, string name, GameObject prefab, Vector3 at, Quaternion rotation)
        {
            if (found.ContainsKey(name) || prefab == null) return;
            var go = Instantiate(prefab, at, rotation);
            go.name = name;
            found[name] = go;
        }

        void LateUpdate()
        {
            if (_steak == null) return;
            bool lit = _steak.HeatOn && !_steak.Served;
            float heat = _steak.HeatMultiplier;   // 0.6 low, 1 medium, 1.5 high
            Drive(_flame, lit, heat);
            Drive(_oil, lit && _steak.HasSteaks, heat);
            Drive(_smoke, _steak.Smoking, 1f);
        }

        static void Drive(Group g, bool on, float strength)
        {
            for (int i = 0; i < g.Systems.Count; i++)
            {
                var ps = g.Systems[i];
                if (ps == null) continue;
                var em = ps.emission;
                if (em.enabled != on) em.enabled = on;   // bursts too; whatever's already in the air finishes on its own
                if (on) em.rateOverTimeMultiplier = g.Rates[i] * strength;
            }
        }
    }
}
