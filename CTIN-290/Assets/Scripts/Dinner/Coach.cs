using System;
using System.Collections;
using UnityEngine;

namespace Dinner
{
    /// Mom's side of the stove.
    /// Level 1 (MomRole.Cooks), the tutorial: you watch her cook. She asks for one key at a time (heat, flip,
    /// serve) and waits for it. With the Life Stage's WaitForPlayer on (Level 1's is), nothing moves on by itself:
    /// she waits as long as it takes, and her lines wait for a click; without it, she does it herself if you take
    /// too long. The salting and the butter are hers, so you see the moves you'll learn next time.
    /// Level 2 (MomRole.Guides): you cook. She points at whatever's next, mostly the seasoning and basting.
    public class Coach : MonoBehaviour
    {
        public static readonly Color MomColor = new Color(0.93f, 0.62f, 0.64f);

        DinnerHUD _hud;
        SteakCooking _steak;
        Mother _mom;
        Hand _pointer;                  // Level 2: the hand she reaches in with
        Func<Vector3> _pointerHover;    // where that hand goes when she's pointing
        Hand _restHand;                 // ... and the one it swaps with at her side
        int _side;                      // which of her arms that is
        bool _tips;
        string _tip = "";
        float _tipSince, _point;
        bool _pressed, _advance, _heatWasUp;
        LifeStageProfile _profile;

        /// The key the tutorial is waiting for ("" while you only watch).
        public string Expected { get; private set; } = "";

        public void Setup(DinnerHUD hud, SteakCooking steak, Mother mom, LifeStageProfile profile = null)
        {
            _hud = hud; _steak = steak; _mom = mom; _profile = profile;
        }

        /// The level's tutorial waits for you at every step (Life Stage: WaitForPlayer): her lines for a click, her
        /// asks for the key. Off, it runs on timers and she does what you don't.
        bool WaitsForPlayer => _profile != null && _profile.WaitForPlayer;

        /// Move Mom's line on, as a click or Space / Enter does.
        public void Advance() { _advance = true; }

        /// While the tutorial waits on you, the steak waits too (it sizzles but doesn't cook): nothing moves on by
        /// itself, the steak included. It cooks through the steps that are about cooking (the crust filling, the bar).
        void Holding(bool on) { if (WaitsForPlayer && _steak != null) _steak.Hold = on; }

        /// Level 2: the hand that points (one of Mom's, on arm `side`), the hand it replaces at her side, and where
        /// it hovers over the pan.
        public void SetPointer(Hand pointer, Hand restHand, int side, Func<Vector3> hover)
        {
            _pointer = pointer; _restHand = restHand; _side = side; _pointerHover = hover;
        }

        public void Say(string line, float talkSeconds = 2f)
        {
            _hud.SetSubtitle("Mom", MomColor, line, false);
            if (_mom != null) _mom.Talk(talkSeconds);
        }

        public void Hush() { _hud.ClearSubtitle(); _hud.HighlightKey(""); _hud.ShowContinue(false); Expected = ""; }

        // ------------------------------------------------------------------ Level 1: she cooks

        public bool Allows(string key) => key == Expected;
        public void Pressed(string key) { if (key == Expected && key != "") _pressed = true; }

        /// The key she's asking for, at the end of her line: marked as a link, which the HUD lights up (DinnerHUD.UpdatePromptGlow).
        static string Press(string key) => "  <nobr><link=\"key\">press <b>" + key + "</b></link></nobr>";

        /// One steak, start to plate. Returns once it's served.
        public IEnumerator MomCooks()
        {
            if (_mom != null) _mom.LookAt(_steak.PanCenter);
            // the tutorial always ends with a perfect steak: no face past medium rare, no crust past its best
            if (WaitsForPlayer) { _steak.DoneCap = SteakCooking.Target; _steak.SearCap = 1f; }
            yield return Line("Steaks go in once the pan's hot. Hear that?", 2.6f);
            yield return Ask("H", "Turn the heat up for me?", 10f,
                () => { while (_steak.HeatLevel != Heat.High) _steak.CycleHeat(); }, "There. All the way up.");
            yield return Line("A pinch of salt on top. That part's my job.", 2.4f, () => _steak.Season());
            _hud.Reveal("Sides");
            _hud.WatchCrust(true);
            yield return Wait("These two cards are the two sides of the steak. Watch the glowing bar: when it fills up, it's time to flip.", () => _steak.DownSear >= 1f, 60f);
            // the crust bar's full: the moment slows nearly to a stop and she waits for you to flip (never does it herself)
            _hud.CrustFull(true);
            yield return SlowForKey("F", "It's full! Flip them!", "Go on, press F!",
                () => _hud.WatchCrust(false));   // straight away: lit on the other side now, it would read as "flip again"
            yield return Line(Praise() + " You flipped it yourself. Salt this side too.", 2.6f, () => _steak.Season());
            yield return Line("And butter. Watch how I spoon it over.", 3.2f, () => { _steak.AddButter(); StartCoroutine(Spoon(3)); });
            _hud.Reveal("Bar");
            yield return Wait("See the Heat bar at the top? When the orange reaches the red, it's done.", Perfect, 60f);
            if (WaitsForPlayer)
            {
                // the orange is in the red: the steak is made exactly perfect (it's within a whisker), time slows, and
                // she waits for the serve
                _steak.MakePerfect();
                yield return SlowForKey("E", "Perfect. Take it off the heat!", "Go on, press E!", null);
                Say("There. Go sit down, I'll bring the plates.", 1.6f);
                _steak.DoneCap = _steak.SearCap = float.MaxValue;
            }
            else yield return Ask("E", "It's at the red. Take it off the heat!", 8f, () => _steak.Serve(), "There. Go sit down, I'll bring the plates.");
            if (_mom != null) _mom.LookAhead();
        }

