using System.Collections.Generic;
using RunwaySort.Core;
using TMPro;
using UnityEngine;

namespace RunwaySort
{
    public enum RampHighlight
    {
        None,
        /// <summary>The dragged group may be dropped here.</summary>
        Valid,
        /// <summary>The dragged group is over this ramp and may be dropped.</summary>
        Hover
    }

    /// <summary>
    /// One ramp: a carpet, the door at its top, slot markers showing how many models it holds, an optional velvet
    /// rope, and the models standing on it. Carpet and door are tinted together so a colored door reads as one unit.
    /// The origin is the top of the carpet; the door stands on it and the line runs down from it.
    /// </summary>
    public sealed class RampView : MonoBehaviour
    {
        /// <summary>World size of the door sprites (curtain, frame, light: 256 x 340 px) at scale 1.</summary>
        public const float DoorSpriteWidth = 2.56f;
        public const float DoorSpriteHeight = 3.40f;
        const float MarkerSpriteSize = 1.28f;
        const float PostSpriteHeight = 1.6f;
        const float RopeSpriteWidth = 2.56f;
        const float BadgeSpriteSize = 1.28f;
        const float RollSpriteWidth = 1.6f;
        const float RollSpriteHeight = 0.64f;
        /// <summary>Below this length the 9-slice carpet would squash its borders, so only the roll shows.</summary>
        const float MinCarpetLength = 0.36f;

        /// <summary>Seconds from <see cref="RollIn"/> until the carpet is down and every model has stepped on.</summary>
        public static float RollInTime(float delay) { return delay + 0.14f + UnrollDuration + 0.26f; }

        /// <summary>Seconds for the carpet to roll back up into the door and the ramp to shrink away.</summary>
        public const float RollOutDuration = 0.4f;
        const float UnrollDuration = 0.46f;
        const float RollUpDuration = 0.26f;

        [Header("Carpet")]
        public Transform carpetRoot;
        public SpriteRenderer carpet;
        public SpriteRenderer carpetTrim;
        public SpriteRenderer[] slotMarkers = new SpriteRenderer[0];
        [Tooltip("Drawn over the carpet while the ramp is locked, hiding what stands behind the rope.")]
        public SpriteRenderer curtain;
        [Tooltip("The rolled-up end of the carpet; travels along the carpet's edge while it unrolls or rolls up.")]
        public SpriteRenderer roll;

        [Header("Door")]
        public Transform doorRoot;
        public SpriteRenderer doorGlow;
        public SpriteRenderer doorLight;
        public SpriteRenderer doorPanel;
        public SpriteRenderer doorFrame;

        [Header("Feedback")]
        public SpriteRenderer highlight;

        [Header("Lock")]
        public Transform lockRoot;
        public SpriteRenderer postLeft;
        public SpriteRenderer postRight;
        public SpriteRenderer rope;
        public SpriteRenderer badge;
        public SpriteRenderer badgeIcon;
        public TMP_Text badgeText;

        [Header("Models")]
        public Transform modelRoot;

        /// <summary>The models on this ramp, door end first. Mirrors the board state.</summary>
        public readonly List<ModelView> models = new List<ModelView>(BoardState.MaxCapacity);

        public int RampId { get; private set; }
        public DressColor Door { get; private set; }
        public bool Locked { get; private set; }
        public Color Accent { get; private set; }

        // Bookkeeping for BoardView, which lets collections play out while the rest of the board stays live.
        /// <summary>On screen (a queued ramp exists in the rules before it has rolled in).</summary>
        [System.NonSerialized] public bool shown;
        /// <summary>Collected: still on screen while the line walks out, but no longer part of the board.</summary>
        [System.NonSerialized] public bool leaving;
        /// <summary>Takes touches from this time on (a lock that opened waits until its rope drops).</summary>
        [System.NonSerialized] public float readyAt;

        static readonly string[] Digits = { "0", "1", "2", "3", "4", "5", "6", "7", "8", "9" };

        RampHighlight _highlight;
        Vector3 _badgeScale = Vector3.one;
        LockType _lockType;
        DressColor _lockColor;
        int _lockCount;

        // Carpet roll. Driven from Update only while rolling; the component is disabled the rest of the time, so an
        // idle ramp costs no per-frame work.
        float _width = 1f;
        float _length = 1f;
        float _slotStart;
        float _slotSpacing;
        int _capacity;
        Vector3 _doorScale = Vector3.one;
        float _unroll = 1f;
        bool _curtainOn;
        bool _rolling;
        bool _unrolling;
        float _rollFrom;
        float _rollTo;
        float _rollTime;
        float _rollDelay;
        float _rollDuration;
        float _rollShowAt;

