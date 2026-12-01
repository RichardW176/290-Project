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
    public partial class DinnerGame : MonoBehaviour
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
        public string ChairMaterial = "Tauari wood.001";
        public string RoomMaterial = "Material.026";                                 // the cutaway room box
        [HideInInspector] public List<Vector3> ChairSeats = new List<Vector3>();   // filled by KitchenLayout, sorted by x
        [HideInInspector] public Renderer FloorSlab, Backdrop;   // found by KitchenLayout: the kitchen's own floor, and the model's grey studio backdrop
        [HideInInspector] public Bounds RoomBounds;
        [HideInInspector] public Vector3 SpareBurner;                              // front-right burner: the spatula rests there
        [HideInInspector] public Color WallColor = new Color(0.8f, 0.68f, 0.58f);
        [NonSerialized] public Renderer FridgeBody, FridgeDoor;                    // found by KitchenLayout; null if the model has no fridge
        [NonSerialized] public List<Renderer> WindowGlow = new List<Renderer>();      // the glowing "outside" behind the windows

        [Header("Level")]
        [Tooltip("Which age of the cook this level is. Its settings (place, age, eye height, hands, Mom, cutscene, steaks) " +
                 "are the asset of the same name in Resources/LifeStages.")]
        public LifeStage Stage = LifeStage.Child;
        public string NextLevel = "Level2";            // scene loaded with N on the ending card; ignored if it isn't in Build Settings
        public bool UseSceneCameraForIntro;            // the establishing shot (shot 3) is wherever Main Camera sits in the scene

        [Header("Wide shot of a prefab kitchen, from inside: how far in from its corner, and how wide")]
        public Vector3 InsideShotInset = new Vector3(0.9f, 2.9f, 1.5f);
        public float InsideShotFov = 62f;

        [Header("End shot: a close-up of the stove behind the end screen")]
        public Transform EndShot;                                       // optional: an empty in the scene, framed by hand (a Camera on it gives the field of view)
        public Vector3 EndShotFrom = new Vector3(0.95f, 0.5f, 1.2f);    // otherwise: where the camera is, from the pan's centre...
        public Vector3 EndShotAt = new Vector3(-0.15f, 0.05f, -0.05f);  // ... what it looks at, from the pan's centre...
        public float EndShotFov = 38f;                                  // ... and how wide
        [Tooltip("The old dinner party: friends at the table talking, Space to turn and listen, Q to ask. Off since the life-stages version.")]
        public bool Dialogue;
        [NonSerialized] public bool PrefabKitchen;     // set by KitchenLayout: a kitchen assembled from named prefabs (Oven, Table_1, ...)
        [HideInInspector] public float StoveFront;     // z of the stove's front edge, found by KitchenLayout
        public LifeStageProfile Profile { get; private set; }

        [Header("Clock")]
        public float CookingMinutesPerSecond = 0.6f;

        [Header("Rounds")]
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

        [Header("Stove effects (filled from Assets/VFX in the Editor)")]
        public GameObject StoveFlame;    // its smoke puffs become the steam off the pan in kitchens without a flame of their own
        public GameObject StoveBurning;  // black smoke while something burns, put at the pan in kitchens without their own
        public Vector3 CounterSpot = new Vector3(0.75f, 1.60f, -0.80f);    // cutting-board cluster on the counter
        public Vector3 CounterSpot2 = new Vector3(0.18f, 1.60f, -1.70f);   // milk and eggs back by the wall

        [Header("HUD tuning")]
        public HudTuning Hud = new HudTuning();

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
        Transform _myPlate;                       // yours: every steak lands here when there are no friends
        Fridge _fridge;
        DayCycle _day;
        House _house;   // the rest of the house round the first kitchen (walls, the clock, the calendar)
        CamPose _tablePose;
        CamPose? _sceneIntroPose;
        Mother _mom;
        Hand _momPointer, _momRestHand;           // Level 2: the hand she points with, and its place at her side
        int _momPointerSide;
        Coach _coach;
        string _pendingKey;                       // the elder: a key pressed, waiting for the hand to follow
        float _pendingAt, _jolt;
        readonly List<GameObject> _firstPerson = new List<GameObject>();   // your own hands: only in the shots through your eyes
        GameObject _momSpatulaHand;               // Level 1: Mom's right hand rides on the spatula, not on her

        void Start()
        {
            Time.timeScale = 1f;   // a level loaded out of the flip lesson's slow motion starts at speed
#if UNITY_EDITOR
            // Dinner > Record Film: this play session shoots the film cut (Film.cs) instead of running the game
            if (!Film.Shooting && UnityEditor.SessionState.GetBool(Film.Flag, false)) { Film.Shooting = true; Film.Segment = 0; }
#endif
            Setup();
            StartCoroutine(Film.Shooting ? ShootFilm() : Run());
        }

        // ------------------------------------------------------------------ build the world
        void Setup()
        {
            Profile = LifeStageProfile.Load(Stage);
            Hand.Look = Profile.Hands;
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
            if (!PrefabKitchen) BuildBackdrop();   // the first kitchen: the rest of the house, the walls on its open sides
            else _house = House.Around(this, Profile.Month, Profile.Year);   // the dorm and the apartment: closed in, with the floor and walls carrying on round them

            // camera
            if (cam == null) cam = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener)) { tag = "MainCamera" }.GetComponent<Camera>();
            cam.nearClipPlane = 0.05f;
            // post-processing on: the scene's Global Volume (tonemapping, bloom, colour, the painterly look) needs it
            UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(cam).renderPostProcessing = true;
            _cam = cam.GetComponent<AttentionCamera>();
            if (_cam == null) _cam = cam.gameObject.AddComponent<AttentionCamera>();
            ComputePoses();
            _cam.Set(Attention.Intro, true);

            // light: the sun, sky and lamps follow the clock from morning to night (DayCycle)
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) _sun = l;
            if (_sun == null) { _sun = new GameObject("Sun").AddComponent<Light>(); _sun.type = LightType.Directional; }
            _sun.shadows = LightShadows.Soft;
            _tableLamp = MakeLamp("TableLamp", TableCenter + Vector3.up * 1.6f * WorldScale * 0.8f, new Color(1f, 0.82f, 0.6f), 1.2f, 6f);
            _hoodLamp = MakeLamp("HoodLamp", PanCenter + new Vector3(0f, 1.0f, 0.1f), new Color(1f, 0.95f, 0.85f), 1.4f, 3f);
            _day = new DayCycle(_sun, _tableLamp, _hoodLamp, WindowGlow);

            // the pan, on the stove (steaks arrive when each round starts)
            _steak = new GameObject("Steaks").AddComponent<SteakCooking>();
            if (SpareBurner != Vector3.zero) _steak.SpatulaRestOffset = new Vector3(SpareBurner.x - PanCenter.x, 0f, SpareBurner.z - PanCenter.z);
            _steak.Build(PanCenter, new Vector3(0.35f, 0f, 1f), WorldScale * 0.95f, Pack.Pan, Pack.Steak, Pack.Spatula);
            _steak.OnPop += OnPop;
            _steak.OnSmokeStarted += OnSmoke;
            StoveVfx.Attach(_steak, PanCenter, StoveFlame, StoveBurning);
            // who's at the stove: Mom cooking (you're small, beside her), or you, with your hands at your age
            if (Profile.Mom == MomRole.Cooks) { BuildMomCooking(); _cam.PanPose = ChildPose(); }
            else
            {
                var mine = HoldSpatula(Profile.Hands, Profile.HandSize);
                if (mine != null) { mine.Shoulder(ShoulderPoint(_cam.PanPose, 1f, Profile.HandSize)); _firstPerson.Add(mine.gameObject); }
                if (Profile.Mom == MomRole.Guides) BuildMomGuiding();
            }
            if (Profile.Mom == MomRole.Cooks || Profile.Stage == LifeStage.Kid) RestFreeHands();
            DressStove();
            if (Profile.Fridge && FridgeBody != null && FridgeDoor != null) _fridge = Fridge.Build(this, FridgeBody, FridgeDoor);

            if (Dialogue) BuildFriends();
            DressTable();
            DressCounter();

            _hud = new GameObject("HUD").AddComponent<DinnerHUD>();
            _hud.Tuning = Hud;
            _hud.Build(DisplayFont, TextFont);
            _hud.CanTurn = Dialogue;
            _hud.ShowOnly(Profile.ShownAtStart);   // the tutorial builds the stove HUD up as it teaches it
            _hud.SetAgeVignette(Profile.Tremor * 0.8f);
            _hud.OnServe += () => OnKey("E");
            _hud.OnKeyPress += OnKey;
            _hud.OnRetry += () => SceneManager.LoadScene(SceneManager.GetActiveScene().name);
            _hud.OnNext += () => { if (!string.IsNullOrEmpty(NextLevel) && Application.CanStreamedLevelBeLoaded(NextLevel)) SceneManager.LoadScene(NextLevel); };
            _cam.Tremor = Profile.Tremor;
            if (Profile.Mom != MomRole.None)
            {
                _coach = gameObject.AddComponent<Coach>();
                _coach.Setup(_hud, _steak, _mom, Profile);
                if (_mom != null && _momPointer != null) _coach.SetPointer(_momPointer, _momRestHand, _momPointerSide, () => PanCenter + new Vector3(0.02f, 0.15f, -0.04f) * WorldScale);
            }

            _uiAudio = gameObject.AddComponent<AudioSource>();
            _uiAudio.spatialBlend = 0f;
            _chime = ProceduralAudio.Chime();
        }

        /// The kitchen is an isometric cutaway, open on two sides. From inside you'd see sky, so close it
        /// with single-sided quads: invisible from the establishing shot outside, solid from the stove.
        void BuildBackdrop()
        {
            _house = House.Build(this, Profile.Month, Profile.Year, Profile.Age);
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
            if (StoveFlame == null) StoveFlame = L("Assets/VFX/TorchYellow.prefab");
            if (StoveBurning == null) StoveBurning = L("Assets/VFX/SmokestackDark.prefab");
        }
