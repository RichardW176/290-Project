using UnityEngine;

namespace Dinner
{
    /// Mom, standing, built from primitives in the friends' style. In Level 1 she cooks (her hands are on the
    /// spatula and the pan's handle); in Level 2 she stands beside you and reaches in to point.
    /// Built in life-size metres under a root scaled with the kitchen; the root's +z is the way she faces.
    /// Her upper arms are stretched every frame from her shoulders to wherever her hands (Hand objects,
    /// which carry the forearm) have been put.
    public class Mother : MonoBehaviour
    {
        public static readonly Color SweaterColor = new Color(0.72f, 0.36f, 0.4f);
        public const int Right = 0, Left = 1;

        const float TieY = 1.03f, TailLength = 0.15f;   // the apron's tie round her waist; the bow's two tails

        Transform _torso, _headPivot, _mouth;
        readonly Transform[] _shoulder = new Transform[2], _upperArm = new Transform[2], _apronTail = new Transform[2];
        readonly Hand[] _hand = new Hand[2];
        Vector3 _lookTarget;
        bool _hasLook;
        float _talkUntil;

        public Vector3 ShoulderPosition(int side) => _shoulder[side].position;

        /// `floor`: where she stands; `facing`: the way she looks (flattened); `scale`: the kitchen's WorldScale.
        public static Mother Build(Vector3 floor, Vector3 facing, float scale)
        {
            var go = new GameObject("Mom");
            facing.y = 0f;
            go.transform.SetPositionAndRotation(floor, Quaternion.LookRotation(facing.sqrMagnitude > 1e-4f ? facing.normalized : Vector3.forward, Vector3.up));
            go.transform.localScale = Vector3.one * scale;
            var m = go.AddComponent<Mother>();
            m.BuildBody();
            return m;
        }