        public void Init(int rampId)
        {
            RampId = rampId;
            Locked = false;
            shown = true;
            leaving = false;
            readyAt = 0f;
            _highlight = RampHighlight.None;
            Tween.Kill(transform);
            Tween.Kill(carpetRoot);
            Tween.Kill(highlight);
            Tween.Kill(doorPanel.transform);
            Tween.Kill(doorLight);
            transform.localScale = Vector3.one;
            carpetRoot.localScale = Vector3.one;
            doorPanel.transform.localScale = Vector3.one;
            SetAlpha(doorLight, 0f);
            SetAlpha(highlight, 0f);
            lockRoot.gameObject.SetActive(false);
            Tween.Kill(doorRoot);
            _curtainOn = false;
            if (curtain != null)
            {
                Tween.Kill(curtain);
                curtain.enabled = false;
            }
            _rolling = false;
            _unroll = 1f;
            if (roll != null) roll.enabled = false;
            enabled = false;
        }

        /// <summary>Sizes and tints the ramp for the current board metrics.</summary>
        public void Configure(BoardMetrics m, DressPalette palette, DressColor door)
        {
            // A white door is a holding ramp: plain, quiet, never clears. A colored door carries its dress color.
            bool white = door == DressColor.None;
            Door = door;
            Accent = white ? palette.whiteDoor : palette.Dress(door);

            _width = m.rampWidth;
            _length = m.carpetLength;
            _slotStart = m.slotStart;
            _slotSpacing = m.slotSpacing;
            _capacity = m.capacity;
            carpet.color = palette.Carpet(door);
            if (curtain != null) curtain.transform.localPosition = carpet.transform.localPosition;
            if (roll != null) roll.color = Color.Lerp(palette.Carpet(door), Color.white, 0.12f);
            // UI 2.0: every ramp is the same white column; the pastel fill and the curtain carry the color.
            carpetTrim.color = palette.whiteTrim;

            // The door is as wide as the column and as tall as the layout allows.
            _doorScale = new Vector3(m.rampWidth / DoorSpriteWidth, m.doorHeight / DoorSpriteHeight, 1f);
            if (!_rolling) doorRoot.localScale = _doorScale;
            doorFrame.color = Color.white; // white rim, gold tie-backs: both painted in the sprite
            doorPanel.color = white ? palette.whiteDoor : palette.Dress(door);
            Color glow = Accent;
            glow.a = white ? 0.06f : 0.5f;
            doorGlow.color = glow;

            highlight.size = new Vector2(m.rampWidth + 0.8f, m.carpetLength + m.doorHeight + 0.8f);
            highlight.transform.localPosition = new Vector3(0f, (m.doorHeight - m.carpetLength) * 0.5f, 0f);
            Color h = Accent;
            h.a = highlight.color.a;
            highlight.color = h;

            float markerWidth = m.rampWidth * 0.62f / MarkerSpriteSize;
            float markerHeight = m.rampWidth * 0.2f / MarkerSpriteSize;
            for (int i = 0; i < slotMarkers.Length; i++)
            {
                if (i >= m.capacity) continue;
                slotMarkers[i].transform.localPosition = m.SlotLocal(i);
                slotMarkers[i].transform.localScale = new Vector3(markerWidth, markerHeight, 1f);
            }
            SetUnroll(_unroll);
        }

        /// <summary>
        /// Lays out the carpet as unrolled to <paramref name="t"/> (0 = all rolled up at the door, 1 = full length).
        /// The carpet is a 9-slice sprite whose length grows down from the door; the roll sits at its far edge and
        /// is thickest when little carpet is out. Slot markers appear only on carpet that is down.
        /// </summary>
        void SetUnroll(float t)
        {
            _unroll = t;
            float length = _length * t;
            bool down = length >= MinCarpetLength;
            var size = new Vector2(_width, Mathf.Max(length, MinCarpetLength));
            carpet.enabled = down;
            carpetTrim.enabled = down;
            if (down)
            {
                carpet.size = size;
                carpetTrim.size = size;
            }
            if (curtain != null)
            {
                curtain.enabled = _curtainOn && down;
                if (curtain.enabled) curtain.size = size;
            }

            for (int i = 0; i < slotMarkers.Length; i++)
                slotMarkers[i].enabled = i < _capacity && _slotStart + i * _slotSpacing <= length;

            if (roll == null) return;
            bool showRoll = _rolling && t < 0.999f && _rollTime >= _rollShowAt;
            roll.enabled = showRoll;
            if (!showRoll) return;
            float thickness = Mathf.Lerp(0.42f, 0.16f, t) * Mathf.Clamp(_width, 0.6f, 1.4f);
            roll.transform.localPosition = new Vector3(0f, -length, 0f);
            roll.transform.localScale = new Vector3(_width * 1.1f / RollSpriteWidth, thickness / RollSpriteHeight, 1f);
        }

