using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Dinner
{
    /// The film cut, "the passage of time": the four ages back to back, then the first kitchen again for a moment.
    /// No HUD and no words but the ones on the wall (the calendar, the clock, the height marks on the door frame);
    /// a lifetime runs as one day, morning in 1954 to night in 2026.
    ///
    /// Menu: Dinner > Record Film (Editor/FilmRecorder.cs) plays it and writes Recordings/EverythingIsAtSteak.mp4.
    /// Each level's scene shoots its own segment (DinnerGame.ShootFilm below) and loads the next; the shot lists are
    /// the Film... methods, in film seconds.
    public static class Film
    {
        public const string Flag = "Dinner.Film";   // set by the menu item for the Editor session; read as play starts
        public const int Fps = 30;

        /// One scene per segment: the four ages, then the first kitchen again (a memory).
        public static readonly string[] Scenes = { "DinnerPrototype", "Level2", "Level3", "Level4", "DinnerPrototype" };
        /// The hour each segment starts at: morning, midday, sunset, night; the memory is morning again.
        public static readonly float[] Hours = { 9f, 12.6f, 18.2f, 21.6f, 9.4f };
        /// How fast the wall clock runs while a segment plays, in hours per second of film (about 40 minutes a segment).
        public const float HoursPerSecond = 0.022f;

        public static bool Shooting;
        public static int Segment;
        public static Action Begin, End;   // the Editor's recorder: start with the first frame, finish after the last
    }

    public partial class DinnerGame
    {
        float _filmHour, _fadeLevel;
        Renderer _fade;

        /// This scene's part of the film, then on to the next scene (or the end).
        IEnumerator ShootFilm()
        {
            int seg = Mathf.Clamp(Film.Segment, 0, Film.Scenes.Length - 1);
            _hud.gameObject.SetActive(false);                              // no HUD, no subtitles
            _filmHour = Film.Hours[seg];
            Current = Phase.Cooking;
            _steak.DoneCap = SteakCooking.Target; _steak.SearCap = 1f;     // nothing overcooks or smokes on camera
            BuildFade();
            SetFade(1f);
            // the kitchen's clock, ticking under everything (the film's only sound besides the pan)
            var clock = _cam.gameObject.AddComponent<AudioSource>();
            clock.clip = ProceduralAudio.Tick();
            clock.loop = true; clock.spatialBlend = 0f; clock.volume = 0.22f;
            clock.Play();
            AudioListener.volume = 1f;
            _cam.Cut(_cam.IntroPose);
            yield return null;                                             // a frame for the kitchen to light up
            if (seg == 0) Film.Begin?.Invoke();
            yield return null;
            switch (seg)
            {
                case 0: yield return FilmChild(); break;
                case 1: yield return FilmKid(); break;
                case 2: yield return FilmAdult(); break;
                case 3: yield return FilmElder(); break;
                default: yield return FilmMemory(); break;
            }
            Time.timeScale = 1f;
            Film.Segment = seg + 1;
            if (Film.Segment < Film.Scenes.Length) SceneManager.LoadScene(Film.Scenes[Film.Segment]);
            else { Film.Shooting = false; Film.End?.Invoke(); }
        }

        // ------------------------------------------------------------------ the four ages

        /// June 1954, morning. You're six: Mom cooks, you hold her apron string.
        IEnumerator FilmChild()
        {
            var dates = WallShot((_house.CalendarPoint + _house.ClockPoint) * 0.5f, 1.0f, 1.7f, 0f, 44f);
            StartCoroutine(FadeTo(0f, 1f));
            yield return Shot(3.4f, dates, Closer(dates, 0.45f));                        // the calendar and the clock
            yield return Shot(3.6f, _cam.IntroPose, Closer(_cam.IntroPose, 0.5f));       // Mom at the stove
            // through your eyes: the steaks in the pan, her hands, your hand on her apron
            _steak.NewSteaks(); _steak.SetHeat(true); HeatUp();
            _cam.Set(Attention.Pan, instant: true);
            yield return Frames(2.6f);
            _steak.Season();
            yield return Frames(1.8f);
            _cam.Cut(PanCloseUp(-1f));                                                   // the crust comes up
            yield return Lapse(3.6f, 4.4f);
            yield return Frames(0.4f);
            _steak.Flip();                                                               // she turns them
            yield return Frames(2f);
            _cam.Set(Attention.Pan, instant: true);
            _steak.Season();
            yield return Frames(1f);
            yield return Butter(3, 0.8f);
            _cam.Cut(PanCloseUp(-1f));
            yield return Lapse(2.6f, 4.4f);
            yield return Plate(3.4f, 0f);
            // the door frame: how tall you were, every birthday
            StartCoroutine(After(2.4f, FadeTo(1f, 0.6f)));
            yield return Shot(3f, MarksShot(-0.3f), MarksShot(0f));
        }

        /// October 1960, midday. You're twelve: you cook, Mom beside you, pointing.
        IEnumerator FilmKid()
        {
            StartCoroutine(FadeTo(0f, 0.6f));
            yield return Shot(3.2f, MarksShot(-0.05f), MarksShot(0.4f));                 // the same door frame, six years on
            var dates = WallShot((_house.CalendarPoint + _house.ClockPoint) * 0.5f, 1.0f, 1.7f, 0f, 44f);
            yield return Shot(2.6f, dates, Closer(dates, 0.2f));
            _steak.NewSteaks(); _steak.SetHeat(true);
            if (_coach != null) _coach.Tips(true);                                       // her hand comes in to point
            _cam.Set(Attention.Pan, instant: true);
            yield return Frames(2.2f);
            HeatUp();
            yield return Frames(1.6f);
            _steak.Season();
            yield return Frames(1.4f);
            _cam.Cut(PanCloseUp(-1f));
            yield return Lapse(3.4f, 4.4f);
            _cam.Set(Attention.Pan, instant: true);
            yield return Frames(0.6f);
            _steak.Flip();
            yield return Frames(1.6f);
            _steak.Season();
            yield return Frames(1.2f);
            yield return Butter(3, 0.8f);
            _cam.Cut(PanCloseUp(-1f));
            yield return Lapse(2.4f, 4.4f);
            if (_coach != null) { _coach.Tips(false); _coach.Hush(); }
            yield return Plate(3.4f, 0.6f);
        }

        /// March 1968, sunset. Twenty, a kitchen of your own, sort of. Nobody beside you.
        IEnumerator FilmAdult()
        {
            StartCoroutine(FadeTo(0f, 0.8f));
            yield return Shot(4.2f, _cam.IntroPose, Closer(_cam.IntroPose, 0.6f));       // the empty kitchen, the light going
            var dates = WallShot((_house.CalendarPoint + _house.ClockPoint) * 0.5f, 1.0f, 1.7f, 0f, 44f);
            yield return Shot(2.6f, dates, Closer(dates, 0.2f));
            if (_fridge != null) yield return _fridge.Play(_cam, 3.2f);                  // into the fridge for the steaks
            _steak.NewSteaks(); _steak.SetHeat(true);
            _cam.Set(Attention.Pan, instant: true);
            yield return Frames(1.4f);
            HeatUp();
            yield return Frames(1.4f);
            _steak.Season();
            yield return Frames(1.4f);
            _cam.Cut(PanCloseUp(1f));
            yield return Lapse(3.4f, 4.4f);
            _cam.Set(Attention.Pan, instant: true);
            yield return Frames(0.6f);
            _steak.Flip();
            yield return Frames(1.6f);
            _steak.Season();
            yield return Frames(1f);
            yield return Butter(3, 0.8f);
            _cam.Cut(PanCloseUp(1f));
            yield return Lapse(2.4f, 4.4f);
            yield return Plate(3.8f, 0.6f);                                              // dinner for one
        }

        /// December 2026, night. Seventy-eight: the same moves, and hands that don't hold still.
        IEnumerator FilmElder()
        {
            var dates = WallShot((_house.CalendarPoint + _house.ClockPoint) * 0.5f, 1.0f, 1.7f, 0f, 44f);
            StartCoroutine(FadeTo(0f, 0.8f));
            yield return Shot(3.2f, dates, Closer(dates, 0.2f));
            yield return Shot(3.6f, _cam.IntroPose, Closer(_cam.IntroPose, 0.6f));
            _steak.NewSteaks(); _steak.SetHeat(true);
            _cam.Set(Attention.Pan, instant: true);
            yield return Frames(1.8f);
            HeatUp();
            yield return Frames(2f);
            _steak.Season();
            yield return Frames(1.6f);
            _cam.Cut(PanCloseUp(1f));
            yield return Lapse(3.4f, 4.4f);
            _cam.Set(Attention.Pan, instant: true);
            yield return Frames(0.8f);
            _steak.Flip();
            yield return Frames(2f);
            _steak.Season();
            yield return Frames(1.4f);
            yield return Butter(2, 1f);
            _cam.Cut(PanCloseUp(1f));
            yield return Lapse(2.4f, 4.4f);
            yield return Plate(3.8f, 0.6f);
        }

        /// 1954 again, for a moment: her hands at the pan, your hand on her apron string. Then out.
        IEnumerator FilmMemory()
        {
            _steak.NewSteaks(); _steak.SetHeat(true); HeatUp();
            _cam.Set(Attention.Pan, instant: true);
            StartCoroutine(FadeTo(0f, 1.2f));
            yield return Frames(2.6f);
            _steak.Flip();
            yield return Frames(2.2f);
            // out: the picture and the sound together
            StartCoroutine(FadeTo(1f, 2f));
            for (int i = 60; i >= 0; i--) { AudioListener.volume = i / 60f; yield return null; }
            yield return Frames(0.5f);
            AudioListener.volume = 1f;
        }

        // ------------------------------------------------------------------ the film's grammar

        /// `seconds` of film, counted in frames: the same length whatever speed the game itself is running at.
        static IEnumerator Frames(float seconds)
        {
            for (int i = Mathf.RoundToInt(seconds * Film.Fps); i > 0; i--) yield return null;
        }

        static IEnumerator After(float seconds, IEnumerator then)
        {
            yield return Frames(seconds);
            yield return then;
        }

        /// A shot: cut to `a` and hold it for `seconds`, drifting to `b` if there is one (a slow push or tilt).
        IEnumerator Shot(float seconds, CamPose a, CamPose? b = null)
        {
            _cam.Cut(a);
            int n = Mathf.Max(1, Mathf.RoundToInt(seconds * Film.Fps));
            for (int i = 0; i < n; i++)
            {
                if (b.HasValue)
                {
                    float u = Mathf.SmoothStep(0f, 1f, i / (float)n);
                    _cam.ShotPose = new CamPose(Vector3.Lerp(a.Position, b.Value.Position, u), Quaternion.Slerp(a.Rotation, b.Value.Rotation, u).eulerAngles, Mathf.Lerp(a.Fov, b.Value.Fov, u));
                }
                yield return null;
            }
        }

        /// The steak browning in a few seconds: the game runs `speed` times faster for `seconds` of film, and the clock with it.
        IEnumerator Lapse(float seconds, float speed)
        {
            Time.timeScale = speed;
            for (int i = Mathf.RoundToInt(seconds * Film.Fps); i > 0; i--)
            {
                _filmHour += Film.HoursPerSecond * (speed - 1f) / Film.Fps;
                yield return null;
            }
            Time.timeScale = 1f;
        }

        /// The butter goes in, then `spoonfuls` over the top.
        IEnumerator Butter(int spoonfuls, float beat)
        {
            _steak.AddButter();
            for (int i = 0; i < spoonfuls; i++) { yield return Frames(beat); _steak.AddButter(); }
            yield return Frames(beat);
        }

        /// Off the heat and onto the plate, from above; `fadeOut` seconds of fade at the end of the shot (0 for a cut).
        IEnumerator Plate(float seconds, float fadeOut)
        {
            _steak.MakePerfect();
            _steak.Serve();
            var report = _steak.Report();
            int who = PlateRound(1, report);
            if (who == -1) yield break;
            if (fadeOut > 0f) StartCoroutine(After(seconds - fadeOut, FadeTo(1f, fadeOut)));
            yield return Shot(seconds, PlatePose(who), Closer(PlatePose(who), 0.12f));
        }

        void HeatUp() { while (_steak.HeatLevel != Heat.High) _steak.CycleHeat(); }

        /// The same shot from a little further in.
        static CamPose Closer(CamPose p, float metres) => new CamPose(p.Position + p.Rotation * Vector3.forward * metres, p.Euler, p.Fov);

        /// Low beside the pan, looking across it: `side` +1 from the counter's side (the title's shot), -1 from the other.
        CamPose PanCloseUp(float side)
        {
            var at = PanCenter + new Vector3(0.7f * side, 0.3f, 0.27f);
            return Pose(at, PanCenter + new Vector3(0f, -0.04f, -0.02f), 34f);
        }

        /// A shot of something on the house's wall of dates: `away` out from the wall, `along` it, `up`.
        CamPose WallShot(Vector3 point, float away, float along, float up, float fov)
            => Pose(point + _house.WallFacing * away + _house.WallAlong * along + Vector3.up * up, point, fov);

        /// The height marks on the door frame, from straight on; `up` slides the framing up the frame.
        CamPose MarksShot(float up)
        {
            var p = _house.DoorMarksPoint + Vector3.up * up;
            return Pose(p + _house.WallFacing * 1.15f + Vector3.up * 0.05f, p, 44f);
        }

        // ------------------------------------------------------------------ fades

        void BuildFade()
        {
            // a black card just in front of the lens (it goes into the recording; a UI overlay wouldn't)
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            q.name = "FilmFade";
            Destroy(q.GetComponent<Collider>());
            q.transform.SetParent(_cam.transform, false);
            q.transform.localPosition = new Vector3(0f, 0f, 0.07f);
            q.transform.localScale = new Vector3(0.5f, 0.3f, 1f);
            _fade = q.GetComponent<Renderer>();
            _fade.sharedMaterial = new Material(Shader.Find("Sprites/Default")) { renderQueue = 4000 };
            _fade.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _fade.receiveShadows = false;
        }

        void SetFade(float level)
        {
            _fadeLevel = Mathf.Clamp01(level);
            _fade.enabled = _fadeLevel > 0.001f;
            _fade.sharedMaterial.color = new Color(0f, 0f, 0f, _fadeLevel);
        }

        IEnumerator FadeTo(float to, float seconds)
        {
            float from = _fadeLevel;
            int n = Mathf.Max(1, Mathf.RoundToInt(seconds * Film.Fps));
            for (int i = 1; i <= n; i++) { SetFade(Mathf.Lerp(from, to, i / (float)n)); yield return null; }
        }
    }
}
