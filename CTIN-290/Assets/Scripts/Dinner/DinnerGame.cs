using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using TMPro;

namespace Dinner
{
    /// Bootstraps the whole prototype at runtime around the imported kitchen and runs the evening, shot by shot:
    /// Title -> the table (they're here) -> the kitchen from outside -> per steak: the fridge, the stove
    /// (stove vs. table), the plate -> Ending.
    public class DinnerGame : MonoBehaviour
    {
        public enum Phase { Title, Intro, Fetch, Cooking, Rating, Ending }

        [Header("Scene hooks")]
        public Transform KitchenRoot;                 // found by name if left empty
        public float WorldScale = 1.42f;              // the kitchen is modelled ~40% larger than life
        public float FloorY = 0.26f;

        [Header("Anchors — refined from the kitchen's materials at startup, override if needed")]
        public Vector3 PanCenter = new Vector3(-1.11f, 1.645f, -1.33f);
        public Vector3 TableCenter = new Vector3(-0.95f, 1.45f, 0.74f);
        public Vector3 TableSize = new Vector3(2.05f, 0.37f, 2.18f);
        public float SeatHeight = 0.95f;
        public string[] HideMaterials = { "Material.013", "Material.014", "Material.016", "Material.002", "Material.001" }; // the model's own pan
        public string ChairMaterial = "Tauari wood.001";
        public string RoomMaterial = "Material.026";                                 // the cutaway room box
        [HideInInspector] public List<Vector3> ChairSeats = new List<Vector3>();   // filled by KitchenLayout, sorted by x
        [HideInInspector] public Bounds RoomBounds;
        [HideInInspector] public Vector3 SpareBurner;                              // front-right burner: the spatula rests there
        [HideInInspector] public Color WallColor = new Color(0.8f, 0.68f, 0.58f);
        [NonSerialized] public Renderer FridgeBody, FridgeDoor;                    // found by KitchenLayout; null if the model has no fridge

        [Header("Level")]
        public string DayName = "Friday";
        public string NextLevel = "Level2";            // scene loaded with N on the ending card; ignored if it isn't in Build Settings
        public bool UseSceneCameraForIntro;            // the establishing shot (shot 3) is wherever Main Camera sits in the scene
        [NonSerialized] public bool PrefabKitchen;     // set by KitchenLayout: a kitchen assembled from named prefabs (Oven, Table_1, ...)

        [Header("Clock")]
        public int StartHour = 19;
        public float CookingMinutesPerSecond = 0.6f;

        [Header("Rounds")]
        public int SteaksToCook = 3;
        public float RatingSeconds = 5f;

        [Serializable]
        public class PropSet
        {
            [Header("Ultimate Food Pack")]
            public GameObject Steak, Pan, Plate, Fork, Knife, Soda, Fries, Broccoli, Bread, Bottle1, Bottle2, Ketchup, Jar, SquarePlate, Lettuce, Tomato, TomatoSlice, Pepper, Mushroom, Egg;
            [Header("LowPoly Kitchen Starter Pack")]
            public GameObject Spatula, CuttingBoard, KitchenKnife, Milk;
        }

        [Header("Props — filled from Assets/Models in the Editor when left empty")]
        public PropSet Pack = new PropSet();
        public Vector3 CounterSpot = new Vector3(0.75f, 1.60f, -0.80f);    // cutting-board cluster on the counter
        public Vector3 CounterSpot2 = new Vector3(0.18f, 1.60f, -1.70f);   // milk and eggs back by the wall

        [Header("HUD fonts — TMP default when empty")]
        public TMP_FontAsset DisplayFont;   // headings, keys, Serve, Raw/Burnt
        public TMP_FontAsset TextFont;      // labels, subtitles

        public Phase Current { get; private set; }
        public int Round { get; private set; }
        public List<SteakReport> Reports { get; } = new List<SteakReport>();

        AttentionCamera _cam;
        DinnerHUD _hud;
        SteakCooking _steak;
        Conversation _talk;
        FriendCharacter[] _friends;
        Light _sun, _tableLamp, _hoodLamp;
        AudioSource _uiAudio;
        AudioClip _chime;
        float _clockMinutes;
        bool _forcedServe;
        Transform[] _plates = new Transform[0];   // one per friend, filled by DressTable
        Fridge _fridge;
        CamPose _tablePose;
        CamPose? _sceneIntroPose;

        void Start()
        {
            Setup();
            StartCoroutine(Run());
        }

        // ------------------------------------------------------------------ build the world
        void Setup()
        {
            if (KitchenRoot == null)
            {
                var k = GameObject.Find("Isometric Kitchen Scene");
                if (k != null) KitchenRoot = k.transform;
            }
            var cam = Camera.main;
            if (cam != null && UseSceneCameraForIntro)
                _sceneIntroPose = new CamPose(cam.transform.position, cam.transform.eulerAngles, cam.fieldOfView);
            if (KitchenRoot != null) KitchenLayout.Apply(this);
#if UNITY_EDITOR
            AutoFillPack();
#endif
            if (!PrefabKitchen) BuildBackdrop();   // a prefab kitchen brings its own walls

            // camera
            if (cam == null) cam = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener)) { tag = "MainCamera" }.GetComponent<Camera>();
            cam.nearClipPlane = 0.05f;
            _cam = cam.GetComponent<AttentionCamera>();
            if (_cam == null) _cam = cam.gameObject.AddComponent<AttentionCamera>();
            ComputePoses();
            _cam.Set(Attention.Intro, true);

