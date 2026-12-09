using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RunwaySort
{
    /// <summary>
    /// The app's persistent UI canvas, made in the Splash scene and kept for the whole session (DontDestroyOnLoad):
    /// splash screen, loading screen and the black banner-ad strip, one of each for the whole app.
    /// The splash holds for a moment, then the loading screen shows a live bar while the game scene loads in the
    /// background. The loading screen stays on top through the scene switch until the first level is actually on
    /// screen (<see cref="GameEvents.GameplayReady"/>), then fades away; only the banner strip remains.
    /// </summary>
    public sealed class SplashFlow : MonoBehaviour
    {
        public CanvasGroup splashScreen;
        public CanvasGroup loadingScreen;
        public RectTransform loadingPanel;
        public BarFill loadingBar;
        public TMP_Text tipLabel;

        [Tooltip("Scene to load; must be in the build settings.")]
        public string gameScene = "GamePlay";
        public float splashSeconds = 1.6f;
        [Tooltip("The bar never fills faster than this, so the loading screen is readable even on a fast phone.")]
        public float minimumLoadingSeconds = 1.4f;
        [Tooltip("Splash plus loading last at least this long from launch. Only inside this window can Remote Config pick " +
                 "the girls (first launch) and the launch App Open ad show; after it the game opens without either.")]
        public float launchWindowSeconds = 5.5f;
        [Tooltip("Safety net: the loading screen goes away after this many seconds in the game scene even if the level never reports ready.")]
        public float gameplayReadyTimeout = 8f;

        static SplashFlow _instance;
        bool _gameplayReady;

        [TextArea] public string[] tips =
        {
            "Match dresses by color to unlock new photos!",
            "Only the same color can join a line.",
            "A model leaves through the door of her color.",
            "Stuck? Undo is free, and a hint shows the next move.",
            "Hard shows pay double coins, Super Hard shows triple!"
        };

        const string LaunchedKey = "runwaysort.launched";

        void Awake()
        {
            // One persistent canvas for the whole app. A second copy (e.g. Splash loaded again) removes itself.
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            if (transform.parent != null) transform.SetParent(null, true);
            DontDestroyOnLoad(gameObject);
            GameEvents.GameplayReady += OnGameplayReady;
        }

        void OnDestroy()
        {
            if (_instance == this)
            {
                _instance = null;
                GameEvents.GameplayReady -= OnGameplayReady;
            }
        }

        void OnGameplayReady(float seconds)
        {
            _gameplayReady = true;
        }

        IEnumerator Start()
        {
            if (_instance != this) yield break;
            Application.targetFrameRate = 60;
            float launched = Time.unscaledTime;

            // Analytics / ads: the app is up. Listeners (AdsBridge, LevelProgressionAnalytics) live in this scene.
            bool firstLaunch = PlayerPrefs.GetInt(LaunchedKey, 0) == 0;
            if (firstLaunch)
            {
                PlayerPrefs.SetInt(LaunchedKey, 1);
                PlayerPrefs.Save();
            }
            GameEvents.RaiseGameLaunched(firstLaunch, LevelProgress.LevelCounter);

            loadingScreen.alpha = 0f;
            loadingScreen.blocksRaycasts = false;
            splashScreen.alpha = 0f;
            loadingBar.Set(0f);
            if (tips.Length > 0) tipLabel.text = tips[Random.Range(0, tips.Length)];

            // Start loading at once; the splash time is not wasted.
            AsyncOperation load = SceneManager.LoadSceneAsync(gameScene);
            load.allowSceneActivation = false;

            yield return Fade(splashScreen, 1f, 0.35f);
            yield return new WaitForSecondsRealtime(splashSeconds); // unscaled: ad/analytics SDKs may pause timeScale at launch

            loadingPanel.localScale = new Vector3(0.9f, 0.9f, 1f);
            Tween.Scale(loadingPanel, 1f, 0.35f, Ease.OutBack);
            yield return Fade(loadingScreen, 1f, 0.3f);

            float shown = 0f, started = Time.unscaledTime;
            // The bar paces itself to end with the launch window.
            float barSeconds = Mathf.Max(minimumLoadingSeconds, launched + launchWindowSeconds - started);
            while (true)
            {
                // Unity reports 0.9 when the scene is ready and only waiting to be activated.
                // The scene load fills the bar to 90%; the last 10% is the first level getting on screen.
                float loaded = Mathf.Clamp01(load.progress / 0.9f) * 0.9f;
                float timeCap = Mathf.Clamp01((Time.unscaledTime - started) / barSeconds) * 0.9f;
                shown = Mathf.MoveTowards(shown, Mathf.Min(loaded, timeCap), Time.unscaledDeltaTime * 1.5f);
                loadingBar.Set(shown);
                if (shown >= 0.899f && loaded >= 0.9f) break;
                yield return null;
            }

            // The launch window ends here: the girls are fixed (first launch) before the game scene wakes up, and the
            // launch App Open ad may no longer show.
            while (Time.unscaledTime - launched < launchWindowSeconds) yield return null;
            GirlCast.Decide();
            GameEvents.RaiseLaunchWindowClosed();

            // Switch scenes under the loading screen; it stays on top until the level is ready.
            splashScreen.alpha = 0f;
            loadingScreen.blocksRaycasts = true;
            load.allowSceneActivation = true;
            while (!load.isDone) yield return null;

            float waited = 0f;
            while (!_gameplayReady && waited < gameplayReadyTimeout)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            for (float t = 0f; t < 0.25f; t += Time.unscaledDeltaTime)
            {
                loadingBar.Set(Mathf.Lerp(0.9f, 1f, t / 0.25f));
                yield return null;
            }
            loadingBar.Set(1f);
            yield return null; // one more frame so the board has drawn under us
            yield return Fade(loadingScreen, 0f, 0.3f);
            loadingScreen.blocksRaycasts = false;
            splashScreen.blocksRaycasts = false;
        }

        static IEnumerator Fade(CanvasGroup group, float to, float seconds)
        {
            float from = group.alpha;
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                group.alpha = Mathf.Lerp(from, to, t / seconds);
                yield return null;
            }
            group.alpha = to;
        }
    }
}