        void StartRoll(float from, float to, float duration, float delay, bool unrolling, float showAt = 0f)
        {
            _rollShowAt = showAt;
            _rolling = true;
            _unrolling = unrolling;
            _rollFrom = from;
            _rollTo = to;
            _rollTime = 0f;
            _rollDelay = delay;
            _rollDuration = duration;
            enabled = true;
            SetUnroll(from);
        }

        /// <summary>Seconds after the roll starts at which its edge reaches a carpet length (inverse of the easing).</summary>
        float TimeToReach(float length, float duration)
        {
            float f = Mathf.Clamp01(length / Mathf.Max(0.01f, _length));
            return duration * (1f - Mathf.Sqrt(1f - f)); // unroll eases out: f = 1 - (1 - u)^2
        }

        void Update()
        {
            if (!_rolling)
            {
                enabled = false;
                return;
            }
            _rollTime += Time.deltaTime;
            float u = Mathf.Clamp01((_rollTime - _rollDelay) / _rollDuration);
            // Unrolling slows as the carpet runs out; rolling up speeds as the roll gathers weight.
            float eased = _unrolling ? 1f - (1f - u) * (1f - u) : u * u;
            if (u >= 1f) _rolling = false;
            SetUnroll(Mathf.LerpUnclamped(_rollFrom, _rollTo, eased));
            if (!_rolling) enabled = false;
        }

        // ------------------------------------------------------------------ highlight

        public void SetHighlight(RampHighlight mode)
        {
            if (_highlight == mode) return;
            _highlight = mode;
            float alpha = mode == RampHighlight.Hover ? 1f : mode == RampHighlight.Valid ? 0.42f : 0f;
            Tween.Alpha(highlight, alpha, 0.12f);
        }

        /// <summary>One bright pulse of the ramp's glow (collection, unlock).</summary>
        public void Pulse()
        {
            _highlight = RampHighlight.None;
            SetAlpha(highlight, 1f);
            Tween.Alpha(highlight, 0f, 0.6f, Ease.OutQuad);
        }

        /// <summary>Small sideways shake: "you cannot do that here".</summary>
        public void Refuse()
        {
            Tween.Punch(carpetRoot, 0.05f, 0.25f);
        }

        // ------------------------------------------------------------------ door

        public Vector3 DoorWorldCenter(BoardMetrics m)
        {
            return transform.position + new Vector3(0f, m.doorHeight * 0.45f, 0f);
        }

        public void OpenDoor()
        {
            Tween.Scale(doorPanel.transform, new Vector3(0f, 1f, 1f), 0.22f, Ease.InQuad);
            Tween.Alpha(doorLight, 1f, 0.2f);
        }

        // ------------------------------------------------------------------ roll in / out

        /// <summary>
        /// The door pops in, then the carpet unrolls down the stage from it. Each model steps on as the roll passes
        /// her spot.
        /// </summary>
        public void RollIn(float delay)
        {
            Tween.Kill(transform);
            transform.localScale = Vector3.one;
            doorRoot.localScale = Vector3.zero;
            Tween.Scale(doorRoot, _doorScale, 0.24f, Ease.OutBack, delay);

            float start = delay + 0.14f;
            StartRoll(0f, 1f, UnrollDuration, start, true, delay); // the roll appears with its door
            for (int i = 0; i < models.Count; i++)
                models[i].PopIn(start + TimeToReach(_slotStart + i * _slotSpacing, UnrollDuration));
        }

        /// <summary>The carpet rolls back up into the door, taking anyone still on it, and the ramp shrinks away.</summary>
        public void RollOut()
        {
            StartRoll(_unroll, 0f, RollUpDuration, 0f, false);
            for (int i = 0; i < models.Count; i++)
            {
                // Rolling up runs u*u, so the edge reaches length L at u = sqrt(1 - L / full).
                float f = Mathf.Clamp01((_slotStart + i * _slotSpacing) / Mathf.Max(0.01f, _length));
                models[i].PopOut(RollUpDuration * Mathf.Sqrt(1f - f));
            }
            Tween.Scale(transform, new Vector3(0f, 0f, 1f), RollOutDuration - RollUpDuration, Ease.InBack, RollUpDuration);
        }

