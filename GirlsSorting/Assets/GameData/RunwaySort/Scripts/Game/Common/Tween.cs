using System;
using UnityEngine;
using UnityEngine.UI;

namespace RunwaySort
{
    public enum Ease
    {
        Linear,
        InQuad,
        OutQuad,
        InOutQuad,
        InCubic,
        OutCubic,
        InOutCubic,
        InBack,
        OutBack,
        OutElastic,
        InOutSine
    }

    public static class Easing
    {
        public static float Evaluate(Ease ease, float t)
        {
            switch (ease)
            {
                case Ease.InQuad: return t * t;
                case Ease.OutQuad: return 1f - (1f - t) * (1f - t);
                case Ease.InOutQuad: return t < 0.5f ? 2f * t * t : 1f - 2f * (1f - t) * (1f - t);
                case Ease.InCubic: return t * t * t;
                case Ease.OutCubic: { float u = 1f - t; return 1f - u * u * u; }
                case Ease.InOutCubic: { if (t < 0.5f) return 4f * t * t * t; float u = -2f * t + 2f; return 1f - u * u * u * 0.5f; }
                case Ease.InBack: return 2.70158f * t * t * t - 1.70158f * t * t;
                case Ease.OutBack: { float u = t - 1f; return 1f + 2.70158f * u * u * u + 1.70158f * u * u; }
                case Ease.OutElastic:
                    if (t <= 0f) return 0f;
                    if (t >= 1f) return 1f;
                    return Mathf.Pow(2f, -10f * t) * Mathf.Sin((t * 10f - 0.75f) * 2.0943951f) + 1f;
                case Ease.InOutSine: return -(Mathf.Cos(Mathf.PI * t) - 1f) * 0.5f;
                default: return t;
            }
        }
    }

    /// <summary>
    /// A tiny tween engine: one MonoBehaviour updating a flat array of structs. No allocation per tween (unless you
    /// pass a capturing lambda), no coroutine per object, no third-party dependency. Starting a tween of a kind that
    /// is already running on the same target replaces it, so views can retarget freely.
    /// </summary>
    [DefaultExecutionOrder(-500)]
    public sealed class Tween : MonoBehaviour
    {
        enum Kind : byte
        {
            Position,
            LocalPosition,
            Jump,
            Scale,
            RotationZ,
            Punch,
            SpriteColor,
            GraphicColor,
            CanvasAlpha,
            Anchored,
            Value,
            Delay
        }

        struct Slot
        {
            public bool alive;
            public bool started;
            public Kind kind;
            public UnityEngine.Object target;
            public Transform tr;
            public SpriteRenderer sr;
            public Graphic gr;
            public CanvasGroup cg;
            public RectTransform rt;
            public Vector4 from;
            public Vector4 to;
            public float time;
            public float duration;
            public float delay;
            public Ease ease;
            public Action done;
            public Action<float> setter;
            /// <summary>Punch around a given rest scale instead of the scale found when it starts.</summary>
            public bool keepFrom;
        }

        static Tween _instance;
        Slot[] _slots = new Slot[128];
        int _count;

        static Tween Instance
        {
            get
            {
                if (_instance == null)
                {
                    var go = new GameObject("[Tween]");
                    go.hideFlags = HideFlags.DontSave;
                    _instance = go.AddComponent<Tween>();
                }
                return _instance;
            }
        }

        // ------------------------------------------------------------------ API

        public static void Move(Transform t, Vector3 to, float duration, Ease ease = Ease.OutCubic, float delay = 0f, Action done = null)
        {
            ref Slot s = ref Add(Kind.Position, t, duration, ease, delay, done);
            s.tr = t;
            s.to = to;
        }

        public static void MoveLocal(Transform t, Vector3 to, float duration, Ease ease = Ease.OutCubic, float delay = 0f, Action done = null)
        {
            ref Slot s = ref Add(Kind.LocalPosition, t, duration, ease, delay, done);
            s.tr = t;
            s.to = to;
        }

