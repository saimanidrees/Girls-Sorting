using RunwaySort.Core;
using UnityEngine;

namespace RunwaySort
{
    /// <summary>
    /// One model on a ramp. Three nested transforms keep animations from fighting each other:
    /// the root is placed and scaled by the board, <see cref="visual"/> takes flips, squashes and tilts, and the
    /// sprite's own transform carries the idle breathing.
    /// </summary>
    public sealed class ModelView : MonoBehaviour
    {
        public Transform visual;
        public SpriteRenderer body;
        public SpriteRenderer shadow;

        static readonly Color ShadowColor = new Color(0f, 0f, 0f, 0.38f);

        DressPalette _palette;
        DressColor _color;
        ModelPose _pose;
        bool _covered;
        float _phase;
        int _settleVersion;

        public DressColor DressColor { get { return _color; } }
        public bool Covered { get { return _covered; } }

        public void Init(DressPalette palette, DressColor color, bool covered)
        {
            _palette = palette;
            _color = color;
            _covered = covered;
            _pose = ModelPose.Idle;
            _phase = Random.value * 6.2831f;
            _settleVersion++;

            StopTweens();
            transform.localEulerAngles = Vector3.zero;
            visual.localPosition = Vector3.zero;
            visual.localScale = Vector3.one;
            visual.localEulerAngles = Vector3.zero;
            body.transform.localScale = Vector3.one;
            body.color = Color.white;
            body.enabled = true;
            shadow.color = ShadowColor;
            shadow.enabled = true;
            RefreshSprite();
        }

        public void StopTweens()
        {
            Tween.Kill(transform);
            Tween.Kill(visual);
            Tween.Kill(body);
            Tween.Kill(shadow);
        }

        public void SetPose(ModelPose pose)
        {
            if (_pose == pose) return;
            _pose = pose;
            RefreshSprite();
        }

        void RefreshSprite()
        {
            body.sprite = _covered ? _palette.covered : _palette.GetSprite(_color, _pose);
        }

        public void SetOrder(int order)
        {
            _settleVersion++;
            body.sortingOrder = order;
        }

        /// <summary>
        /// Lands the model after a move: once <paramref name="delay"/> has passed she drops to her final sorting
        /// order, squashes and kicks up dust. Cancelled automatically if she is picked up or re-initialised first.
        /// </summary>
        public void SettleAfter(int finalOrder, float delay)
        {
            int version = ++_settleVersion;
            Tween.After(delay, () =>
            {
                if (version != _settleVersion || !isActiveAndEnabled) return;
                body.sortingOrder = finalOrder;
                Squash();
                VfxService.PlayAt(Vfx.Dust, transform.position, new Color(1f, 1f, 1f, 0.5f));
                VfxService.PlayAt(Vfx.PlaceBurst, Center, Color.white);
            });
        }

        /// <summary>Models behind a lock stay out of sight until it opens.</summary>
        public void SetHidden(bool hidden)
        {
            body.enabled = !hidden;
            shadow.enabled = !hidden;
        }

        /// <summary>Steps onto a carpet as it unrolls under her.</summary>
        public void PopIn(float delay)
        {
            visual.localScale = new Vector3(0f, 0f, 1f);
            Tween.Scale(visual, Vector3.one, 0.24f, Ease.OutBack, delay);
            Color c = ShadowColor;
            c.a = 0f;
            shadow.color = c; // the shadow is not under the visual, so it fades in with her
            Tween.Alpha(shadow, ShadowColor.a, 0.2f, Ease.OutQuad, delay);
        }

        /// <summary>Is swept up as the carpet rolls back into the door.</summary>
        public void PopOut(float delay)
        {
            Tween.Scale(visual, new Vector3(0f, 0f, 1f), 0.12f, Ease.InQuad, delay);
            Tween.Alpha(shadow, 0f, 0.1f, Ease.InQuad, delay);
        }

        /// <summary>Steps out from behind an opened lock: shown again with a small pop.</summary>
        public void Appear(float delay)
        {
            SetHidden(false);
            visual.localScale = new Vector3(0.2f, 0.2f, 1f);
            Tween.Scale(visual, Vector3.one, 0.32f, Ease.OutBack, delay);
        }

        /// <summary>The garment bag comes off: a quick flip that swaps the sprite at the thinnest point.</summary>
        public void Reveal(DressColor color)
        {
            _color = color;
            _covered = false;
            Tween.Scale(visual, new Vector3(0f, 1.06f, 1f), 0.09f, Ease.InQuad, 0f, FinishReveal);
        }

        void FinishReveal()
        {
            RefreshSprite();
            Tween.Scale(visual, Vector3.one, 0.26f, Ease.OutBack);
        }

        /// <summary>Landing squash.</summary>
        public void Squash()
        {
            visual.localScale = new Vector3(1.1f, 0.9f, 1f);
            Tween.Scale(visual, Vector3.one, 0.3f, Ease.OutBack);
        }

        public void Hop(float delay)
        {
            // Around her rest size, so a hop that interrupts a pop-in or squash can never leave her shrunk.
            Tween.PunchAround(visual, Vector3.one, 0.12f, 0.45f, delay);
        }

        public void SetTilt(float degrees)
        {
            visual.localEulerAngles = new Vector3(0f, 0f, degrees);
        }

        /// <summary>Called every frame by the board for models standing in line.</summary>
        public void Breathe(float time)
        {
            float s = 1f + 0.012f * Mathf.Sin(time * 2.1f + _phase);
            body.transform.localScale = new Vector3(1f, s, 1f);
        }

        /// <summary>World position of roughly the model's chest; where effects should appear.</summary>
        public Vector3 Center
        {
            get { return transform.position + new Vector3(0f, BoardLayout.FigureHeight * 0.55f * transform.lossyScale.y, 0f); }
        }
    }
}
