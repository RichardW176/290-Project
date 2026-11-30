using System.Collections.Generic;
using System.Linq;
using UnityEditor;

namespace Dinner.EditorTools
{
    /// Keeps the evenings in Build Settings, in order, so DinnerGame.NextLevel can load the next one.
    /// Runs on every script reload; scenes already listed (and anything else in the list) are left alone.
    [InitializeOnLoad]
    static class DinnerBuildScenes
    {
        static readonly string[] Levels =
        {
            "Assets/Scenes/DinnerPrototype.unity",   // level 1, a child: Home (the isometric kitchen), Mom cooks
            "Assets/Scenes/Level2.unity",            // level 2, a kid: Home again, Mom points
            "Assets/Scenes/Level3.unity",            // level 3, young adult: the Dorm (the Cartoon Flat Kitchen for now)
            "Assets/Scenes/Level4.unity",            // level 4, old: the Apartment (the Cartoon Flat Kitchen for now)
        };

        static DinnerBuildScenes() => EditorApplication.delayCall += Ensure;

        [MenuItem("Dinner/Add Levels To Build Settings")]
        static void Ensure()
        {
            var scenes = EditorBuildSettings.scenes.ToList();
            bool changed = false;
            int insertAt = 0;
            foreach (var path in Levels)
            {
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null) continue;
                int i = scenes.FindIndex(s => s.path == path);
                if (i < 0) { scenes.Insert(insertAt, new EditorBuildSettingsScene(path, true)); changed = true; i = insertAt; }
                else if (!scenes[i].enabled) { scenes[i].enabled = true; changed = true; }
                insertAt = i + 1;
            }
            if (changed) EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