        /// <summary>World-space move along an arc that peaks <paramref name="height"/> above the straight line.</summary>
        public static void Jump(Transform t, Vector3 to, float height, float duration, Ease ease = Ease.OutQuad, float delay = 0f, Action done = null)
        {
            ref Slot s = ref Add(Kind.Position, t, duration, ease, delay, done);
            s.kind = Kind.Jump;
            s.tr = t;
            s.to = new Vector4(to.x, to.y, to.z, height);
        }

        public static void Scale(Transform t, Vector3 to, float duration, Ease ease = Ease.OutCubic, float delay = 0f, Action done = null)
        {
            ref Slot s = ref Add(Kind.Scale, t, duration, ease, delay, done);
            s.tr = t;
            s.to = to;
        }

        public static void Scale(Transform t, float to, float duration, Ease ease = Ease.OutCubic, float delay = 0f, Action done = null)
        {
            Scale(t, new Vector3(to, to, to), duration, ease, delay, done);
        }

        public static void RotateZ(Transform t, float degrees, float duration, Ease ease = Ease.OutCubic, float delay = 0f, Action done = null)
        {
            ref Slot s = ref Add(Kind.RotationZ, t, duration, ease, delay, done);
            s.tr = t;
            s.to = new Vector4(degrees, 0f, 0f, 0f);
        }

        /// <summary>Scale kick that settles back to the scale the transform had when the punch began.</summary>
        public static void Punch(Transform t, float amount, float duration, float delay = 0f)
        {
            ref Slot s = ref Add(Kind.Scale, t, duration, Ease.Linear, delay, null);
            s.kind = Kind.Punch;
            s.tr = t;
            s.to = new Vector4(amount, 0f, 0f, 0f);
        }

        /// <summary>
        /// A punch that bounces around <paramref name="rest"/> and ends there, whatever scale the transform has when
        /// it starts. Safe to fire while another scale tween (a pop-in, a squash) is still running.
        /// </summary>
        public static void PunchAround(Transform t, Vector3 rest, float amount, float duration, float delay = 0f)
        {
            ref Slot s = ref Add(Kind.Scale, t, duration, Ease.Linear, delay, null);
            s.kind = Kind.Punch;
            s.tr = t;
            s.to = new Vector4(amount, 0f, 0f, 0f);
            s.from = rest;
            s.keepFrom = true;
        }

        public static void Color(SpriteRenderer r, Color to, float duration, Ease ease = Ease.OutQuad, float delay = 0f, Action done = null)
        {
            ref Slot s = ref Add(Kind.SpriteColor, r, duration, ease, delay, done);
            s.sr = r;
            s.to = to;
        }

        public static void Alpha(SpriteRenderer r, float to, float duration, Ease ease = Ease.OutQuad, float delay = 0f, Action done = null)
        {
            ref Slot s = ref Add(Kind.SpriteColor, r, duration, ease, delay, done);
            s.sr = r;
            s.to = new Vector4(float.NaN, 0f, 0f, to); // NaN red = "keep current rgb"
        }

        public static void Color(Graphic g, Color to, float duration, Ease ease = Ease.OutQuad, float delay = 0f, Action done = null)
        {
            ref Slot s = ref Add(Kind.GraphicColor, g, duration, ease, delay, done);
            s.gr = g;
            s.to = to;
        }

        public static void Alpha(Graphic g, float to, float duration, Ease ease = Ease.OutQuad, float delay = 0f, Action done = null)
        {
            ref Slot s = ref Add(Kind.GraphicColor, g, duration, ease, delay, done);
            s.gr = g;
            s.to = new Vector4(float.NaN, 0f, 0f, to);
        }

        public static void Fade(CanvasGroup g, float to, float duration, Ease ease = Ease.OutQuad, float delay = 0f, Action done = null)
        {
            ref Slot s = ref Add(Kind.CanvasAlpha, g, duration, ease, delay, done);
            s.cg = g;
            s.to = new Vector4(to, 0f, 0f, 0f);
        }

