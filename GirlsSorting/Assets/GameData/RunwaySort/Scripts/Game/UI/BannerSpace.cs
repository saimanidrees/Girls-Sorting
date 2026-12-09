using System;
using UnityEngine;

namespace RunwaySort
{
    /// <summary>
    /// The strip at the bottom of the screen kept for the banner ad (AppLovin MAX / AdMob, bottom-center): 50 dp on
    /// phones, 90 dp on tablets, sitting just above the device's bottom safe inset (home bar). UI and the board stay
    /// above it; <see cref="BannerBackground"/> paints it black so it never shows the game through an unfilled ad.
    /// Turn <see cref="Reserved"/> off (e.g. after a "No Ads" purchase) and everything slides back down.
    /// </summary>
    public static class BannerSpace
    {
        public const float PhoneHeightDp = 50f;
        public const float TabletHeightDp = 90f;

        static bool _reserved = true;

        /// <summary>Raised when the strip is turned on or off.</summary>
        public static event Action Changed;

        public static bool Reserved
        {
            get { return _reserved; }
            set
            {
                if (_reserved == value) return;
                _reserved = value;
                if (Changed != null) Changed();
            }
        }

        /// <summary>Screen pixels per dp. Devices report their dpi; the editor's Game view does not, so it is
        /// treated as a phone 411 dp wide (or a tablet 800 dp wide).</summary>
        public static float PixelsPerDp
        {
            get
            {
#if UNITY_EDITOR
                float shortSide = Mathf.Min(Screen.width, Screen.height);
                float longSide = Mathf.Max(Screen.width, Screen.height);
                return shortSide / (longSide / shortSide < 1.5f ? 800f : 411f);
#else
                float dpi = Screen.dpi;
                return dpi > 0f ? dpi / 160f : Mathf.Min(Screen.width, Screen.height) / 411f;
#endif
            }
        }

        /// <summary>Tablets get the 728 x 90 leaderboard banner (smallest side 600 dp or more).</summary>
        public static bool IsTablet
        {
            get { return Mathf.Min(Screen.width, Screen.height) / PixelsPerDp >= 600f; }
        }

        /// <summary>Height of the banner itself, in screen pixels (0 when not reserved).</summary>
        public static float BannerPixels
        {
            get { return _reserved ? (IsTablet ? TabletHeightDp : PhoneHeightDp) * PixelsPerDp : 0f; }
        }

        /// <summary>Everything below this many screen pixels belongs to the banner and the bottom safe inset.</summary>
        public static float BottomPixels
        {
            get { return Screen.safeArea.yMin + BannerPixels; }
        }

        /// <summary><see cref="BottomPixels"/> as a fraction of the screen height (for RectTransform anchors).</summary>
        public static float BottomFraction
        {
            get { return Screen.height > 0 ? BottomPixels / Screen.height : 0f; }
        }
    }
}
