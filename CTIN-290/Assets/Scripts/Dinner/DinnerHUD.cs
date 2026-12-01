using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using TMPro;
using static Dinner.UIKit;

namespace Dinner
{
    /// Screen-space overlay built in code after the UI kit's art sheet (1920x1080 reference): Serve (top left), the
    /// Heat gauge with its pan and thermometer (top centre), the clock (top right), a notebook-paper card per side
    /// of the steak (bottom left), the pan keys (bottom right), the turn-around key (right). Plus the title, centre
    /// cards, the dialogue box, the end screen and Settings (Esc). Lettering is Luckiest Guy (UIKit.Display) and
    /// Sniglet (UIKit.Body); the drawn pieces come from UIArt.
    /// The HUD's numbers a designer may want to move without touching code: on DinnerGame in the Inspector ("Hud").
    [System.Serializable]
    public class HudTuning
    {
        [Tooltip("The glow behind the key in Mom's line (press F) and the colour of the lit key's word.")]
        public Color KeyGlow = new Color(0.984f, 0.69f, 0.231f);
        [Tooltip("How strong that glow is at its brightest.")]
        [Range(0f, 1f)] public float KeyGlowStrength = 0.85f;
        [Tooltip("The Side A / Side B cards, as a fraction of their drawn size.")]
        [Range(0.4f, 1f)] public float SideCardScale = 1f;
        [Tooltip("Title, Settings and end-screen buttons, as a multiple of their drawn size.")]
        [Range(0.7f, 1.25f)] public float ButtonScale = 1f;
    }

    public class DinnerHUD : MonoBehaviour
    {
        /// Set before Build.
        public HudTuning Tuning = new HudTuning();
        RectTransform _sidesHolder, _crustTipArrow;
        Image _promptGlow;

        const float DoneMax = 1.5f;                     // the gauge runs from raw (0) to burnt (1.5 doneness)
        const float WindowLo = 0.62f, WindowHi = 0.8f;  // its red block, when to serve: medium rare
        static readonly Vector2 WideBox = new Vector2(1382f, 216f);    // the dialogue box, facing the table or between shots
        static readonly Vector2 CompactBox = new Vector2(1100f, 150f); // at the pan: clear of the keys (the side cards are up under Serve now)
        static readonly Vector2 SideSize = new Vector2(280f, 404f);
        const float SideGap = 22f, SideBand = 50f;      // clear space over a side card's band (its title sticks up into it); the band
        const float SidesTop = 236f;                    // the side cards hang this far below the top of the screen: under where Serve is

        /// Settings is open: the game is paused (time stopped, sound held). Game input checks this.
        public static bool Paused { get; private set; }

        public event System.Action OnStart, OnQuit, OnServe;
        /// The end screen's buttons: play the level again / go on to the next one.
        public event System.Action OnRetry, OnNext;
        /// A pan key clicked on screen ("H" "F" "S" "B"): the same as pressing it.
        public event System.Action<string> OnKeyPress;

        // the flip lesson: the crust bar of the side in the pan lit up, a tag pointing at it, slow motion at the end
        bool _watchCrust, _crustFull;
        float _slowMo, _ageBase;
        RectTransform _crustTip;
        TextMeshProUGUI _crustTipText;
        CanvasGroup _crustTipGroup;

        TextMeshProUGUI _clock, _day, _round, _doneWord, _cue, _cardTitle, _cardSub, _speaker, _subtitle, _endText, _butterLabel, _continue;
        bool _continueOn;
        CanvasGroup _chrome, _stove, _space, _askRow, _card, _subtitleGroup, _endGroup, _title, _settings;
        RectTransform _roundRect, _cardRect, _doneFill, _gaugeIcon, _flame, _friendsIcon, _panIcon;
        RectTransform _subtitleBox, _speakerTag;
        Image _doneFillImage, _window, _vignette, _speakerTagImage;
        SideCard[] _sides = new SideCard[2];
        Button _startButton, _settingsFirst;
        float _cardUntil, _cueUntil, _cardAlphaTarget, _flash, _doneShown, _pausedTimeScale = 1f;
        bool _chromeOn, _endShowing, _cooking, _facingPan, _askable;
        SteakCooking _steak;

        // storyboard cutscenes, the key Mom is asking for, the edges of an old man's eyes
        CanvasGroup _cutscene, _cutPanelGroup;
        RawImage _cutPanel;
        RectTransform _cutFrame;
        Image _ageVignette;
        readonly Dictionary<string, RectTransform> _keyRows = new Dictionary<string, RectTransform>();
        readonly Dictionary<string, TextMeshProUGUI> _keyLabels = new Dictionary<string, TextMeshProUGUI>();
        RectTransform _serveRect;
        string _highlight = "";
        readonly Dictionary<string, float> _highlightScale = new Dictionary<string, float>();

        // the title's and Settings' buttons: hover or arrow keys select one, which grows and brightens
        readonly List<(Button button, Image face)> _titleButtons = new List<(Button, Image)>();
        readonly List<(Button button, Image face)> _settingsButtons = new List<(Button, Image)>();

        /// The stove HUD in parts that can be held back until they're taught (the tutorial) and then pop in:
        /// "H" "F" "S" "B" (the key rows), "E" (Serve), "Bar" (the Heat gauge), "Sides" (the two side cards).
        class Part
        {
            public readonly List<RectTransform> Rects = new List<RectTransform>();
            public readonly List<CanvasGroup> Groups = new List<CanvasGroup>();
            public bool Shown = true;
            public float ShownAt = -99f;
        }
        readonly Dictionary<string, Part> _parts = new Dictionary<string, Part>();
        public const string AllParts = "H F S B E Bar Sides";

        /// Whether the turn-around key shows: only while there's a table to turn to (the dialogue levels).
        public bool CanTurn = true;

        class SideCard
        {
            public Image Hot, Glow;           // Hot: round the card while its face is in the pan. Glow: behind the crust row, lit for the flip lesson
            public RectTransform Card, CrustRow;
            public RectTransform[] Fill = new RectTransform[3];
            public Image[] FillImage = new Image[3];
            public float[] Shown = new float[3];
            public TextMeshProUGUI Where;
        }

        public void Build(TMP_FontAsset display = null, TMP_FontAsset body = null)
        {
            UIKit.Display = display; UIKit.Body = body;   // qualified: UnityEngine has a Display type
            Paused = false;
            GameSettings.Apply();
            var canvasGo = new GameObject("DinnerHUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            var root = canvasGo.transform;
            EnsureEventSystem();

            _ageVignette = BuildAgeVignette(root);
            _vignette = Panel(Node("Flash", root, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero), new Color(0f, 0f, 0f, 0f), 0f);

            BuildChrome(root);
            BuildStove(root);
            BuildCentreCard(root);
            BuildSubtitles(root);
            BuildEnd(root);
            BuildTitle(root);
            BuildCutscene(root);
            BuildSettings(root);   // over everything
        }

        void OnDestroy()
        {
            // leaving a scene from the pause menu: don't carry the pause into the next one
            if (!Paused) return;
            Paused = false;
            Time.timeScale = 1f;
            AudioListener.pause = false;
        }

        /// Dark, soft edges over the whole view; SetAgeVignette fades them in (and the flip lesson's slow motion).
        static Image BuildAgeVignette(Transform root) => SoftEdges(root, "AgeVignette");

        /// A full-screen image, clear in the middle and dark toward the edges; its colour's alpha sets how dark.
        static Image SoftEdges(Transform parent, string name)
        {
            const int n = 128;
            var tex = new Texture2D(n, n, TextureFormat.Alpha8, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1.35f, Mathf.Sqrt(dx * dx + dy * dy)));
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            tex.SetPixels32(px);
            tex.Apply();
            var img = Panel(Node(name, parent, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero), new Color(0.05f, 0.04f, 0.03f, 0f), 0f);
            img.sprite = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
            return img;
        }