        public static void Anchor(RectTransform rt, Vector2 to, float duration, Ease ease = Ease.OutCubic, float delay = 0f, Action done = null)
        {
            ref Slot s = ref Add(Kind.Anchored, rt, duration, ease, delay, done);
            s.rt = rt;
            s.to = to;
        }

        public static void Value(float from, float to, float duration, Action<float> setter, Ease ease = Ease.Linear, float delay = 0f, Action done = null)
        {
            ref Slot s = ref Add(Kind.Value, null, duration, ease, delay, done);
            s.from = new Vector4(from, 0f, 0f, 0f);
            s.to = new Vector4(to, 0f, 0f, 0f);
            s.setter = setter;
            s.started = true;
        }

        public static void After(float delay, Action action)
        {
            Add(Kind.Delay, null, 0.0001f, Ease.Linear, delay, action);
        }

        /// <summary>Stops every tween on this exact object (a Transform, SpriteRenderer, Graphic or CanvasGroup) without completing it.</summary>
        public static void Kill(UnityEngine.Object target)
        {
            if (_instance == null || ReferenceEquals(target, null)) return;
            Slot[] slots = _instance._slots;
            for (int i = 0; i < _instance._count; i++)
                if (slots[i].alive && ReferenceEquals(slots[i].target, target)) slots[i].alive = false;
        }

        public static void KillAll()
        {
            if (_instance == null) return;
            for (int i = 0; i < _instance._count; i++) _instance._slots[i] = default(Slot);
            _instance._count = 0;
        }

        // ------------------------------------------------------------------ engine

        static ref Slot Add(Kind kind, UnityEngine.Object target, float duration, Ease ease, float delay, Action done)
        {
            Tween t = Instance;
            if (!ReferenceEquals(target, null))
            {
                // Position and Jump share a channel, as do Scale and Punch: a new one replaces the old.
                for (int i = 0; i < t._count; i++)
                    if (t._slots[i].alive && ReferenceEquals(t._slots[i].target, target) && Channel(t._slots[i].kind) == Channel(kind))
                        t._slots[i].alive = false;
            }
            if (t._count == t._slots.Length) Array.Resize(ref t._slots, t._count * 2);
            ref Slot s = ref t._slots[t._count++];
            s = default(Slot);
            s.alive = true;
            s.kind = kind;
            s.target = target;
            s.duration = Mathf.Max(0.0001f, duration);
            s.ease = ease;
            s.delay = delay;
            s.done = done;
            return ref s;
        }

        static Kind Channel(Kind kind)
        {
            return kind == Kind.Jump ? Kind.Position : kind == Kind.Punch ? Kind.Scale : kind;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            int n = _count;
            for (int i = 0; i < n; i++)
            {
                // Take the reference fresh each iteration: a completion callback may grow the array.
                ref Slot s = ref _slots[i];
                if (!s.alive) continue;
                if (s.kind != Kind.Value && s.kind != Kind.Delay && s.target == null)
                {
                    s.alive = false; // target was destroyed
                    continue;
                }

                float step = dt;
                if (s.delay > 0f)
                {
                    s.delay -= step;
                    if (s.delay > 0f) continue;
                    step = -s.delay;
                }
                if (!s.started)
                {
                    s.started = true;
                    Capture(ref s);
                }

                s.time += step;
                float k = Mathf.Clamp01(s.time / s.duration);
                Apply(ref s, k);
                if (k >= 1f)
                {
                    Action done = s.done;
                    s.alive = false;
                    s.done = null;
                    if (done != null) done();
                }
            }

            int w = 0;
            for (int i = 0; i < _count; i++)
            {
                if (!_slots[i].alive) continue;
                if (w != i) _slots[w] = _slots[i];
                w++;
            }
            for (int i = w; i < _count; i++) _slots[i] = default(Slot);
            _count = w;
        }

