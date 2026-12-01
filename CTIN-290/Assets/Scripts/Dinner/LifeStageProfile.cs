using System.Collections.Generic;
using UnityEngine;

namespace Dinner
{
    /// The four levels are four ages of the same cook.
    public enum LifeStage { Child, Kid, Adult, Elder }

    /// What Mom does in a level: cooks while you press the keys she asks for (a child), stands beside you and
    /// points (a kid), or isn't there.
    public enum MomRole { None, Cooks, Guides }

    /// One stage of a life, as a level plays it: who you are, where, what you see and how your hands behave.
    /// One asset per stage lives in Resources/LifeStages, named after the stage (Child, Kid, Adult, Elder);
    /// DinnerGame loads the one its Stage names. A missing asset falls back to Defaults(), so a scene always plays.
    [CreateAssetMenu(menuName = "Dinner/Life Stage", fileName = "LifeStage")]
    public class LifeStageProfile : ScriptableObject
    {
        [Header("Who and where")]
        public LifeStage Stage;
        public string Place = "Home";
        public int Age = 20;
        [Tooltip("Under the place name on the wide shot of the kitchen.")]
        [TextArea] public string IntroLine = "";
        public int StartHour = 19;
        [Tooltip("On the kitchen's wall calendar (the first kitchen has one). Year 0: no calendar.")]
        public string Month = "June";
        public int Year;

        [Header("Storyboard cutscene, played before the level")]
        public Texture2D[] Cutscene = new Texture2D[0];
        public float PanelSeconds = 3.2f;
        [Tooltip("The title screen. The first level only.")]
        public bool ShowTitle;

        [Header("The evening")]
        public int Steaks = 2;
        [Tooltip("The fridge shot at the start of each round.")]
        public bool Fridge;
        [Tooltip("The steak comes to the table cut into strips (the elder's), coloured by how you cooked it.")]
        public bool Sliced;
        public MomRole Mom = MomRole.None;
        [Tooltip("The stove HUD parts that are up from the start (H F S B E Bar Sides). The rest pop in when Mom first " +
                 "teaches them, or the first time you use them.")]
        public string ShownAtStart = DinnerHUD.AllParts;

        [Header("Tutorial (Mom cooks)")]
        [Tooltip("Nothing moves on by itself: each of Mom's lines waits for a click (or Space / Enter), and each key she " +
                 "asks for waits for you. She never does it for you.")]
        public bool WaitForPlayer;
        [Tooltip("How slow time goes at the tutorial's two big moments, the flip and the serve (0.15 = 15% speed). " +
                 "1: no slow motion. With WaitForPlayer, the steak also can't go past a perfect medium rare.")]
        [Range(0.05f, 1f)] public float SlowMotion = 1f;

        [Header("No safety net")]
        [Tooltip("Cooking the steak past OvercookAt ends the level on a fail screen: try again. Off, someone serves it " +
                 "for you once it's burnt.")]
        public bool OvercookFails;
        [Tooltip("Doneness that fails it: 1.25 is past well done (the serving window is 0.62-0.8).")]
        public float OvercookAt = 1.25f;

        [Header("Your body")]
        [Tooltip("Standing eye height in life-size metres; sets the camera at the stove.")]
        public float EyeHeight = 1.65f;
        [Tooltip("Hand size; an adult's is 1.")]
        public float HandSize = 1f;
        public Color Skin = new Color(0.87f, 0.68f, 0.55f);
        public Color Sleeve = new Color(0.22f, 0.27f, 0.36f);
        public Color Cuff = new Color(0.9f, 0.89f, 0.86f);
        public bool AgeSpots;
        [Tooltip("0 steady .. 1 very shaky: the hand on the spatula, the camera, and how often a move slips.")]
        [Range(0f, 1f)] public float Tremor;
        [Tooltip("Seconds between pressing a key and your hand doing it.")]
        public float Reaction;

        [Header("Ending")]
        public string EndHeading = "The evening was over before you noticed.";
        [TextArea] public string EndLine = "";

        public HandLook Hands => new HandLook { Skin = Skin, Sleeve = Sleeve, Cuff = Cuff, Spots = AgeSpots };