        /// Time to serve: the bar's orange is in the red. In the tutorial that waits for the second crust too (it gets
        /// there first), so the steak is all but perfect when she calls it. (Waiting for the exact value took the
        /// slow-cooking top face another half a minute after the bar was in the red: it looked stuck.)
        bool Perfect() => _steak.Doneness >= 0.66f && (!WaitsForPlayer || _steak.DownSear >= 0.97f);

        /// Her spoonfuls of butter over the top, while she talks.
        IEnumerator Spoon(int times)
        {
            for (int i = 0; i < times; i++) { yield return new WaitForSeconds(0.8f); _steak.AddButter(); }
        }

        /// Mom says a line (and does `act`, her part, as she says it); it stays until you move it on, or for `seconds`
        /// when the tutorial doesn't wait.
        IEnumerator Line(string line, float seconds, Action act = null)
        {
            Say(line, seconds * 0.8f);
            act?.Invoke();
            if (WaitsForPlayer) yield return ClickToContinue();
            else yield return new WaitForSeconds(seconds);
        }

        /// Until a click, Space or Enter (or Advance): the dialogue box says so.
        IEnumerator ClickToContinue()
        {
            _advance = false;
            _hud.ShowContinue(true);
            Holding(true);
            yield return null;   // not the press that brought this line up
            while (!_advance)
            {
                if (!DinnerHUD.Paused)
                {
                    var kb = UnityEngine.InputSystem.Keyboard.current;
                    var mouse = UnityEngine.InputSystem.Mouse.current;
                    if ((kb != null && (kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame))
                        || (mouse != null && mouse.leftButton.wasPressedThisFrame)) break;
                }
                yield return null;
            }
            _advance = false;
            _hud.ShowContinue(false);
            Holding(false);
        }

        /// Says `line` and waits for `until`: as long as it takes when the tutorial waits, else at most `max` seconds.
        IEnumerator Wait(string line, Func<bool> until, float max)
        {
            Say(line, 2f);
            for (float t = 0f; (WaitsForPlayer || t < max) && !until(); t += Time.deltaTime) yield return null;
        }

        /// Ask for a key and wait. When the tutorial waits she asks again every so often and never does it herself;
        /// otherwise, after `patience` seconds she does.
        IEnumerator Ask(string key, string line, float patience, Action momDoesIt, string momDidIt)
        {
            Expected = key; _pressed = false;
            Say(line + Press(key), 1.6f);
            _hud.Reveal(key);   // the key's first appearance on screen is when she asks for it
            _hud.HighlightKey(key);
            Holding(true);
            float since = 0f;
            for (float t = 0f; !_pressed && (WaitsForPlayer || t < patience); t += Time.deltaTime)
            {
                if (WaitsForPlayer && !DinnerHUD.Paused)
                {
                    since += Time.unscaledDeltaTime;
                    if (since > 7f) { since = 0f; Say("Go on, press " + key + "!" + Press(key), 1.2f); _hud.Flash(0.08f); }
                }
                yield return null;
            }
            Expected = "";
            _hud.HighlightKey("");
            Holding(false);
            if (_pressed) { Say(Praise(), 0.8f); yield return new WaitForSeconds(1.2f); yield break; }
            momDoesIt();
            Say(momDidIt, 1.6f);
            yield return new WaitForSeconds(1.8f);
        }

