using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RunwaySort
{
    /// <summary>
    /// One booster in the bottom bar: icon, a badge showing uses left (or a video icon: none left and not enough
    /// coins, so a rewarded ad gives one), a gold price tag when it is bought with coins, or a lock.
    /// </summary>
    public sealed class BoosterButton : MonoBehaviour
    {
        public Button button;
        public Image icon;
        public CanvasGroup group;
        public GameObject badge;
        public TMP_Text badgeLabel;
        public GameObject lockMark;
        [Tooltip("Video icon on the badge, shown when the booster is earned by watching a rewarded ad.")]
        public GameObject adMark;
        [Tooltip("Gold price tag under the button (UI 2.0): shown instead of the badge when buying with coins.")]
        public GameObject pricePill;
        public TMP_Text priceLabel;

        public const int Unlimited = -1;

        int _shownCount = int.MinValue;
        int _shownPrice = int.MinValue;
        bool _shownAd;
        bool _shownFree;

        /// <param name="unlocked">False until the level that introduces this booster.</param>
        /// <param name="count">Uses left; <see cref="Unlimited"/> for a free booster.</param>
        /// <param name="price">Coin price shown when count is zero.</param>
        /// <param name="usable">Whether pressing it would do anything right now.</param>
        /// <param name="viaAd">None left and not enough coins: the badge shows a video icon instead of the price.</param>
        /// <param name="free">Already paid for (a hint not yet played): the badge says FREE and nothing is charged.</param>
        public void SetState(bool unlocked, int count, int price, bool usable, bool viaAd = false, bool free = false)
        {
            lockMark.SetActive(!unlocked);
            icon.enabled = unlocked;
            badge.SetActive(unlocked);
            button.interactable = unlocked && usable;
            group.alpha = !unlocked ? 0.45f : usable ? 1f : 0.55f;
            if (!unlocked)
            {
                if (adMark != null) adMark.SetActive(false);
                return;
            }

            bool buy = count == 0 && !free;
            bool ad = buy && viaAd && adMark != null;
            // count on the red badge ("x3"), price on the gold tag below the button
            bool tag = buy && !ad;
            pricePill.SetActive(tag);
            badge.SetActive(free || (!tag && count != Unlimited)); // Undo is always free: no count to show
            if (adMark != null) adMark.SetActive(ad);
            badgeLabel.gameObject.SetActive(!ad);
            if (count == _shownCount && price == _shownPrice && ad == _shownAd && free == _shownFree) return;
            _shownCount = count;
            _shownPrice = price;
            _shownAd = ad;
            _shownFree = free;
            badgeLabel.text = free || count == Unlimited ? "FREE" : "x" + count;
            priceLabel.text = price.ToString();
        }

        public void Bump()
        {
            Tween.Punch(icon.transform, 0.25f, 0.35f);
        }
    }
}
