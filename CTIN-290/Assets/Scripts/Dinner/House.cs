using TMPro;
using UnityEngine;

namespace Dinner
{
    /// The rest of the house round the first kitchen. The kitchen model is a cutaway on a base: two walls and a floor,
    /// open on the other two sides, standing in front of a plain grey studio backdrop. This puts a house there instead:
    /// - Outside the cutaway (the wide shots look in from there): the kitchen's own floor carries on, and its two
    ///   walls run on past the corner, so the frame is filled with house instead of backdrop.
    /// - Inside (the shots at the stove): the two open sides are closed with walls that look like walls (skirting,
    ///   panelling to a rail, a door with the child's height pencilled up its frame, pictures, a calendar showing the
    ///   level's month and year, a clock that keeps the game's time) and there's a ceiling. Those only exist while
    ///   the camera is in the room, so the cutaway stays open from outside.
    public class House : MonoBehaviour
    {
        GameObject _inside;
        Transform _hourHand, _minuteHand;

        /// Where the things that tell the time are, and the way their wall faces (into the room): for a shot of them.
        public Vector3 CalendarPoint { get; private set; }
        public Vector3 ClockPoint { get; private set; }
        public Vector3 DoorMarksPoint { get; private set; }
        public Vector3 WallFacing { get; private set; }
        /// Along that wall, toward the open middle of the room: a camera stepped this way sees the wall at an angle.
        public Vector3 WallAlong { get; private set; }
        public bool HasCalendar { get; private set; }
        public bool HasDoorMarks { get; private set; }
        Bounds _room;

        class Look
        {
            public Material Wall, Panel, Trim, Door, DoorPanel, Brass, Wood, Paper, Red, Ink, Sky, Hill, Sun, Dot, ClockFace;
            public Look(Color wall)
            {
                Wall = Visuals.Opaque(wall, 0.15f);
                Panel = Visuals.Opaque(Color.Lerp(wall, new Color(1f, 0.95f, 0.86f), 0.5f), 0.2f);
                Trim = Visuals.Opaque(new Color(0.96f, 0.93f, 0.87f), 0.25f);
                Door = Visuals.Opaque(new Color(0.42f, 0.6f, 0.52f), 0.25f);
                DoorPanel = Visuals.Opaque(new Color(0.5f, 0.68f, 0.59f), 0.25f);
                Brass = Visuals.Opaque(new Color(0.85f, 0.68f, 0.3f), 0.6f);
                Wood = Visuals.Opaque(new Color(0.45f, 0.29f, 0.18f), 0.3f);
                Paper = Visuals.Opaque(new Color(0.98f, 0.96f, 0.9f), 0.1f);
                Red = Visuals.Opaque(new Color(0.76f, 0.15f, 0.18f), 0.15f);
                Ink = Visuals.Opaque(new Color(0.2f, 0.16f, 0.14f), 0.1f);
                Sky = Visuals.Opaque(new Color(0.62f, 0.8f, 0.9f), 0.1f);
                Hill = Visuals.Opaque(new Color(0.45f, 0.65f, 0.4f), 0.1f);
                Sun = Visuals.Opaque(new Color(0.98f, 0.8f, 0.35f), 0.1f);
                Dot = Visuals.Opaque(new Color(0.7f, 0.68f, 0.64f), 0.1f);
                ClockFace = Visuals.Opaque(new Color(0.99f, 0.97f, 0.92f), 0.2f);
            }
        }

