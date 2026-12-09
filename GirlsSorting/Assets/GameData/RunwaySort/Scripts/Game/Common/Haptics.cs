using UnityEngine;

namespace RunwaySort
{
    public enum HapticStrength
    {
        Tick,    // tiniest tap: a model placed
        Light,
        Medium,
        Success  // a level won: two quick taps
    }

    /// <summary>
    /// Short haptic taps through the Vibration plugin (GameData/3rdParty/Vibration-master): real iOS haptic feedback
    /// (UIImpactFeedbackGenerator) and a brief one-shot pulse on Android, instead of the long Handheld.Vibrate buzz.
    /// Does nothing in the editor or on other platforms. Callers check the player's Haptics setting.
    /// </summary>
    public static class Haptics
    {
        const long AndroidTickMs = 12;
        const long AndroidLightMs = 20;
        const long AndroidMediumMs = 40;
        static readonly long[] AndroidSuccessPattern = { 0, 30, 80, 50 }; // wait, tap, pause, tap (ms)

        static bool _ready;

        public static void Play(HapticStrength strength)
        {
#if UNITY_ANDROID || UNITY_IOS
            if (!Application.isMobilePlatform) return;
            try
            {
                if (!_ready)
                {
                    Vibration.Init();
                    _ready = true;
                }
#if UNITY_IOS
                switch (strength)
                {
                    case HapticStrength.Tick: Vibration.VibrateIOS_SelectionChanged(); break;
                    case HapticStrength.Light: Vibration.VibrateIOS(ImpactFeedbackStyle.Light); break;
                    case HapticStrength.Success: Vibration.VibrateIOS(NotificationFeedbackStyle.Success); break;
                    default: Vibration.VibrateIOS(ImpactFeedbackStyle.Medium); break;
                }
#else
                switch (strength)
                {
                    case HapticStrength.Tick: Vibration.VibrateAndroid(AndroidTickMs); break;
                    case HapticStrength.Light: Vibration.VibrateAndroid(AndroidLightMs); break;
                    case HapticStrength.Success: Vibration.VibrateAndroid(AndroidSuccessPattern, -1); break;
                    default: Vibration.VibrateAndroid(AndroidMediumMs); break;
                }
#endif
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("Runway Sort: haptics unavailable. " + e.Message);
            }
#endif
        }
    }
}