        /// The storyboard: one hand-drawn panel at a time on paper, framed like the sheet it came from.
        void BuildCutscene(Transform root)
        {
            var paper = Node("Cutscene", root, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            Panel(paper, new Color(0.965f, 0.95f, 0.915f), 0f).raycastTarget = true;
            _cutscene = paper.gameObject.AddComponent<CanvasGroup>();
            _cutFrame = At("Frame", paper, new Vector2(0.5f, 0.5f), new Vector2(0f, 24f), new Vector2(1440f, 806f));
            Panel(_cutFrame, new Color(0.42f, 0.45f, 0.62f), 0f);   // the sheet's pale blue rule
            _cutPanelGroup = _cutFrame.gameObject.AddComponent<CanvasGroup>();
            _cutPanel = Node("Panel", _cutFrame, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-6f, -6f)).gameObject.AddComponent<RawImage>();
            _cutPanel.raycastTarget = false;
            var hint = Label(At("Hint", paper, new Vector2(1f, 0f), new Vector2(-70f, 44f), new Vector2(500f, 40f)), "any key ›", 28f, new Color(Ink.r, Ink.g, Ink.b, 0.45f), TextAlignmentOptions.Right, false, FontStyles.Bold);
            hint.rectTransform.pivot = new Vector2(1f, 0f);
            _cutscene.alpha = 0f;
            _cutscene.blocksRaycasts = false;
        }

        static void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;
            var es = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            var module = es.GetComponent<InputSystemUIInputModule>();
            if (module.actionsAsset == null) module.AssignDefaultActions();
        }

        // ------------------------------------------------------------------ always-on chrome: clock, day, round
        void BuildChrome(Transform root)
        {
            var g = Node("Chrome", root, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            _chrome = g.gameObject.AddComponent<CanvasGroup>();
            // the clock, top right: plain white figures with a thin dark edge, as in the kit ("10:30 AM")
            _clock = Lettered(Label(At("Clock", g, new Vector2(1f, 1f), new Vector2(-40f, -20f), new Vector2(400f, 90f)), "7:00 PM", 76f, UIArt.Letter, TextAlignmentOptions.Right), 0.16f, UIArt.Black);
            _day = Lettered(Label(At("Day", g, new Vector2(1f, 1f), new Vector2(-42f, -106f), new Vector2(400f, 46f)), "Friday", 34f, UIArt.Letter, TextAlignmentOptions.Right, false, FontStyles.Bold), 0.2f, UIArt.Black);
            _roundRect = At("Round", g, new Vector2(0f, 1f), new Vector2(32f, -40f), new Vector2(600f, 52f));
            _round = Lettered(Label(_roundRect, "", 40f, UIArt.Letter, TextAlignmentOptions.Left, true));
            _chrome.alpha = 0f;
        }

        // ------------------------------------------------------------------ the stove HUD (the kit's layout)
        void BuildStove(Transform root)
        {
            var g = Node("Stove", root, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            _stove = g.gameObject.AddComponent<CanvasGroup>();

            // Serve, top left: a notebook card with a blue band, its E key on the corner; the card's a button
            // (smaller than on the art sheet, and it grows from its middle: at full size, pulsing from its top-left
            // corner, it ran down over the side cards under it)
            var serveSize = new Vector2(300f, 160f);
            var serve = Node("Serve", g, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0.5f, 0.5f), new Vector2(24f + serveSize.x * 0.5f, -20f - serveSize.y * 0.5f), serveSize);
            _serveRect = serve;
            AddPart("E", serve);
            var serveImg = serve.gameObject.AddComponent<Image>();
            serveImg.sprite = UIArt.Card(serve.sizeDelta, UIArt.Blue, 38f, 0f, 3);
            serveImg.raycastTarget = true;
            var button = serve.gameObject.AddComponent<Button>();
            button.targetGraphic = serveImg;
            var cb = button.colors; cb.highlightedColor = new Color(1f, 0.96f, 0.9f); cb.pressedColor = new Color(0.88f, 0.84f, 0.78f); cb.selectedColor = Color.white; button.colors = cb;
            button.onClick.AddListener(() => OnServe?.Invoke());
            Lettered(Label(Node("Word", serve, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), new Vector2(-16f, 22f), new Vector2(-36f, 0f)), "Serve", 94f, UIArt.Letter, TextAlignmentOptions.Center, true), 0.3f);
            var e = At("Key E", serve, new Vector2(1f, 0f), new Vector2(12f, -8f), new Vector2(64f, 64f));   // on the corner, clear of the cards below
            Panel(e, UIArt.Red, 15f);
            Lettered(Label(Node("Letter", e, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), new Vector2(0f, -2f), Vector2.zero), "E", 54f, UIArt.Letter, TextAlignmentOptions.Center, true), 0.3f);