        /// `month`, `year`: on the calendar (year 0: no calendar). `age`: the height marks on the door frame go up to it.
        public static House Build(DinnerGame g, string month, int year, int age)
        {
            var b = g.RoomBounds;
            if (b.size.x < 0.5f) return null;
            var h = new GameObject("House").AddComponent<House>();
            h._room = b;
            float s = g.WorldScale, floor = g.FloorY, height = b.max.y - floor, below = floor - b.min.y;
            var slab = g.FloorSlab != null ? g.FloorSlab.bounds : b;   // its edges on the walled sides are those walls' inner faces
            var look = new Look(g.WallColor);

            // --- outside the cutaway: the model's studio backdrop goes, the floor and the two walls carry on
            if (g.Backdrop != null) g.Backdrop.enabled = false;
            var outside = new GameObject("Outside").transform;
            outside.SetParent(h.transform, false);
            var mesh = g.FloorSlab != null ? g.FloorSlab.GetComponent<MeshFilter>() : null;
            if (mesh != null)
                for (int ix = 0; ix <= 2; ix++)
                    for (int iz = 0; iz <= 2; iz++)
                    {
                        if (ix == 0 && iz == 0) continue;   // the kitchen's own
                        var tile = new GameObject("Floor", typeof(MeshFilter), typeof(MeshRenderer));
                        tile.transform.SetParent(outside, false);
                        tile.transform.SetPositionAndRotation(g.FloorSlab.transform.position + new Vector3(-ix * slab.size.x, 0f, iz * slab.size.z), g.FloorSlab.transform.rotation);
                        tile.transform.localScale = g.FloorSlab.transform.lossyScale;
                        tile.GetComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
                        tile.GetComponent<MeshRenderer>().sharedMaterials = g.FloorSlab.sharedMaterials;
                    }
            float run = slab.size.x * 2f, tall = height + 1.2f;
            // the tiled wall runs on past the stove (seen from the room's side, it goes off to the right, toward -x)
            var on = Wall(outside, "WallPastStove", new Vector3(b.min.x, floor, slab.min.z), Vector3.forward, run, tall, below, look, s);
            Door(on, run * 0.2f, s, look, 0, null);
            Picture(on, new Vector2(run * 0.42f, 1.6f * s), new Vector2(0.5f, 0.38f) * s, s, look);
            Picture(on, new Vector2(run * 0.55f, 1.75f * s), new Vector2(0.3f, 0.4f) * s, s, look);
            // the window wall runs on toward the front (from the room's side it comes in from the left)
            var front = Wall(outside, "WallPastWindow", new Vector3(slab.max.x, floor, b.max.z + run), Vector3.left, run, tall, below, look, s);
            Picture(front, new Vector2(run * 0.75f, 1.65f * s), new Vector2(0.55f, 0.4f) * s, s, look);

            // --- inside: the open sides closed, a ceiling. Only while the camera's in the room.
            h._inside = new GameObject("Inside");
            h._inside.transform.SetParent(h.transform, false);
            var inside = h._inside.transform;
            // beside the stove (the cook's right): the door, the calendar, the clock
            var side = Wall(inside, "WallBesideStove", new Vector3(b.min.x + 0.01f, floor, b.min.z), Vector3.right, b.size.z, height, below, look, s);
            float w = b.size.z;
            Door(side, w * 0.7f, s, look, age, g.TextFont);
            if (year > 0) Calendar(side, new Vector2(w * 0.4f, 1.3f * s), s, look, month, year, g.DisplayFont);
            h.Clock(side, new Vector2(w * 0.4f, 1.9f * s), s, look);
            h.WallFacing = Vector3.right;
            h.WallAlong = Vector3.forward;
            h.HasCalendar = year > 0;
            h.CalendarPoint = side.TransformPoint(new Vector3(w * 0.4f, 1.3f * s, 0f));
            h.ClockPoint = side.TransformPoint(new Vector3(w * 0.4f, 1.9f * s, 0f));
            h.HasDoorMarks = age >= 2;
            h.DoorMarksPoint = side.TransformPoint(new Vector3(w * 0.7f + (0.43f + 0.09f) * s, 1.15f * s, 0f));   // the right-hand frame, at a child's height
            Picture(side, new Vector2(w * 0.9f, 1.6f * s), new Vector2(0.34f, 0.44f) * s, s, look);
            // behind you
            var back = Wall(inside, "WallBehind", new Vector3(b.min.x, floor, b.max.z - 0.01f), Vector3.back, b.size.x, height, below, look, s);
            Picture(back, new Vector2(b.size.x * 0.3f, 1.6f * s), new Vector2(0.6f, 0.42f) * s, s, look);
            Picture(back, new Vector2(b.size.x * 0.62f, 1.7f * s), new Vector2(0.32f, 0.42f) * s, s, look);
            var ceiling = Visuals.Primitive(PrimitiveType.Quad, "Ceiling", inside, new Vector3(b.center.x, b.max.y - 0.01f, b.center.z), new Vector3(b.size.x, b.size.z, 1f), Visuals.Opaque(Color.Lerp(g.WallColor, Color.white, 0.5f), 0.1f));
            ceiling.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
            return h;
        }

