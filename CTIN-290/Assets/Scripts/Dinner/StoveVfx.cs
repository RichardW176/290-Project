using System.Collections.Generic;
using UnityEngine;

namespace Dinner
{
    /// The hand-placed stove effects in the first two kitchens (StoveFlame, SizzlingOilSplatter, BlackSmoke) used to
    /// play all the time, so black smoke hung over the pan from the title screen on. This runs them off the steak:
    /// the flame with the burner (bigger on high), the spitting oil and its steam while steaks sizzle, and every
    /// smoke only while something's actually burning. The effects keep their own look and placement; a scene
    /// without them is fine.
    public class StoveVfx : MonoBehaviour
    {
        class Group
        {
            public readonly List<ParticleSystem> Systems = new List<ParticleSystem>();
            public readonly List<float> Rates = new List<float>();
            public void Add(ParticleSystem ps) { Systems.Add(ps); Rates.Add(ps.emission.rateOverTimeMultiplier); }
        }

        static readonly string[] Roots = { "StoveFlame", "SizzlingOilSplatter", "BlackSmoke" };

        readonly Group _flame = new Group(), _oil = new Group(), _smoke = new Group();
        SteakCooking _steak;

        public static StoveVfx Attach(SteakCooking steak)
        {
            var fx = steak.gameObject.AddComponent<StoveVfx>();
            fx._steak = steak;
            foreach (var root in steak.gameObject.scene.GetRootGameObjects())
            {
                if (System.Array.IndexOf(Roots, root.name) < 0) continue;
                foreach (var ps in root.GetComponentsInChildren<ParticleSystem>(true))
                {
                    if (ps.name.Contains("Smoke")) fx._smoke.Add(ps);          // BlackSmoke, and the burner's own puffs
                    else if (root.name == "StoveFlame") fx._flame.Add(ps);     // the flame and its glow
                    else fx._oil.Add(ps);                                      // the spitting oil and its steam
                }
            }
            fx.LateUpdate();   // off before the first frame draws, not after
            return fx;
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