        static void Capture(ref Slot s)
        {
            switch (s.kind)
            {
                case Kind.Position:
                case Kind.Jump:
                    s.from = s.tr.position;
                    break;
                case Kind.LocalPosition:
                    s.from = s.tr.localPosition;
                    break;
                case Kind.Scale:
                case Kind.Punch:
                    if (!s.keepFrom) s.from = s.tr.localScale;
                    break;
                case Kind.RotationZ:
                    s.from = new Vector4(Mathf.DeltaAngle(0f, s.tr.localEulerAngles.z), 0f, 0f, 0f);
                    break;
                case Kind.SpriteColor:
                    s.from = s.sr.color;
                    if (float.IsNaN(s.to.x)) s.to = new Vector4(s.from.x, s.from.y, s.from.z, s.to.w);
                    break;
                case Kind.GraphicColor:
                    s.from = s.gr.color;
                    if (float.IsNaN(s.to.x)) s.to = new Vector4(s.from.x, s.from.y, s.from.z, s.to.w);
                    break;
                case Kind.CanvasAlpha:
                    s.from = new Vector4(s.cg.alpha, 0f, 0f, 0f);
                    break;
                case Kind.Anchored:
                    s.from = s.rt.anchoredPosition;
                    break;
            }
        }

        static void Apply(ref Slot s, float k)
        {
            float e = Easing.Evaluate(s.ease, k);
            switch (s.kind)
            {
                case Kind.Position:
                    s.tr.position = Vector3.LerpUnclamped(s.from, s.to, e);
                    break;
                case Kind.Jump:
                {
                    Vector3 p = Vector3.LerpUnclamped(s.from, new Vector3(s.to.x, s.to.y, s.to.z), e);
                    p.y += s.to.w * 4f * k * (1f - k);
                    s.tr.position = p;
                    break;
                }
                case Kind.LocalPosition:
                    s.tr.localPosition = Vector3.LerpUnclamped(s.from, s.to, e);
                    break;
                case Kind.Scale:
                    s.tr.localScale = Vector3.LerpUnclamped(s.from, s.to, e);
                    break;
                case Kind.Punch:
                {
                    float kick = s.to.x * Mathf.Sin(k * Mathf.PI * 3f) * (1f - k);
                    s.tr.localScale = (Vector3)s.from * (1f + kick);
                    break;
                }
                case Kind.RotationZ:
                    s.tr.localEulerAngles = new Vector3(0f, 0f, Mathf.LerpUnclamped(s.from.x, s.to.x, e));
                    break;
                case Kind.SpriteColor:
                    s.sr.color = Vector4.LerpUnclamped(s.from, s.to, e);
                    break;
                case Kind.GraphicColor:
                    s.gr.color = Vector4.LerpUnclamped(s.from, s.to, e);
                    break;
                case Kind.CanvasAlpha:
                    s.cg.alpha = Mathf.LerpUnclamped(s.from.x, s.to.x, e);
                    break;
                case Kind.Anchored:
                    s.rt.anchoredPosition = Vector2.LerpUnclamped(s.from, s.to, e);
                    break;
                case Kind.Value:
                    if (s.setter != null) s.setter(Mathf.LerpUnclamped(s.from.x, s.to.x, e));
                    break;
            }
        }

        void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }
    }

    /// <summary>Cached yield instructions so sequencing coroutines do not allocate a WaitForSeconds per step.</summary>
    public static class Wait
    {
        static readonly System.Collections.Generic.Dictionary<int, WaitForSeconds> Cache =
            new System.Collections.Generic.Dictionary<int, WaitForSeconds>();

        public static WaitForSeconds Seconds(float seconds)
        {
            int key = Mathf.RoundToInt(seconds * 1000f);
            WaitForSeconds wait;
            if (!Cache.TryGetValue(key, out wait))
            {
                wait = new WaitForSeconds(key / 1000f);
                Cache[key] = wait;
            }
            return wait;
        }
    }
}