        /// Round a prefab kitchen (the dorm, the apartment): a room open on its +x side, standing on a flat blue plinth
        /// under a blank backdrop. The plinth goes; the kitchen's own floor tiles carry on in every direction the wide
        /// shot looks, walls run on from the two far corners (other rooms), and the rest of the building falls away
        /// into the dark (distance fog, well beyond the room, in the colour of the hour).
        public static House Around(DinnerGame g, string month, int year)
        {
            var b = g.RoomBounds;
            if (b.size.x < 0.5f || g.KitchenRoot == null) return null;
            var h = new GameObject("House").AddComponent<House>();
            h._room = b;
            h._fog = true;
            var outside = new GameObject("Outside").transform;
            outside.SetParent(h.transform, false);
            foreach (var mf in g.KitchenRoot.GetComponentsInChildren<MeshFilter>(true))
            {
                var src = mf.GetComponent<Renderer>();
                if (src == null) continue;
                if (mf.name == "Base_back") { src.enabled = false; continue; }
                if (!mf.name.StartsWith("Floor_Kitchen") || !src.enabled || !mf.gameObject.activeInHierarchy) continue;   // the floor that's showing (the kitchen has a light one and a dark one)
                var size = src.bounds.size;
                for (int ix = -3; ix <= 1; ix++)
                    for (int iz = -4; iz <= 1; iz++)
                    {
                        if (ix == 0 && iz == 0) continue;   // the kitchen's own
                        var tile = new GameObject("Floor", typeof(MeshFilter), typeof(MeshRenderer));
                        tile.transform.SetParent(outside, false);
                        tile.transform.SetPositionAndRotation(mf.transform.position + new Vector3(ix * size.x, 0f, iz * size.z), mf.transform.rotation);
                        tile.transform.localScale = mf.transform.lossyScale;
                        tile.GetComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                        tile.GetComponent<MeshRenderer>().sharedMaterials = src.sharedMaterials;
                    }
            }
            // walls as thick and as tall as the kitchen's, running on from its two far corners
            var wall = Visuals.Opaque(new Color(0.9f, 0.9f, 0.86f), 0.15f);
            var trim = Visuals.Opaque(new Color(0.72f, 0.74f, 0.8f), 0.2f);
            float run = b.size.z, t = 0.6f, tall = b.size.y, y = b.min.y + tall * 0.5f;
            void Run(string name, Vector3 centre, Vector3 size)
            {
                Visuals.Primitive(PrimitiveType.Cube, name, outside, centre, size, wall);
                Visuals.Primitive(PrimitiveType.Cube, name + "Skirting", outside, new Vector3(centre.x, b.min.y + 0.09f, centre.z), new Vector3(size.x + 0.04f, 0.18f, size.z + 0.04f), trim);
            }
            Run("WallOnLeft", new Vector3(b.min.x + t * 0.5f, y, b.min.z - run * 0.5f), new Vector3(t, tall, run));
            Run("WallOnRight", new Vector3(b.min.x + t * 0.5f, y, b.max.z + run * 0.5f), new Vector3(t, tall, run));
            Run("WallBackLeft", new Vector3(b.min.x - run * 0.5f, y, b.min.z + t * 0.5f), new Vector3(run, tall, t));
            Run("WallBackRight", new Vector3(b.min.x - run * 0.5f, y, b.max.z - t * 0.5f), new Vector3(run, tall, t));

            // --- inside: the open side closed with a wall (a clock and the calendar on it, pictures), and a ceiling.
            // Only while the camera's in the room, like the first kitchen's.
            h._inside = new GameObject("Inside");
            h._inside.transform.SetParent(h.transform, false);
            float s = g.WorldScale, w = b.size.z;
            var look = new Look(new Color(0.9f, 0.9f, 0.86f));
            var east = Wall(h._inside.transform, "WallFourth", new Vector3(b.max.x - 0.01f, b.min.y, b.max.z), Vector3.left, w, tall, 0f, look, s);
            if (year > 0) Calendar(east, new Vector2(w * 0.3f, 1.45f * s), s, look, month, year, g.DisplayFont);
            h.Clock(east, new Vector2(w * 0.3f, 2.02f * s), s, look);
            Picture(east, new Vector2(w * 0.12f, 1.6f * s), new Vector2(0.4f, 0.5f) * s, s, look);
            Picture(east, new Vector2(w * 0.46f, 1.65f * s), new Vector2(0.55f, 0.4f) * s, s, look);
            h.WallFacing = Vector3.left;
            h.WallAlong = Vector3.back;
            h.HasCalendar = year > 0;
            h.CalendarPoint = east.TransformPoint(new Vector3(w * 0.3f, 1.45f * s, 0f));
            h.ClockPoint = east.TransformPoint(new Vector3(w * 0.3f, 2.02f * s, 0f));
            var ceiling = Visuals.Primitive(PrimitiveType.Quad, "Ceiling", h._inside.transform, new Vector3(b.center.x, b.max.y - 0.01f, b.center.z), new Vector3(b.size.x, b.size.z, 1f), Visuals.Opaque(new Color(0.95f, 0.95f, 0.92f), 0.1f));
            ceiling.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
            return h;
        }

