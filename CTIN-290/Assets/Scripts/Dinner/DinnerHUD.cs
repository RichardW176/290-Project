using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using TMPro;
using static Dinner.UIKit;

namespace Dinner
{
    /// Screen-space overlay built in code, laid out after the HUD mockup (1920x1080 reference):
    /// Serve (top left), the Raw-to-Burnt bar (top centre), clock and day (top right), the turn-around key
    /// (right), a card per side of the steak (bottom left), the pan keys (bottom right). Plus the title,
    /// centre cards, subtitles and the end screen.
    public class DinnerHUD : MonoBehaviour
    {
        const float DoneMax = 1.5f;                     // the bar runs from raw (0) to burnt (1.5 doneness)
        const float WindowLo = 0.62f, WindowHi = 0.8f;  // the green: medium rare to medium
        static readonly Vector2 WideBox = new Vector2(1382f, 216f);    // the dialogue box, facing the table or between shots
        static readonly Vector2 CompactBox = new Vector2(800f, 124f);  // at the pan: narrow enough to clear the side cards and keys
        static readonly Color LineInk = new Color(0.78f, 0.57f, 0.27f);

        public event System.Action OnStart, OnQuit, OnServe;
        /// A pan key clicked on screen ("H" "F" "S" "B"): the same as pressing it.
        public event System.Action<string> OnKeyPress;

        // the flip lesson: the crust bar of the side in the pan lit up, a tag pointing at it, slow motion at the end
        bool _watchCrust, _crustFull;
        float _slowMo, _ageBase;
        RectTransform _crustTip;
        TextMeshProUGUI _crustTipText;
        CanvasGroup _crustTipGroup;

        TextMeshProUGUI _clock, _day, _round, _doneWord, _cue, _cardTitle, _cardSub, _speaker, _subtitle, _endText, _butterLabel;
        CanvasGroup _chrome, _stove, _space, _askRow, _card, _subtitleGroup, _endGroup, _title;
        RectTransform _roundRect, _cardRect, _doneFill, _friendsIcon, _panIcon;
        RectTransform _subtitleBox, _speakerTag;
        Image _doneFillImage, _vignette;
        Image[] _heatPips = new Image[3];
        SideCard[] _sides = new SideCard[2];
        Button _startButton;
        float _cardUntil, _cueUntil, _cardAlphaTarget, _flash, _doneShown;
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

        /// The stove HUD in parts that can be held back until they're taught (the tutorial) and then pop in:
        /// "H" "F" "S" "B" (the key rows), "E" (Serve), "Bar" (Raw to Burnt), "Sides" (the two side cards).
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
            public Image Back, Glow;          // Glow: behind the crust row, lit for the flip lesson
            public RectTransform Card, CrustRow;
            public RectTransform[] Fill = new RectTransform[3];
            public Image[] FillImage = new Image[3];
            public float[] Shown = new float[3];
            public TextMeshProUGUI Where;
        }

        public void Build(TMP_FontAsset display = null, TMP_FontAsset body = null)
        {
            UIKit.Display = display; UIKit.Body = body;   // qualified: UnityEngine has a Display type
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
            var hint = Label(At("Hint", paper, new Vector2(1f, 0f), new Vector2(-70f, 44f), new Vector2(500f, 40f)), "any key ›", 26f, new Color(Ink.r, Ink.g, Ink.b, 0.45f), TextAlignmentOptions.Right, false, FontStyles.Italic);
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
            var clock = At("Clock", g, new Vector2(1f, 1f), new Vector2(-64f, -78f), new Vector2(196f, 80f));
            Panel(clock, Gold, 40f);
            _clock = Label(Fill(clock), "7:00 PM", 38f, Cream, TextAlignmentOptions.Center, true);
            _day = Outlined(Label(At("Day", g, new Vector2(1f, 1f), new Vector2(-64f, -168f), new Vector2(196f, 44f)), "Friday", 32f, Gold, TextAlignmentOptions.Center));
            _roundRect = At("Round", g, new Vector2(0f, 1f), new Vector2(84f, -96f), new Vector2(520f, 44f));
            _round = Outlined(Label(_roundRect, "", 28f, Gold, TextAlignmentOptions.Left, true));
            _chrome.alpha = 0f;
        }