            // light: warm early evening, dims as the clock runs
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) _sun = l;
            if (_sun == null) { _sun = new GameObject("Evening Sun").AddComponent<Light>(); _sun.type = LightType.Directional; _sun.transform.rotation = Quaternion.Euler(45f, -30f, 0f); }
            _sun.shadows = LightShadows.Soft;
            _tableLamp = MakeLamp("TableLamp", TableCenter + Vector3.up * 1.6f * WorldScale * 0.8f, new Color(1f, 0.82f, 0.6f), 1.2f, 6f);
            _hoodLamp = MakeLamp("HoodLamp", PanCenter + new Vector3(0f, 1.0f, 0.1f), new Color(1f, 0.95f, 0.85f), 1.4f, 3f);

            // the pan, on the stove (steaks arrive when each round starts)
            _steak = new GameObject("Steaks").AddComponent<SteakCooking>();
            if (SpareBurner != Vector3.zero) _steak.SpatulaRestOffset = new Vector3(SpareBurner.x - PanCenter.x, 0f, SpareBurner.z - PanCenter.z);
            _steak.Build(PanCenter, new Vector3(0.35f, 0f, 1f), WorldScale * 0.95f, Pack.Pan, Pack.Steak, Pack.Spatula);
            _steak.OnPop += OnPop;
            _steak.OnSmokeStarted += OnSmoke;
            HoldSpatula();
            DressStove();
            if (FridgeBody != null && FridgeDoor != null) _fridge = Fridge.Build(this, FridgeBody, FridgeDoor);

            // the friends: two on the kitchen's own chairs along the far side, one at the end of the table
            _talk = new GameObject("Conversation").AddComponent<Conversation>();
            _talk.transform.position = TableCenter;
            _friends = new FriendCharacter[3];
            float farZ = TableCenter.z + TableSize.z * 0.5f - 0.06f;
            var seats = new List<(Vector3 pos, Vector3 facing)>();
            if (ChairSeats.Count >= 2)
            {
                seats.Add((new Vector3(ChairSeats[0].x, FloorY, farZ), Vector3.back));
                seats.Add((new Vector3(ChairSeats[1].x, FloorY, farZ), Vector3.back));
                seats.Add((new Vector3(TableCenter.x - TableSize.x * 0.5f - 0.02f, FloorY, TableCenter.z + 0.15f), Vector3.right));
            }
            else
            {
                float[] xs = { -0.6f, 0f, 0.6f };
                foreach (var x in xs) seats.Add((new Vector3(TableCenter.x + x * (TableSize.x / 2.05f), FloorY, farZ), Vector3.back));
            }
            for (int i = 0; i < 3; i++)
            {
                var go = new GameObject("Friend_" + ConversationScript.Names[i]);
                go.transform.position = seats[i].pos;
                go.transform.localScale = Vector3.one * WorldScale;
                var f = go.AddComponent<FriendCharacter>();
                f.Build(ConversationScript.Names[i], i, ConversationScript.ShirtColors[i], (SeatHeight - FloorY) / WorldScale, seats[i].facing);
                _friends[i] = f;
                go.SetActive(false);   // they arrive during the intro
            }
            if (ChairSeats.Count >= 2) BuildChair(_friends[2]);   // the model only has two chairs
            DressTable();
            DressCounter();
            _talk.Friends = _friends;
            _talk.PlayerFocus = _cam.PanPose.Position;
            _talk.IsAttending = () => _cam.AttendingFriends;
            _talk.OnBeatEnded += OnBeatEnded;
            _talk.OnLaughter += OnLaughter;

            _hud = new GameObject("HUD").AddComponent<DinnerHUD>();
            _hud.Build(DisplayFont, TextFont);
            _hud.OnServe += () => { if (Current == Phase.Cooking && _cam.Target == Attention.Pan && !_cam.Turning) _steak.Serve(); };

            _uiAudio = gameObject.AddComponent<AudioSource>();
            _uiAudio.spatialBlend = 0f;
            _chime = ProceduralAudio.Chime();
        }

        /// The kitchen is an isometric cutaway, open on two sides. From inside you'd see sky, so close it
        /// with single-sided quads: invisible from the establishing shot outside, solid from the stove.
        void BuildBackdrop()
        {
            if (RoomBounds.size.x < 0.5f) return;
            var parent = new GameObject("Backdrop").transform;
            var wall = Visuals.Opaque(WallColor, 0.15f);
            var b = RoomBounds;
            var back = Visuals.Primitive(PrimitiveType.Quad, "WallBack", parent, new Vector3(b.center.x, b.center.y, b.max.z - 0.01f), new Vector3(b.size.x, b.size.y, 1f), wall);
            back.transform.rotation = Quaternion.identity;
            var side = Visuals.Primitive(PrimitiveType.Quad, "WallSide", parent, new Vector3(b.min.x + 0.01f, b.center.y, b.center.z), new Vector3(b.size.z, b.size.y, 1f), wall);
            side.transform.rotation = Quaternion.Euler(0f, -90f, 0f);
            var ceiling = Visuals.Primitive(PrimitiveType.Quad, "Ceiling", parent, new Vector3(b.center.x, b.max.y - 0.01f, b.center.z), new Vector3(b.size.x, b.size.z, 1f), Visuals.Opaque(Color.Lerp(WallColor, Color.white, 0.5f), 0.1f));
            ceiling.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
        }

        /// A plain white chair in the style of the kitchen's own, under a friend who didn't get one.
        void BuildChair(FriendCharacter f)
        {
            var white = Visuals.Opaque(new Color(0.93f, 0.92f, 0.9f), 0.3f);
            var root = new GameObject("Chair_" + f.Name).transform;
            root.SetPositionAndRotation(f.transform.position, f.transform.rotation);
            float s = WorldScale, h = SeatHeight - FloorY;
            Visuals.Primitive(PrimitiveType.Cube, "Seat", root, new Vector3(0f, h - 0.03f * s, 0f), new Vector3(0.5f * s, 0.06f * s, 0.5f * s), white);
            Visuals.Primitive(PrimitiveType.Cube, "Back", root, new Vector3(0f, h + 0.32f * s, -0.23f * s), new Vector3(0.5f * s, 0.7f * s, 0.05f * s), white);
            for (int i = 0; i < 4; i++)
                Visuals.Primitive(PrimitiveType.Cube, "Leg", root, new Vector3((i % 2 == 0 ? -0.21f : 0.21f) * s, h * 0.5f, (i < 2 ? -0.21f : 0.21f) * s), new Vector3(0.05f * s, h, 0.05f * s), white);
        }

#if UNITY_EDITOR
        /// In the Editor, any prop left unassigned is picked up from the packs by path.
        void AutoFillPack()
        {
            const string food = "Assets/Models/Ultimate_Food_Pack/Prefabs/";
            const string low = "Assets/Models/LowPolyKitchenStarterPack/Prefabs/";
            GameObject L(string path) => UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (Pack.Steak == null) Pack.Steak = L(food + "Steak.prefab");
            if (Pack.Pan == null) Pack.Pan = L(food + "FryingPan.prefab");
            if (Pack.Plate == null) Pack.Plate = L(food + "Plate2.prefab");
            if (Pack.Fork == null) Pack.Fork = L(food + "Fork.prefab");
            if (Pack.Knife == null) Pack.Knife = L(food + "Knife.prefab");
            if (Pack.Soda == null) Pack.Soda = L(food + "Soda.prefab");
            if (Pack.Fries == null) Pack.Fries = L(food + "Fries.prefab");
            if (Pack.Broccoli == null) Pack.Broccoli = L(food + "Broccoli.prefab");
            if (Pack.Bread == null) Pack.Bread = L(food + "Bread.prefab");
            if (Pack.Bottle1 == null) Pack.Bottle1 = L(food + "Bottle1.prefab");
            if (Pack.Bottle2 == null) Pack.Bottle2 = L(food + "Bottle2.prefab");
            if (Pack.Ketchup == null) Pack.Ketchup = L(food + "KetchupMustard.prefab");
            if (Pack.Jar == null) Pack.Jar = L(food + "Jar_Large.prefab");
            if (Pack.SquarePlate == null) Pack.SquarePlate = L(food + "Plate_Square.prefab");
            if (Pack.Lettuce == null) Pack.Lettuce = L(food + "Lettuce.prefab");
            if (Pack.Tomato == null) Pack.Tomato = L(food + "Tomato.prefab");
            if (Pack.TomatoSlice == null) Pack.TomatoSlice = L(food + "Tomato_Slice.prefab");
            if (Pack.Pepper == null) Pack.Pepper = L(food + "Pepper_Red.prefab");
            if (Pack.Mushroom == null) Pack.Mushroom = L(food + "Mushroom.prefab");
            if (Pack.Egg == null) Pack.Egg = L(food + "Egg_Whole.prefab");
            if (Pack.Spatula == null) Pack.Spatula = L(low + "Spatula.prefab");
            if (Pack.CuttingBoard == null) Pack.CuttingBoard = L(low + "CuttingBoard.prefab");
            if (Pack.KitchenKnife == null) Pack.KitchenKnife = L(low + "KitchenKnife.prefab");
            if (Pack.Milk == null) Pack.Milk = L(low + "MilkCarton.prefab");
        }
