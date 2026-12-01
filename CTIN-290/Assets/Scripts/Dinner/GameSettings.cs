using System.Collections.Generic;
using UnityEngine;

namespace Dinner
{
    /// The Settings panel's two volumes, kept between sessions. Sound effects are everything heard through the
    /// AudioListener (the game has no music yet); a music source registers here, which takes it off the sound-effects
    /// volume (ignoreListenerVolume) and puts it on the music one.
    public static class GameSettings
    {
        const string MusicKey = "Dinner.MusicVolume", SfxKey = "Dinner.SfxVolume";
        static readonly List<AudioSource> Music_ = new List<AudioSource>();

        public static float Music
        {
            get => PlayerPrefs.GetFloat(MusicKey, 0.8f);
            set { PlayerPrefs.SetFloat(MusicKey, Mathf.Clamp01(value)); ApplyMusic(); }
        }

        public static float Sfx
        {
            get => PlayerPrefs.GetFloat(SfxKey, 1f);
            set { PlayerPrefs.SetFloat(SfxKey, Mathf.Clamp01(value)); AudioListener.volume = Mathf.Clamp01(value); }
        }

        /// Put the saved volumes into effect (each scene, as the HUD is built).
        public static void Apply() { AudioListener.volume = Sfx; ApplyMusic(); }

        /// A music source: it plays at the music volume, whatever the sound effects are set to.
        public static void RegisterMusic(AudioSource source)
        {
            if (source == null) return;
            source.ignoreListenerVolume = true;
            if (!Music_.Contains(source)) Music_.Add(source);
            source.volume = Music;
        }

        static void ApplyMusic()
        {
            Music_.RemoveAll(s => s == null);
            foreach (var s in Music_) s.volume = Music;
        }
    }
}
