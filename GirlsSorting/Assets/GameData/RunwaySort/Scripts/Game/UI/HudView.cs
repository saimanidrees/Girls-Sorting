using RunwaySort.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RunwaySort
{
    /// <summary>The in-level HUD: level title, collection progress, coins, streak, boosters, toasts and praise.</summary>
    public sealed class HudView : MonoBehaviour
    {
        [Header("Top bar")]
        public TMP_Text levelLabel;
        public GameObject hardBadge;
        public TMP_Text goalLabel;
        public Image goalFill;
        [Tooltip("Optional: grows a 9-sliced fill instead of cutting goalFill.")]
        public BarFill goalBar;
        public RectTransform goalIcon;
        public TMP_Text coinLabel;
        public RectTransform coinIcon;
        public GameObject streakChip;
        public TMP_Text streakLabel;
        public Button settingsButton;
        public Button lookbookButton;

        [Header("Boosters")]
        public BoosterButton undoButton;
        public BoosterButton hintButton;
        public BoosterButton rampButton;

        [Header("Messages")]
        public CanvasGroup toastGroup;
        public TMP_Text toastLabel;
        [Tooltip("Lettered praise word (UI 2.0 text art) that pops over the stage when a collection walks out.")]
        public Image praiseArt;

        [Header("Flying icons")]
        public Image[] flyers = new Image[0];

        int _coinsShown;
        int _nextFlyer;
        int _toastVersion;

        void Awake()
        {
            toastGroup.alpha = 0f;
            praiseArt.gameObject.SetActive(false);
            for (int i = 0; i < flyers.Length; i++) flyers[i].gameObject.SetActive(false);
        }

        public void SetLevel(int level, LevelDifficulty difficulty)
        {
            levelLabel.text = "SHOW " + level;
            hardBadge.SetActive(difficulty != LevelDifficulty.Normal);
            if (difficulty == LevelDifficulty.Normal) return;
            if (_hardLabel == null) _hardLabel = hardBadge.GetComponentInChildren<TMP_Text>(true);
            bool super = difficulty == LevelDifficulty.SuperHard;
            if (_hardLabel != null) _hardLabel.text = super ? "SUPER HARD  ·  x3 COINS" : "HARD  ·  x2 COINS";
        }

        TMP_Text _hardLabel;

        public void SetGoal(int done, int goal, bool animate)
        {
            goalLabel.text = done + " / " + goal;
            float fill = goal > 0 ? Mathf.Clamp01(done / (float)goal) : 0f;
            if (animate)
            {
                Tween.Value(_goalShown, fill, 0.4f, SetGoalFill, Ease.OutCubic);
                Tween.Punch(goalIcon, 0.3f, 0.4f);
            }
            else
            {
                SetGoalFill(fill);
            }
        }

        float _goalShown;

        void SetGoalFill(float value)
        {
            _goalShown = value;
            if (goalBar != null) goalBar.Set(value);
            else goalFill.fillAmount = value;
        }

        public void SetCoins(int coins, bool animate)
        {
            if (animate && coins != _coinsShown)
            {
                Tween.Value(_coinsShown, coins, 0.6f, SetCoinText, Ease.OutCubic);
                Tween.Punch(coinIcon, 0.3f, 0.4f);
            }
            else
            {
                SetCoinText(coins);
            }
        }

        void SetCoinText(float value)
        {
            int coins = Mathf.RoundToInt(value);
            if (coins == _coinsShown && coinLabel.text.Length > 0) return;
            _coinsShown = coins;
            coinLabel.text = coins.ToString();
        }

        public void SetStreak(int streak)
        {
            streakChip.SetActive(streak >= 2);
            if (streak >= 2) streakLabel.text = streak.ToString();
        }

        /// <summary>A short message above the booster bar.</summary>
        public void ShowToast(string text, float seconds = 2.2f)
        {
            int version = ++_toastVersion;
            toastLabel.text = text;
            Tween.Fade(toastGroup, 1f, 0.2f);
            Tween.After(seconds, () =>
            {
                if (version == _toastVersion) Tween.Fade(toastGroup, 0f, 0.35f);
            });
        }

        public void HideToast()
        {
            _toastVersion++;
            Tween.Fade(toastGroup, 0f, 0.2f);
        }

        /// <summary>The lettered praise word (e.g. "Gorgeous!") popping over the stage.</summary>
        public void ShowPraise(Sprite word)
        {
            if (word == null) return;
            Transform t = praiseArt.transform;
            Tween.Kill(t);
            Tween.Kill(praiseArt);
            praiseArt.gameObject.SetActive(true);
            praiseArt.sprite = word;
            praiseArt.color = Color.white;
            t.localScale = new Vector3(0.4f, 0.4f, 1f);
            t.localEulerAngles = new Vector3(0f, 0f, Random.Range(-5f, 5f));
            Tween.Scale(t, 1f, 0.35f, Ease.OutBack);
            Tween.Alpha(praiseArt, 0f, 0.35f, Ease.InQuad, 0.85f, HidePraiseArt);
        }

        void HidePraiseArt()
        {
            praiseArt.gameObject.SetActive(false);
        }

        /// <summary>
        /// Sends an icon from a point on the stage up to a HUD element. The HUD canvas is rendered by the stage
        /// camera, so world positions and UI positions share one coordinate space and no conversion is needed.
        /// </summary>
        public void Fly(Sprite sprite, Color color, Vector3 fromWorld, RectTransform target, float delay = 0f)
        {
            if (flyers.Length == 0) return;
            Image flyer = flyers[_nextFlyer];
            _nextFlyer = (_nextFlyer + 1) % flyers.Length;

            Transform t = flyer.transform;
            Tween.Kill(t);
            flyer.sprite = sprite;
            flyer.color = color;
            flyer.gameObject.SetActive(true);
            Vector3 start = fromWorld;
            start.z = t.position.z;
            t.position = start;
            t.localScale = new Vector3(0.2f, 0.2f, 1f);
            Tween.Scale(t, 1f, 0.2f, Ease.OutBack, delay);
            Tween.Jump(t, target.position, 1.2f, 0.6f, Ease.InOutQuad, delay + 0.12f, () => flyer.gameObject.SetActive(false));
        }
    }
}