        // ------------------------------------------------------------------ the stove HUD (from the mockup)
        void BuildStove(Transform root)
        {
            var g = Node("Stove", root, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            _stove = g.gameObject.AddComponent<CanvasGroup>();

            // Serve: a cream pill in a gold ring, E as its shortcut
            var serve = At("Serve", g, new Vector2(0f, 1f), new Vector2(80f, -80f), new Vector2(206f, 92f));
            _serveRect = serve;
            AddPart("E", serve);
            Panel(serve, Gold, 46f);
            var inner = Node("Inner", serve, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-18f, -18f));
            var innerImg = Panel(inner, Cream, 37f);
            innerImg.raycastTarget = true;
            Label(Fill(inner), "Serve", 50f, Gold, TextAlignmentOptions.Center, true);
            var button = inner.gameObject.AddComponent<Button>();
            button.targetGraphic = innerImg;
            var cb = button.colors; cb.highlightedColor = new Color(1f, 0.93f, 0.8f); cb.pressedColor = GoldLight; cb.selectedColor = Color.white; button.colors = cb;
            button.onClick.AddListener(() => OnServe?.Invoke());
            Key(serve, "E", new Vector2(1f, 0f), new Vector2(10f, -8f), new Vector2(38f, 38f));

            // doneness: Raw [red fill | cream | green window | cream] Burnt
            var bar = At("Doneness", g, new Vector2(0.5f, 1f), new Vector2(0f, -100f), new Vector2(864f, 28f));
            bar.pivot = new Vector2(0.5f, 0.5f);
            AddPart("Bar", bar);
            Panel(bar, Cream, 14f);
            var window = Node("Window", bar, new Vector2(WindowLo / DoneMax, 0f), new Vector2(WindowHi / DoneMax, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            Panel(window, Green, 0f);
            _doneFill = Node("Fill", bar, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(28f, 0f));
            _doneFillImage = Panel(_doneFill, Red, 14f);
            foreach (var edge in new[] { WindowLo, WindowHi })   // the window's edges stay visible over the fill
                Panel(Node("Edge", bar, new Vector2(edge / DoneMax, 0.5f), new Vector2(edge / DoneMax, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(4f, 36f)), new Color(0.27f, 0.21f, 0.17f, 0.7f), 2f);
            var raw = Outlined(Label(At("Raw", g, new Vector2(0.5f, 1f), new Vector2(-446f, -100f), new Vector2(160f, 60f)), "Raw", 46f, Gold, TextAlignmentOptions.Right, true)).rectTransform;
            raw.pivot = new Vector2(1f, 0.5f);
            var burnt = Outlined(Label(At("Burnt", g, new Vector2(0.5f, 1f), new Vector2(446f, -100f), new Vector2(180f, 60f)), "Burnt", 46f, Gold, TextAlignmentOptions.Left, true)).rectTransform;
            burnt.pivot = new Vector2(0f, 0.5f);
            AddPart("Bar", raw); AddPart("Bar", burnt);
            _doneWord = Outlined(Label(Node("Word", _doneFill, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 1f), new Vector2(-14f, -6f), new Vector2(220f, 34f)), "", 24f, Cream, TextAlignmentOptions.Top));

            // the two faces of the steak
            for (int i = 0; i < 2; i++) _sides[i] = BuildSide(g, i == 0 ? "Side A" : "Side B", new Vector2(77f + i * 229f, 69f));

            // the flip lesson's pointer: a tag over whichever side is in the pan, aimed down at it
            _crustTip = At("CrustTip", g, Vector2.zero, new Vector2(183f, 400f), new Vector2(290f, 56f));
            _crustTip.pivot = new Vector2(0.5f, 0.5f);
            var tipArrow = At("Arrow", _crustTip, new Vector2(0.5f, 0f), new Vector2(0f, -12f), new Vector2(26f, 26f));
            tipArrow.pivot = new Vector2(0.5f, 0.5f);
            tipArrow.localRotation = Quaternion.Euler(0f, 0f, 45f);   // a diamond, half of it showing under the tag: a pointer
            Panel(tipArrow, Cream, 4f);
            Panel(_crustTip, Cream, 28f);
            _crustTipText = Label(Fill(_crustTip), "", 30f, GoldDark, TextAlignmentOptions.Center, true);
            _crustTipGroup = _crustTip.gameObject.AddComponent<CanvasGroup>();
            _crustTipGroup.alpha = 0f;

            // pan keys, bottom right: H F S B (heat shows its level as pips)
            string[] keys = { "H", "F", "S", "B" }, words = { "Heat", "Flip", "Salt", "Butter" };
            for (int i = 0; i < 4; i++)
            {
                var row = At("Row " + keys[i], g, new Vector2(1f, 0f), new Vector2(-228f, 277f - i * 62f), new Vector2(200f, 44f));
                row.pivot = new Vector2(0f, 0.5f);
                var cap = Key(row, keys[i], new Vector2(0f, 0.5f), new Vector2(0f, 0f), new Vector2(44f, 44f));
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
                var label = Outlined(Label(Node("Label", row, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(62f, 0f), new Vector2(160f, 44f)), words[i], 32f, Cream, TextAlignmentOptions.Left));
                if (i == 3) _butterLabel = label;
                _keyRows[keys[i]] = row;
                _keyLabels[keys[i]] = label;
                AddPart(keys[i], row);
                if (i == 0)
                    for (int p = 0; p < 3; p++)
                        _heatPips[p] = Panel(Node("Pip", row, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(146f + p * 16f, -2f + p * 3f), new Vector2(11f, 16f + p * 6f)), Gold, 4f);
            }

            // the table's question, shown instead of the pan keys while you're facing them
            var ask = At("Ask", root, new Vector2(1f, 0.5f), new Vector2(-330f, -84f), new Vector2(300f, 44f));   // under the Space key, clear of the dialogue box
            ask.pivot = new Vector2(0f, 0.5f);
            _askRow = ask.gameObject.AddComponent<CanvasGroup>();
            Key(ask, "Q", new Vector2(0f, 0.5f), Vector2.zero, new Vector2(44f, 44f)).pivot = new Vector2(0f, 0.5f);
            Outlined(Label(Node("Label", ask, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(62f, 0f), new Vector2(240f, 44f)), "What was that?", 32f, Cream, TextAlignmentOptions.Left));
            _askRow.alpha = 0f;

            // turn around: friends (or, facing them, the pan) over a Space key
            var space = At("Space", root, new Vector2(1f, 0.5f), new Vector2(-142f, 55f), new Vector2(140f, 170f));
            space.pivot = new Vector2(0.5f, 0.5f);
            _space = space.gameObject.AddComponent<CanvasGroup>();
            _friendsIcon = FriendsIcon(space, new Vector2(0.5f, 1f), Vector2.zero, 88f);
            _panIcon = PanIcon(space, new Vector2(0.5f, 1f), Vector2.zero, 88f);
            var spaceKey = At("Key", space, new Vector2(0.5f, 0f), Vector2.zero, new Vector2(126f, 46f));
            Panel(spaceKey, Gold, 9f);
            Label(Fill(spaceKey), "Space", 32f, Cream, TextAlignmentOptions.Center, true);

            _cue = Outlined(Label(At("Cue", root, new Vector2(0f, 0f), new Vector2(80f, 372f), new Vector2(760f, 44f)), "", 28f, GoldLight, TextAlignmentOptions.Left, false, FontStyles.Italic));
            _cue.rectTransform.pivot = new Vector2(0f, 0.5f);

            _stove.alpha = 0f; _space.alpha = 0f;
            _stove.interactable = false; _stove.blocksRaycasts = false;
        }

        SideCard BuildSide(Transform parent, string title, Vector2 pos)
        {
            var c = new SideCard();
            var card = At(title, parent, Vector2.zero, pos, new Vector2(212f, 273f));
            card.pivot = Vector2.zero;
            AddPart("Sides", card);
            c.Back = Panel(card, Gold, 16f);
            Label(Node("Title", card, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 66f)), title, 38f, Cream, TextAlignmentOptions.Center, true);
            var body = Node("Body", card, Vector2.zero, new Vector2(1f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(0f, 207f));
            Panel(body, Cream, 16f);
            Panel(Node("Square", body, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 20f)), Cream, 0f);   // square where it meets the header
            c.Card = card;
            for (int r = 0; r < 3; r++)
            {
                if (r == 2)   // the crust row's glow sits behind it, a little bigger all round
                {
                    c.Glow = Panel(Node("CrustGlow", body, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -40f - r * 60f), new Vector2(224f, 84f)), new Color(UIKit.Heat.r, UIKit.Heat.g, UIKit.Heat.b, 0f), 22f);   // wide enough to show round the row even when it grows
                }
                var row = Node("Row", body, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -15f - r * 60f), new Vector2(182f, 50f));
                if (r == 2) { c.CrustRow = row; row.pivot = new Vector2(0.5f, 0.5f); row.anchoredPosition += new Vector2(0f, -25f); }   // centred, so it grows in place
                Panel(row, Beige, 10f);
                var iconAt = new Vector2(5f, 0f);
                if (r == 0) SaltIcon(row, new Vector2(0f, 0.5f), iconAt, 42f);
                else if (r == 1) ButterIcon(row, new Vector2(0f, 0.5f), iconAt, 42f);
                else SteakIcon(row, new Vector2(0f, 0.5f), iconAt, 42f);
                var track = Node("Track", row, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(54f, 0f), new Vector2(114f, 22f));
                Panel(track, Cream, 11f);
                c.Fill[r] = Node("Fill", track, Vector2.zero, new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(0f, 0f));
                c.FillImage[r] = Panel(c.Fill[r], Red, 11f);
            }
            c.Where = Outlined(Label(Node("Where", card, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, -6f), new Vector2(212f, 34f)), "", 22f, Gold, TextAlignmentOptions.Top));
            return c;
        }

        // ------------------------------------------------------------------ centre card, subtitles, end, title
        void BuildCentreCard(Transform root)
        {
            _cardRect = At("Card", root, new Vector2(0.5f, 0.5f), new Vector2(0f, 120f), new Vector2(1300f, 210f));
            Panel(_cardRect, new Color(Cream.r, Cream.g, Cream.b, 0.94f), 26f);
            _card = _cardRect.gameObject.AddComponent<CanvasGroup>();
            _cardTitle = Label(Node("Title", _cardRect, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), new Vector2(0f, 34f), new Vector2(-60f, -110f)), "", 54f, Gold, TextAlignmentOptions.Center, true);
            _cardSub = Label(Node("Sub", _cardRect, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), new Vector2(0f, -42f), new Vector2(-60f, -120f)), "", 30f, Ink, TextAlignmentOptions.Center, false, FontStyles.Italic);
            _cardSub.textWrappingMode = TextWrappingModes.Normal;
            _card.alpha = 0f;
        }

        void BuildSubtitles(Transform root)
        {
            // a wide beige box along the bottom, the speaker's name on a gold tag over its top-left corner
            _subtitleBox = At("Dialogue", root, new Vector2(0.5f, 0f), new Vector2(0f, 64f), new Vector2(WideBox.x, WideBox.y));
            _subtitleBox.pivot = new Vector2(0.5f, 0f);
            Panel(_subtitleBox, new Color(0.925f, 0.85f, 0.73f, 0.97f), 26f);
            _subtitleGroup = _subtitleBox.gameObject.AddComponent<CanvasGroup>();
            _speakerTag = Node("Tag", _subtitleBox, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(-44f, 0f), new Vector2(236f, 84f));
            Panel(_speakerTag, Gold, 42f);
            _speaker = Label(Fill(_speakerTag), "", 54f, Cream, TextAlignmentOptions.Center, true);
            _subtitle = Label(Node("Line", _subtitleBox, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), new Vector2(0f, -8f), new Vector2(-140f, -70f)), "", 44f, LineInk, TextAlignmentOptions.Center, true);
            _subtitle.enableAutoSizing = true; _subtitle.fontSizeMin = 28f; _subtitle.fontSizeMax = 44f;
            _subtitle.textWrappingMode = TextWrappingModes.Normal;
            _subtitleGroup.alpha = 0f;
        }

        void BuildEnd(Transform root)
        {
            var end = Node("End", root, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            Panel(end, new Color(0.13f, 0.1f, 0.08f, 0.94f), 0f);
            _endGroup = end.gameObject.AddComponent<CanvasGroup>();
            _endText = Label(Node("Text", end, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-300f, -160f)), "", 30f, Cream, TextAlignmentOptions.Center);
            _endText.textWrappingMode = TextWrappingModes.Normal;
            _endGroup.alpha = 0f;
            _endGroup.blocksRaycasts = false;
        }

        void BuildTitle(Transform root)
        {
            var bg = Node("TitleScreen", root, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            // behind it, a close-up of steaks in the pan: only lightly dimmed, darker toward the edges where the words are
            Panel(bg, new Color(0.09f, 0.07f, 0.06f, 0.28f), 0f).raycastTarget = true;
            SoftEdges(bg, "Edges").color = new Color(0.05f, 0.04f, 0.03f, 0.85f);
            _title = bg.gameObject.AddComponent<CanvasGroup>();
            // the name across the top (it shrinks to fit a narrow window), the buttons along the bottom: the steak's the middle
            var name = Outlined(Label(Node("Name", bg, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -80f), new Vector2(-160f, 200f)), "Everything Is At Steak", 136f, Gold, TextAlignmentOptions.Center, true), 0.12f);
            name.enableAutoSizing = true; name.fontSizeMin = 60f; name.fontSizeMax = 136f;
            _startButton = TitleButton(bg, "Start Game", new Vector2(0f, 230f), Gold, Cream, () => OnStart?.Invoke());   // from the bottom edge
            var quit = TitleButton(bg, "Quit Game", new Vector2(0f, 100f), new Color(0.925f, 0.85f, 0.73f), GoldDark, () => OnQuit?.Invoke());
            _startButton.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnDown = quit, selectOnUp = quit };
            quit.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnDown = _startButton, selectOnUp = _startButton };
            ShowTitle(false);
        }

        /// A pill button; the selected one (mouse over, or arrow keys) grows a little and brightens.
        Button TitleButton(Transform parent, string label, Vector2 pos, Color fill, Color ink, UnityEngine.Events.UnityAction onClick)
        {
            var rt = At(label.Replace(" ", "") + "Button", parent, new Vector2(0.5f, 0f), pos, new Vector2(336f, 104f));
            rt.pivot = new Vector2(0.5f, 0.5f);   // grows from its middle when selected
            var img = Panel(rt, fill, 30f);
            img.raycastTarget = true;
            var b = rt.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None;   // the look is driven in Update, so hover and keyboard selection match
            b.targetGraphic = img;
            b.onClick.AddListener(onClick);
            Label(Fill(rt), label, 42f, ink, TextAlignmentOptions.Center, true);
            _titleButtons.Add((b, img, fill));
            return b;
        }

        readonly List<(Button button, Image image, Color fill)> _titleButtons = new List<(Button, Image, Color)>();

        void UpdateTitleButtons(float dt)
        {
            if (_title.alpha < 0.01f || EventSystem.current == null) return;
            // moving the mouse over a button selects it, so there's only ever one highlighted (arrow keys still work)
            var mouse = UnityEngine.InputSystem.Mouse.current;
            bool moved = mouse != null && mouse.delta.ReadValue().sqrMagnitude > 0.01f;
            foreach (var t in _titleButtons)
            {
                bool hovered = moved && RectTransformUtility.RectangleContainsScreenPoint((RectTransform)t.button.transform, mouse.position.ReadValue());
                if (hovered && EventSystem.current.currentSelectedGameObject != t.button.gameObject) EventSystem.current.SetSelectedGameObject(t.button.gameObject);
            }
            foreach (var t in _titleButtons)
            {
                bool on = EventSystem.current.currentSelectedGameObject == t.button.gameObject;
                t.button.transform.localScale = Vector3.Lerp(t.button.transform.localScale, Vector3.one * (on ? 1.07f : 1f), 1f - Mathf.Exp(-dt * 14f));
                t.image.color = on ? Color.Lerp(t.fill, Color.white, 0.18f) : t.fill;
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
            _subtitle.text = text;
            _subtitle.color = muffled ? new Color(LineInk.r, LineInk.g, LineInk.b, 0.6f) : LineInk;
            _subtitleGroup.alpha = 1f;
        }

        public void ClearSubtitle() { _subtitleGroup.alpha = 0f; }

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
            var kb = UnityEngine.InputSystem.Keyboard.current;
            var mouse = UnityEngine.InputSystem.Mouse.current;
            return (kb != null && kb.anyKey.wasPressedThisFrame) || (mouse != null && mouse.leftButton.wasPressedThisFrame);
        }

        /// The card after each plated steak, above the plate in the overhead shot.
        public void ShowRating(int round, int total, SteakReport r, float seconds)
        {
            string grade = r.Score >= 85 ? "<color=#6E9E6A>" : r.Score >= 60 ? "<color=#C2913F>" : "<color=#A8424A>";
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
            sb.Append("\n<size=24><alpha=#80>[R]  do it again, differently");
            if (hasNext) sb.Append("      [N]  years later");
            sb.Append("<alpha=#FF></size>");
            _endText.text = sb.ToString();
            _endGroup.alpha = 0f;
            _endShowing = true;
            ClearSubtitle();
        }

        // ------------------------------------------------------------------ per frame
        void Update()
        {
            float dt = Time.unscaledDeltaTime;   // the HUD keeps real time, slow motion or not
            if (Time.time > _cardUntil) _cardAlphaTarget = 0f;
            _card.alpha = Mathf.MoveTowards(_card.alpha, _cardAlphaTarget, dt * (_cardAlphaTarget > 0f ? 2.5f : 2f));
            if (_endShowing) _endGroup.alpha = Mathf.MoveTowards(_endGroup.alpha, 1f, dt * 0.6f);
            _chrome.alpha = Mathf.MoveTowards(_chrome.alpha, _chromeOn && !_endShowing ? 1f : 0f, dt * 2f);
            _flash = Mathf.MoveTowards(_flash, 0f, dt * 1.5f);
            _vignette.color = new Color(0f, 0f, 0f, _flash);
            _ageVignette.color = new Color(0.05f, 0.04f, 0.03f, Mathf.Max(_ageBase, 0.8f * _slowMo));
            UpdateTitleButtons(dt);

            bool atPan = _cooking && _facingPan && !_endShowing;
            _stove.alpha = Mathf.MoveTowards(_stove.alpha, atPan ? 1f : 0f, dt * 5f);
            _stove.interactable = _stove.blocksRaycasts = atPan;
            _space.alpha = Mathf.MoveTowards(_space.alpha, _cooking && CanTurn && !_endShowing ? 1f : 0f, dt * 5f);
            // parts held back until they're taught fade in and pop (big, then settling); the key Mom is asking for
            // breathes, its label lit
            float pulse = 1f + 0.14f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 4.5f));
            foreach (var kv in _parts)
            {
                var p = kv.Value;
                float age = Time.time - p.ShownAt;
                float alpha = p.Shown ? Mathf.Clamp01(age / 0.3f) : 0f;
                float pop = p.Shown && age < 0.5f ? 1f + 0.35f * (1f - Mathf.SmoothStep(0f, 1f, age / 0.5f)) : 1f;
                bool lit = atPan && kv.Key == _highlight;
                if (!_highlightScale.TryGetValue(kv.Key, out float hs)) hs = 1f;
                hs = Mathf.Lerp(hs, lit ? pulse : 1f, 1f - Mathf.Exp(-dt * 16f));
                _highlightScale[kv.Key] = hs;
                foreach (var cg in p.Groups) { cg.alpha = alpha; cg.interactable = cg.blocksRaycasts = p.Shown; }
                foreach (var r in p.Rects) r.localScale = Vector3.one * (hs * pop);
                if (_keyLabels.TryGetValue(kv.Key, out var label)) label.color = lit ? GoldLight : Cream;
            }
            _askRow.alpha = Mathf.MoveTowards(_askRow.alpha, _cooking && !_facingPan && _askable ? 1f : 0f, dt * 5f);
            var box = atPan ? CompactBox : WideBox;
            _subtitleBox.sizeDelta = Vector2.Lerp(_subtitleBox.sizeDelta, box, 1f - Mathf.Exp(-dt * 10f));
            _friendsIcon.gameObject.SetActive(_facingPan);
            _panIcon.gameObject.SetActive(!_facingPan);
            // the round sits where Serve is until there's a Serve button to make room for
            bool serveUp = _stove.alpha > 0.5f && _parts["E"].Shown;
            _roundRect.anchoredPosition = Vector2.Lerp(_roundRect.anchoredPosition, new Vector2(84f, serveUp ? -196f : -96f), 1f - Mathf.Exp(-dt * 10f));

            if (Time.time > _cueUntil) _cue.text = "";
            if (_steak == null) return;
            if (_cue.text.Length == 0 || Time.time > _cueUntil)
                _cue.text = !atPan ? "" : _steak.Smoking ? "<color=#E58A5C>it's smoking</color>" : Time.time - _steak.LastEventTime < 2.5f ? _steak.LastEvent : "";
            UpdateDoneness(dt);
            UpdateSides(dt);
            _cue.alpha = _watchCrust ? 0f : 1f;   // the flip lesson's tag takes the cue's place over the cards
            int heat = _steak.HeatLevel == Dinner.Heat.Low ? 1 : _steak.HeatLevel == Dinner.Heat.Medium ? 2 : 3;
            for (int p = 0; p < 3; p++) _heatPips[p].color = p < heat ? (heat == 3 ? UIKit.Heat : Gold) : new Color(Cream.r, Cream.g, Cream.b, 0.35f);
            _butterLabel.text = _steak.ButterIn ? "Baste" : "Butter";
        }

        void UpdateDoneness(float dt)
        {
            float d = _steak.HasSteaks ? _steak.Doneness : 0f;
            _doneShown = Mathf.Lerp(_doneShown, d, 1f - Mathf.Exp(-dt * 6f));
            float width = ((RectTransform)_doneFill.parent).rect.width;
            _doneFill.sizeDelta = new Vector2(Mathf.Max(28f, width * Mathf.Clamp01(_doneShown / DoneMax)), 0f);
            _doneFillImage.color = _doneShown < WindowLo ? Red : _doneShown <= WindowHi ? Green : _doneShown < 1.15f ? Gold : UIKit.Burnt;
            _doneWord.text = _steak.HasSteaks ? SteakCooking.DonenessWord(d).ToLower() : "";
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
                    v.Salted ? Green : Red,
                    v.Butter < 0.34f ? Red : v.Butter < 0.67f ? Gold : Green,
                    v.Sear > 1.1f ? UIKit.Burnt : v.Sear < 0.3f ? Red : v.Sear < 0.75f ? Gold : Green,
                };
                for (int r = 0; r < 3; r++)
                {
                    c.Shown[r] = Mathf.MoveTowards(c.Shown[r], want[r], dt * 2.5f);
                    float w = ((RectTransform)c.Fill[r].parent).rect.width;
                    c.Fill[r].sizeDelta = new Vector2(c.Shown[r] > 0.005f ? Mathf.Max(22f, w * c.Shown[r]) : 0f, 0f);
                    c.FillImage[r].color = col[r];
                }
                // the face on the pan glows a little hotter
                c.Back.color = Color.Lerp(c.Back.color, v.OnPan ? Color.Lerp(Gold, UIKit.Heat, 0.45f) : Gold, 1f - Mathf.Exp(-dt * 8f));
                c.Where.text = v.OnPan ? "in the pan" : "facing up";
                c.Where.color = v.OnPan ? GoldLight : new Color(Cream.r, Cream.g, Cream.b, 0.6f);

                // the flip lesson: the side in the pan has its crust bar lit, breathing while it fills, throbbing once full
                bool watch = _watchCrust && v.OnPan;
                float t = Time.unscaledTime;
                float glow = !watch ? 0f : _crustFull ? 0.75f + 0.25f * Mathf.Abs(Mathf.Sin(t * 7f)) : 0.35f + 0.3f * Mathf.Abs(Mathf.Sin(t * 3f));
                c.Glow.color = new Color(UIKit.Heat.r, UIKit.Heat.g, UIKit.Heat.b, Mathf.MoveTowards(c.Glow.color.a, glow, dt * 4f));
                float grow = !watch ? 1f : _crustFull ? 1.1f + 0.05f * Mathf.Sin(t * 7f) : 1.05f;
                c.CrustRow.localScale = Vector3.Lerp(c.CrustRow.localScale, Vector3.one * grow, 1f - Mathf.Exp(-dt * 12f));
                if (watch) tipX = c.Card.anchoredPosition.x + c.Card.rect.width * 0.5f;
            }
            _crustTipGroup.alpha = Mathf.MoveTowards(_crustTipGroup.alpha, _watchCrust && _parts["Sides"].Shown ? 1f : 0f, dt * 4f);
            if (_watchCrust)
            {
                float bob = 6f * Mathf.Sin(Time.unscaledTime * (_crustFull ? 8f : 3.5f));
                _crustTip.anchoredPosition = new Vector2(Mathf.Lerp(_crustTip.anchoredPosition.x, tipX, 1f - Mathf.Exp(-dt * 10f)), 400f + bob);
                _crustTipText.text = _crustFull ? "Full! Press F" : "Flip when this fills";
            }
        }
    }
}
