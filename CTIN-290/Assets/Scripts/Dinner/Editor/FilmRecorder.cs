using System.Collections.Generic;
using System.IO;
using Unity.Collections;
using UnityEditor;
using UnityEditor.Media;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Dinner.EditorTools
{
    /// Dinner > Record Film: plays the film cut (Film.cs) from the first level and writes it, with the game's sound,
    /// to Recordings/EverythingIsAtSteak.mp4 beside the Assets folder (H.264, 30 frames a second).
    /// The game is stepped one video frame at a time (Time.captureFramerate) and the sound rendered to match
    /// (AudioRenderer), so the result is smooth and in sync however long each frame takes to draw. The main camera
    /// draws into a texture while it records, so the Game view is blank; the film has no HUD.
    /// A quick small-size pass: Dinner > Record Film (preview).
    [InitializeOnLoad]
    static class FilmRecorder
    {
        const string HeightKey = "Dinner.Film.Height", StateKey = "Dinner.Film.State", FramesKey = "Dinner.Film.Frames";

        static MediaEncoder _encoder;
        static RenderTexture _target;
        static Texture2D _frame;
        static int _channels, _frames, _lastFrame = -1;
        static bool _wasMuted, _recording;
        static string _path;

        static FilmRecorder()
        {
            Film.Begin = Begin;
            Film.End = End;
            EditorApplication.playModeStateChanged += change =>
            {
                if (change == PlayModeStateChange.ExitingPlayMode) Close();
                if (change == PlayModeStateChange.EnteredEditMode) SessionState.SetBool(Film.Flag, false);
            };
        }

        [MenuItem("Dinner/Record Film")]
        static void RecordFull() => Record(1080);

        [MenuItem("Dinner/Record Film (preview)")]
        static void RecordPreview() => Record(360);

        static void Record(int height)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene("Assets/Scenes/" + Film.Scenes[0] + ".unity");
            SessionState.SetInt(HeightKey, height);
            SessionState.SetString(StateKey, "starting");
            SessionState.SetBool(Film.Flag, true);
            EditorApplication.isPlaying = true;
        }

        static void Begin()
        {
            Close();
            int h = SessionState.GetInt(HeightKey, 1080), w = h * 16 / 9;
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Recordings"));
            Directory.CreateDirectory(dir);
            _path = Path.Combine(dir, h >= 1080 ? "EverythingIsAtSteak.mp4" : "EverythingIsAtSteak_preview.mp4");
            if (File.Exists(_path)) File.Delete(_path);

            _target = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "Film" };
            _target.Create();
            _frame = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var video = new VideoTrackAttributes { frameRate = new MediaRational(Film.Fps), width = (uint)w, height = (uint)h, includeAlpha = false, bitRateMode = VideoBitrateMode.High };
            _channels = AudioSettings.speakerMode == AudioSpeakerMode.Mono ? 1 : 2;
            var audio = new AudioTrackAttributes { sampleRate = new MediaRational(AudioSettings.outputSampleRate), channelCount = (ushort)_channels, language = "en" };
            _encoder = new MediaEncoder(_path, video, audio);

            Time.captureFramerate = Film.Fps;
            AudioRenderer.Start();
            // the Game view's Mute Audio would record silence; nothing plays out loud while the renderer has the output
            _wasMuted = EditorUtility.audioMasterMute;
            EditorUtility.audioMasterMute = false;
            _frames = 0; _lastFrame = -1; _recording = true;
            RenderPipelineManager.endContextRendering += OnRendered;
            SessionState.SetString(StateKey, "recording");
        }

        static void OnRendered(ScriptableRenderContext context, List<Camera> cameras)
        {
            if (!_recording) return;
            var cam = Camera.main;   // a new one with each level
            if (cam == null) return;
            if (cam.targetTexture != _target) { cam.targetTexture = _target; return; }   // drawn into it from the next frame
            if (!cameras.Contains(cam) || Time.frameCount == _lastFrame) return;
            _lastFrame = Time.frameCount;
            try
            {
                var previous = RenderTexture.active;
                RenderTexture.active = _target;
                _frame.ReadPixels(new Rect(0, 0, _target.width, _target.height), 0, 0, false);
                _frame.Apply(false);
                RenderTexture.active = previous;
                _encoder.AddFrame(_frame);
                int samples = AudioRenderer.GetSampleCountForCaptureFrame();
                if (samples > 0)
                {
                    var buffer = new NativeArray<float>(samples * _channels, Allocator.Temp);
                    AudioRenderer.Render(buffer);
                    _encoder.AddSamples(buffer);
                    buffer.Dispose();
                }
                _frames++;
                if (_frames % 30 == 0) SessionState.SetInt(FramesKey, _frames);
            }
            catch (System.Exception e)
            {
                Debug.LogError("Film recording stopped: " + e.Message);
                SessionState.SetString(StateKey, "error: " + e.Message);
                Close();
            }
        }

        static void End()
        {
            bool was = _recording;
            int frames = _frames;
            Close();
            if (was)
            {
                SessionState.SetString(StateKey, "done " + frames + " frames: " + _path);
                Debug.Log("Film recorded: " + _path + " (" + frames + " frames, " + (frames / (float)Film.Fps).ToString("F1") + " s)");
            }
            SessionState.SetBool(Film.Flag, false);
            EditorApplication.isPlaying = false;
        }

        static void Close()
        {
            if (!_recording && _encoder == null) return;
            _recording = false;
            RenderPipelineManager.endContextRendering -= OnRendered;
            try { AudioRenderer.Stop(); } catch { }
            Time.captureFramerate = 0;
            EditorUtility.audioMasterMute = _wasMuted;
            var cam = Camera.main;
            if (cam != null && cam.targetTexture == _target) cam.targetTexture = null;
            if (_encoder != null) { _encoder.Dispose(); _encoder = null; }
            if (_target != null) { _target.Release(); Object.DestroyImmediate(_target); _target = null; }
            if (_frame != null) { Object.DestroyImmediate(_frame); _frame = null; }
        }
    }
}
