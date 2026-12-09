using System;
using System.Collections;
using RunwaySort.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RunwaySort
{
    /// <summary>
    /// The end-of-level photo shoot. One star per dress color in the level takes the stage and strikes three poses
    /// (hand on hip, wave, forward step) under camera flashes; a Polaroid of each drops into the Lookbook; the
    /// rating lands as a lettered word on the cover; then the coin reward and "Next show".
    /// Art: Graphics/UI/Photoshoot.png, sliced into Art/UI/shoot_* (see the README).
    /// </summary>
    public sealed class PhotoShootView : MonoBehaviour
    {
        public CanvasGroup group;

        [Header("Cover")]
        public RectTransform masthead;
        public TMP_Text issueLabel;
        [Tooltip("Holds the rating word; it pops in with the first pose.")]
        public RectTransform headlinePlate;
        [Tooltip("Lettered rating word (UI 2.0 text art), e.g. FLAWLESS.")]
        public Image headlineArt;

        [Header("Stars")]
        public RectTransform starsRoot;
        public Image[] stars = new Image[0];
        public Image flash;
        public Image[] bulbs = new Image[0];

        [Header("Lookbook")]
        public RectTransform polaroidRoot;
        public PolaroidView[] polaroids = new PolaroidView[0];
        public CanvasGroup lookbookGroup;
        public TMP_Text lookbookLabel;

        [Header("Reward")]
        public RectTransform rewardRoot;
        public TMP_Text rewardLabel;
        public Button nextButton;

        const float ReferenceHeight = 1920f;
        const float StageBaseline = 650f;
        const float FrontHeight = 640f;
        const float BackHeight = 560f;
        const float SpriteAspect = 500f / 680f;

        Action _onNext;
        DressPalette _palette;
        DressColor[] _colors;
        int _starCount;
        bool _open;

        void Awake()
        {
            nextButton.onClick.AddListener(Next);
            gameObject.SetActive(false);
        }

        /// <param name="ratingArt">The lettered rating word (FLAWLESS, GORGEOUS...).</param>
        public void Show(LevelDefinition level, DressPalette palette, Sprite ratingArt, int reward, Action onNext)
        {
            _onNext = onNext;
            _palette = palette;
            _colors = level.colors;
            _starCount = Mathf.Min(_colors.Length, stars.Length);
            _open = true;

            gameObject.SetActive(true);
            group.alpha = 0f;
            group.blocksRaycasts = true;

            issueLabel.text = "SHOW " + level.level;
            headlineArt.gameObject.SetActive(ratingArt != null);
            headlineArt.sprite = ratingArt;
            headlinePlate.localScale = Vector3.zero;
            rewardLabel.text = "+0";
            rewardRoot.localScale = Vector3.zero;
            nextButton.transform.localScale = Vector3.zero;
            lookbookGroup.alpha = 0f;
            SetAlpha(flash, 0f);
            for (int i = 0; i < bulbs.Length; i++) bulbs[i].gameObject.SetActive(false);

            // On screens taller than 9:16 the cast moves up a little, so the cover does not look bottom-heavy; when
            // the room is shorter (e.g. the banner ad strip takes the bottom), the cast shrinks to fit under the cover.
            float room = ((RectTransform)starsRoot.parent).rect.height;
            float extra = Mathf.Max(0f, room - ReferenceHeight);
            _fit = Mathf.Clamp(1f - (ReferenceHeight - room) / 900f, 0.75f, 1f);
            starsRoot.anchoredPosition = new Vector2(0f, StageBaseline + extra * 0.4f);

            LayoutStars();
            LayoutPolaroids();
            StopAllCoroutines();
            StartCoroutine(Run(reward));
        }

        void LayoutStars()
        {
            // Up to five stars stand in one row; more than that and the first half steps back a row. The back row
            // stands higher and spreads wider than the front one, so every face is in the shot.
            int back = _starCount > 5 ? (_starCount + 1) / 2 : 0;
            int front = _starCount - back;
            float size = (_starCount <= 4 ? 1.26f : _starCount <= 6 ? 1.17f : 1.04f) * _fit;

            for (int i = 0; i < stars.Length; i++)
            {
                Image star = stars[i];
                bool used = i < _starCount;
                star.gameObject.SetActive(used);
                if (!used) continue;

                bool isBack = i < back;
                int row = isBack ? back : front;
                int column = isBack ? i : i - back;
                float widest = isBack ? 300f : 250f;
                float step = Mathf.Min(widest * size, (isBack ? 860f : 780f) / Mathf.Max(1, row - 1));
                float x = (column - (row - 1) * 0.5f) * step;
                float height = (isBack ? BackHeight : FrontHeight) * size;

                RectTransform rt = star.rectTransform;
                rt.sizeDelta = new Vector2(height * SpriteAspect, height);
                rt.anchoredPosition = new Vector2(x, isBack ? 290f * size : 0f);
                rt.localScale = Vector3.one;
                rt.SetSiblingIndex(i); // back row first, so the front row draws over it
                star.sprite = _palette.EndingSprite(_colors[i], ModelPose.Idle);
                SetAlpha(star, 0f);
            }
        }

        void LayoutPolaroids()
        {
            int count = Mathf.Min(_starCount, polaroids.Length);
            float step = Mathf.Min(160f, 980f / Mathf.Max(1, count));
            for (int i = 0; i < polaroids.Length; i++)
            {
                PolaroidView card = polaroids[i];
                bool used = i < count;
                card.gameObject.SetActive(false);
                if (!used) continue;
                card.Show(_palette, _colors[i], null);
            }
            _polaroidStep = step;
        }

        float _polaroidStep;
        float _fit = 1f;

        IEnumerator Run(int reward)
        {
            Tween.Fade(group, 1f, 0.3f);
            Flash(0.9f);
            AudioService.PlaySfx(Sfx.Win);
            yield return Wait.Seconds(0.25f);

            // The stars walk on.
            for (int i = 0; i < _starCount; i++)
            {
                RectTransform rt = stars[i].rectTransform;
                Vector2 home = rt.anchoredPosition;
                rt.anchoredPosition = home + new Vector2(0f, -90f);
                Tween.Anchor(rt, home, 0.45f, Ease.OutCubic, i * 0.05f);
                Tween.Alpha(stars[i], 1f, 0.3f, Ease.OutQuad, i * 0.05f);
            }
            yield return Wait.Seconds(0.55f + _starCount * 0.05f);

            // Three poses, a flash on each.
            Pose(ModelPose.Celebrate, false);
            Shutter();
            Tween.Scale(headlinePlate, 1f, 0.45f, Ease.OutBack);
            yield return Wait.Seconds(0.7f);

            Pose(ModelPose.Drag, true);
            Shutter();
            yield return Wait.Seconds(0.65f);

            Pose(ModelPose.Celebrate, false);
            Shutter();
            yield return Wait.Seconds(0.3f);

            // Polaroids drop into the Lookbook.
            int cards = Mathf.Min(_starCount, polaroids.Length);
            for (int i = 0; i < cards; i++)
            {
                PolaroidView card = polaroids[i];
                RectTransform rt = (RectTransform)card.transform;
                float x = (i - (cards - 1) * 0.5f) * _polaroidStep;
                var home = new Vector2(x, -Mathf.Abs(x) * 0.06f);
                card.gameObject.SetActive(true);
                rt.anchoredPosition = home + new Vector2(0f, 520f);
                rt.localEulerAngles = new Vector3(0f, 0f, 25f);
                rt.localScale = Vector3.one;
                Tween.Anchor(rt, home, 0.4f, Ease.OutBack, i * 0.07f);
                Tween.RotateZ(rt, -x * 0.035f + ((i & 1) == 0 ? 3f : -3f), 0.4f, Ease.OutCubic, i * 0.07f);
            }
            lookbookLabel.text = cards + (cards == 1 ? " new photo in your Lookbook" : " new photos in your Lookbook");
            Tween.Fade(lookbookGroup, 1f, 0.3f, Ease.OutQuad, 0.3f);
            yield return Wait.Seconds(0.45f + cards * 0.07f);
            Pose(ModelPose.Idle, false);

            // Reward, then the way out.
            Tween.Scale(rewardRoot, 1f, 0.35f, Ease.OutBack);
            Tween.Value(0f, reward, 0.7f, SetReward, Ease.OutCubic, 0.15f);
            AudioService.PlaySfx(Sfx.Coin);
            yield return Wait.Seconds(0.6f);
            AudioService.PlaySfx(Sfx.Coin, 1.12f);
            Tween.Scale(nextButton.transform, 1f, 0.35f, Ease.OutBack);
        }

        void SetReward(float value)
        {
            rewardLabel.text = "+" + Mathf.RoundToInt(value);
        }

        void Pose(ModelPose pose, bool alternate)
        {
            for (int i = 0; i < _starCount; i++)
            {
                ModelPose p = alternate && (i & 1) == 1 ? ModelPose.Celebrate : pose;
                stars[i].sprite = _palette.EndingSprite(_colors[i], p);
                Tween.Punch(stars[i].transform, 0.06f, 0.35f, i * 0.02f);
            }
        }

        void Shutter()
        {
            Flash(0.75f);
            AudioService.PlaySfx(Sfx.Shutter, UnityEngine.Random.Range(0.94f, 1.08f));
            Rect area = starsRoot.rect;
            for (int i = 0; i < bulbs.Length; i++)
            {
                Image bulb = bulbs[i];
                RectTransform rt = bulb.rectTransform;
                bulb.gameObject.SetActive(true);
                rt.anchoredPosition = new Vector2(
                    UnityEngine.Random.Range(area.xMin * 0.9f, area.xMax * 0.9f),
                    UnityEngine.Random.Range(-60f, area.height * 0.9f));
                rt.localScale = Vector3.zero;
                rt.localEulerAngles = new Vector3(0f, 0f, UnityEngine.Random.Range(0f, 90f));
                SetAlpha(bulb, 1f);
                float delay = i * 0.045f;
                Tween.Scale(rt, UnityEngine.Random.Range(0.7f, 1.5f), 0.14f, Ease.OutBack, delay);
                Tween.Alpha(bulb, 0f, 0.3f, Ease.InQuad, delay + 0.12f);
            }
        }

        void Flash(float peak)
        {
            SetAlpha(flash, peak);
            Tween.Alpha(flash, 0f, 0.32f, Ease.OutQuad);
        }

        void Next()
        {
            if (!_open) return;
            _open = false;
            group.blocksRaycasts = false;
            StopAllCoroutines();
            Tween.Fade(group, 0f, 0.25f, Ease.OutQuad, 0f, Closed);
            Action next = _onNext;
            _onNext = null;
            if (next != null) next();
        }

        void Closed()
        {
            if (!_open) gameObject.SetActive(false);
        }

        static void SetAlpha(Graphic g, float a)
        {
            Color c = g.color;
            c.a = a;
            g.color = c;
        }
    }
}