        bool _fog;

        /// Each frame: the inside walls exist while `eye` (the camera) is in the room; the clock shows `hour`.
        public void Tick(Vector3 eye, float hour)
        {
            if (_fog)
            {
                // the building beyond the kitchen fades out: nothing nearer than 24 m (the whole room) is touched
                var dark = RenderSettings.ambientEquatorColor * 0.3f; dark.a = 1f;
                RenderSettings.fog = true;
                RenderSettings.fogMode = FogMode.Linear;
                RenderSettings.fogStartDistance = 24f; RenderSettings.fogEndDistance = 44f;
                RenderSettings.fogColor = dark;
                var cam = Camera.main;
                if (cam != null) { cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = dark; }
            }
            if (_inside == null) return;
            bool inside = eye.x > _room.min.x && eye.x < _room.max.x && eye.z > _room.min.z && eye.z < _room.max.z && eye.y < _room.max.y;
            if (_inside.activeSelf != inside) _inside.SetActive(inside);
            if (_hourHand == null) return;
            _hourHand.localRotation = Quaternion.Euler(0f, 0f, -Mathf.Repeat(hour, 12f) / 12f * 360f);   // clockwise, seen from the room
            _minuteHand.localRotation = Quaternion.Euler(0f, 0f, -Mathf.Repeat(hour, 1f) * 360f);
        }

        // ------------------------------------------------------------------ pieces
        // A wall is built in its own frame: x along it (left to right as you face it), y up from the floor, z into
        // the wall; things stand out from it toward you (-z).

        /// A wall facing `normal`, its bottom-left corner (as you face it) at `corner` on the floor: the surface (down
        /// past the floor to the base), skirting board, and panelling up to a rail.
        static Transform Wall(Transform parent, string name, Vector3 corner, Vector3 normal, float width, float height, float below, Look look, float s)
        {
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            root.SetPositionAndRotation(corner, Quaternion.LookRotation(-normal, Vector3.up));
            Flat(root, "Surface", new Vector2(width * 0.5f, (height - below) * 0.5f), new Vector2(width, height + below), 0f, look.Wall);
            Flat(root, "Panelling", new Vector2(width * 0.5f, 0.5f * s), new Vector2(width, 0.9f * s), 0.004f, look.Panel);
            Box(root, "Rail", new Vector2(width * 0.5f, 0.96f * s), new Vector3(width, 0.05f * s, 0.03f * s), look.Trim);
            Box(root, "Skirting", new Vector2(width * 0.5f, 0.055f * s), new Vector3(width, 0.11f * s, 0.022f * s), look.Trim);
            return root;
        }