        void BuildBody()
        {
            var t = transform;
            var look = HandLook.Mom;
            var skin = Visuals.Opaque(look.Skin, 0.3f);
            var sweater = Visuals.Opaque(SweaterColor, 0.25f);
            var trousers = Visuals.Opaque(new Color(0.22f, 0.22f, 0.27f), 0.2f);
            var shoes = Visuals.Opaque(new Color(0.15f, 0.11f, 0.1f), 0.35f);
            var apron = Visuals.Opaque(new Color(0.95f, 0.93f, 0.86f), 0.2f);
            var hair = Visuals.Opaque(new Color(0.24f, 0.15f, 0.1f), 0.4f);
            var dark = Visuals.Opaque(new Color(0.12f, 0.06f, 0.05f), 0.2f);

            for (int s = -1; s <= 1; s += 2)
            {
                Visuals.Primitive(PrimitiveType.Capsule, "Leg", t, new Vector3(0.09f * s, 0.45f, 0f), new Vector3(0.14f, 0.43f, 0.14f), trousers);
                Visuals.Primitive(PrimitiveType.Cube, "Shoe", t, new Vector3(0.09f * s, 0.04f, 0.05f), new Vector3(0.11f, 0.08f, 0.26f), shoes);
            }
            _torso = Visuals.Primitive(PrimitiveType.Capsule, "Torso", t, new Vector3(0f, 1.17f, 0f), new Vector3(0.4f, 0.34f, 0.27f), sweater).transform;
            // hips under the sweater and a ribbed hem round it, so she isn't a capsule on two sticks
            Visuals.Primitive(PrimitiveType.Sphere, "Hips", t, new Vector3(0f, 0.88f, 0f), new Vector3(0.37f, 0.26f, 0.26f), trousers);
            Visuals.Primitive(PrimitiveType.Cylinder, "Hem", t, new Vector3(0f, 0.93f, 0f), new Vector3(0.392f, 0.028f, 0.266f), Visuals.Opaque(SweaterColor * 0.82f, 0.25f));
            // the apron's straps: up her back from the bow in a V and over the shoulders
            for (int s = -1; s <= 1; s += 2)
            {
                Strap(t, new Vector3(0.02f * s, TieY, -0.141f), new Vector3(0.115f * s, 1.38f, -0.139f), apron);
                Strap(t, new Vector3(0.115f * s, 1.38f, -0.139f), new Vector3(0.125f * s, 1.5f, -0.04f), apron);
                Strap(t, new Vector3(0.125f * s, 1.5f, -0.04f), new Vector3(0.12f * s, 1.3f, 0.138f), apron);
            }
            Visuals.Primitive(PrimitiveType.Cube, "Apron", t, new Vector3(0f, 1.0f, 0.135f), new Vector3(0.34f, 0.62f, 0.02f), apron);
            // the apron's tie: a band round her waist (just proud of the sweater), knotted in a bow at the small of
            // her back, two tails hanging from it. Two loose loops on their own read as a pair of stray dots.
            Visuals.Primitive(PrimitiveType.Cylinder, "ApronTie", t, new Vector3(0f, TieY, 0f), new Vector3(0.41f, 0.011f, 0.28f), apron);
            var knot = Visuals.Empty("ApronKnot", t, new Vector3(0f, TieY, -0.142f)).transform;
            Visuals.Primitive(PrimitiveType.Sphere, "Knot", knot, Vector3.zero, new Vector3(0.026f, 0.024f, 0.016f), apron);
            for (int s = -1; s <= 1; s += 2)
            {
                var loop = Visuals.Primitive(PrimitiveType.Sphere, "BowLoop", knot, new Vector3(0.036f * s, 0.007f, 0.002f), new Vector3(0.05f, 0.03f, 0.012f), apron);
                loop.transform.localRotation = Quaternion.Euler(0f, 0f, 18f * s);
                // facing +z her right is +x, so the -x tail is her left
                var tail = Visuals.Empty(s < 0 ? "ApronTailL" : "ApronTailR", knot, new Vector3(0.008f * s, -0.006f, 0f)).transform;
                tail.localRotation = Quaternion.Euler(0f, 0f, 8f * s);   // hanging, splayed a little
                Visuals.Primitive(PrimitiveType.Cube, "Tail", tail, new Vector3(0f, -TailLength * 0.5f, 0f), new Vector3(0.016f, TailLength, 0.005f), apron);
                _apronTail[s < 0 ? Left : Right] = tail;
            }
            Visuals.Primitive(PrimitiveType.Cylinder, "Neck", t, new Vector3(0f, 1.53f, 0f), new Vector3(0.09f, 0.04f, 0.09f), skin);
            _headPivot = Visuals.Empty("HeadPivot", t, new Vector3(0f, 1.56f, 0f)).transform;
            Visuals.Primitive(PrimitiveType.Sphere, "Head", _headPivot, new Vector3(0f, 0.12f, 0f), new Vector3(0.21f, 0.24f, 0.22f), skin);
            Visuals.Primitive(PrimitiveType.Sphere, "Hair", _headPivot, new Vector3(0f, 0.165f, -0.025f), new Vector3(0.226f, 0.2f, 0.23f), hair);
            // down the back of her head to the nape: from behind (the wide shots) the bare skin there read as a blank face
            Visuals.Primitive(PrimitiveType.Sphere, "HairBack", _headPivot, new Vector3(0f, 0.095f, -0.035f), new Vector3(0.222f, 0.18f, 0.2f), hair);
            Visuals.Primitive(PrimitiveType.Sphere, "Bun", _headPivot, new Vector3(0f, 0.2f, -0.125f), new Vector3(0.11f, 0.1f, 0.1f), hair);
            // a face with some shape to it: round eyes under brows, a nose, ears, a little colour in the cheeks
            var blush = Visuals.Opaque(Color.Lerp(look.Skin, new Color(0.95f, 0.55f, 0.5f), 0.45f), 0.2f);
            for (int s = -1; s <= 1; s += 2)
            {
                Visuals.Primitive(PrimitiveType.Sphere, s < 0 ? "EyeL" : "EyeR", _headPivot, new Vector3(0.045f * s, 0.132f, 0.098f), new Vector3(0.026f, 0.034f, 0.018f), dark);
                var brow = Visuals.Primitive(PrimitiveType.Capsule, "Brow", _headPivot, new Vector3(0.046f * s, 0.166f, 0.1f), new Vector3(0.011f, 0.02f, 0.011f), hair);
                brow.transform.localRotation = Quaternion.Euler(0f, 0f, 90f - 8f * s);
                Visuals.Primitive(PrimitiveType.Sphere, "Ear", _headPivot, new Vector3(0.104f * s, 0.115f, 0.005f), new Vector3(0.028f, 0.05f, 0.036f), skin);
                Visuals.Primitive(PrimitiveType.Sphere, "Cheek", _headPivot, new Vector3(0.062f * s, 0.085f, 0.09f), new Vector3(0.042f, 0.028f, 0.014f), blush);
            }
            Visuals.Primitive(PrimitiveType.Sphere, "Nose", _headPivot, new Vector3(0f, 0.1f, 0.11f), new Vector3(0.028f, 0.03f, 0.03f), Visuals.Opaque(look.Skin * 0.95f, 0.3f));
            _mouth = Visuals.Primitive(PrimitiveType.Cube, "Mouth", _headPivot, new Vector3(0f, 0.06f, 0.105f), new Vector3(0.05f, 0.012f, 0.01f), dark).transform;

            for (int i = 0; i < 2; i++)
            {
                float side = i == Right ? 1f : -1f;   // facing +z, her right is +x
                _shoulder[i] = Visuals.Empty(i == Right ? "ShoulderR" : "ShoulderL", t, new Vector3(0.21f * side, 1.43f, 0f)).transform;
                _upperArm[i] = Visuals.Primitive(PrimitiveType.Capsule, i == Right ? "UpperArmR" : "UpperArmL", t, _shoulder[i].localPosition + Vector3.down * 0.15f, new Vector3(0.11f, 0.17f, 0.11f), sweater).transform;
                Visuals.Primitive(PrimitiveType.Sphere, "ShoulderCap", t, _shoulder[i].localPosition, Vector3.one * 0.135f, sweater);   // the joint, rounded
            }
        }