        // ------------------------------------------------------------------ lock

        public void SetLock(LockType type, DressColor color, int count, BoardMetrics m, DressPalette palette)
        {
            _lockType = type;
            _lockColor = color;
            _lockCount = count;
            Locked = type != LockType.None;
            lockRoot.gameObject.SetActive(Locked);
            bool colorLock = type == LockType.Color;
            _curtainOn = Locked;
            if (curtain != null)
            {
                curtain.enabled = Locked && carpet.enabled;
                // Tinted toward the color that opens it, so a VIP ramp reads at a glance.
                Color shade = colorLock ? Color.Lerp(palette.Dress(color), new Color(0.08f, 0.04f, 0.12f), 0.62f)
                    : new Color(0.13f, 0.08f, 0.21f);
                shade.a = 0.97f;
                curtain.color = shade;
            }
            if (!Locked) return;

            // Nothing behind the rope is visible, so it hangs across the middle of the carpet.
            float y = -m.carpetLength * 0.42f;
            lockRoot.localPosition = new Vector3(0f, y, 0f);
            lockRoot.localScale = Vector3.one;

            float half = m.rampWidth * 0.5f;
            float postScale = m.modelHeight * 0.36f / PostSpriteHeight;
            float postTop = PostSpriteHeight * postScale;
            SetupPost(postLeft, -half, postScale);
            SetupPost(postRight, half, postScale);

            float ropeScale = half * 2f / RopeSpriteWidth;
            rope.transform.localPosition = new Vector3(0f, postTop * 0.9f, 0f);
            rope.transform.localScale = new Vector3(ropeScale, ropeScale * 1.25f, 1f);
            SetAlpha(rope, 1f);

            float badgeSize = Mathf.Min(m.rampWidth * 0.62f, 1.1f);
            _badgeScale = Vector3.one * (badgeSize / BadgeSpriteSize);
            badge.transform.localPosition = new Vector3(0f, postTop * 0.42f, 0f);
            badge.transform.localScale = _badgeScale;
            SetAlpha(badge, 1f);

            badge.color = colorLock ? palette.Dress(color) : new Color(0.16f, 0.09f, 0.26f);
            badgeIcon.enabled = colorLock;
            badgeText.gameObject.SetActive(!colorLock);
            if (!colorLock) SetLockCount(count, false);
        }

        void SetupPost(SpriteRenderer post, float x, float scale)
        {
            post.transform.localPosition = new Vector3(x, 0f, 0f);
            post.transform.localScale = new Vector3(scale, scale, 1f);
            SetAlpha(post, 1f);
        }

        /// <summary>Re-applies the lock after the board metrics changed (screen resize, extra ramp).</summary>
        public void RefreshLock(BoardMetrics m, DressPalette palette)
        {
            if (Locked) SetLock(_lockType, _lockColor, _lockCount, m, palette);
        }

        public void SetLockCount(int count, bool animate)
        {
            _lockCount = count;
            badgeText.text = Digits[Mathf.Clamp(count, 0, 9)];
            if (animate)
            {
                badge.transform.localScale = _badgeScale;
                Tween.Punch(badge.transform, 0.35f, 0.4f);
            }
        }

        /// <summary>The rope drops away and the ramp is open for business.</summary>
        public void PlayUnlock()
        {
            Locked = false;
            _lockType = LockType.None;
            Tween.Alpha(rope, 0f, 0.25f);
            Tween.Alpha(postLeft, 0f, 0.3f, Ease.OutQuad, 0.1f);
            Tween.Alpha(postRight, 0f, 0.3f, Ease.OutQuad, 0.1f);
            Tween.Scale(badge.transform, _badgeScale * 1.6f, 0.3f, Ease.OutCubic);
            Tween.Alpha(badge, 0f, 0.3f, Ease.InQuad, 0f, HideLock);
            badgeIcon.enabled = false;
            badgeText.gameObject.SetActive(false);
            if (curtain != null) Tween.Alpha(curtain, 0f, 0.35f, Ease.OutQuad, 0.08f);
            Pulse();
        }

        void HideLock()
        {
            lockRoot.gameObject.SetActive(false);
            if (Locked) return;
            _curtainOn = false;
            if (curtain != null) curtain.enabled = false;
        }

        static void SetAlpha(SpriteRenderer r, float a)
        {
            Color c = r.color;
            c.a = a;
            r.color = c;
        }
    }
}