        static GameObject Flat(Transform wall, string name, Vector2 at, Vector2 size, float proud, Material m)
        {
            var q = Visuals.Primitive(PrimitiveType.Quad, name, wall, new Vector3(at.x, at.y, -proud), new Vector3(size.x, size.y, 1f), m);
            q.transform.localRotation = Quaternion.identity;   // a quad faces -z: toward you
            return q;
        }

        static GameObject Box(Transform wall, string name, Vector2 at, Vector3 size, Material m)
            => Visuals.Primitive(PrimitiveType.Cube, name, wall, new Vector3(at.x, at.y, -size.z * 0.5f), size, m);

        static GameObject Disc(Transform parent, string name, Vector3 local, float diameter, float thick, Material m)
        {
            var d = Visuals.Primitive(PrimitiveType.Cylinder, name, parent, local, new Vector3(diameter, thick * 0.5f, diameter), m);
            d.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);   // its flat face toward you
            return d;
        }

        static TextMeshPro Text(Transform wall, string text, Vector2 at, Vector2 size, float proud, Color color, TMP_FontAsset font)
        {
            var go = new GameObject("Text " + text);
            go.transform.SetParent(wall, false);
            go.transform.localPosition = new Vector3(at.x, at.y, -proud);
            var t = go.AddComponent<TextMeshPro>();
            if (font != null) t.font = font;
            t.rectTransform.sizeDelta = size;
            t.text = text; t.color = color; t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.enableAutoSizing = true; t.fontSizeMin = 0.05f; t.fontSizeMax = 60f;
            return t;
        }

        // a child's height by age, in centimetres (2 to 12)
        static readonly float[] HeightAt = { 86f, 95f, 102f, 109f, 115f, 121f, 127f, 133f, 138f, 143f, 149f };

        /// A panelled door in its frame, centred at `x` along the wall. `marksToAge` > 0: a pencil mark and the age up
        /// its right-hand frame for each birthday from 2 to that age.
        static void Door(Transform wall, float x, float s, Look look, int marksToAge, TMP_FontAsset font)
        {
            float w = 0.86f * s, h = 2.03f * s, f = 0.09f * s, proud = 0.045f * s;
            Box(wall, "DoorFrameL", new Vector2(x - w * 0.5f - f * 0.5f, (h + f) * 0.5f), new Vector3(f, h + f, proud), look.Trim);
            Box(wall, "DoorFrameR", new Vector2(x + w * 0.5f + f * 0.5f, (h + f) * 0.5f), new Vector3(f, h + f, proud), look.Trim);
            Box(wall, "DoorFrameTop", new Vector2(x, h + f * 0.5f), new Vector3(w + f * 2f, f, proud), look.Trim);
            Flat(wall, "Door", new Vector2(x, h * 0.5f), new Vector2(w, h), 0.012f * s, look.Door);
            Flat(wall, "DoorPanelTop", new Vector2(x, h * 0.68f), new Vector2(w * 0.72f, h * 0.42f), 0.016f * s, look.DoorPanel);
            Flat(wall, "DoorPanelBottom", new Vector2(x, h * 0.24f), new Vector2(w * 0.72f, h * 0.3f), 0.016f * s, look.DoorPanel);
            Visuals.Primitive(PrimitiveType.Sphere, "DoorKnob", wall, new Vector3(x + w * 0.38f, 1.0f * s, -0.045f * s), Vector3.one * 0.06f * s, look.Brass);
            for (int age = 2; age <= Mathf.Min(marksToAge, 12); age++)
            {
                float y = HeightAt[age - 2] * 0.01f * s;
                float fx = x + w * 0.5f + f * 0.5f;
                Flat(wall, "HeightMark", new Vector2(fx, y), new Vector2(f * 0.8f, 0.007f * s), proud + 0.002f, look.Ink);
                Text(wall, age.ToString(), new Vector2(fx + f * 0.5f + 0.045f * s, y), new Vector2(0.08f, 0.05f) * s, 0.006f, new Color(0.25f, 0.2f, 0.17f), font);
            }
        }