        public static LifeStageProfile Load(LifeStage stage)
        {
            var p = Resources.Load<LifeStageProfile>("LifeStages/" + stage);
            return p != null ? p : Defaults(stage);
        }

        /// The same values as the assets ship with, for a scene whose asset has gone missing.
        public static LifeStageProfile Defaults(LifeStage stage)
        {
            var p = CreateInstance<LifeStageProfile>();
            p.Stage = stage;
            switch (stage)
            {
                case LifeStage.Child:
                    p.Place = "Home"; p.Age = 6; p.StartHour = 18; p.ShowTitle = true; p.Month = "June"; p.Year = 1954;
                    p.IntroLine = "Mom's making steak. You get to help.";
                    p.Steaks = 1; p.Mom = MomRole.Cooks; p.ShownAtStart = ""; p.WaitForPlayer = true; p.SlowMotion = 0.15f;
                    p.EyeHeight = 1.05f; p.HandSize = 0.6f;
                    p.Skin = new Color(0.93f, 0.75f, 0.63f); p.Sleeve = new Color(0.86f, 0.42f, 0.35f); p.Cuff = new Color(0.98f, 0.94f, 0.86f);
                    p.EndHeading = "You carried the plate yourself.";
                    p.EndLine = "Home, age 6. You'll remember the sound of that pan for a long time.";
                    break;
                case LifeStage.Kid:
                    p.Place = "Home"; p.Age = 12; p.StartHour = 18; p.Month = "October"; p.Year = 1960;
                    p.IntroLine = "Mom says you're old enough to cook it yourself. She's staying close anyway.";
                    p.Steaks = 2; p.Mom = MomRole.Guides; p.ShownAtStart = "H F E Bar Sides"; p.OvercookFails = true;
                    p.EyeHeight = 1.38f; p.HandSize = 0.78f;
                    p.Skin = new Color(0.9f, 0.72f, 0.6f); p.Sleeve = new Color(0.3f, 0.52f, 0.42f); p.Cuff = new Color(0.36f, 0.6f, 0.5f);
                    p.EndHeading = "She only helped a little.";
                    p.EndLine = "Home, age 12.";
                    break;
                case LifeStage.Adult:
                    p.Place = "Dorm"; p.Age = 20; p.StartHour = 21; p.Month = "March"; p.Year = 1968;
                    p.IntroLine = "Your own kitchen, sort of. Nobody to tell you when to flip it.";
                    p.Steaks = 2; p.Fridge = true;
                    p.EyeHeight = 1.68f;
                    p.EndHeading = "Dinner for one.";
                    p.EndLine = "The dorm, age 20.";
                    break;
                case LifeStage.Elder:
                    p.Place = "Apartment"; p.Age = 78; p.StartHour = 17; p.Month = "December"; p.Year = 2026;
                    p.IntroLine = "Your hands know this by heart. They just don't hold still anymore.";
                    p.Steaks = 1;
                    p.EyeHeight = 1.52f; p.HandSize = 0.97f;
                    p.Skin = new Color(0.86f, 0.74f, 0.68f); p.Sleeve = new Color(0.55f, 0.47f, 0.4f); p.Cuff = new Color(0.6f, 0.52f, 0.45f);
                    p.AgeSpots = true; p.Tremor = 0.6f; p.Reaction = 0.45f; p.Sliced = true;
                    p.EndHeading = "Some things your hands remember.";
                    p.EndLine = "The apartment, age 78.";
                    break;
            }
            return p;
        }
    }

    /// What each level left behind, for the last ending. Kept while the game runs, across scene loads.
    public static class LifeLog
    {
        public struct Entry { public LifeStage Stage; public string Place; public int Age; public int Average; }

        public static readonly List<Entry> Entries = new List<Entry>();

        public static void Record(LifeStageProfile p, int average)
        {
            Entries.RemoveAll(e => e.Stage == p.Stage);   // a replayed level replaces its last result
            Entries.Add(new Entry { Stage = p.Stage, Place = p.Place, Age = p.Age, Average = average });
            Entries.Sort((a, b) => a.Stage.CompareTo(b.Stage));
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear() => Entries.Clear();   // a new play session starts a new life, even without a domain reload
    }
}