            // the Heat gauge, top centre: the orange fill creeps up toward the red block (when to serve); the pan
            // hangs under the bar where it reads, its thermometer the needle, its flame as high as the burner's set
            var gauge = At("Heat", g, new Vector2(0.5f, 1f), new Vector2(24f, -52f), new Vector2(800f, 124f));
            AddPart("Bar", gauge);
            Panel(gauge, UIArt.GaugeRim, 26f);
            Panel(Node("Face", gauge, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-10f, -10f)), UIArt.Gauge, 21f);
            var track = Node("Track", gauge, Vector2.zero, new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 16f), new Vector2(-44f, 48f));
            Panel(track, UIArt.Outline, 24f);
            Panel(Node("Shine", track, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-8f, -8f)), UIArt.TrackShine, 20f);
            var inner = Node("Inner", track, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-14f, -14f));
            Panel(inner, UIArt.Track, 17f);
            _window = Panel(Node("Target", inner, new Vector2(WindowLo / DoneMax, 0.14f), new Vector2(WindowHi / DoneMax, 0.86f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero), UIArt.Red, 9f);
            _doneFill = Node("Fill", inner, Vector2.zero, new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(34f, 0f));
            _doneFillImage = Panel(_doneFill, UIArt.Orange, 17f);
            // the pan: placed by its thermometer's tip, which pokes up over the top of the bar at the fill's end
            _gaugeIcon = Node("Pan", inner, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(74f / 104f, 1f - 2.5f / 76f), new Vector2(17f, 10f), new Vector2(104f, 76f));
            _gaugeIcon.localScale = Vector3.one * 1.5f;
            var pan = _gaugeIcon.gameObject.AddComponent<Image>();
            pan.sprite = UIArt.PanThermometer(); pan.raycastTarget = false;
            _flame = Node("Flame", _gaugeIcon, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0.5f, 3f / 46f), new Vector2(74f, -57f), new Vector2(36f, 46f));
            var flame = _flame.gameObject.AddComponent<Image>();
            flame.sprite = UIArt.Flame(); flame.raycastTarget = false;
            // (centred on the letters' midline: Luckiest Guy's tall line box otherwise pushes them up off the screen)
            Lettered(Label(Node("Title", gauge, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(-64f, -6f), new Vector2(330f, 124f)), "Heat", 112f, UIArt.Letter, TextAlignmentOptions.MidlineLeft, true), 0.3f);
            _doneWord = Lettered(Label(Node("Word", gauge, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), new Vector2(-28f, -32f), new Vector2(440f, 46f)), "", 36f, UIArt.Letter, TextAlignmentOptions.Right, false, FontStyles.Bold), 0.24f);

            // the two faces of the steak, bottom left
            // small, under where Serve is (along the bottom they crowded the dialogue); a holder carries the scale, since
            // each card's own is animated as it pops in
            _sidesHolder = Node("Sides", g, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -SidesTop), new Vector2(SideSize.x * 2f + 16f, SideSize.y));
            _sidesHolder.localScale = Vector3.one * Tuning.SideCardScale;
            for (int i = 0; i < 2; i++) _sides[i] = BuildSide(_sidesHolder, i == 0 ? "Side A" : "Side B", new Vector2(i * (SideSize.x + 16f), 0f), i + 1);

            // the flip lesson's pointer: a tag under whichever side is in the pan, aimed up at it
            _crustTip = At("CrustTip", g, new Vector2(0f, 1f), new Vector2(24f + SideSize.x * 0.5f * Tuning.SideCardScale, -TipDrop), new Vector2(320f, 62f));
            _crustTip.pivot = new Vector2(0.5f, 0.5f);
            var tipArrow = _crustTipArrow = At("Arrow", _crustTip, new Vector2(0.5f, 1f), new Vector2(0f, 12f), new Vector2(28f, 28f));
            tipArrow.pivot = new Vector2(0.5f, 0.5f);
            tipArrow.localRotation = Quaternion.Euler(0f, 0f, 45f);   // a diamond, half of it showing over the tag: a pointer
            Panel(tipArrow, UIArt.Orange, 4f);
            Panel(_crustTip, UIArt.Orange, 31f);
            _crustTipText = Lettered(Label(Node("Text", _crustTip, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), new Vector2(0f, -1f), Vector2.zero), "", 36f, UIArt.Letter, TextAlignmentOptions.Center, true), 0.28f);
            _crustTipGroup = _crustTip.gameObject.AddComponent<CanvasGroup>();
            _crustTipGroup.alpha = 0f;

            // pan keys, bottom right: H F S B, pale caps and the kit's lettering
            string[] keys = { "H", "F", "S", "B" }, words = { "Heat", "Flip", "Salt", "Butter" };
            for (int i = 0; i < 4; i++)
            {
                var row = At("Row " + keys[i], g, new Vector2(1f, 0f), new Vector2(-300f, 66f + (3 - i) * 94f), new Vector2(280f, 68f));
                row.pivot = new Vector2(0f, 0.5f);
                var cap = Key(row, keys[i], new Vector2(0f, 0.5f), Vector2.zero, new Vector2(68f, 68f));
                cap.pivot = new Vector2(0f, 0.5f);
                // the key caps click, too
                var capImage = cap.GetComponent<Image>();
                capImage.raycastTarget = true;
                var capButton = cap.gameObject.AddComponent<Button>();
                capButton.targetGraphic = capImage;
                string pressed = keys[i];
                capButton.onClick.AddListener(() =>
                {
                    OnKeyPress?.Invoke(pressed);
                    if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);   // or Enter/Space would press it again
                });
                var label = Lettered(Label(Node("Label", row, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(86f, 2f), new Vector2(210f, 68f)), words[i], 56f, UIArt.Letter, TextAlignmentOptions.Left, true), 0.28f);
                if (i == 3) _butterLabel = label;
                _keyRows[keys[i]] = row;
                _keyLabels[keys[i]] = label;
                AddPart(keys[i], row);
            }

            // the table's question, shown instead of the pan keys while you're facing them
            var ask = At("Ask", root, new Vector2(1f, 0.5f), new Vector2(-372f, -84f), new Vector2(340f, 60f));   // under the Space key, clear of the dialogue box
            ask.pivot = new Vector2(0f, 0.5f);
            _askRow = ask.gameObject.AddComponent<CanvasGroup>();
            Key(ask, "Q", new Vector2(0f, 0.5f), Vector2.zero, new Vector2(60f, 60f)).pivot = new Vector2(0f, 0.5f);
            Lettered(Label(Node("Label", ask, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(76f, 2f), new Vector2(270f, 60f)), "What was that?", 40f, UIArt.Letter, TextAlignmentOptions.Left, true), 0.28f);
            _askRow.alpha = 0f;

            // turn around: friends (or, facing them, the pan) over a Space key
            var space = At("Space", root, new Vector2(1f, 0.5f), new Vector2(-142f, 55f), new Vector2(150f, 176f));
            space.pivot = new Vector2(0.5f, 0.5f);
            _space = space.gameObject.AddComponent<CanvasGroup>();
            _friendsIcon = FriendsIcon(space, new Vector2(0.5f, 1f), Vector2.zero, 88f);
            _panIcon = PanIcon(space, new Vector2(0.5f, 1f), Vector2.zero, 88f);
            Key(space, "Space", new Vector2(0.5f, 0f), Vector2.zero, new Vector2(140f, 58f));

            _cue = Lettered(Label(At("Cue", root, Vector2.zero, new Vector2(24f, 250f), new Vector2(760f, 46f)), "", 34f, UIArt.Letter, TextAlignmentOptions.Left, false, FontStyles.Bold | FontStyles.Italic), 0.24f);
            _cue.rectTransform.pivot = new Vector2(0f, 0.5f);

            _stove.alpha = 0f; _space.alpha = 0f;
            _stove.interactable = false; _stove.blocksRaycasts = false;
        }

        /// A side of the steak on a sheet of notebook paper with a red band: salt, butter and crust written on its
        /// lines (an icon and a bar each), and where that face is.
        SideCard BuildSide(Transform parent, string title, Vector2 pos, int seed)
        {
            var c = new SideCard();
            var card = Node(title, parent, Vector2.zero, Vector2.zero, new Vector2(0.5f, 0.5f), pos + SideSize * 0.5f, SideSize);   // pops from its middle
            AddPart("Sides", card);
            // under the paper: an orange glow round it while this face is down in the pan
            c.Hot = Panel(Node("Hot", card, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), new Vector2(0f, -SideGap * 0.5f), new Vector2(20f, 20f - SideGap)), new Color(UIArt.Orange.r, UIArt.Orange.g, UIArt.Orange.b, 0f), 32f);
            var paper = Node("Paper", card, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero).gameObject.AddComponent<Image>();
            paper.sprite = UIArt.Card(SideSize, UIArt.Red, SideBand, SideGap, seed);
            paper.raycastTarget = false;
            Lettered(Label(Node("Title", card, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -SideGap - 6f), new Vector2(0f, 96f)), title, 78f, UIArt.Letter, TextAlignmentOptions.Center, true), 0.3f);
            c.Card = card;
            float under = SideGap + SideBand;   // the band's bottom, from the card's top; the rules run every 52 from 38 under it
            for (int r = 0; r < 3; r++)
            {
                float y = -(under + 64f + r * 52f);   // between two rules
                if (r == 2)   // the crust row's glow sits behind it, a little bigger all round
                    c.Glow = Panel(Node("CrustGlow", card, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(10f, y), new Vector2(262f, 58f)), new Color(UIKit.Heat.r, UIKit.Heat.g, UIKit.Heat.b, 0f), 26f);
                var row = Node("Row", card, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(10f, y), new Vector2(240f, 46f));
                if (r == 2) c.CrustRow = row;   // centred, so it grows in place
                var iconAt = new Vector2(2f, 0f);
                if (r == 0) SaltIcon(row, new Vector2(0f, 0.5f), iconAt, 44f);
                else if (r == 1) ButterIcon(row, new Vector2(0f, 0.5f), iconAt, 44f);
                else SteakIcon(row, new Vector2(0f, 0.5f), iconAt, 44f);
                var trackRt = Node("Track", row, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(54f, 0f), new Vector2(180f, 28f));
                Panel(trackRt, UIArt.Outline, 14f);
                var trackInner = Node("Inner", trackRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-7f, -7f));
                Panel(trackInner, UIArt.TrackShine, 11f);
                c.Fill[r] = Node("Fill", trackInner, Vector2.zero, new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);
                c.FillImage[r] = Panel(c.Fill[r], UIArt.Red, 11f);
            }
            c.Where = Label(Node("Where", card, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(12f, -(under + 64f + 3 * 52f + 2f)), new Vector2(240f, 42f)), "", 32f, UIArt.Writing, TextAlignmentOptions.Center, false, FontStyles.Bold);
            return c;
        }

        // ------------------------------------------------------------------ centre card, subtitles, end, title
        void BuildCentreCard(Transform root)
        {
            _cardRect = At("Card", root, new Vector2(0.5f, 0.5f), new Vector2(0f, 120f), new Vector2(1300f, 220f));
            var img = _cardRect.gameObject.AddComponent<Image>();
            img.sprite = UIArt.PlainPaper(); img.type = Image.Type.Sliced; img.raycastTarget = false;
            _card = _cardRect.gameObject.AddComponent<CanvasGroup>();
            _cardTitle = Lettered(Label(Node("Title", _cardRect, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), new Vector2(0f, 38f), new Vector2(-60f, -110f)), "", 68f, UIArt.Letter, TextAlignmentOptions.Center, true), 0.3f);
            _cardSub = Label(Node("Sub", _cardRect, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), new Vector2(0f, -46f), new Vector2(-70f, -120f)), "", 34f, UIArt.Writing, TextAlignmentOptions.Center, false, FontStyles.Bold);
            _cardSub.textWrappingMode = TextWrappingModes.Normal;
            _card.alpha = 0f;
        }

        void BuildSubtitles(Transform root)
        {
            // a wide sheet of the paper along the bottom, the speaker's name on a tag in their colour over its corner
            _subtitleBox = At("Dialogue", root, new Vector2(0.5f, 0f), new Vector2(0f, 64f), WideBox);
            _subtitleBox.pivot = new Vector2(0.5f, 0f);
            var box = _subtitleBox.gameObject.AddComponent<Image>();
            box.sprite = UIArt.PlainPaper(); box.type = Image.Type.Sliced; box.raycastTarget = false;
            _subtitleGroup = _subtitleBox.gameObject.AddComponent<CanvasGroup>();
            _speakerTag = Node("Tag", _subtitleBox, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(-44f, 0f), new Vector2(240f, 80f));
            _speakerTagImage = Panel(_speakerTag, UIArt.Red, 22f);
            _speaker = Lettered(Label(Node("Name", _speakerTag, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), new Vector2(0f, -2f), Vector2.zero), "", 54f, UIArt.Letter, TextAlignmentOptions.Center, true), 0.3f);
            // behind the words: the glow under a key prompt ("press F") in the line, placed each frame
            _promptGlow = Panel(Node("PromptGlow", _subtitleBox, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(10f, 10f)), new Color(1f, 1f, 1f, 0f), 16f);
            _subtitle = Label(Node("Line", _subtitleBox, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), new Vector2(0f, -8f), new Vector2(-140f, -70f)), "", 44f, UIArt.Writing, TextAlignmentOptions.Center, false, FontStyles.Bold);
            _subtitle.enableAutoSizing = true; _subtitle.fontSizeMin = 28f; _subtitle.fontSizeMax = 44f;
            _subtitle.textWrappingMode = TextWrappingModes.Normal;
            // the tutorial's lines wait for you: this, softly pulsing, in the box's corner
            _continue = Label(Node("Continue", _subtitleBox, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-24f, 6f), new Vector2(320f, 30f)), "click to continue ›", 22f, UIArt.Writing, TextAlignmentOptions.BottomRight, false, FontStyles.Bold);
            _continue.alpha = 0f;
            _subtitleGroup.alpha = 0f;
        }

        void BuildEnd(Transform root)
        {
            var end = Node("End", root, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            Panel(end, new Color(0.13f, 0.1f, 0.08f, 0.74f), 0f);   // the close-up of the stove shows through
            SoftEdges(end, "Edges").color = new Color(0.05f, 0.04f, 0.03f, 0.6f);
            _endGroup = end.gameObject.AddComponent<CanvasGroup>();
            _endText = Label(Node("Text", end, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), new Vector2(0f, 50f), new Vector2(-300f, -260f)), "", 30f, Cream, TextAlignmentOptions.Center);
            _endText.textWrappingMode = TextWrappingModes.Normal;
            // the buttons along the bottom: do it again, and (when there's a next level) years later
            var size = new Vector2(400f, 92f);
            _retry = KitButton(end, "Do it again", new Vector2(0.5f, 0f), new Vector2(-224f, 110f), size, () => OnRetry?.Invoke());
            _next = KitButton(end, "Years later", new Vector2(0.5f, 0f), new Vector2(224f, 110f), size, () => OnNext?.Invoke());
            _retryLabel = _retry.button.GetComponentInChildren<TextMeshProUGUI>();
            _endButtons.Add(_retry); _endButtons.Add(_next);
            _retry.button.gameObject.SetActive(false); _next.button.gameObject.SetActive(false);
            _endGroup.alpha = 0f;
            _endGroup.blocksRaycasts = false;
        }

        (Button button, Image face) _retry, _next;
        TextMeshProUGUI _retryLabel;
        readonly List<(Button button, Image face)> _endButtons = new List<(Button, Image)>();

        /// The end screen's buttons: `retry` ("Do it again", or "Try again" after a fail) and `next` ("Years later"),
        /// centred between them when there's only the one.
        void ShowEndButtons(bool next, string retryWord)
        {
            _retryLabel.text = retryWord;
            _retry.button.gameObject.SetActive(true);
            _next.button.gameObject.SetActive(next);
            ((RectTransform)_retry.button.transform).anchoredPosition = new Vector2(next ? -224f : 0f, 110f);
            _retry.button.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnRight = next ? _next.button : null, selectOnLeft = next ? _next.button : null };
            _next.button.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnRight = _retry.button, selectOnLeft = _retry.button };
            _endGroup.blocksRaycasts = _endGroup.interactable = true;
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject((next ? _next : _retry).button.gameObject);
        }

        /// No safety net: the steak's ruined. The level stops on this, with Try again.
        public void ShowFail(string heading, string line)
        {
            _endText.text = "<size=64><b><color=#E2574C>" + heading + "</color></b></size>\n<size=30><i>" + line + "</i></size>";
            _endGroup.alpha = 0f;
            _endShowing = true;
            ClearSubtitle();
            ShowEndButtons(false, "Try again");
        }

        void BuildTitle(Transform root)
        {
            var bg = Node("TitleScreen", root, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            // behind it, a close-up of steaks in the pan: only lightly dimmed, darker toward the edges where the words are
            Panel(bg, new Color(0.09f, 0.07f, 0.06f, 0.28f), 0f).raycastTarget = true;
            SoftEdges(bg, "Edges").color = new Color(0.05f, 0.04f, 0.03f, 0.85f);
            _title = bg.gameObject.AddComponent<CanvasGroup>();
            // the name across the top (it shrinks to fit a narrow window), the buttons along the bottom: the steak's the middle
            var name = Lettered(Label(Node("Name", bg, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -70f), new Vector2(-160f, 220f)), "Everything Is At Steak", 150f, UIArt.Letter, TextAlignmentOptions.Center, true), 0.3f);
            name.enableAutoSizing = true; name.fontSizeMin = 60f; name.fontSizeMax = 150f;
            var size = new Vector2(380f, 96f);
            var start = KitButton(bg, "Start Game", new Vector2(0.5f, 0f), new Vector2(0f, 296f), size, () => OnStart?.Invoke());
            var settings = KitButton(bg, "Settings", new Vector2(0.5f, 0f), new Vector2(0f, 180f), size, () => OpenSettings(true));
            var quit = KitButton(bg, "Quit Game", new Vector2(0.5f, 0f), new Vector2(0f, 64f), size, () => OnQuit?.Invoke());
            _startButton = start.button;
            _titleButtons.Add(start); _titleButtons.Add(settings); _titleButtons.Add(quit);
            Chain(_titleButtons);
            ShowTitle(false);
        }

        /// Up and down move through `buttons` in order, round from the last to the first.
        static void Chain(List<(Button button, Image face)> buttons)
        {
            for (int i = 0; i < buttons.Count; i++)
                buttons[i].button.navigation = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnUp = buttons[(i + buttons.Count - 1) % buttons.Count].button,
                    selectOnDown = buttons[(i + 1) % buttons.Count].button,
                };
        }

        // ------------------------------------------------------------------ Settings (Esc): the kit's green card
        void BuildSettings(Transform root)
        {
            var dim = Node("Settings", root, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            Panel(dim, new Color(0.05f, 0.04f, 0.03f, 0.55f), 0f).raycastTarget = true;   // and nothing under it takes clicks
            _settings = dim.gameObject.AddComponent<CanvasGroup>();
            var size = new Vector2(500f, 706f);
            var card = At("Card", dim, new Vector2(0.5f, 0.5f), new Vector2(0f, -6f), size);
            var paper = card.gameObject.AddComponent<Image>();
            paper.sprite = UIArt.Card(size, UIArt.Green, 82f, 0f, 5);
            paper.raycastTarget = true;
            Lettered(Label(Node("Title", card, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -44f), new Vector2(0f, 96f)), "Settings", 86f, UIArt.Letter, TextAlignmentOptions.Center, true), 0.3f);
            var buttonSize = new Vector2(372f, 90f);
            // Resume first (and selected): back exactly where you were, time, sound and keys as they were
            var resume = KitButton(card, "Resume", new Vector2(0.5f, 1f), new Vector2(14f, -150f), buttonSize, () => OpenSettings(false));
            var menu = KitButton(card, "Menu", new Vector2(0.5f, 1f), new Vector2(14f, -258f), buttonSize, GoToMenu);
            var exit = KitButton(card, "Exit Game", new Vector2(0.5f, 1f), new Vector2(14f, -366f), buttonSize, QuitGame);
            _settingsButtons.Add(resume); _settingsButtons.Add(menu); _settingsButtons.Add(exit);
            _settingsFirst = resume.button;
            var music = SettingSlider(card, "Music", -462f, GameSettings.Music, v => GameSettings.Music = v);
            var sfx = SettingSlider(card, "Sound Effects", -566f, GameSettings.Sfx, v => GameSettings.Sfx = v);
            // the arrow keys: down through the buttons and the sliders (left and right then set a slider)
            resume.button.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnDown = menu.button, selectOnUp = sfx };
            menu.button.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnDown = exit.button, selectOnUp = resume.button };
            exit.button.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnDown = music, selectOnUp = menu.button };
            music.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnDown = sfx, selectOnUp = exit.button };
            sfx.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnDown = resume.button, selectOnUp = music };
            _settings.alpha = 0f;
            _settings.blocksRaycasts = _settings.interactable = false;
        }

        /// A label on the paper and its slider under it: a dark track, pale to the left of a green handle.
        static Slider SettingSlider(RectTransform card, string label, float y, float value, UnityEngine.Events.UnityAction<float> onChange)
        {
            Lettered(Label(Node(label + " Label", card, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(14f, y), new Vector2(372f, 56f)), label, 48f, Color.white, TextAlignmentOptions.Left, true), 0.24f, UIArt.Black);
            var rt = Node(label + " Slider", card, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(14f, y - 50f), new Vector2(372f, 46f));
            var trackRt = Node("Track", rt, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(0f, 24f));
            var trackImg = Panel(trackRt, UIArt.Black, 12f);
            trackImg.raycastTarget = true;   // a click anywhere along it sets it
            Panel(Node("Inner", trackRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-6f, -6f)), UIArt.Dark, 9f);
            var fillArea = Node("Fill Area", rt, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(0f, 24f));
            var fill = Node("Fill", fillArea, Vector2.zero, new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);
            Panel(fill, UIArt.Black, 12f);
            Panel(Node("Inner", fill, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-6f, -6f)), UIArt.Edge, 9f);
            var slideArea = Node("Handle Slide Area", rt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-26f, 0f));
            var handle = Node("Handle", slideArea, Vector2.zero, new Vector2(0f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(26f, 0f));
            var handleImg = Panel(handle, UIArt.Black, 8f);
            handleImg.raycastTarget = true;
            Panel(Node("Face", handle, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-7f, -7f)), UIArt.Green, 5f);
            var s = rt.gameObject.AddComponent<Slider>();
            s.fillRect = fill; s.handleRect = handle; s.targetGraphic = handleImg;
            s.direction = Slider.Direction.LeftToRight;
            s.minValue = 0f; s.maxValue = 1f;
            var colors = s.colors; colors.highlightedColor = new Color(0.85f, 1f, 0.9f); colors.selectedColor = new Color(0.85f, 1f, 0.9f); s.colors = colors;
            s.SetValueWithoutNotify(value);
            s.onValueChanged.AddListener(onChange);
            return s;
        }

        void OpenSettings(bool on)
        {
            if (on == Paused) return;
            Paused = on;
            if (on) { _pausedTimeScale = Time.timeScale; Time.timeScale = 0f; }
            else Time.timeScale = _pausedTimeScale;
            AudioListener.pause = on;
            _settings.alpha = on ? 1f : 0f;
            _settings.blocksRaycasts = _settings.interactable = on;
            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(on ? _settingsFirst.gameObject : _title.alpha > 0.5f ? _startButton.gameObject : null);
        }

        /// Menu: back to the title (the first scene), or just close if that's where we are.
        void GoToMenu()
        {
            bool onTitle = _title.alpha > 0.5f;
            OpenSettings(false);
            if (onTitle) return;
            Time.timeScale = 1f;
            SceneManager.LoadScene(0);
        }

        static void QuitGame()
        {
            Paused = false;
            Time.timeScale = 1f;
            AudioListener.pause = false;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        /// The selected button (mouse over it, or the arrow keys) of whichever set is up grows a little and brightens.
        void UpdateButtons(float dt)
        {
            var set = Paused ? _settingsButtons : _title.alpha > 0.01f ? _titleButtons : _endShowing ? _endButtons : null;
            if (set == null || EventSystem.current == null) return;
            // moving the mouse over a button selects it, so there's only ever one highlighted (arrow keys still work)
            var mouse = UnityEngine.InputSystem.Mouse.current;
            bool moved = mouse != null && mouse.delta.ReadValue().sqrMagnitude > 0.01f;
            foreach (var t in set)
            {
                if (!t.button.gameObject.activeInHierarchy) continue;
                bool hovered = moved && RectTransformUtility.RectangleContainsScreenPoint((RectTransform)t.button.transform, mouse.position.ReadValue());
                if (hovered && EventSystem.current.currentSelectedGameObject != t.button.gameObject) EventSystem.current.SetSelectedGameObject(t.button.gameObject);
            }
            foreach (var t in set)
            {
                bool on = EventSystem.current.currentSelectedGameObject == t.button.gameObject;
                t.button.transform.localScale = Vector3.Lerp(t.button.transform.localScale, Vector3.one * ((on ? 1.07f : 1f) * Tuning.ButtonScale), 1f - Mathf.Exp(-dt * 14f));
                t.face.color = on ? Color.Lerp(UIArt.Green, Color.white, 0.2f) : UIArt.Green;
            }
        }

        // ------------------------------------------------------------------ API
        public void ShowTitle(bool on)
        {
            _title.alpha = on ? 1f : 0f;
            _title.interactable = on;
            _title.blocksRaycasts = on;
            if (on && EventSystem.current != null) EventSystem.current.SetSelectedGameObject(_startButton.gameObject);
        }

        public void SetChrome(bool on) { _chromeOn = on; }
        public void SetRound(string text) { _round.text = text; }
        public void SetClock(string time, string day) { _clock.text = time; _day.text = day; }

        /// The stove HUD, every frame: shown while cooking; the pan half only while you face the pan.
        public void SetStove(bool cooking, bool facingPan, bool askable, SteakCooking s)
        {
            _cooking = cooking; _facingPan = facingPan; _askable = askable; _steak = s;
        }

        /// `y`: the card's height on screen; raise it (300) when the middle of the shot matters.
        public void ShowCard(string title, string sub, float seconds, float y = 120f)
        {
            _cardRect.anchoredPosition = new Vector2(0f, y);
            _cardTitle.text = title; _cardSub.text = sub;
            _cardUntil = Time.time + seconds; _cardAlphaTarget = 1f;
        }

        public void HideCard() { _cardUntil = 0f; }

        public void SetSubtitle(string speaker, Color speakerColor, string text, bool muffled)
        {
            // muffled (you're at the pan): no name, just faint dots
            _speaker.text = muffled ? "" : speaker;
            _speakerTag.gameObject.SetActive(!muffled && !string.IsNullOrEmpty(speaker));
            _speakerTagImage.color = Color.Lerp(speakerColor, UIArt.Outline, 0.12f);
            _subtitle.text = text;
            _subtitle.color = muffled ? new Color(UIArt.Writing.r, UIArt.Writing.g, UIArt.Writing.b, 0.6f) : UIArt.Writing;
            _subtitleGroup.alpha = 1f;
        }

        public void ClearSubtitle() { _subtitleGroup.alpha = 0f; }

        /// The line on screen waits for a click (the tutorial): say so in the dialogue box's corner.
        public void ShowContinue(bool on) { _continueOn = on; }

        /// A cue from the pan while you're facing the other way.
        public void PanCue(string cue, float seconds = 1.6f) { _cue.text = cue; _cueUntil = Time.time + seconds; }

        public void Flash(float strength = 0.35f) { _flash = strength; }

        /// Pulse one of the pan keys (H, F, S, B) or Serve (E): the one Mom is asking for. "" for none.
        public void HighlightKey(string key) { _highlight = key ?? ""; }

        void AddPart(string name, RectTransform rt)
        {
            if (!_parts.TryGetValue(name, out var p)) _parts[name] = p = new Part();
            p.Rects.Add(rt);
            var cg = rt.gameObject.GetComponent<CanvasGroup>();
            p.Groups.Add(cg != null ? cg : rt.gameObject.AddComponent<CanvasGroup>());
        }

        /// Which parts of the stove HUD are up from the start, space-separated from AllParts ("H F S B E Bar Sides").
        /// The rest stay hidden until Reveal.
        public void ShowOnly(string parts)
        {
            var keep = new HashSet<string>((parts ?? "").Split(new[] { ' ', ',' }, System.StringSplitOptions.RemoveEmptyEntries));
            foreach (var kv in _parts) { kv.Value.Shown = keep.Contains(kv.Key); kv.Value.ShownAt = -99f; }
        }

        /// Bring a held-back part in, with a pop. Nothing happens if it's already up.
        public void Reveal(string part)
        {
            if (string.IsNullOrEmpty(part) || !_parts.TryGetValue(part, out var p) || p.Shown) return;
            p.Shown = true;
            p.ShownAt = Time.time;
        }

        /// 0..1: how dark the edges of the view are (the elder's eyes).
        public void SetAgeVignette(float strength) { _ageBase = Mathf.Clamp01(strength); }

        /// The flip lesson: light up the crust bar of whichever side is in the pan and point a tag at it.
        public void WatchCrust(bool on) { _watchCrust = on; if (!on) _crustFull = false; }

        /// ... and when that bar's full: the tag says so and the bar throbs.
        public void CrustFull(bool full) { _crustFull = full; }

        /// 0..1: how far into slow motion the game is (the edges darken with it).
        public void SetSlowMo(float amount) { _slowMo = Mathf.Clamp01(amount); }

        /// The storyboard panels one after another on paper, each fading in with a slow push, `seconds` apiece.
        /// Any key (or a click) moves on to the next one.
        public System.Collections.IEnumerator PlayCutscene(Texture2D[] panels, float seconds)
        {
            if (panels == null || panels.Length == 0) yield break;
            _cutscene.blocksRaycasts = true;
            _cutPanelGroup.alpha = 0f;
            while (_cutscene.alpha < 1f) { _cutscene.alpha = Mathf.MoveTowards(_cutscene.alpha, 1f, Time.deltaTime * 4f); yield return null; }
            foreach (var tex in panels)
            {
                if (tex == null) continue;
                _cutPanel.texture = tex;
                // fit the frame to the drawing, inside a 1440 x 806 box
                float aspect = tex.height > 0 ? tex.width / (float)tex.height : 16f / 9f;
                _cutFrame.sizeDelta = aspect >= 1440f / 806f ? new Vector2(1440f, 1440f / aspect) : new Vector2(806f * aspect, 806f);
                for (float t = 0f; t < seconds; t += Time.deltaTime)
                {
                    _cutPanelGroup.alpha = Mathf.Clamp01(t / 0.45f);
                    _cutFrame.localScale = Vector3.one * Mathf.Lerp(1f, 1.035f, t / seconds);
                    if (t > 0.3f && SkipPressed()) break;
                    yield return null;
                }
                while (_cutPanelGroup.alpha > 0f) { _cutPanelGroup.alpha = Mathf.MoveTowards(_cutPanelGroup.alpha, 0f, Time.deltaTime * 4f); yield return null; }
            }
            while (_cutscene.alpha > 0f) { _cutscene.alpha = Mathf.MoveTowards(_cutscene.alpha, 0f, Time.deltaTime * 2.5f); yield return null; }
            _cutscene.blocksRaycasts = false;
        }

        static bool SkipPressed()
        {
            if (Paused) return false;
            var kb = UnityEngine.InputSystem.Keyboard.current;
            var mouse = UnityEngine.InputSystem.Mouse.current;
            return (kb != null && kb.anyKey.wasPressedThisFrame && !kb.escapeKey.wasPressedThisFrame) || (mouse != null && mouse.leftButton.wasPressedThisFrame);
        }

        /// The card after each plated steak, above the plate in the overhead shot.
        public void ShowRating(int round, int total, SteakReport r, float seconds)
        {
            string grade = r.Score >= 85 ? "<color=#7FD38A>" : r.Score >= 60 ? "<color=#FBB03B>" : "<color=#E2574C>";
            ShowCard("Steak " + round + " of " + total + "     " + grade + r.Score + " / 100</color>", r.Summary, seconds);
            _cardRect.anchoredPosition = new Vector2(0f, 300f);
        }

        /// The end of a level: its heading and line, the steaks, the moments at the table (dialogue levels only),
        /// and on the last level the whole life, one line per level played.
        public void ShowEnd(string heading, string line, List<SteakReport> reports, List<Beat> caught, List<Beat> missed, bool hasNext, IList<LifeLog.Entry> life = null)
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("<size=56><b><color=#E0B05E>" + heading + "</color></b></size>");
            if (!string.IsNullOrEmpty(line)) sb.AppendLine("<size=26><i>" + line + "</i></size>");
            sb.AppendLine();
            int sum = 0;
            sb.AppendLine("<b><color=#E0B05E>THE STEAKS</color></b>");
            sb.Append("<size=26>");
            for (int i = 0; i < reports.Count; i++)
            {
                sum += reports[i].Score;
                sb.AppendLine((i + 1) + "   <b>" + reports[i].Score + "</b>   <alpha=#B0>" + reports[i].Summary + "<alpha=#FF>");
            }
            if (reports.Count > 1) sb.AppendLine("<alpha=#80>average " + Mathf.RoundToInt(sum / (float)reports.Count) + " / 100<alpha=#FF>");
            sb.AppendLine("</size>");
            if (caught != null && missed != null && caught.Count + missed.Count > 0)
            {
                sb.AppendLine("<b><color=#E0B05E>THE EVENING</color></b>   " + caught.Count + " / " + (caught.Count + missed.Count) + " moments you were there for");
                sb.Append("<size=26>");
                foreach (var b in caught) sb.AppendLine("<color=#8FBF8A>there</color>   " + b.Title);
                foreach (var b in missed) sb.AppendLine("<color=#D07A80>missed</color>   " + b.Title + "  <alpha=#70>— \"" + b.BrushOff + "\"<alpha=#FF>");
                sb.AppendLine("</size>");
            }
            if (life != null && life.Count > 1)
            {
                sb.AppendLine("<b><color=#E0B05E>A LIFE IN STEAKS</color></b>");
                sb.Append("<size=26>");
                foreach (var e in life) sb.AppendLine("age " + e.Age + "   <alpha=#B0>" + e.Place.ToLower() + "<alpha=#FF>   <b>" + e.Average + "</b>");
                sb.AppendLine("</size>");
            }
            _endText.text = sb.ToString();
            _endGroup.alpha = 0f;
            _endShowing = true;
            ClearSubtitle();
            ShowEndButtons(hasNext, "Do it again");   // the R and N keys still work too
        }

        // ------------------------------------------------------------------ per frame
        void Update()
        {
            float dt = Time.unscaledDeltaTime;   // the HUD keeps real time, slow motion or paused
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) OpenSettings(!Paused);

            if (Time.time > _cardUntil) _cardAlphaTarget = 0f;
            _card.alpha = Mathf.MoveTowards(_card.alpha, _cardAlphaTarget, dt * (_cardAlphaTarget > 0f ? 2.5f : 2f));
            if (_endShowing) _endGroup.alpha = Mathf.MoveTowards(_endGroup.alpha, 1f, dt * 0.6f);
            _chrome.alpha = Mathf.MoveTowards(_chrome.alpha, _chromeOn && !_endShowing ? 1f : 0f, dt * 2f);
            _flash = Mathf.MoveTowards(_flash, 0f, dt * 1.5f);
            _vignette.color = new Color(0f, 0f, 0f, _flash);
            _ageVignette.color = new Color(0.05f, 0.04f, 0.03f, Mathf.Max(_ageBase, 0.8f * _slowMo));
            UpdateButtons(dt);

            bool atPan = _cooking && _facingPan && !_endShowing;
            _stove.alpha = Mathf.MoveTowards(_stove.alpha, atPan ? 1f : 0f, dt * 5f);
            _stove.interactable = _stove.blocksRaycasts = atPan;
            _space.alpha = Mathf.MoveTowards(_space.alpha, _cooking && CanTurn && !_endShowing ? 1f : 0f, dt * 5f);
            // parts held back until they're taught fade in and pop (big, then settling); the key Mom is asking for
            // breathes, its word lit orange
            float pulse = 1f + 0.14f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 4.5f));
            foreach (var kv in _parts)
            {
                var p = kv.Value;
                float age = Time.time - p.ShownAt;
                float alpha = p.Shown ? Mathf.Clamp01(age / 0.3f) : 0f;
                // a key cap pops in big and pulses hard; the big pieces (Serve, the side cards, the gauge) a third as
                // much, or they jump across their neighbours
                float punch = kv.Key.Length == 1 && kv.Key != "E" ? 1f : 0.35f;
                float pop = p.Shown && age < 0.5f ? 1f + 0.35f * punch * (1f - Mathf.SmoothStep(0f, 1f, age / 0.5f)) : 1f;
                bool lit = atPan && kv.Key == _highlight;
                if (!_highlightScale.TryGetValue(kv.Key, out float hs)) hs = 1f;
                hs = Mathf.Lerp(hs, lit ? 1f + (pulse - 1f) * punch : 1f, 1f - Mathf.Exp(-dt * 16f));
                _highlightScale[kv.Key] = hs;
                foreach (var cg in p.Groups) { cg.alpha = alpha; cg.interactable = cg.blocksRaycasts = p.Shown; }
                foreach (var r in p.Rects) r.localScale = Vector3.one * (hs * pop);
                if (_keyLabels.TryGetValue(kv.Key, out var label)) label.color = lit ? Tuning.KeyGlow : UIArt.Letter;
            }
            _askRow.alpha = Mathf.MoveTowards(_askRow.alpha, _cooking && !_facingPan && _askable ? 1f : 0f, dt * 5f);
            var box = atPan ? CompactBox : WideBox;
            _subtitleBox.sizeDelta = Vector2.Lerp(_subtitleBox.sizeDelta, box, 1f - Mathf.Exp(-dt * 10f));
            _continue.alpha = _continueOn ? 0.5f + 0.4f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 3f)) : 0f;
            _friendsIcon.gameObject.SetActive(_facingPan);
            _panIcon.gameObject.SetActive(!_facingPan);
            // the round sits where Serve is until there's a Serve card to make room for
            bool serveUp = _stove.alpha > 0.5f && _parts["E"].Shown;
            bool sidesUp = _stove.alpha > 0.5f && _parts["Sides"].Shown;
            float roundY = sidesUp ? -(SidesTop + SideSize.y * Tuning.SideCardScale + 30f) : serveUp ? -244f : -40f;
            _roundRect.anchoredPosition = Vector2.Lerp(_roundRect.anchoredPosition, new Vector2(32f, roundY), 1f - Mathf.Exp(-dt * 10f));
            _round.alpha = _watchCrust ? 0f : 1f;   // the flip lesson's tag is there
            UpdatePromptGlow();

            if (Time.time > _cueUntil) _cue.text = "";
            if (_steak == null) return;
            if (_cue.text.Length == 0 || Time.time > _cueUntil)
                _cue.text = !atPan ? "" : _steak.Smoking ? "<color=#FF9A6B>it's smoking</color>" : Time.time - _steak.LastEventTime < 2.5f ? _steak.LastEvent : "";
            UpdateDoneness(dt);
            UpdateSides(dt);
            _cue.alpha = _watchCrust ? 0f : 1f;   // the flip lesson's tag takes the cue's place over the cards
            _butterLabel.text = _steak.ButterIn ? "Baste" : "Butter";
        }

        /// How far below the top of the screen the flip lesson's tag sits: just under the side cards.
        float TipDrop => SidesTop + SideSize.y * Tuning.SideCardScale + 52f;

        /// A key prompt in the line on screen (Coach marks it as a link: "press F") gets a glow behind it, pulsing in
        /// the lit key's colour. Plain lines have no link, so nothing glows.
        void UpdatePromptGlow()
        {
            float alpha = 0f;
            var info = _subtitle.textInfo;
            if (_subtitleGroup.alpha > 0.5f && info != null && info.linkCount > 0 && _subtitle.text.Contains("<link"))
            {
                var link = info.linkInfo[0];
                Vector3 min = new Vector3(float.MaxValue, float.MaxValue, 0f), max = new Vector3(float.MinValue, float.MinValue, 0f);
                bool any = false;
                for (int i = 0; i < link.linkTextLength; i++)
                {
                    int ci = link.linkTextfirstCharacterIndex + i;
                    if (ci >= info.characterCount) break;
                    var ch = info.characterInfo[ci];
                    if (!ch.isVisible) continue;
                    min = Vector3.Min(min, ch.bottomLeft); max = Vector3.Max(max, ch.topRight); any = true;
                }
                if (any)
                {
                    var rt = _promptGlow.rectTransform;
                    var centre = _subtitleBox.InverseTransformPoint(_subtitle.transform.TransformPoint((min + max) * 0.5f));
                    float pulse = Mathf.Abs(Mathf.Sin(Time.unscaledTime * 4.5f));   // in time with the lit key
                    rt.localPosition = new Vector3(centre.x, centre.y, 0f);
                    rt.sizeDelta = new Vector2(max.x - min.x + 30f, max.y - min.y + 14f) * (1f + 0.06f * pulse);
                    alpha = Tuning.KeyGlowStrength * (0.55f + 0.45f * pulse);
                }
            }
            _promptGlow.color = new Color(Tuning.KeyGlow.r, Tuning.KeyGlow.g, Tuning.KeyGlow.b, alpha);
        }

        void UpdateDoneness(float dt)
        {
            float d = _steak.HasSteaks ? _steak.Doneness : 0f;
            _doneShown = Mathf.Lerp(_doneShown, d, 1f - Mathf.Exp(-dt * 6f));
            float width = ((RectTransform)_doneFill.parent).rect.width;
            float reach = Mathf.Max(34f, width * Mathf.Clamp01(_doneShown / DoneMax));
            _doneFill.sizeDelta = new Vector2(reach, 0f);
            // orange while it's cooking toward the red block; browner once it's past it
            _doneFillImage.color = _doneShown <= WindowHi ? UIArt.Orange : _doneShown < 1.15f ? Color.Lerp(UIArt.Orange, UIKit.Burnt, 0.45f) : UIKit.Burnt;
            _gaugeIcon.anchoredPosition = new Vector2(reach - 17f, 10f);   // the needle at the fill's rounded end
            // the red block throbs while the steak's in it: serve now
            bool ready = _doneShown >= WindowLo && _doneShown <= WindowHi;
            float throb = ready ? 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 6f) : 0f;
            _window.color = Color.Lerp(UIArt.Red, new Color(1f, 0.42f, 0.36f), throb * 0.65f);
            _doneWord.text = _steak.HasSteaks ? SteakCooking.DonenessWord(d).ToLower() : "";
            // the flame in the pan: as high as the burner's set, and alive
            float heat = !_steak.HeatOn ? 0f : _steak.HeatLevel == Dinner.Heat.Low ? 0.55f : _steak.HeatLevel == Dinner.Heat.Medium ? 0.8f : 1.05f;
            float t = Time.unscaledTime;
            float flicker = 1f + 0.07f * Mathf.Sin(t * 17f) * Mathf.Sin(t * 6.3f);
            var want = new Vector3(heat * (2f - flicker), heat * flicker, 1f);
            _flame.localScale = Vector3.Lerp(_flame.localScale, want, 1f - Mathf.Exp(-dt * 12f));
        }

        void UpdateSides(float dt)
        {
            float tipX = _crustTip.anchoredPosition.x;
            for (int i = 0; i < 2; i++)
            {
                var v = _steak.Side(i);
                var c = _sides[i];
                // the crust bar is full at a good crust (1), so "full means flip"; past it the colour goes burnt
                float[] want = { v.Salted ? 1f : 0f, v.Butter, Mathf.Clamp01(v.Sear) };
                Color[] col =
                {
                    v.Salted ? UIArt.Green : UIArt.Red,
                    v.Butter < 0.34f ? UIArt.Red : v.Butter < 0.67f ? UIArt.Orange : UIArt.Green,
                    v.Sear > 1.1f ? UIKit.Burnt : v.Sear < 0.3f ? UIArt.Red : v.Sear < 0.75f ? UIArt.Orange : UIArt.Green,
                };
                for (int r = 0; r < 3; r++)
                {
                    c.Shown[r] = Mathf.MoveTowards(c.Shown[r], want[r], dt * 2.5f);
                    float w = ((RectTransform)c.Fill[r].parent).rect.width;
                    c.Fill[r].sizeDelta = new Vector2(c.Shown[r] > 0.005f ? Mathf.Max(21f, w * c.Shown[r]) : 0f, 0f);
                    c.FillImage[r].color = col[r];
                }
                // the face in the pan: its card glows hot round the edge
                c.Hot.color = new Color(UIArt.Orange.r, UIArt.Orange.g, UIArt.Orange.b, Mathf.MoveTowards(c.Hot.color.a, v.OnPan ? 0.95f : 0f, dt * 4f));
                c.Where.text = v.OnPan ? "in the pan" : "facing up";
                c.Where.color = v.OnPan ? UIArt.Red : new Color(UIArt.Writing.r, UIArt.Writing.g, UIArt.Writing.b, 0.7f);

                // the flip lesson: the side in the pan has its crust bar lit, breathing while it fills, throbbing once full
                bool watch = _watchCrust && v.OnPan;
                float t = Time.unscaledTime;
                float glow = !watch ? 0f : _crustFull ? 0.75f + 0.25f * Mathf.Abs(Mathf.Sin(t * 7f)) : 0.35f + 0.3f * Mathf.Abs(Mathf.Sin(t * 3f));
                c.Glow.color = new Color(UIKit.Heat.r, UIKit.Heat.g, UIKit.Heat.b, Mathf.MoveTowards(c.Glow.color.a, glow, dt * 4f));
                float grow = !watch ? 1f : _crustFull ? 1.1f + 0.05f * Mathf.Sin(t * 7f) : 1.05f;
                c.CrustRow.localScale = Vector3.Lerp(c.CrustRow.localScale, Vector3.one * grow, 1f - Mathf.Exp(-dt * 12f));
                if (watch) tipX = 24f + c.Card.anchoredPosition.x * Tuning.SideCardScale;   // the card's middle
            }
            _crustTipGroup.alpha = Mathf.MoveTowards(_crustTipGroup.alpha, _watchCrust && _parts["Sides"].Shown ? 1f : 0f, dt * 4f);
            if (_watchCrust)
            {
                float bob = 6f * Mathf.Sin(Time.unscaledTime * (_crustFull ? 8f : 3.5f));
                // the tag is as wide as its words and stays on the screen; its pointer slides along it to stay under the card
                _crustTipText.text = _crustFull ? "Full! Press F" : "Flip when this fills";
                float tagWidth = Mathf.Max(240f, _crustTipText.preferredWidth + 64f);
                _crustTip.sizeDelta = new Vector2(tagWidth, 62f);
                _crustTip.anchoredPosition = new Vector2(Mathf.Lerp(_crustTip.anchoredPosition.x, Mathf.Max(tipX, 24f + tagWidth * 0.5f), 1f - Mathf.Exp(-dt * 10f)), -TipDrop + bob);
                _crustTipArrow.anchoredPosition = new Vector2(Mathf.Clamp(tipX - _crustTip.anchoredPosition.x, -(tagWidth * 0.5f - 34f), tagWidth * 0.5f - 34f), 12f);
            }
        }
    }
}