        /// A big moment (the flip, the serve): time slows nearly to a stop (the Life Stage's SlowMotion), the key
        /// pulses, and she waits for it, asking again every few seconds, never doing it herself; the steak waits too.
        /// `onPressed` runs the moment it's pressed, then time comes back up to speed.
        IEnumerator SlowForKey(string key, string line, string nag, Action onPressed)
        {
            Expected = key; _pressed = false;
            _hud.Reveal(key);
            _hud.HighlightKey(key);
            _hud.Flash(0.12f);
            Say(line + Press(key), 1.6f);
            Holding(true);
            float slow = SlowMotion, since = 0f;
            while (!_pressed)
            {
                if (DinnerHUD.Paused) { yield return null; continue; }   // Settings holds time at 0; leave it
                if (slow < 1f)
                {
                    Time.timeScale = Mathf.MoveTowards(Time.timeScale, slow, Time.unscaledDeltaTime * 2.5f);
                    _hud.SetSlowMo(Mathf.InverseLerp(1f, slow, Time.timeScale));
                }
                since += Time.unscaledDeltaTime;
                if (since > 6f) { since = 0f; Say(nag + Press(key), 1.2f); _hud.Flash(0.1f); }
                yield return null;
            }
            Expected = "";
            _hud.HighlightKey("");
            Holding(false);
            onPressed?.Invoke();
            while (Time.timeScale < 1f)
            {
                if (DinnerHUD.Paused) { yield return null; continue; }
                Time.timeScale = Mathf.MoveTowards(Time.timeScale, 1f, Time.unscaledDeltaTime * 4f);
                _hud.SetSlowMo(slow < 1f ? Mathf.InverseLerp(1f, slow, Time.timeScale) : 0f);
                yield return null;
            }
            _hud.SetSlowMo(0f);
        }

        /// How slow the tutorial's big moments get (Time.timeScale): the Life Stage's SlowMotion, 1 for none.
        float SlowMotion => _profile != null ? Mathf.Clamp(_profile.SlowMotion, 0.05f, 1f) : 1f;

        static string Praise()
        {
            string[] p = { "Good!", "That's it.", "Perfect.", "Just like that." };
            return p[UnityEngine.Random.Range(0, p.Length)];
        }

        // ------------------------------------------------------------------ Level 2: she points

        public void Tips(bool on)
        {
            _tips = on;
            if (!on) { _tip = ""; Hush(); }
        }

        /// What Mom would say right now, and the key it's about. "" when there's nothing to add.
        string NextTip(out string key)
        {
            var s = _steak;
            key = "";
            if (s == null || s.Served || !s.HasSteaks) return "";
            if (s.Smoking) { key = "H"; return "Too hot! Turn it down."; }
            // first the heat up, then the salt (once it's been up, she won't ask again: turning it down is your call)
            if (s.HeatLevel == Heat.High) _heatWasUp = true;
            if (s.Flips == 0 && !_heatWasUp) { key = "H"; return "Turn the heat up first."; }
            if (s.Flips == 0 && !s.UpSalted) { key = "S"; return "Now salt the top."; }
            if (s.Flips == 0 && s.DownSear >= 0.95f) { key = "F"; return "The crust bar's full. Flip it."; }
            if (s.Flips > 0 && !s.UpSalted) { key = "S"; return "Salt this side too."; }
            if (s.Doneness >= 0.64f) { key = "E"; return "It's at the red. Plate it!"; }
            if (s.Flips > 0 && !s.ButterIn && s.Doneness >= 0.3f) { key = "B"; return "Now a knob of butter."; }
            if (s.ButterIn && s.Baste < 0.99f) { key = "B"; return "Tip the pan and spoon it over the top. Keep going."; }
            if (s.Flips > 0 && s.Evenness < 0.55f && s.DownSear >= 0.6f) { key = "F"; return "Flip it again so both sides cook the same."; }
            return "";
        }

        void Update()
        {
            if (_tips)
            {
                var tip = NextTip(out var key);
                if (tip != _tip)
                {
                    _tip = tip; _tipSince = Time.time;
                    if (tip.Length > 0) { Say(tip + Press(key), 1.6f); _hud.Reveal(key); _hud.HighlightKey(key); }
                    else _hud.HighlightKey("");
                }
                if (_tip.Length == 0 && Time.time - _tipSince > 1.2f) _hud.ClearSubtitle();
            }

            // her hand comes in over the pan while she's pointing at something, and goes back to her side after
            if (_pointer != null && _pointerHover != null && _mom != null)
            {
                _point = Mathf.MoveTowards(_point, _tips && _tip.Length > 0 ? 1f : 0f, Time.deltaTime * 2.2f);
                bool showPointer = _point > 0.02f;
                _pointer.gameObject.SetActive(showPointer);
                if (_restHand != null) _restHand.gameObject.SetActive(!showPointer);
                if (showPointer)
                {
                    var shoulder = _mom.ShoulderPosition(_side);
                    var rest = shoulder + Vector3.down * 0.55f * _mom.transform.lossyScale.y;
                    float e = Mathf.SmoothStep(0f, 1f, _point);
                    var palm = Vector3.Lerp(rest, _pointerHover(), e) + Vector3.up * Mathf.Sin(Time.time * 3f) * 0.006f * e;
                    _pointer.Reach(palm, palm - shoulder + Vector3.up * 0.15f, -70f);
                    _mom.AttachHand(_side, _pointer);
                }
                else if (_restHand != null) _mom.AttachHand(_side, _restHand);
            }
        }
    }
}