        /// A framed picture: sky, a hill, a sun.
        static void Picture(Transform wall, Vector2 at, Vector2 size, float s, Look look)
        {
            float proud = 0.03f * s;
            Box(wall, "PictureFrame", at, new Vector3(size.x + 0.05f * s, size.y + 0.05f * s, proud), look.Wood);
            Flat(wall, "PictureSky", at, size, proud + 0.002f, look.Sky);
            Flat(wall, "PictureHill", new Vector2(at.x, at.y - size.y * 0.3f), new Vector2(size.x, size.y * 0.4f), proud + 0.003f, look.Hill);
            Disc(wall, "PictureSun", new Vector3(at.x + size.x * 0.2f, at.y + size.y * 0.18f, -(proud + 0.004f)), Mathf.Min(size.x, size.y) * 0.24f, 0.002f, look.Sun);
        }

        /// A wall calendar: a red band with the month, the year big under it, four weeks of days.
        static void Calendar(Transform wall, Vector2 at, float s, Look look, string month, int year, TMP_FontAsset font)
        {
            float w = 0.34f * s, h = 0.46f * s;
            Flat(wall, "CalendarPage", at, new Vector2(w, h), 0.006f, look.Paper);
            Flat(wall, "CalendarBand", new Vector2(at.x, at.y + h * 0.37f), new Vector2(w, h * 0.26f), 0.008f, look.Red);
            Disc(wall, "CalendarNail", new Vector3(at.x, at.y + h * 0.5f, -0.012f), 0.02f * s, 0.01f, look.Ink);
            Text(wall, (month ?? "").ToUpperInvariant(), new Vector2(at.x, at.y + h * 0.37f), new Vector2(w * 0.86f, h * 0.17f), 0.011f, Color.white, font);
            Text(wall, year.ToString(), new Vector2(at.x, at.y + h * 0.1f), new Vector2(w * 0.9f, h * 0.27f), 0.011f, new Color(0.2f, 0.16f, 0.14f), font);
            for (int r = 0; r < 4; r++)
                for (int c = 0; c < 7; c++)
                    Flat(wall, "CalendarDay", new Vector2(at.x + (c - 3) * w * 0.125f, at.y - h * 0.14f - r * h * 0.085f), new Vector2(w * 0.07f, h * 0.045f), 0.008f, r == 1 && c == 4 ? look.Red : look.Dot);
        }

        /// A round wall clock; Tick turns its hands.
        void Clock(Transform wall, Vector2 at, float s, Look look)
        {
            float r = 0.17f * s;
            var root = new GameObject("Clock").transform;
            root.SetParent(wall, false);
            root.localPosition = new Vector3(at.x, at.y, 0f);
            Disc(root, "Rim", new Vector3(0f, 0f, -0.02f * s), r * 2f + 0.035f * s, 0.04f * s, look.Wood);
            Disc(root, "Face", new Vector3(0f, 0f, -0.041f * s), r * 2f, 0.004f * s, look.ClockFace);
            for (int i = 0; i < 12; i++)
            {
                float a = i / 12f * Mathf.PI * 2f;
                var tick = Visuals.Primitive(PrimitiveType.Cube, "Tick", root, new Vector3(Mathf.Sin(a), Mathf.Cos(a), 0f) * r * 0.84f + Vector3.back * 0.045f * s,
                    new Vector3(i % 3 == 0 ? 0.016f : 0.008f, 0.04f, 0.004f) * s, look.Ink);
                tick.transform.localRotation = Quaternion.Euler(0f, 0f, -i * 30f);
            }
            _hourHand = Hand(root, "HourHand", r * 0.5f, 0.022f * s, 0.048f * s, look.Ink);
            _minuteHand = Hand(root, "MinuteHand", r * 0.8f, 0.014f * s, 0.052f * s, look.Ink);
            Disc(root, "Cap", new Vector3(0f, 0f, -0.056f * s), 0.03f * s, 0.006f * s, look.Red);
        }

        static Transform Hand(Transform clock, string name, float length, float width, float proud, Material m)
        {
            var pivot = Visuals.Empty(name, clock, new Vector3(0f, 0f, -proud)).transform;
            Visuals.Primitive(PrimitiveType.Cube, "Hand", pivot, new Vector3(0f, length * 0.42f, 0f), new Vector3(width, length, 0.004f), m);
            return pivot;
        }
    }
}