#endif

        GameObject Place(GameObject prefab, Transform parent, Vector3 pos, float yaw, float size, Props.Fit fit = Props.Fit.Largest)
            => Props.Spawn(prefab, parent, pos, yaw, size, fit);

        /// A place for everyone (yours stays empty all night) and the middle of the table.
        void DressTable()
        {
            var parent = new GameObject("TableSetting").transform;
            float top = TableCenter.y + 0.004f;
            _plates = new Transform[_friends.Length];
            for (int i = 0; i < _friends.Length; i++)
            {
                var f = _friends[i].transform;
                bool endSeat = i == 2 && ChairSeats.Count >= 2;
                var spot = f.position + f.forward * (endSeat ? 0.55f : 0.62f) + (endSeat ? f.right * 0.14f : Vector3.zero);
                spot.y = top;
                float yaw = f.eulerAngles.y;
                var side = Quaternion.Euler(0f, yaw, 0f);
                var plate = Place(Pack.Plate, parent, spot, yaw, 0.30f);
                _plates[i] = plate != null ? plate.transform : null;
                Place(Pack.Fork, parent, spot + side * new Vector3(-0.21f, 0f, 0f), yaw, 0.22f);
                Place(Pack.Knife, parent, spot + side * new Vector3(0.21f, 0f, 0f), yaw, 0.22f);
                Place(Pack.Soda, parent, spot + side * new Vector3(0.27f, 0f, -0.15f), 0f, 0.085f);
            }
            var mine = new Vector3(TableCenter.x + 0.1f, top, TableCenter.z - TableSize.z * 0.5f + 0.40f);
            Place(Pack.Plate, parent, mine, 0f, 0.30f);
            Place(Pack.Fork, parent, mine + new Vector3(-0.21f, 0f, 0f), 0f, 0.22f);
            Place(Pack.Knife, parent, mine + new Vector3(0.21f, 0f, 0f), 0f, 0.22f);

            Place(Pack.Bread, parent, new Vector3(TableCenter.x - 0.12f, top, TableCenter.z + 0.02f), 20f, 0.26f);
            Place(Pack.Bottle1, parent, new Vector3(TableCenter.x - 0.5f, top, TableCenter.z + 0.36f), 0f, 0.10f);
            Place(Pack.Bottle2, parent, new Vector3(TableCenter.x - 0.63f, top, TableCenter.z + 0.17f), 0f, 0.10f);
            Place(Pack.Ketchup, parent, new Vector3(TableCenter.x + 0.36f, top, TableCenter.z + 0.4f), -30f, 0.20f);
            Place(Pack.Jar, parent, new Vector3(TableCenter.x + 0.42f, top, TableCenter.z - 0.08f), 0f, 0.12f);
            var salad = Place(Pack.SquarePlate, parent, new Vector3(TableCenter.x - 0.15f, top, TableCenter.z + 0.56f), 15f, 0.26f);
            if (salad != null)
            {
                float saladTop = Props.WorldBounds(salad).max.y;
                var c = new Vector3(TableCenter.x - 0.15f, saladTop, TableCenter.z + 0.56f);
                Place(Pack.Lettuce, parent, c + new Vector3(-0.03f, 0f, 0.0f), 0f, 0.16f);
                Place(Pack.TomatoSlice, parent, c + new Vector3(0.07f, 0.004f, 0.05f), 30f, 0.09f);
                Place(Pack.TomatoSlice, parent, c + new Vector3(0.06f, 0.004f, -0.05f), -40f, 0.09f);
            }
        }

        /// Prep clutter on the counter: what the chef was working with before the guests arrived.
        void DressCounter()
        {
            var parent = new GameObject("CounterProps").transform;
            var board = Place(Pack.CuttingBoard, parent, CounterSpot, 15f, 0.42f);
            float boardTop = board != null ? Props.WorldBounds(board).max.y : CounterSpot.y;
            var onBoard = new Vector3(0f, boardTop - CounterSpot.y + 0.002f, 0f);
            Place(Pack.Tomato, parent, CounterSpot + onBoard + new Vector3(-0.08f, 0f, 0.03f), 0f, 0.09f);
            Place(Pack.TomatoSlice, parent, CounterSpot + onBoard + new Vector3(0.06f, 0f, -0.02f), 40f, 0.09f);
            Place(Pack.TomatoSlice, parent, CounterSpot + onBoard + new Vector3(0.11f, 0f, 0.06f), -20f, 0.09f);
            Place(Pack.KitchenKnife, parent, CounterSpot + onBoard + new Vector3(0.0f, 0f, 0.15f), 100f, 0.25f);
            Place(Pack.Pepper, parent, CounterSpot + new Vector3(-0.33f, 0f, -0.05f), 0f, 0.10f);
            Place(Pack.Mushroom, parent, CounterSpot + new Vector3(-0.27f, 0f, 0.14f), 0f, 0.06f);
            Place(Pack.Mushroom, parent, CounterSpot + new Vector3(-0.2f, 0f, 0.19f), 60f, 0.055f);
            Place(Pack.Broccoli, parent, CounterSpot + new Vector3(0.34f, 0f, 0.1f), 0f, 0.11f);
            Place(Pack.Milk, parent, CounterSpot2, 10f, 0.10f);
            for (int i = 0; i < 3; i++) Place(Pack.Egg, parent, CounterSpot2 + new Vector3(0.15f + i * 0.07f, 0f, (i % 2) * 0.03f), 0f, 0.06f);
        }

        /// Your hand on the spatula's handle, the forearm coming in from where you stand. It rides along on a flip.
        void HoldSpatula()
        {
            var sp = _steak.Spatula;
            if (sp == null) return;
            var b = Props.WorldBounds(sp.gameObject);
            var handleDir = _steak.transform.forward;   // the pan's handle points at the cook; so does the spatula's
            var grip = b.center + handleDir * (Vector3.Dot(b.extents, new Vector3(Mathf.Abs(handleDir.x), 0f, Mathf.Abs(handleDir.z))) * 0.75f) + Vector3.up * 0.02f;
            var hand = Hand.Build("SpatulaHand", WorldScale);
            var elbow = grip + handleDir * 0.42f + Vector3.left * 0.12f + Vector3.up * 0.22f;
            hand.Reach(grip, grip - elbow, -20f);
            hand.GripNow(0.85f);
            hand.transform.SetParent(sp, true);
        }

        /// What's out on the counter by the stove (shot 5): salt and a mug behind the pan, the butter dish
        /// to its left, a tub of rosemary and one of salt at the front.
        void DressStove()
        {
            var parent = new GameObject("StoveProps").transform;
            float counter = CounterSpot.y;
            var p = new Vector3(PanCenter.x, counter, PanCenter.z);
            Garnish.SaltShaker(parent, p + new Vector3(0.44f, 0f, -0.24f), 0.12f);
            Garnish.Mug(parent, p + new Vector3(0.62f, 0f, -0.22f), 0.11f, new Color(0.32f, 0.45f, 0.58f), 30f);
            Garnish.ButterDish(parent, p + new Vector3(0.56f, 0f, -0.02f), 0.2f, 10f);
            Garnish.Tub(parent, p + new Vector3(0.5f, 0f, 0.17f), 0.11f, new Color(0.85f, 0.83f, 0.78f), true);
            Garnish.Tub(parent, p + new Vector3(0.66f, 0f, 0.15f), 0.1f, new Color(0.62f, 0.7f, 0.66f), false);
        }

        /// The round's steaks go onto one friend's plate, with sides. Yours stays empty. Returns whose plate (-1: none).
        int PlateRound(int round)
        {
            var steaks = _steak.TakeSteaks();
            int who = (round - 1) % Mathf.Max(1, _plates.Length);
            var plate = _plates.Length > 0 ? _plates[who] : null;
            if (plate == null) { foreach (var s in steaks) Destroy(s.gameObject); return -1; }
            var b = Props.WorldBounds(plate.gameObject);
            var center = new Vector3(b.center.x, b.max.y + 0.002f, b.center.z);
            float yaw = plate.eulerAngles.y;
            var side = Quaternion.Euler(0f, yaw, 0f);
            for (int i = 0; i < steaks.Count; i++)
            {
                var s = steaks[i];
                float half = Props.WorldBounds(s.gameObject).size.y * 0.5f;
                s.rotation = Quaternion.Euler(0f, yaw + 70f + i * 14f, s.eulerAngles.z);   // keep whichever face was up
                s.position = center + side * new Vector3(-0.03f + i * 0.02f, half, 0.03f - i * 0.06f);
                s.SetParent(plate, true);
            }
            Place(Pack.Fries, plate, center + side * new Vector3(0.09f, 0f, -0.04f), yaw + 20f, 0.13f);
            Place(Pack.Broccoli, plate, center + side * new Vector3(-0.09f, 0f, -0.07f), yaw, 0.08f);
            Garnish.Rosemary(plate, center + side * new Vector3(-0.01f, 0.035f, 0.07f), yaw + 100f, 0.13f);
            return who;
        }

        Light MakeLamp(string name, Vector3 pos, Color color, float intensity, float range)
        {
            var l = new GameObject(name).AddComponent<Light>();
            l.transform.position = pos;
            l.type = LightType.Point; l.color = color; l.intensity = intensity; l.range = range;
            l.shadows = LightShadows.None;
            return l;
        }

        void ComputePoses()
        {
            float eye = FloorY + 1.62f * WorldScale;
            var standing = new Vector3(PanCenter.x + 0.1f, eye, PanCenter.z + 0.78f);
            var friendsFocus = new Vector3(TableCenter.x, FloorY + 1.25f * WorldScale, TableCenter.z + 0.45f);   // chest height across the table
            // at the pan you lean in over the stove and look down at it, the counter things off to the left (shot 5)
            _cam.PanPose = Pose(new Vector3(PanCenter.x + 0.1f, PanCenter.y + 0.98f, PanCenter.z + 0.62f), PanCenter + new Vector3(0.14f, 0f, -0.06f), 56f);
            _cam.FriendsPose = Pose(standing, friendsFocus, 60f);
            var intro = new Vector3(TableCenter.x - 3.7f, FloorY + 3.4f, TableCenter.z + 3.2f);
            _cam.IntroPose = _sceneIntroPose ?? Pose(intro, (TableCenter + PanCenter) * 0.5f + Vector3.up * 0.2f, 34f);
            // behind the two friends on the far side, between their shoulders, looking across the table (shot 2)
            // (a prefab kitchen's big round table needs the camera further back to get the friends in)
            float back = Mathf.Min(TableCenter.z + TableSize.z * 0.5f + (PrefabKitchen ? 1.1f : 0.42f), RoomBounds.size.x > 0.5f ? RoomBounds.max.z - 0.08f : 99f);
            float midX = ChairSeats.Count >= 2 ? (ChairSeats[0].x + ChairSeats[1].x) * 0.5f : TableCenter.x;
            _tablePose = Pose(new Vector3(midX, FloorY + 1.62f * WorldScale, back), new Vector3(midX, TableCenter.y, TableCenter.z - 0.25f), 70f);
        }

        static CamPose Pose(Vector3 from, Vector3 lookAt, float fov)
            => new CamPose(from, Quaternion.LookRotation(lookAt - from, Vector3.up).eulerAngles, fov);

        // ------------------------------------------------------------------ the evening
        IEnumerator Run()
        {
            // --- shot 1: the title, over the house at dusk
            Current = Phase.Title;
            _hud.SetChrome(false);
            _hud.ShowTitle(true);
            bool start = false;
            _hud.OnStart += () => start = true;
            _hud.OnQuit += Quit;
            while (!start)
            {
                var kb = Keyboard.current;
                if (kb != null && kb.escapeKey.wasPressedThisFrame) Quit();
                yield return null;
            }
            _hud.ShowTitle(false);
            _uiAudio.PlayOneShot(_chime, 0.4f);

            // --- shot 2: they're here — over their shoulders, across the table
            Current = Phase.Intro;
            foreach (var f in _friends) f.gameObject.SetActive(true);
            _cam.Cut(_tablePose);
            _hud.ShowCard("They're here.", DayName + ". You've been practising this steak.", 3.4f);
            yield return new WaitForSeconds(3.8f);

            // --- shot 3: the whole kitchen, the evening laid out on the HUD
            _cam.Set(Attention.Intro, instant: true);
            _hud.SetChrome(true);
            _hud.SetRound("Dinner for three");
            _hud.ShowCard("", "Three friends. " + SteaksToCook + " rounds of steak. The pan is already hot.", 3.4f);
            yield return new WaitForSeconds(3.8f);

            for (Round = 1; Round <= SteaksToCook; Round++)
            {
                // --- shot 4: into the fridge for the steaks
                Current = Phase.Fetch;
                _hud.SetRound("Steak " + Round + " <alpha=#80>of " + SteaksToCook);
                if (Round > 1) _hud.ShowCard("Steak " + Round + " of " + SteaksToCook, "", 2.2f);
                if (_fridge != null) yield return _fridge.Play(_cam, Round == 1 ? 3.2f : 2.6f);

                // --- shot 5: the stove
                _cam.Set(Attention.Pan, instant: true);
                if (Round == 1)
                {
                    _talk.StartCookingTalk(ConversationScript.CookingBeats());
                    _hud.ShowCard("", "Cook both sides. Serve when the bar is in the green.", 4f, 270f);   // up under the bar, off the pan
                }
                Current = Phase.Cooking;
                _forcedServe = false;
                _steak.NewSteaks();
                _steak.SetHeat(true);

                while (!_steak.Served)
                {
                    if (_steak.Doneness > 1.5f && !_forcedServe)
                    {
                        _forcedServe = true;
                        _talk.Interject(ConversationScript.Maya, "Chef— that one's done. Plate it.");
                        StartCoroutine(ForceServeSoon(6f));
                    }
                    yield return null;
                }

                // --- shot 6: the plate, from above, while the table rates it
                Current = Phase.Rating;
                var report = _steak.Report();
                Reports.Add(report);
                var plate = PlateRound(Round);
                if (plate >= 0) { _cam.Cut(PlatePose(plate)); foreach (var f in _friends) f.SitBack(true); }
                _uiAudio.PlayOneShot(_chime, 0.5f);
                _hud.ShowRating(Round, SteaksToCook, report, RatingSeconds);
                var verdict = ConversationScript.SteakVerdict(report);
                _talk.Interject(UnityEngine.Random.Range(0, 3), verdict[UnityEngine.Random.Range(0, verdict.Length)]);
                yield return new WaitForSeconds(RatingSeconds + 0.5f);
                foreach (var f in _friends) f.SitBack(false);
            }

            // --- goodnight
            Current = Phase.Ending;
            _talk.Stop();
            string clock = ClockString();
            _hud.ClearSubtitle();
            _hud.ShowCard("", "Coats. Hugs at the door.", 3.5f);
            yield return new WaitForSeconds(2f);
            foreach (var f in _friends) f.gameObject.SetActive(false);
            _cam.Set(Attention.Intro, instant: true);   // and back out: the house from the street, lights low
            yield return new WaitForSeconds(2f);
            bool hasNext = !string.IsNullOrEmpty(NextLevel) && Application.CanStreamedLevelBeLoaded(NextLevel);
            _hud.ShowEnd(Reports, _talk.Caught, _talk.Missed, clock, hasNext);

            while (true)
            {
                var kb = Keyboard.current;
                if (kb != null && kb.rKey.wasPressedThisFrame) SceneManager.LoadScene(SceneManager.GetActiveScene().name);
                if (kb != null && hasNext && kb.nKey.wasPressedThisFrame) SceneManager.LoadScene(NextLevel);
                yield return null;
            }
        }

        /// Straight down onto a friend's plate, their side at the bottom of the frame: fork left, knife right.
        CamPose PlatePose(int who)
        {
            var plate = _plates[who];
            var c = Props.WorldBounds(plate.gameObject).center;
            var away = _friends[who].transform.forward;
            var pos = c + Vector3.up * 1.0f;   // above the diners' heads with a long lens: heads fall outside the frame, hands and cutlery stay
            return new CamPose(pos, Quaternion.LookRotation(Vector3.down, away).eulerAngles, 30f);
        }

        void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        IEnumerator ForceServeSoon(float seconds)
        {
            yield return new WaitForSeconds(seconds);
            if (!_steak.Served) { _steak.Serve(); _hud.ShowCard("", "You pull the pan off. It's... fine. It's fine.", 3f); }
        }

        // ------------------------------------------------------------------ per-frame
        void Update()
        {
            if (_hud == null) return;
            float rate = Current == Phase.Fetch || Current == Phase.Cooking || Current == Phase.Rating ? CookingMinutesPerSecond : 0f;
            _clockMinutes += rate * Time.deltaTime;
            _hud.SetClock(ClockString(), DayName);
            EveningLight();
            HandleInput();
            UpdateHud();
        }

        void HandleInput()
        {
            var kb = Keyboard.current;
            if (kb == null) return;
            if (Current != Phase.Cooking) return;   // the other shots play out on their own

            bool atPan = _cam.Target == Attention.Pan;
            if (kb.spaceKey.wasPressedThisFrame || kb.tabKey.wasPressedThisFrame)
                _cam.Set(atPan ? Attention.Friends : Attention.Pan);

            bool action = kb.hKey.wasPressedThisFrame || kb.fKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame || kb.bKey.wasPressedThisFrame || kb.eKey.wasPressedThisFrame;
            if (atPan && !_cam.Turning)
            {
                if (kb.hKey.wasPressedThisFrame) _steak.CycleHeat();
                if (kb.fKey.wasPressedThisFrame) _steak.Flip();
                if (kb.sKey.wasPressedThisFrame) _steak.Season();
                if (kb.bKey.wasPressedThisFrame) _steak.AddButter();
                if (kb.eKey.wasPressedThisFrame) _steak.Serve();
            }
            else if (action)
            {
                _cam.Set(Attention.Pan);   // you have to turn back first; that costs you the sentence
            }

            if (!atPan && kb.qKey.wasPressedThisFrame && _talk.AskWhatWasThat()) _hud.Flash(0.15f);
        }

        void UpdateHud()
        {
            // the stove HUD only while cooking; its pan half flips away as soon as you turn to the table
            _hud.SetStove(Current == Phase.Cooking, _cam.Target == Attention.Pan, _talk.AskableBeat != null, _steak);

            var line = _talk.CurrentLine;
            if (line != null)
            {
                bool friendLine = line.Speaker >= 0;
                // you only hear them properly when you're facing them, or standing at the table with the plate
                bool muffled = friendLine && !_cam.AttendingFriends && Current != Phase.Rating;
                string who = friendLine ? ConversationScript.Names[line.Speaker] : line.Speaker == ConversationScript.You ? "You" : "";
                Color c = friendLine ? Color.Lerp(ConversationScript.ShirtColors[line.Speaker], Color.white, 0.35f) : new Color(0.9f, 0.9f, 0.8f);
                string text = muffled ? Conversation.Muffle(line.Text) : line.Speaker == ConversationScript.Stage ? "<i>" + line.Text + "</i>" : line.Text;
                _hud.SetSubtitle(who, c, text, muffled);
            }
            else if (_talk.IsLaughing) _hud.SetSubtitle("", Color.white, "<i>(laughter)</i>", false);
            else _hud.ClearSubtitle();
        }

        void OnPop()
        {
            if (Current != Phase.Cooking || !_cam.AttendingFriends) return;
            _hud.PanCue("<b>*pop*</b>  — from the pan, behind you", 2f);
            _hud.Flash(0.22f);
        }

        void OnSmoke()
        {
            if (Current != Phase.Cooking) return;
            var lines = ConversationScript.SmokeReactions;
            _talk.Interject(UnityEngine.Random.Range(0, 3), lines[UnityEngine.Random.Range(0, lines.Length)]);
        }

        void OnLaughter()
        {
            if (Current == Phase.Cooking && !_cam.AttendingFriends) _hud.PanCue("behind you: everyone laughs", 2.2f);
        }

        void OnBeatEnded(Beat beat, bool caught)
        {
            if (Current == Phase.Cooking && !caught && !_cam.AttendingFriends) _hud.PanCue("...you missed something", 2.2f);
        }

        void EveningLight()
        {
            float t = Mathf.Clamp01(_clockMinutes / 270f);   // 7:00 PM -> 11:30 PM
            _sun.intensity = Mathf.Lerp(1.05f, 0.12f, t);
            _sun.color = Color.Lerp(new Color(1f, 0.87f, 0.72f), new Color(0.45f, 0.5f, 0.78f), t);
            _tableLamp.intensity = Mathf.Lerp(1.2f, 2.6f, t);
            _hoodLamp.intensity = Current == Phase.Ending ? Mathf.Lerp(1.4f, 0.4f, t) : 1.4f;
            RenderSettings.ambientIntensity = Mathf.Lerp(1f, 0.4f, t);
        }

        string ClockString()
        {
            int total = StartHour * 60 + Mathf.FloorToInt(_clockMinutes);
            int h = (total / 60) % 24, m = total % 60;
            int h12 = h % 12 == 0 ? 12 : h % 12;
            return h12 + ":" + m.ToString("00") + (h >= 12 ? " PM" : " AM");
        }
    }

    /// Reads the imported kitchen for the few things the game needs, hides the model's own pan,
    /// and switches off the camera and area lights that came along with the FBX.
    public static class KitchenLayout
    {
        /// The model's own tray, pastries, cutlery and candle on the table — replaced by the pack's setting.
        static readonly string[] TableClutter = { "Material.007", "Material.008", "Material.030", "Material.029", "Material.022", "Material.019", "Material.018", "plate.001" };

        public static void Apply(DinnerGame g)
        {
            foreach (var c in g.KitchenRoot.GetComponentsInChildren<Camera>(true)) c.enabled = false;        // would draw over Main Camera
            foreach (var l in g.KitchenRoot.GetComponentsInChildren<Light>(true)) l.enabled = false;         // Blender area lights: baked-only in URP
            foreach (var a in g.KitchenRoot.GetComponentsInChildren<AudioListener>(true)) a.enabled = false;
            FinishIntroAnimation(g.KitchenRoot);
            if (ApplyPrefabKitchen(g)) return;

            // Textured materials in this FBX are named by texture, which can change between imports;
            // the plain "Material.NNN" ones are stable. Names are matched loosely and chairs have a geometric fallback.
            Bounds stove = default, cloth = default;
            bool hasStove = false, hasCloth = false;
            var chairParts = new List<Bounds>();
            var renderers = g.KitchenRoot.GetComponentsInChildren<Renderer>(true);
            foreach (var r in renderers)
            {
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null) continue;
                    string n = m.name;
                    if (n.StartsWith("gas stove")) { stove = hasStove ? Encapsulate(stove, r.bounds) : r.bounds; hasStove = true; }
                    else if (n.IndexOf("Tartan", StringComparison.OrdinalIgnoreCase) >= 0) { cloth = hasCloth ? Encapsulate(cloth, r.bounds) : r.bounds; hasCloth = true; }
                    else if (n == g.ChairMaterial) chairParts.Add(r.bounds);
                    else if (n == g.RoomMaterial)
                    {
                        g.RoomBounds = r.bounds;
                        if (m.HasProperty("_BaseColor")) g.WallColor = m.GetColor("_BaseColor");
                    }
                    if (Array.IndexOf(g.HideMaterials, n) >= 0 || Array.IndexOf(TableClutter, n) >= 0) r.enabled = false;
                }
            }
            if (hasStove) FindBurners(g, stove, renderers);
            FindFridge(g, renderers);
            if (hasCloth) { g.TableCenter = new Vector3(cloth.center.x, cloth.max.y, cloth.center.z); g.TableSize = cloth.size; }

            // --- geometry takes over for whatever the names didn't settle
            if (g.RoomBounds.size.x < 0.5f)
            {
                // the room is the smallest box-sized renderer that is still bigger than any furniture
                float best = float.MaxValue;
                foreach (var r in renderers)
                {
                    var b = r.bounds;
                    if (b.size.x < 3.5f || b.size.x > 7.5f || b.size.z < 3.5f || b.size.z > 7.5f || b.size.y < 2.5f || b.size.y > 6f) continue;
                    if (b.size.x * b.size.z < best) { best = b.size.x * b.size.z; g.RoomBounds = b; var m = r.sharedMaterial; if (m != null && m.HasProperty("_BaseColor")) g.WallColor = m.GetColor("_BaseColor"); }
                }
            }
            foreach (var r in renderers)
            {
                if (!r.enabled) continue;
                var b = r.bounds;
                // the model's own pan (and whatever is in it) on our burner — small things just above the grate
                float dx = b.center.x - g.PanCenter.x, dz = b.center.z - g.PanCenter.z;
                bool onBurner = dx * dx + dz * dz < 0.33f * 0.33f && b.center.y > g.PanCenter.y - 0.012f && b.center.y < g.PanCenter.y + 0.15f && b.size.magnitude < 0.8f;
                // the model's own table setting — small things sitting on the table top, within the table's footprint
                bool onTable = Mathf.Abs(b.center.x - g.TableCenter.x) < 0.8f && Mathf.Abs(b.center.z - g.TableCenter.z) < 0.8f
                               && b.center.y > g.TableCenter.y - 0.06f && b.center.y < g.TableCenter.y + 0.4f && b.size.x < 0.7f && b.size.z < 0.7f && b.size.y < 0.5f;
                if (onBurner || onTable) r.enabled = false;
            }
            if (chairParts.Count == 0)
            {
                // the pieces standing in the strip behind the table are the chairs
                foreach (var r in renderers)
                {
                    var b = r.bounds;
                    bool inStrip = Mathf.Abs(b.center.x - g.TableCenter.x) < 1.4f && b.center.z > g.TableCenter.z + 0.5f && b.center.z < g.TableCenter.z + 1.5f;
                    bool chairSized = b.size.x < 1.3f && b.size.z < 1.3f && b.center.y < g.FloorY + 1.6f;
                    if (inStrip && chairSized && r.enabled) chairParts.Add(b);
                }
            }

            // chairs come in as a dozen loose parts; cluster them along x to find each seat
            g.ChairSeats.Clear();
            chairParts.Sort((a, b) => a.center.x.CompareTo(b.center.x));
            Bounds cluster = default; bool open = false;
            foreach (var b in chairParts)
            {
                if (open && b.center.x - cluster.max.x < 0.15f) { cluster.Encapsulate(b); continue; }
                if (open) g.ChairSeats.Add(new Vector3(cluster.center.x, g.FloorY, cluster.center.z));
                cluster = b; open = true;
            }
            if (open) g.ChairSeats.Add(new Vector3(cluster.center.x, g.FloorY, cluster.center.z));
        }

        /// The grate is four little crosses of bars on the stove top, one per burner; group them by quadrant.
        /// The pan goes on the front-left one as you stand at the stove (front = toward the room, +z; facing
        /// the wall your left is +x) — the burner the model's own pan sat on. The spatula rests front-right.
        static void FindBurners(DinnerGame g, Bounds stove, Renderer[] renderers)
        {
            var sum = new Vector3[4]; var count = new int[4]; float grateTop = stove.max.y;
            var area = stove; area.Expand(new Vector3(0.2f, 0f, 0.2f));   // the grate's outer bars overhang the stove-top mesh
            foreach (var r in renderers)
            {
                if (!r.enabled) continue;   // the model's pan and what's in it, already hidden
                var b = r.bounds;
                float thin = Mathf.Min(b.size.x, b.size.z), longSide = Mathf.Max(b.size.x, b.size.z);
                bool bar = thin < 0.05f && longSide > 0.07f && longSide < 0.16f && b.size.y < 0.05f
                           && b.center.y > stove.max.y - 0.01f && b.center.y < stove.max.y + 0.06f
                           && b.center.x > area.min.x && b.center.x < area.max.x && b.center.z > area.min.z && b.center.z < area.max.z;
                if (!bar) continue;
                int q = (b.center.x > stove.center.x ? 1 : 0) + (b.center.z > stove.center.z ? 2 : 0);
                sum[q] += b.center; count[q]++;
                grateTop = Mathf.Max(grateTop, b.max.y);
            }
            Vector3 Burner(int q, float fx) => count[q] > 0 ? sum[q] / count[q]
                : new Vector3(stove.center.x + stove.size.x * fx, 0f, stove.center.z + stove.size.z * 0.25f);
            var frontLeft = Burner(3, 0.3f);
            var frontRight = Burner(2, -0.3f);
            g.PanCenter = new Vector3(frontLeft.x, grateTop + 0.004f, frontLeft.z);   // Build sinks the pan 4 mm, so its base sits on the grate
            g.SpareBurner = new Vector3(frontRight.x, grateTop, frontRight.z);
        }

        /// The fridge is the tallest free-standing box in the room (its material is called "fridge" in the
        /// current import); its lower door is the thin, tall slab on its front.
        static void FindFridge(DinnerGame g, Renderer[] renderers)
        {
            Renderer body = null; float best = 0f;
            foreach (var r in renderers)
            {
                var b = r.bounds;
                bool named = r.sharedMaterial != null && r.sharedMaterial.name.IndexOf("fridge", StringComparison.OrdinalIgnoreCase) >= 0;
                bool boxy = b.size.y > 1.8f && b.size.y < 3.2f && Mathf.Min(b.size.x, b.size.z) > 0.5f && Mathf.Max(b.size.x, b.size.z) < 1.5f;
                if (!boxy) continue;
                float score = b.size.x * b.size.y * b.size.z * (named ? 10f : 1f);
                if (score > best) { best = score; body = r; }
            }
            if (body == null) return;
            Renderer door = null; float lowest = float.MaxValue;
            var near = body.bounds; near.Expand(new Vector3(0.3f, 0f, 0.3f));
            foreach (var r in renderers)
            {
                if (r == body) continue;
                var b = r.bounds;
                bool slab = Mathf.Min(b.size.x, b.size.z) < 0.2f && Mathf.Max(b.size.x, b.size.z) > 0.6f && b.size.y > 0.8f;
                if (slab && near.Contains(b.center) && b.min.y < lowest) { lowest = b.min.y; door = r; }
            }
            if (door == null) return;
            g.FridgeBody = body; g.FridgeDoor = door;
        }

        static Bounds Encapsulate(Bounds a, Bounds b) { a.Encapsulate(b); return a; }

        // ------------------------------------------------------------------ prefab kitchens (Level 2 on)

        /// A kitchen that assembles itself with an intro animation (pieces dropping in) is measured at its
        /// last frame, then left there: the game moves things around it and the animator would undo that.
        static void FinishIntroAnimation(Transform root)
        {
            foreach (var an in root.GetComponentsInChildren<Animator>(true))
            {
                var ctrl = an.runtimeAnimatorController;
                if (ctrl == null) continue;
                foreach (var clip in ctrl.animationClips)
                {
                    int hash = Animator.StringToHash(clip.name);
                    if (!an.HasState(0, hash)) continue;
                    an.Play(hash, 0, 1f);
                    an.Update(0f);
                    break;
                }
                an.enabled = false;
            }
        }

        /// A kitchen built from separate, named prefabs (the L2&3 Cartoon Flat Kitchen) is read by name:
        /// Oven, Table_1, Chair_kitchen_*, Freezer, the floor and walls under Base. The model's own frying pans
        /// mark the burners. The kitchen's parent is expected to turn it so the oven faces +z and scale it to
        /// the game's ~1.42x life size, like the first kitchen. Returns false for any other model.
        static bool ApplyPrefabKitchen(DinnerGame g)
        {
            var oven = Find(g.KitchenRoot, n => n == "Oven");
            var table = Find(g.KitchenRoot, n => n == "Table_1");
            if (oven == null || table == null) return false;
            g.PrefabKitchen = true;

            var floor = Find(g.KitchenRoot, n => n.StartsWith("Floor_Kitchen"));
            if (floor != null && TryBounds(floor, out var fb)) g.FloorY = fb.max.y;
            g.SeatHeight = g.FloorY + 0.486f * g.WorldScale;   // same seat as the first kitchen's chairs
            var room = Find(g.KitchenRoot, n => n == "Base");
            if (room != null && TryBounds(room, out var rb)) g.RoomBounds = rb;

            TryBounds(table, out var tb);
            g.TableCenter = new Vector3(tb.center.x, tb.max.y, tb.center.z);
            g.TableSize = tb.size;

            // the burners: the hob has no separate grate to find, so they're placed on the oven's footprint
            // (measured off the model: a square grid ±22% of its width either side, the back row 12% behind
            // its middle, the front row 27% ahead). The model's pans sit on the hob, so their pivots give its height.
            // Ours goes on the front-left burner as you stand at the stove facing -z (your left is +x),
            // the spatula rests on the front-right one.
            var ovenBody = oven.GetComponent<Renderer>();
            var ob = ovenBody != null ? ovenBody.bounds : default;
            if (ovenBody == null) TryBounds(oven, out ob);
            var pans = FindAll(g.KitchenRoot, n => n.StartsWith("Frying_pan"));
            float counter = ob.min.y + ob.size.y * 0.6f;
            if (pans.Count > 0) { counter = float.MaxValue; foreach (var p in pans) counter = Mathf.Min(counter, p.position.y); }
            float frontZ = ob.center.z + ob.size.z * 0.27f, side = ob.size.x * 0.22f;
            g.PanCenter = new Vector3(ob.center.x + side, counter + 0.004f, frontZ);
            g.SpareBurner = new Vector3(ob.center.x - side, counter, frontZ);
            foreach (var p in pans) Hide(p);

            // the friends sit on the chairs on the far side of the table; the near one is yours
            g.ChairSeats.Clear();
            foreach (var c in FindAll(g.KitchenRoot, n => n.StartsWith("Chair_kitchen")))
                if (c.position.z > g.TableCenter.z) g.ChairSeats.Add(new Vector3(c.position.x, g.FloorY, c.position.z));
            g.ChairSeats.Sort((a, b) => a.x.CompareTo(b.x));

            // the counter: the cabinet beside the oven for the chopping board, the bar for milk and eggs
            var cab = Find(g.KitchenRoot, n => n == "Shelf_floor_1");
            var bar = Find(g.KitchenRoot, n => n == "Bar");
            g.CounterSpot = cab != null && TryBounds(cab, out var cb) ? new Vector3(cb.center.x, cb.max.y, cb.center.z) : g.PanCenter + new Vector3(-1.2f, 0f, 0f);
            g.CounterSpot.y = counter;
            g.CounterSpot2 = bar != null && TryBounds(bar, out var bb) ? new Vector3(bb.center.x, bb.max.y, bb.center.z) : g.CounterSpot + new Vector3(-0.5f, 0f, 0f);

            // clear the model's own clutter wherever the game sets things down
            var loose = new List<Transform>();
            foreach (var group in new[] { "Props", "Food" })
            {
                var t = Find(g.KitchenRoot, n => n == group);
                if (t != null) foreach (Transform child in t) loose.Add(child);
            }
            var stoveProps = g.PanCenter + new Vector3(0.55f, 0f, 0f);
            foreach (var t in loose)
            {
                if (!TryBounds(t, out var b)) continue;
                bool onTable = b.center.x > tb.min.x && b.center.x < tb.max.x && b.center.z > tb.min.z && b.center.z < tb.max.z && b.min.y > tb.max.y - 0.1f;
                if (onTable || Near(b, g.PanCenter, 0.5f) || Near(b, stoveProps, 0.45f) || Near(b, g.CounterSpot, 0.55f) || Near(b, g.CounterSpot2, 0.4f))
                    Hide(t);
            }

            var freezer = Find(g.KitchenRoot, n => n == "Freezer");
            if (freezer != null) FindFridgeParts(g, freezer.GetComponentsInChildren<Renderer>(true));
            return true;
        }

        /// The freezer's body is its biggest part; its door the lowest thin, tall slab on it (thin counting
        /// the handle, which sticks out of the door). The drawers inside are wide but short, so they don't count.
        static void FindFridgeParts(DinnerGame g, Renderer[] parts)
        {
            Renderer body = null; float best = 0f;
            foreach (var r in parts) { var s = r.bounds.size; if (s.x * s.y * s.z > best) { best = s.x * s.y * s.z; body = r; } }
            if (body == null) return;
            var bs = body.bounds.size;
            Renderer door = null; float lowest = float.MaxValue;
            var near = body.bounds; near.Expand(new Vector3(1.2f, 0f, 1.2f));   // Expand grows the size: 0.6 each side
            foreach (var r in parts)
            {
                if (r == body) continue;
                var b = r.bounds;
                bool slab = Mathf.Min(b.size.x, b.size.z) < 0.6f * Mathf.Min(bs.x, bs.z) && Mathf.Max(b.size.x, b.size.z) > 0.6f * Mathf.Min(bs.x, bs.z) && b.size.y > 0.3f * bs.y;
                if (slab && near.Contains(b.center) && b.min.y < lowest) { lowest = b.min.y; door = r; }
            }
            if (door == null) return;
            g.FridgeBody = body; g.FridgeDoor = door;
            // the model's own drawers and veg behind that door would sit in front of the game's shelves and
            // steak tray when it opens; nothing else shows them, so they go
            float doorTop = door.bounds.max.y - 0.05f;
            foreach (var r in parts) if (r != body && r != door && r.bounds.min.y < doorTop) r.enabled = false;
        }

        static bool Near(Bounds b, Vector3 p, float r)
            => (b.center.x - p.x) * (b.center.x - p.x) + (b.center.z - p.z) * (b.center.z - p.z) < r * r && b.min.y < p.y + 0.3f && b.max.y > p.y - 0.05f;

        static void Hide(Transform t) { foreach (var r in t.GetComponentsInChildren<Renderer>(true)) r.enabled = false; }

        static bool TryBounds(Transform t, out Bounds b)
        {
            b = default; bool any = false;
            foreach (var r in t.GetComponentsInChildren<Renderer>(true))
            {
                if (!r.enabled) continue;
                if (any) b.Encapsulate(r.bounds); else { b = r.bounds; any = true; }
            }
            return any;
        }

        /// The shallowest match: a prefab instance rather than the identically named mesh inside it.
        static Transform Find(Transform root, Func<string, bool> match)
        {
            var all = FindAll(root, match);
            return all.Count > 0 ? all[0] : null;
        }

        /// Every match, shallowest first, skipping matches nested inside another match (an FBX's mesh node
        /// usually carries its prefab's name).
        static List<Transform> FindAll(Transform root, Func<string, bool> match)
        {
            var list = new List<Transform>();
            var queue = new Queue<Transform>();
            queue.Enqueue(root);
            while (queue.Count > 0)
            {
                var t = queue.Dequeue();
                if (t != root && match(t.name)) { list.Add(t); continue; }
                foreach (Transform c in t) queue.Enqueue(c);
            }
            return list;
        }
    }
}
