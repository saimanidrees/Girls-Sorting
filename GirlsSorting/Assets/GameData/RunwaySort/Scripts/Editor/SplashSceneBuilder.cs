using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace RunwaySort.EditorTools
{
    /// <summary>
    /// Builds Assets/GameData/RunwaySort/Scenes/Splash.unity: one canvas with two screens, the splash and the loading screen
    /// (art sliced from Assets/GameData/Graphics/UI/Splash.png), driven by <see cref="SplashFlow"/>. The splash scene
    /// is the first scene in the build; it loads the game scene.
    /// </summary>
    public static class SplashSceneBuilder
    {
        static readonly Color Ink = new Color(0.2f, 0.08f, 0.22f, 1f);
        static readonly Color Night = new Color(0.16f, 0.1f, 0.3f, 1f);

        [MenuItem("Runway Sort/Build/Build Splash Scene")]
        public static void BuildMenu()
        {
            Build();
            AssetDatabase.SaveAssets();
        }

        public static void Build()
        {
            if (EditorApplication.isPlaying)
            {
                Debug.LogError("Runway Sort: leave Play mode before building the splash scene.");
                return;
            }
            Directory.CreateDirectory(BuildPaths.Scenes);
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var cameraObject = new GameObject("Main Camera");
            cameraObject.tag = "MainCamera";
            var camera = cameraObject.AddComponent<Camera>();
            camera.orthographic = true;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Night;
            camera.cullingMask = 0; // the overlay canvas draws everything

            var canvasObject = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.layer = Ui.Layer;
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = SortOrder.BannerCanvas; // persistent app canvas: above every game canvas
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            scaler.referencePixelsPerUnit = 100f;
            var flow = canvasObject.AddComponent<SplashFlow>();
            var music = canvasObject.AddComponent<MusicPlayer>(); // persistent with the canvas: plays from launch
            music.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(SceneBuilder.MusicClip);

            // ---- splash screen: the art, full screen
            RectTransform splash = Ui.Rect("SplashScreen", canvasObject.transform).Stretch();
            flow.splashScreen = Ui.Group(splash);
            Background(splash);

            // ---- loading screen: the same art with the loading card and a tip
            RectTransform loading = Ui.Rect("LoadingScreen", canvasObject.transform).Stretch();
            flow.loadingScreen = Ui.Group(loading);
            Background(loading);
            RectTransform safe = Ui.Rect("SafeArea", loading).Stretch();
            safe.gameObject.AddComponent<SafeArea>();

            Image panel = SceneBuilder.ArtImage("LoadingPanel", safe, "loading_panel");
            panel.rectTransform.Place(Ui.Bottom, new Vector2(0f, 352f), SceneBuilder.Native("loading_panel"));
            flow.loadingPanel = panel.rectTransform;

            Image track = SceneBuilder.ArtImage("Track", panel.transform, "loading_track", true);
            track.rectTransform.Place(Ui.Center, new Vector2(0f, -33f), new Vector2(782f, 86f));
            Image fill = SceneBuilder.ArtImage("Fill", track.transform, "loading_fill", true);
            flow.loadingBar = fill.gameObject.AddComponent<BarFill>();
            flow.loadingBar.inset = 11f;

            Image tip = SceneBuilder.ArtImage("Tip", safe, "tip_pill", true);
            tip.rectTransform.Place(Ui.Bottom, new Vector2(0f, 142f), new Vector2(844f, 110f));
            SceneBuilder.ArtImage("Bulb", tip.transform, "icon_bulb")
                .rectTransform.Place(new Vector2(0f, 0.5f), new Vector2(70f, 0f), new Vector2(62f, 76f));
            flow.tipLabel = Ui.Text("Label", tip.transform, "Match dresses by color to unlock new photos!", 34f, Ink,
                FontStyles.Bold | FontStyles.Italic, TextAlignmentOptions.Center);
            flow.tipLabel.enableAutoSizing = true;
            flow.tipLabel.fontSizeMin = 20f;
            flow.tipLabel.fontSizeMax = 34f;
            flow.tipLabel.rectTransform.Stretch(108f, 8f, 34f, 8f);

            ApplyLoadingLayout(flow);
            SceneBuilder.FitCapsules(canvasObject);
            SceneBuilder.AddBannerStrip(canvasObject.transform); // the app's one black strip behind the bottom banner ad
            EditorSceneManager.SaveScene(scene, BuildPaths.SplashScene);
            OrderBuildScenes();
        }

        static readonly Color TipInk = new Color(0.29f, 0.09f, 0.6f, 1f);

        /// <summary>
        /// UI 2.0 loading screen (ui 2.0/01_loading.png): no card and no tip, just the striped pink bar on the runway
        /// floor under the cast. Moves and re-skins the existing pieces, so it serves both a fresh build and the
        /// Splash scene as it is (which holds the ads and music objects).
        /// </summary>
        internal static void ApplyLoadingLayout(SplashFlow flow)
        {
            // UI 2.0 loading (second version): the bar alone on the runway floor, 900 x 96 with its centre 310 above
            // the bottom of the 1919-high art; cream rim, plum inside, candy-striped pink fill. No tip line.
            var panel = flow.loadingPanel;
            panel.Place(Ui.Bottom, new Vector2(0f, 310f), new Vector2(900f, 96f));
            var panelImage = panel.GetComponent<Image>();
            if (panelImage != null) panelImage.enabled = false;

            var track = (RectTransform)flow.loadingBar.transform.parent;
            track.Place(Ui.Center, Vector2.zero, new Vector2(900f, 96f));
            flow.loadingBar.inset = 12f;
            // the stripes repeat (tiled middle) instead of stretching as the bar fills
            var fill = flow.loadingBar.GetComponent<Image>();
            fill.type = Image.Type.Tiled;
            fill.pixelsPerUnitMultiplier = fill.sprite.rect.height * (100f / UiSpriteImporter.PixelsPerUnit) / (96f - 24f);

            flow.tipLabel.transform.parent.gameObject.SetActive(false);

            // the new art's own aspect, so it is cropped, never stretched
            foreach (AspectRatioFitter fitter in flow.GetComponentsInChildren<AspectRatioFitter>(true))
            {
                var image = fitter.GetComponent<Image>();
                if (image != null && image.sprite != null) fitter.aspectRatio = image.sprite.rect.width / image.sprite.rect.height;
            }
        }

        /// <summary>Re-skins the loading screen of the open Splash scene to UI 2.0 in place (keeps ads and music). Saves it.</summary>
        [MenuItem("Runway Sort/Build/Restyle Loading Screen for UI 2.0 (open scene)")]
        public static void RestyleLoadingInOpenScene()
        {
            if (EditorApplication.isPlaying) return;
            var flow = Object.FindFirstObjectByType<SplashFlow>(FindObjectsInactive.Include);
            if (flow == null)
            {
                Debug.LogError("Runway Sort: open the Splash scene first.");
                return;
            }
            Undo.RegisterFullObjectHierarchyUndo(flow.gameObject, "Restyle loading screen");
            ApplyLoadingLayout(flow);
            SceneBuilder.FitCapsules(flow.gameObject);
            Scene scene = flow.gameObject.scene;
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("Runway Sort: loading screen restyled for UI 2.0 in " + scene.path);
        }

        /// <summary>Full-screen art that keeps its proportions: it fills the screen and crops the overflow.</summary>
        static void Background(RectTransform parent)
        {
            RectTransform frame = Ui.Rect("Background", parent).Stretch();
            var fill = Ui.Image("Fill", frame, null, Night);
            fill.rectTransform.Stretch();
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(UiSpriteImporter.BackgroundFolder + "/splash_background.png");
            Image art = Ui.Image("Art", frame, sprite, Color.white);
            var fitter = art.gameObject.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fitter.aspectRatio = sprite != null ? sprite.rect.width / sprite.rect.height : 941f / 1672f;
            art.rectTransform.anchorMin = Vector2.zero;
            art.rectTransform.anchorMax = Vector2.one;
            art.rectTransform.pivot = Ui.Center;
        }

        /// <summary>Splash first (the player starts there), then the game, then anything else already listed.</summary>
        public static void OrderBuildScenes()
        {
            var scenes = new List<EditorBuildSettingsScene>();
            if (File.Exists(BuildPaths.SplashScene)) scenes.Add(new EditorBuildSettingsScene(BuildPaths.SplashScene, true));
            if (File.Exists(BuildPaths.Scene)) scenes.Add(new EditorBuildSettingsScene(BuildPaths.Scene, true));
            foreach (EditorBuildSettingsScene existing in EditorBuildSettings.scenes)
                if (existing.path != BuildPaths.SplashScene && existing.path != BuildPaths.Scene) scenes.Add(existing);
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