        /// A flat strap between two points on her body.
        static void Strap(Transform body, Vector3 from, Vector3 to, Material m)
        {
            var d = to - from;
            var s = Visuals.Primitive(PrimitiveType.Cube, "ApronStrap", body, (from + to) * 0.5f, new Vector3(0.03f, d.magnitude + 0.01f, 0.008f), m);
            s.transform.localRotation = Quaternion.FromToRotation(Vector3.up, d.normalized);
        }

        /// Give her a hand to hold: its root (the elbow) is where her upper arm ends.
        public void AttachHand(int side, Hand hand) { _hand[side] = hand; }

        /// A hand hanging relaxed at her side.
        public Hand RestHand(int side)
        {
            var h = Hand.Build(side == Right ? "MomHandR" : "MomHandL", transform.lossyScale.x, HandLook.Mom);
            float s = side == Right ? 1f : -1f;
            var palm = transform.TransformPoint(new Vector3(0.25f * s, 0.8f, 0.07f));
            h.Reach(palm, transform.TransformDirection(new Vector3(0.05f * s, -1f, 0.18f)), 90f * s);
            h.GripNow(0.35f);
            h.transform.SetParent(transform, true);
            AttachHand(side, h);
            return h;
        }

        /// Pull one of the apron's tails out from the bow toward `toward` (a small child's fist, Level 1), taut;
        /// returns where its end now is.
        public Vector3 TugApronString(int side, Vector3 toward)
        {
            var tail = _apronTail[side];
            var d = toward - tail.position;
            if (d.sqrMagnitude > 1e-6f) tail.rotation = Quaternion.FromToRotation(Vector3.down, d.normalized);
            return tail.TransformPoint(new Vector3(0f, -TailLength, 0f));
        }

        public void LookAt(Vector3 worldPoint) { _lookTarget = worldPoint; _hasLook = true; }
        public void LookAhead() { _hasLook = false; }
        public void Talk(float seconds) { _talkUntil = Time.time + seconds; }

        void LateUpdate()
        {
            float t = Time.time;
            _torso.localScale = new Vector3(0.4f, 0.34f + 0.005f * Mathf.Sin(t * 1.3f), 0.27f);

            // head: toward what she's watching, else a little down at the stove
            Quaternion want = transform.rotation * Quaternion.Euler(14f, 0f, 0f);
            if (_hasLook)
            {
                var to = _lookTarget - _headPivot.position;
                var flat = new Vector3(to.x, 0f, to.z);
                if (flat.sqrMagnitude > 1e-4f)
                    want = Quaternion.LookRotation(flat.normalized + Vector3.up * Mathf.Clamp(to.y / flat.magnitude, -0.9f, 0.5f), Vector3.up);
            }
            bool talking = t < _talkUntil;
            want *= Quaternion.Euler(talking ? Mathf.Sin(t * 6.1f) * 3f : Mathf.Sin(t * 0.6f) * 1.2f, 0f, 0f);
            _headPivot.rotation = Quaternion.Slerp(_headPivot.rotation, want, 1f - Mathf.Exp(-Time.deltaTime * 4f));
            _mouth.localScale = new Vector3(0.05f, talking ? 0.012f + 0.03f * Mathf.Abs(Mathf.Sin(t * 17f) * Mathf.Sin(t * 6.7f)) : 0.012f, 0.01f);

            // upper arms: shoulder to elbow (the hand's root)
            float k = Mathf.Max(1e-4f, transform.lossyScale.y);
            for (int i = 0; i < 2; i++)
            {
                if (_hand[i] == null) continue;
                Vector3 s = _shoulder[i].position, e = _hand[i].transform.position, d = e - s;
                if (d.sqrMagnitude < 1e-6f) continue;
                _upperArm[i].SetPositionAndRotation((s + e) * 0.5f, Quaternion.FromToRotation(Vector3.up, d));
                _upperArm[i].localScale = new Vector3(0.11f, d.magnitude / k * 0.5f + 0.04f, 0.11f);
            }
        }
    }
}