#endif

        GameObject Place(GameObject prefab, Transform parent, Vector3 pos, float yaw, float size, Props.Fit fit = Props.Fit.Largest)
            => Props.Spawn(prefab, parent, pos, yaw, size, fit);

        /// A place for everyone (yours stays empty all night) and the middle of the table.
        void DressTable()
        {
            var parent = new GameObject("TableSetting").transform;
            float top = TableCenter.y + 0.004f;
            int guests = _friends != null ? _friends.Length : 0;
            _plates = new Transform[guests];
            for (int i = 0; i < guests; i++)
            {
                var f = _friends[i].transform;
                bool endSeat = i == 2 && ChairSeats.Count >= 2;
                var spot = f.position + f.forward * (endSeat ? 0.55f : 0.62f) + (endSeat ? f.right * 0.14f : Vector3.zero);
                spot.y = top;
                float yaw = f.eulerAngles.y;
                var side = Quaternion.Euler(0f, yaw, 0f);
                var plate = Place(Pack.Plate, parent, spot, yaw, PlateSize);
                _plates[i] = plate != null ? plate.transform : null;
                Place(Pack.Fork, parent, spot + side * new Vector3(-CutleryOut, 0f, 0f), yaw, 0.22f);
                Place(Pack.Knife, parent, spot + side * new Vector3(CutleryOut, 0f, 0f), yaw, 0.22f);
                Place(Pack.Soda, parent, spot + side * new Vector3(CutleryOut + 0.06f, 0f, -0.15f), 0f, 0.085f);
            }
            // your place: well in from the near edge (the first kitchen's tablecloth hangs over its corners, so its
            // bounds run past the table top; the plate used to end up on the drape)
            var mine = new Vector3(TableCenter.x + 0.1f, top, TableCenter.z - Mathf.Min(TableSize.z * 0.5f - 0.35f, 0.5f));
            var myPlate = Place(Pack.Plate, parent, mine, 0f, PlateSize);
            _myPlate = myPlate != null ? myPlate.transform : null;
            Place(Pack.Fork, parent, mine + new Vector3(-CutleryOut, 0f, 0f), 0f, 0.22f);
            Place(Pack.Knife, parent, mine + new Vector3(CutleryOut, 0f, 0f), 0f, 0.22f);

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

        /// A hand on the spatula's handle, the forearm coming in from where the cook stands. It rides along on a flip.
        /// `size`: 1 for an adult's hand, less for a child's.
        Hand HoldSpatula(HandLook look, float size)
        {
            var sp = _steak.Spatula;
            if (sp == null) return null;
            var b = Props.WorldBounds(sp.gameObject);
            var handleDir = _steak.transform.forward;   // the pan's handle points at the cook; so does the spatula's
            var grip = b.center + handleDir * (Vector3.Dot(b.extents, new Vector3(Mathf.Abs(handleDir.x), 0f, Mathf.Abs(handleDir.z))) * 0.75f) + Vector3.up * 0.02f;
            var hand = Hand.Build("SpatulaHand", WorldScale * size, look);
            var elbow = grip + (handleDir * 0.42f + Vector3.left * 0.12f + Vector3.up * 0.22f) * size;
            hand.Reach(grip, grip - elbow, -20f);
            hand.GripNow(0.85f);
            hand.transform.SetParent(sp, true);
            return hand;
        }

        /// Level 1: Mom at the stove, her right hand on the spatula, her left on the pan's handle.
        void BuildMomCooking()
        {
            var right = HoldSpatula(HandLook.Mom, 1f);
            if (right != null) _momSpatulaHand = right.gameObject;
            var elbow = right != null ? right.transform.position : SpareBurner + new Vector3(0f, 0.3f, 0.5f);
            // she stands behind her right elbow, facing the stove (-z): her right shoulder sits over it
            float front = StoveFront != 0f ? StoveFront : PanCenter.z + 0.35f;
            var floor = new Vector3(elbow.x + 0.2f * WorldScale, FloorY, Mathf.Max(elbow.z + 0.06f * WorldScale, front + 0.17f * WorldScale));
            _mom = Mother.Build(floor, Vector3.back, WorldScale);
            if (right != null) _mom.AttachHand(Mother.Right, right);
            var left = Hand.Build("MomHandL", WorldScale, HandLook.Mom);
            var palm = _steak.HandleGrip != Vector3.zero ? _steak.HandleGrip : PanCenter + _steak.transform.forward * 0.3f;
            left.Reach(palm, palm - _mom.ShoulderPosition(Mother.Left), 15f);
            left.GripNow(0.8f);
            left.transform.SetParent(_mom.transform, true);
            _mom.AttachHand(Mother.Left, left);
            _mom.LookAt(PanCenter);
        }

        /// Level 2: Mom beside you on the pan's side of the stove (the spatula's side is yours), reaching in to point.
        void BuildMomGuiding()
        {
            float front = StoveFront != 0f ? StoveFront : PanCenter.z + 0.35f;
            var floor = new Vector3(PanCenter.x + 0.78f * WorldScale, FloorY, front + 0.3f * WorldScale);
            _mom = Mother.Build(floor, new Vector3(-1f, 0f, -0.35f), WorldScale);
            _mom.LookAt(PanCenter);
            // the arm nearer the pan does the pointing; until then both hang at her sides
            _momPointerSide = (_mom.ShoulderPosition(Mother.Left) - PanCenter).sqrMagnitude < (_mom.ShoulderPosition(Mother.Right) - PanCenter).sqrMagnitude ? Mother.Left : Mother.Right;
            _momRestHand = _mom.RestHand(_momPointerSide);
            _mom.RestHand(1 - _momPointerSide);
            _momPointer = Hand.Build("MomPointer", WorldScale, HandLook.Mom);
            _momPointer.GripNow(0.15f);
            _momPointer.gameObject.SetActive(false);
        }

        /// A small child's hand holding on to Mom's apron string (Level 1); a kid's free hand beside the stove
        /// (Level 2, the other one's on the spatula).
        void RestFreeHands()
        {
            float counter = CounterSpot.y;
            float front = StoveFront != 0f ? StoveFront : PanCenter.z + 0.35f;
            float size = WorldScale * Profile.HandSize;
            if (Profile.Mom == MomRole.Cooks && _mom != null)
            {
                // the left tail of her apron's bow (she faces -z; her left is toward you), pulled out taut toward your
                // shoulder, your fist round its end. (Reaching for her sweater put the fingers inside her.)
                var eye = _cam.PanPose.Position;
                var shoulder = eye + new Vector3(-0.1f, -0.45f, -0.05f);
                var end = _mom.TugApronString(Mother.Left, shoulder);
                var reach = end - shoulder;
                var h = Hand.Build("HandHoldingMom", size);
                h.Reach(end - reach.normalized * 0.012f * size, reach, 80f);   // the string runs through the fist
                h.GripNow(0.9f);
                h.transform.SetParent(_mom.transform, true);
                h.Shoulder(shoulder);   // the arm runs on, straight, out through the bottom of the shot
                _firstPerson.Add(h.gameObject);
            }
            else
            {
                var h = Hand.Build("FreeHand", size);
                var palm = new Vector3(PanCenter.x + 0.42f, counter + 0.012f, front - 0.05f);
                h.Reach(palm, new Vector3(0.12f, -0.35f, -1f), 30f);
                h.GripNow(0.3f);
                h.Shoulder(ShoulderPoint(_cam.PanPose, -1f, Profile.HandSize));   // facing the stove, +x is your left
                _firstPerson.Add(h.gameObject);
            }
        }

        /// Your shoulder, for a first-person arm in the shot `pose`: to `side` (+1 right, -1 left), below the eye and
        /// just ahead of it. It's outside the frame, so the arm runs out of the picture rather than ending in it, and the
        /// sleeve leaves the shot through its edge, well clear of the camera itself.
        Vector3 ShoulderPoint(CamPose pose, float side, float handSize)
        {
            float s = WorldScale * handSize;
            return pose.Position + pose.Rotation * new Vector3(0.2f * side, -0.3f, 0.06f) * s;
        }

        /// The old dinner party: two friends on the kitchen's own chairs along the far side, one at the end of the table.
        void BuildFriends()
        {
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
            _talk.Friends = _friends;
            _talk.PlayerFocus = _cam.PanPose.Position;
            _talk.IsAttending = () => _cam.AttendingFriends;
            _talk.OnBeatEnded += OnBeatEnded;
            _talk.OnLaughter += OnLaughter;
        }

        /// What's out on the counter by the stove (shot 5): salt and a mug behind the pan, the butter dish
        /// to its left, a tub of rosemary and one of salt at the front.
        void DressStove()
        {
            var parent = new GameObject("StoveProps").transform;
            var p = new Vector3(PanCenter.x, CounterSpot.y, PanCenter.z);
            // where each goes, to the left of the pan (your left is +x): salt, mug, butter dish, herb tub, salt tub
            Vector3[] at = { new Vector3(0.44f, 0f, -0.24f), new Vector3(0.62f, 0f, -0.22f), new Vector3(0.56f, 0f, -0.02f), new Vector3(0.5f, 0f, 0.17f), new Vector3(0.66f, 0f, 0.15f) };
            // they need something under them: where the stove is followed by a gap (the prefab kitchens), the group
            // slides further left until every piece lands on a counter; with none in reach, they're left out
            var ys = new float[at.Length];
            float shift = 0f;
            bool fits = false;
            for (; shift <= 1.2f && !fits; shift += 0.05f)
            {
                fits = true;
                for (int i = 0; i < at.Length && fits; i++)
                {
                    var y = SurfaceUnder(p + at[i] + new Vector3(shift, 0f, 0f));
                    if (y.HasValue) ys[i] = y.Value; else fits = false;
                }
                if (fits) break;
            }
            if (!fits) return;
            Vector3 Spot(int i) => new Vector3(p.x + at[i].x + shift, ys[i], p.z + at[i].z);
            Garnish.SaltShaker(parent, Spot(0), 0.12f);
            Garnish.Mug(parent, Spot(1), 0.11f, new Color(0.32f, 0.45f, 0.58f), 30f);
            Garnish.ButterDish(parent, Spot(2), 0.2f, 10f);
            Garnish.Tub(parent, Spot(3), 0.11f, new Color(0.85f, 0.83f, 0.78f), true);
            Garnish.Tub(parent, Spot(4), 0.1f, new Color(0.62f, 0.7f, 0.66f), false);
        }

        /// The top of the kitchen surface under `p` (a counter, a cabinet, the bar: read from renderer bounds),
        /// if there's one within a little of p's height; null over a gap or the floor.
        float? SurfaceUnder(Vector3 p, float below = 0.25f, float above = 0.12f)
        {
            if (KitchenRoot == null) return p.y;
            float? best = null;
            foreach (var r in KitchenRoot.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled) continue;
                var b = r.bounds;
                if (p.x < b.min.x || p.x > b.max.x || p.z < b.min.z || p.z > b.max.z) continue;
                if (b.max.y < p.y - below || b.max.y > p.y + above) continue;
                if (best == null || b.max.y > best.Value) best = b.max.y;
            }
            return best;
        }

        /// The round's steaks go onto a plate with sides: a friend's in turn at a dinner party, otherwise yours
        /// (the plate from the round before is cleared first). Returns whose plate: a friend's index, -2 for
        /// yours, -1 for none.
        int PlateRound(int round, SteakReport report)
        {
            var steaks = _steak.TakeSteaks();
            int who; Transform plate;
            if (_plates.Length > 0) { who = (round - 1) % _plates.Length; plate = _plates[who]; }
            else { who = -2; plate = _myPlate; }
            if (plate == null) { foreach (var s in steaks) Destroy(s.gameObject); return -1; }
            // what's served sits in its own group on the plate, so clearing the last round's (eaten) leaves the
            // plate itself: its mesh is a child too, and clearing every child used to take it away
            var old = plate.Find("Served");
            var b = PlateBounds(plate, old);
            if (old != null) { old.name = "Eaten"; Destroy(old.gameObject); }
            var served = new GameObject("Served").transform;
            served.SetParent(plate, false);
            var center = new Vector3(b.center.x, b.max.y + 0.002f, b.center.z);
            float yaw = plate.eulerAngles.y;
            var side = Quaternion.Euler(0f, yaw, 0f);
            if (Profile.Sliced)
            {
                // cut up before it reaches the table (the elder's): strips of your steak, as pink as you left it
                foreach (var s in steaks) Destroy(s.gameObject);
                Garnish.SlicedSteak(served, center + side * new Vector3(-0.015f, 0f, 0.02f), yaw + 12f, 0.16f, report.Inside, report.Outside);
            }
            else if (steaks.Count > 0)
            {
                // the round's steaks side by side across the back of the plate, never through each other: each is
                // turned long side front-to-back (keeping whichever face was up), measured, and the row shrunk a
                // little if it wouldn't fit inside the rim. The sides go in front of them, in what room is left.
                float radius = Mathf.Min(b.size.x, b.size.z) * 0.5f * 0.86f;
                const float gap = 0.012f;
                int n = steaks.Count;
                var lo = new Vector2[n]; var hi = new Vector2[n];
                float row = 0f, depth = 0f;
                for (int i = 0; i < n; i++)
                {
                    var s = steaks[i];
                    s.rotation = Quaternion.Euler(0f, yaw, s.eulerAngles.z);
                    Footprint(s, side, out lo[i], out hi[i]);
                    if (hi[i].x - lo[i].x > hi[i].y - lo[i].y)
                    {
                        s.rotation = Quaternion.Euler(0f, yaw + 90f, s.eulerAngles.z);
                        Footprint(s, side, out lo[i], out hi[i]);
                    }
                    row += hi[i].x - lo[i].x;
                    depth = Mathf.Max(depth, hi[i].y - lo[i].y);
                }
                row += gap * (n - 1);
                // the row's back corners inside the rim with room in front for the sides: a pair shrinks a little (to 75%)
                float k = Mathf.Clamp(radius * 1.6f / Mathf.Max(row, 1e-4f), 0.75f, 1f);
                if (k < 1f)
                    for (int i = 0; i < n; i++) { steaks[i].localScale *= k; lo[i] *= k; hi[i] *= k; }
                row = (row - gap * (n - 1)) * k + gap * (n - 1);
                depth *= k;
                float halfRow = row * 0.5f;
                float back = Mathf.Sqrt(Mathf.Max(0f, radius * radius - halfRow * halfRow));
                float rowZ = Mathf.Clamp(back - depth * 0.5f, -radius * 0.2f, radius * 0.45f);
                float x = -halfRow, top = 0f;
                for (int i = 0; i < n; i++)
                {
                    var s = steaks[i];
                    float w = hi[i].x - lo[i].x;
                    var at = new Vector2(x + w * 0.5f, rowZ) - (lo[i] + hi[i]) * 0.5f;   // its footprint's centre onto its slot
                    s.position = center + side * new Vector3(at.x, 0f, at.y);
                    s.position += Vector3.up * (center.y - Props.WorldBounds(s.gameObject).min.y);   // resting on the plate
                    top = Mathf.Max(top, Props.WorldBounds(s.gameObject).max.y);
                    s.SetParent(served, true);
                    x += w + gap;
                }
                // the sides in front of the row, as big as the room there allows
                float room = (rowZ - depth * 0.5f) + radius;   // from the row's front edge to the rim
                float fries = Mathf.Clamp(room * 0.95f, 0.06f, 0.13f), broccoli = Mathf.Clamp(room * 0.7f, 0.05f, 0.08f);
                float frontZ = rowZ - depth * 0.5f - 0.006f;
                Place(Pack.Fries, served, center + side * new Vector3(radius * 0.32f, 0f, frontZ - fries * 0.42f), yaw + 20f, fries);
                Place(Pack.Broccoli, served, center + side * new Vector3(-radius * 0.34f, 0f, frontZ - broccoli * 0.45f), yaw, broccoli);
                // a sprig laid along the first steak
                float firstX = -halfRow + (hi[0].x - lo[0].x) * 0.5f;
                var sprig = center + side * new Vector3(firstX, 0f, rowZ);
                Garnish.Rosemary(served, new Vector3(sprig.x, top + 0.004f, sprig.z), yaw + 6f, Mathf.Min(0.11f, depth * 0.85f));
                return who;
            }
            Place(Pack.Fries, served, center + side * new Vector3(0.12f, 0f, -0.06f), yaw + 20f, 0.13f);
            Place(Pack.Broccoli, served, center + side * new Vector3(-0.12f, 0f, -0.09f), yaw, 0.08f);
            Garnish.Rosemary(served, center + side * new Vector3(-0.015f, 0.035f, 0.09f), yaw + 100f, 0.13f);
            return who;
        }

        // a dinner plate (28 cm at life size: room for the round's pair of steaks side by side) and its cutlery
        const float PlateSize = 0.40f, CutleryOut = 0.27f;

        /// How far `t`'s meshes reach across (x) and along (y) a plate turned `frame`, measured from `t`'s pivot,
        /// in world units: the corners of each mesh's own bounds, so a turned steak isn't over-measured.
        static void Footprint(Transform t, Quaternion frame, out Vector2 min, out Vector2 max)
        {
            min = new Vector2(float.MaxValue, float.MaxValue); max = -min;
            var inv = Quaternion.Inverse(frame);
            foreach (var mf in t.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null) continue;
                var lb = mf.sharedMesh.bounds;
                for (int c = 0; c < 8; c++)
                {
                    var corner = lb.center + Vector3.Scale(lb.extents, new Vector3((c & 1) == 0 ? -1f : 1f, (c & 2) == 0 ? -1f : 1f, (c & 4) == 0 ? -1f : 1f));
                    var p = inv * (mf.transform.TransformPoint(corner) - t.position);
                    min = Vector2.Min(min, new Vector2(p.x, p.z));
                    max = Vector2.Max(max, new Vector2(p.x, p.z));
                }
            }
            if (min.x > max.x) { min = Vector2.zero; max = Vector2.zero; }
        }

        /// A plate's own bounds, leaving out whatever's on it (`food`, may be null).
        static Bounds PlateBounds(Transform plate, Transform food)
        {
            Bounds b = default; bool any = false;
            foreach (var r in plate.GetComponentsInChildren<Renderer>())
            {
                if (food != null && r.transform.IsChildOf(food)) continue;
                if (any) b.Encapsulate(r.bounds); else { b = r.bounds; any = true; }
            }
            return any ? b : new Bounds(plate.position, Vector3.one * 0.05f);
        }

        Light MakeLamp(string name, Vector3 pos, Color color, float intensity, float range)
        {
            var l = new GameObject(name).AddComponent<Light>();
            l.transform.position = pos;
            l.type = LightType.Point; l.color = color; l.intensity = intensity; l.range = range;
            l.shadows = LightShadows.Soft;   // warm soft shadows at night, when the lamps carry the kitchen (PC quality; costs a little)
            l.shadowStrength = 0.65f;
            return l;
        }

        void ComputePoses()
        {
            float eye = FloorY + Profile.EyeHeight * WorldScale;
            var standing = new Vector3(PanCenter.x + 0.1f, eye, PanCenter.z + 0.78f);
            var friendsFocus = new Vector3(TableCenter.x, FloorY + 1.25f * WorldScale, TableCenter.z + 0.45f);   // chest height across the table
            float front = StoveFront != 0f ? StoveFront : PanCenter.z + 0.35f;
            if (Profile.Mom == MomRole.Cooks)
            {
                // Level 1 is placed once Mom is (ChildPose); until then, a step back from the stove at child height
                var at = new Vector3(PanCenter.x + 0.5f, Mathf.Max(eye, CounterSpot.y + 0.12f), front + 1f);
                _cam.PanPose = Pose(at, new Vector3(PanCenter.x, CounterSpot.y + 0.3f, PanCenter.z), 68f);
            }
            else
            {
                // at the pan you lean in over the stove and look down at it, the counter things off to the left (shot 5);
                // how high you stand and how far you lean in is your age: a kid close and low, an old cook stooped in
                float lean = Profile.Stage == LifeStage.Kid ? 0.5f : Profile.Stage == LifeStage.Elder ? 0.55f : 0.62f;
                var at = new Vector3(PanCenter.x + 0.1f, Mathf.Max(eye, PanCenter.y + 0.45f), PanCenter.z + lean);
                // a shaky hand is the point of the old cook's view: look a little toward the spatula so it's in frame
                var look = PanCenter + (Profile.Tremor > 0f ? new Vector3(-0.1f, 0f, -0.04f) : new Vector3(0.14f, 0f, -0.06f));
                _cam.PanPose = Pose(at, look, Profile.Stage == LifeStage.Kid ? 60f : 56f);
            }
            _cam.FriendsPose = Pose(standing, friendsFocus, 60f);
            var intro = new Vector3(TableCenter.x - 3.7f, FloorY + 3.4f, TableCenter.z + 3.2f);
            _cam.IntroPose = _sceneIntroPose ?? Pose(intro, (TableCenter + PanCenter) * 0.5f + Vector3.up * 0.2f, 34f);
            // a prefab kitchen is a closed room now: its wide shot is from inside (a scene camera placed outside it
            // looked in over the walls, at the outside of the room)
            if (PrefabKitchen && !InRoom(_cam.IntroPose.Position)) _cam.IntroPose = InsidePose();
            // behind the two friends on the far side, between their shoulders, looking across the table (shot 2)
            // (a prefab kitchen's big round table needs the camera further back to get the friends in)
            float back = Mathf.Min(TableCenter.z + TableSize.z * 0.5f + (PrefabKitchen ? 1.1f : 0.42f), RoomBounds.size.x > 0.5f ? RoomBounds.max.z - 0.08f : 99f);
            float midX = ChairSeats.Count >= 2 ? (ChairSeats[0].x + ChairSeats[1].x) * 0.5f : TableCenter.x;
            _tablePose = Pose(new Vector3(midX, FloorY + 1.62f * WorldScale, back), new Vector3(midX, TableCenter.y, TableCenter.z - 0.25f), 70f);
        }

        /// Level 1 at the stove: a small child a step behind Mom, at her elbow on the pan's side. Eyes just over the
        /// counter, so the pan is nearly at eye level past her arm and she towers on the right.
        CamPose ChildPose()
        {
            var m = _mom.transform.position;
            float eye = Mathf.Max(FloorY + Profile.EyeHeight * WorldScale, CounterSpot.y + 0.12f);
            var at = new Vector3(PanCenter.x + 0.75f, eye, m.z + 0.7f);
            return Pose(at, new Vector3(PanCenter.x - 0.1f, CounterSpot.y + 0.22f, PanCenter.z + 0.1f), 68f);
        }

        /// The title's shot: beside the pan on the counter side, high enough to see over its rim to the steaks lying on
        /// its floor, the tiles behind. Aimed below the steaks so they sit above the middle of the frame, between the
        /// name at the top and the buttons at the bottom.
        CamPose TitlePose()
        {
            var at = PanCenter + new Vector3(0.7f, 0.3f, 0.27f);
            return Pose(at, PanCenter + new Vector3(0f, -0.04f, -0.02f), 34f);
        }

        bool InRoom(Vector3 p) => p.x > RoomBounds.min.x && p.x < RoomBounds.max.x && p.z > RoomBounds.min.z && p.z < RoomBounds.max.z && p.y < RoomBounds.max.y;

        /// The whole of a prefab kitchen from inside: high in the corner by its fourth wall, looking across the room
        /// to the far corner (the stove wall on the left, the window ahead).
        CamPose InsidePose()
        {
            var b = RoomBounds;
            var from = new Vector3(b.max.x - InsideShotInset.x, b.min.y + InsideShotInset.y, b.max.z - InsideShotInset.z);
            return Pose(from, new Vector3(b.center.x - 1.2f, b.min.y + 1.0f, b.center.z - 1.0f), InsideShotFov);
        }

        /// Behind the end screen: the scene's EndShot if it has one, else the close-up set by EndShotFrom/At/Fov.
        /// (It used to pull back out to the opening wide shot: the whole map.)
        CamPose EndPose()
        {
            if (EndShot != null)
            {
                var c = EndShot.GetComponent<Camera>();
                return new CamPose(EndShot.position, EndShot.eulerAngles, c != null ? c.fieldOfView : EndShotFov);
            }
            return Pose(PanCenter + EndShotFrom, PanCenter + EndShotAt, EndShotFov);
        }

        /// Mom (Level 1) in or out of the picture: her body, and the hand she keeps on the spatula.
        void ShowCook(bool on)
        {
            if (_mom != null) _mom.gameObject.SetActive(on);
            if (_momSpatulaHand != null) _momSpatulaHand.SetActive(on);
        }

        static CamPose Pose(Vector3 from, Vector3 lookAt, float fov)
            => new CamPose(from, Quaternion.LookRotation(lookAt - from, Vector3.up).eulerAngles, fov);

        // ------------------------------------------------------------------ the evening
        IEnumerator Run()
        {
            int steaks = Mathf.Max(1, Profile.Steaks);

            // --- shot 1: the title, over the house at dusk (the first level only)
            Current = Phase.Title;
            _hud.SetChrome(false);
            if (Profile.ShowTitle)
            {
                // behind the menu: a close-up of steaks sizzling in the pan, nobody in frame
                ShowCook(false);
                _steak.NewSteaks();
                _steak.SetShowcase(true);   // they sizzle but don't cook, so they can't burn while the menu waits
                _steak.SetHeat(true);
                _cam.Cut(TitlePose());
                _hud.ShowTitle(true);
                bool start = false;
                _hud.OnStart += () => start = true;
                _hud.OnQuit += Quit;
                while (!start) yield return null;   // (Esc opens Settings, which has Exit Game)
                _hud.ShowTitle(false);
                _steak.ClearSteaks();   // the real ones go in when the cooking starts
                ShowCook(true);
                _uiAudio.PlayOneShot(_chime, 0.4f);
            }

            // --- the storyboard: this stage's drawn panels, before the kitchen
            yield return _hud.PlayCutscene(Profile.Cutscene, Profile.PanelSeconds);

            // --- shot 2: they're here — over their shoulders, across the table (the dinner party only)
            Current = Phase.Intro;
            if (_friends != null)
            {
                foreach (var f in _friends) f.gameObject.SetActive(true);
                _cam.Cut(_tablePose);
                _hud.ShowCard("They're here.", "You've been practising this steak.", 3.4f);
                yield return new WaitForSeconds(3.8f);
            }

            // --- shot 3: the whole kitchen: where you are, and how old
            _cam.Set(Attention.Intro, instant: true);
            _hud.SetChrome(true);
            _hud.SetRound(Profile.Place);
            _hud.ShowCard(Profile.Place + "<size=60%><alpha=#99>   age " + Profile.Age, Profile.IntroLine, 3.8f);
            yield return new WaitForSeconds(4.2f);

            for (Round = 1; Round <= steaks; Round++)
            {
                // --- shot 4: into the fridge for the steaks
                Current = Phase.Fetch;
                _hud.SetRound(steaks > 1 ? "Steak " + Round + " <alpha=#80>of " + steaks : Profile.Place);
                if (Round > 1) _hud.ShowCard("Steak " + Round + " of " + steaks, "", 2.2f);
                if (_fridge != null) yield return _fridge.Play(_cam, Round == 1 ? 3.2f : 2.6f);

                // --- shot 5: the stove
                _cam.Set(Attention.Pan, instant: true);
                if (Round == 1)
                {
                    if (_talk != null) _talk.StartCookingTalk(ConversationScript.CookingBeats());
                    if (Profile.Mom == MomRole.None)
                        _hud.ShowCard("", "Cook both sides. Serve when the Heat bar reaches the red.", 4f, 270f);   // up under the bar, off the pan
                }
                Current = Phase.Cooking;
                _forcedServe = false;
                _steak.NewSteaks();
                _steak.SetHeat(true);

                if (Profile.Mom == MomRole.Cooks) yield return _coach.MomCooks();
                if (Profile.Mom == MomRole.Guides) _coach.Tips(true);
                while (!_steak.Served)
                {
                    // no safety net (Level 2): past saving, and the level's over; try again
                    if (Profile.OvercookFails && _steak.Doneness > Profile.OvercookAt) { yield return Overcooked(); yield break; }
                    if (_steak.Doneness > 1.5f && !_forcedServe)
                    {
                        _forcedServe = true;
                        if (_talk != null) _talk.Interject(ConversationScript.Maya, "Chef— that one's done. Plate it.");
                        else if (_coach != null) _coach.Say("That one's done. Plate it!");
                        StartCoroutine(ForceServeSoon(6f));
                    }
                    yield return null;
                }
                if (_coach != null) { _coach.Tips(false); _coach.Hush(); }
                _pendingKey = null;

                // --- shot 6: the plate, from above, while the table rates it
                Current = Phase.Rating;
                var report = _steak.Report();
                Reports.Add(report);
                var plate = PlateRound(Round, report);
                if (plate != -1) { _cam.Cut(PlatePose(plate)); if (_friends != null) foreach (var f in _friends) f.SitBack(true); }
                _uiAudio.PlayOneShot(_chime, 0.5f);
                _hud.ShowRating(Round, steaks, report, RatingSeconds);
                if (_talk != null)
                {
                    var verdict = ConversationScript.SteakVerdict(report);
                    _talk.Interject(UnityEngine.Random.Range(0, 3), verdict[UnityEngine.Random.Range(0, verdict.Length)]);
                }
                else if (_coach != null) _coach.Say(MomVerdict(report), 1.6f);
                yield return new WaitForSeconds(RatingSeconds + 0.5f);
                if (_coach != null) _coach.Hush();
                if (_friends != null) foreach (var f in _friends) f.SitBack(false);
            }

            // --- goodnight
            Current = Phase.Ending;
            if (_talk != null) _talk.Stop();
            _hud.ClearSubtitle();
            if (_friends != null)
            {
                _hud.ShowCard("", "Coats. Hugs at the door.", 3.5f);
                yield return new WaitForSeconds(2f);
                foreach (var f in _friends) f.gameObject.SetActive(false);
            }
            _cam.Cut(EndPose());   // a close-up of the stove, the pan empty, the lights going down
            yield return new WaitForSeconds(2f);
            int sum = 0;
            foreach (var r in Reports) sum += r.Score;
            LifeLog.Record(Profile, Reports.Count > 0 ? Mathf.RoundToInt(sum / (float)Reports.Count) : 0);
            bool hasNext = !string.IsNullOrEmpty(NextLevel) && Application.CanStreamedLevelBeLoaded(NextLevel);
            _hud.ShowEnd(Profile.EndHeading, Profile.EndLine, Reports, _talk != null ? _talk.Caught : null, _talk != null ? _talk.Missed : null,
                hasNext, hasNext ? null : LifeLog.Entries);

            while (true)
            {
                var kb = DinnerHUD.Paused ? null : Keyboard.current;
                if (kb != null && kb.rKey.wasPressedThisFrame) SceneManager.LoadScene(SceneManager.GetActiveScene().name);
                if (kb != null && hasNext && kb.nKey.wasPressedThisFrame) SceneManager.LoadScene(NextLevel);
                yield return null;
            }
        }

        /// What Mom says when the plate comes out: about your steak, or, in the level where she cooked it and you
        /// helped, about that.
        string MomVerdict(SteakReport r)
        {
            if (r.Burnt) return "Well. We'll open a window.";
            if (Profile.Mom == MomRole.Cooks)
                return r.Score >= 85 ? "That's how it's done. I couldn't have managed without my helper." : "Not my best. We'll do better next time, you and me.";
            if (r.Score >= 85) return "Look at that. Better than mine.";
            if (r.Score >= 65) return "That's a good steak. Really.";
            return "Next time it'll be even better.";
        }

        /// Straight down onto a plate, its diner's side at the bottom of the frame: fork left, knife right.
        /// `who`: a friend's index, or -2 for your own plate.
        CamPose PlatePose(int who)
        {
            var plate = who >= 0 ? _plates[who] : _myPlate;
            var c = Props.WorldBounds(plate.gameObject).center;
            var away = who >= 0 ? _friends[who].transform.forward : Vector3.forward;   // you sit on the near side, facing +z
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

        /// The steak went past OvercookAt with no one to save it (Level 2): the burner off, the cooking stops where it
        /// is, smoking in the pan, and the level ends on a fail screen. Try again (or R) starts it over.
        IEnumerator Overcooked()
        {
            Current = Phase.Ending;
            _steak.SetHeat(false);
            if (_coach != null) { _coach.Tips(false); _coach.Hush(); }
            if (_talk != null) _talk.Stop();
            _pendingKey = null;
            _hud.ShowFail("Overcooked.", "It went past well done. Mom opens a window and doesn't say anything.");
            while (true)
            {
                var kb = DinnerHUD.Paused ? null : Keyboard.current;
                if (kb != null && kb.rKey.wasPressedThisFrame) SceneManager.LoadScene(SceneManager.GetActiveScene().name);
                yield return null;
            }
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
            if (Film.Shooting) _filmHour += Film.HoursPerSecond / Film.Fps;   // the film's own clock, a frame at a time
            _hud.SetClock(ClockString(), "Age " + Profile.Age);
            _day.Update(HourOfDay, Time.deltaTime, Current == Phase.Ending);
            if (_house != null) _house.Tick(_cam.transform.position, HourOfDay);
            // your own hands belong to the shots through your eyes; in the wide shots they'd float in the air
            bool throughYourEyes = _cam.Target == Attention.Pan || _cam.Target == Attention.Friends;
            foreach (var h in _firstPerson) if (h != null && h.activeSelf != throughYourEyes) h.SetActive(throughYourEyes);
            HandleInput();
            Shake();
            if (_pendingKey != null && Time.time >= _pendingAt) { var k = _pendingKey; _pendingKey = null; Act(k, true); }
            UpdateHud();
        }

        void HandleInput()
        {
            var kb = Keyboard.current;
            if (kb == null || DinnerHUD.Paused || Film.Shooting) return;   // Settings is open, or the film is directing
            if (Current != Phase.Cooking) return;   // the other shots play out on their own

            bool atPan = _cam.Target == Attention.Pan;
            if (Dialogue && (kb.spaceKey.wasPressedThisFrame || kb.tabKey.wasPressedThisFrame))
                _cam.Set(atPan ? Attention.Friends : Attention.Pan);

            if (kb.hKey.wasPressedThisFrame) OnKey("H");
            if (kb.fKey.wasPressedThisFrame) OnKey("F");
            if (kb.sKey.wasPressedThisFrame) OnKey("S");
            if (kb.bKey.wasPressedThisFrame) OnKey("B");
            if (kb.eKey.wasPressedThisFrame) OnKey("E");

            if (_talk != null && !atPan && kb.qKey.wasPressedThisFrame && _talk.AskWhatWasThat()) _hud.Flash(0.15f);
        }

        /// A pan key (H F S B) or Serve (E), from the keyboard or the Serve button.
        void OnKey(string key)
        {
            if (Current != Phase.Cooking) return;
            if (_cam.Target != Attention.Pan || _cam.Turning)
            {
                if (Dialogue) _cam.Set(Attention.Pan);   // you have to turn back first; that costs you the sentence
                return;
            }
            if (Profile.Mom == MomRole.Cooks)
            {
                // you're six: you press what Mom asks for, when she asks
                if (_coach.Allows(key)) { Act(key, false); _coach.Pressed(key); }
                else _hud.PanCue("Mom's got it. Watch for now.", 1.6f);
                return;
            }
            if (Profile.Reaction > 0f)
            {
                // old hands: the key goes in, the hand follows a moment later (one move at a time)
                if (_pendingKey != null) return;
                _pendingKey = key;
                _pendingAt = Time.time + Profile.Reaction * UnityEngine.Random.Range(0.7f, 1.4f);
                return;
            }
            Act(key, false);
        }

        /// Do what a key does. `steadiness`: whether a shaky hand gets a chance to fumble it.
        void Act(string key, bool steadiness)
        {
            if (Current != Phase.Cooking || _steak.Served) return;
            _hud.Reveal(key);   // found it yourself before anyone showed you: it's on screen from now on
            float slip = steadiness ? Profile.Tremor : 0f;
            bool fumble(float chance) => UnityEngine.Random.value < chance * slip;
            switch (key)
            {
                case "H": _steak.CycleHeat(); break;
                case "F":
                    if (fumble(0.45f)) { _jolt = 1f; _hud.PanCue("Your hand shakes. The spatula skates off the steak.", 2.2f); }
                    else _steak.Flip();
                    break;
                case "S":
                    if (fumble(0.4f)) { _jolt = 0.6f; _hud.PanCue("Most of the salt misses the pan.", 2.2f); }
                    else _steak.Season();
                    break;
                case "B":
                    if (_steak.ButterIn && fumble(0.45f)) { _jolt = 0.7f; _hud.PanCue("The spoon wobbles. Butter on the stovetop.", 2.2f); }
                    else _steak.AddButter();
                    break;
                case "E": _steak.Serve(); break;
            }
        }

        /// The elder's hand on the spatula: a fine, constant tremor, and a jolt when a move slips.
        void Shake()
        {
            if (Profile.Tremor <= 0f || _steak == null) return;
            _jolt = Mathf.MoveTowards(_jolt, 0f, Time.deltaTime * 1.6f);
            float t = Time.time, amp = Profile.Tremor * (1f + 3f * _jolt);
            float n(float seed, float hz) => (Mathf.PerlinNoise(t * hz, seed) - 0.5f) * 2f;
            _steak.SpatulaShake = new Vector3(n(0.3f, 6.2f), n(2.1f, 5.4f) * 0.5f, n(4.7f, 6.8f)) * 0.006f * amp;   // pan-local: ~6 mm
            _steak.SpatulaShakeEuler = new Vector3(n(6.1f, 5.9f), n(8.3f, 6.6f), n(9.9f, 5.1f)) * 2.5f * amp;
        }

        void UpdateHud()
        {
            // the stove HUD only while cooking; its pan half flips away as soon as you turn to the table
            _hud.SetStove(Current == Phase.Cooking, _cam.Target == Attention.Pan, _talk != null && _talk.AskableBeat != null, _steak);
            if (_pendingKey != null) _hud.PanCue("…", 0.2f);   // the hand still on its way
            if (_talk == null) return;   // no table talk: the subtitle box is Mom's (the Coach), or empty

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
            if (_talk != null)
            {
                var lines = ConversationScript.SmokeReactions;
                _talk.Interject(UnityEngine.Random.Range(0, 3), lines[UnityEngine.Random.Range(0, lines.Length)]);
            }
            else if (_coach == null) _hud.PanCue("<color=#E58A5C>Smoke. The alarm's going.</color>", 2.4f);   // Mom's tips cover it when she's there
        }

        void OnLaughter()
        {
            if (Current == Phase.Cooking && !_cam.AttendingFriends) _hud.PanCue("behind you: everyone laughs", 2.2f);
        }

        void OnBeatEnded(Beat beat, bool caught)
        {
            if (Current == Phase.Cooking && !caught && !_cam.AttendingFriends) _hud.PanCue("...you missed something", 2.2f);
        }

        /// The level's clock as an hour of the day, for DayCycle: the light is whatever time it is in this level.
        float HourOfDay => Film.Shooting ? _filmHour : Profile.StartHour + _clockMinutes / 60f;

        string ClockString()
        {
            int total = Profile.StartHour * 60 + Mathf.FloorToInt(_clockMinutes);
            int h = (total / 60) % 24, m = total % 60;
            int h12 = h % 12 == 0 ? 12 : h % 12;
            return h12 + ":" + m.ToString("00") + (h >= 12 ? " PM" : " AM");
        }
    }

    /// Reads the imported kitchen for the few things the game needs, hides the model's own pan,
    /// and switches off the camera and area lights that came along with the FBX.
    public static class KitchenLayout
    {
        // The model's own pan on the burner and its own place settings on the table are hidden by where they sit
        // (below), not by material name: the names shift between imports, and lists of them ended up hiding the
        // chair seats, the wooden floor, the plates on the wall shelf and a panel on the oven.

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
                }
            }
            if (hasStove)
            {
                FindBurners(g, stove, renderers);
                // the hob is set back in the counter: the front edge is the cabinet's (or oven's) under it
                float front = stove.max.z;
                foreach (var r in renderers)
                {
                    var b = r.bounds;
                    bool under = b.min.x < g.PanCenter.x && b.max.x > g.PanCenter.x && b.min.z < g.PanCenter.z && b.max.z > g.PanCenter.z
                                 && b.max.y <= stove.max.y + 0.05f && b.max.y > stove.max.y - 0.3f && b.size.y > 0.5f && b.size.z < 1.6f;
                    if (under) front = Mathf.Max(front, b.max.z);
                }
                g.StoveFront = front;
            }
            FindFridge(g, renderers);
            // the view out of the window is a thin plane with a strong glow; the day cycle drives it
            g.WindowGlow.Clear();
            foreach (var r in renderers)
            {
                var m = r.sharedMaterial;
                bool glows = m != null && m.IsKeywordEnabled("_EMISSION") && m.HasProperty("_EmissionColor") && m.GetColor("_EmissionColor").maxColorComponent > 2f;
                var s = r.bounds.size;
                if (glows && Mathf.Min(s.x, Mathf.Min(s.y, s.z)) < 0.05f && Mathf.Max(s.x, Mathf.Max(s.y, s.z)) > 0.5f) g.WindowGlow.Add(r);
            }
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
            // the floor the furniture stands on: the top of the highest room-wide slab (the wooden layer on the base)
            float floorTop = float.MinValue;
            foreach (var r in renderers)
            {
                var b = r.bounds;
                if (r.enabled && b.size.x > 3f && b.size.z > 3f && b.size.y < 0.5f && b.max.y < 1f && b.max.y > floorTop) { floorTop = b.max.y; g.FloorSlab = r; }
                if (b.size.x > 8f && b.size.z > 8f && b.size.y > 4f) g.Backdrop = r;   // the model's studio backdrop, far bigger than the room
            }
            if (floorTop > float.MinValue) g.FloorY = floorTop;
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
            g.StoveFront = ob.max.z;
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
            // (the cabinet's own top: it sits a few cm under the hob, and things set at hob height floated over it)
            g.CounterSpot = cab != null && TryBounds(cab, out var cb) ? new Vector3(cb.center.x, cb.max.y, cb.center.z) : g.PanCenter + new Vector3(-1.2f, 0f, 0f);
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
