using System.Collections.Generic;
using System.IO;
using RunwaySort.Core;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace RunwaySort.EditorTools
{
    /// <summary>
    /// Builds Assets/GameData/RunwaySort/Scenes/Game.unity from scratch: camera, backdrop, board, effects, the four UI
    /// canvases and the GameManager, fully wired. The result is an ordinary scene made of ordinary objects, so it
    /// can be restyled by hand afterwards; re-running the builder replaces it.
    /// </summary>
    public static class SceneBuilder
    {
        static readonly Color Plum = new Color(0.17f, 0.095f, 0.29f, 1f);
        static readonly Color PlumDark = new Color(0.085f, 0.045f, 0.16f, 1f);
        static readonly Color Cream = new Color(1f, 0.96f, 0.89f, 1f);
        static readonly Color Ink = new Color(0.15f, 0.08f, 0.24f, 1f);
        static readonly Color Crimson = new Color(0.86f, 0.13f, 0.3f, 1f);
        /// <summary>The photo shoot's veil over its background: dark plum, part see-through.</summary>
        internal static readonly Color PhotoShootVeil = new Color(0.1f, 0.03f, 0.18f, 0.6f);
        static readonly Color Navy = new Color(0.12f, 0.12f, 0.42f, 1f);
        static readonly Color GreenDark = new Color(0.02f, 0.33f, 0.08f, 1f);

        static ProjectBuilder.Assets _a;
        static ArtLibrary _art;
        static Color _gold;

        public static void Build(ProjectBuilder.Assets assets)
        {
            if (EditorApplication.isPlaying)
            {
                Debug.LogError("Runway Sort: leave Play mode before building the scene.");
                return;
            }

            _a = assets;
            _art = assets.art;
            _gold = assets.palette.gold;
            Directory.CreateDirectory(BuildPaths.Scenes);
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // ---- camera
            var cameraObject = new GameObject("Main Camera");
            cameraObject.tag = "MainCamera";
            cameraObject.transform.position = new Vector3(0f, 0f, -10f);
            var camera = cameraObject.AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 9.6f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.04f, 0.025f, 0.09f);
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 50f;
            cameraObject.AddComponent<AudioListener>();
            var stage = cameraObject.AddComponent<StageCamera>();
            stage.config = assets.config;

            // ---- stage
            var stageRoot = new GameObject("Stage");
            StageBackdrop backdrop = BuildBackdrop(stageRoot.transform, stage);
            BoardController board = BuildBoard(stageRoot.transform, stage);

            var vfxObject = new GameObject("Vfx");
            vfxObject.transform.SetParent(stageRoot.transform, false);
            var vfx = vfxObject.AddComponent<VfxService>();
            vfx.prefabs = assets.vfx;

            // ---- ui
            var uiRoot = new GameObject("UI");
            Canvas hudCanvas = MakeCanvas("HudCanvas", uiRoot.transform, camera, SortOrder.HudCanvas, 5f);
            RectTransform inputRect = Ui.Rect("BoardInput", hudCanvas.transform).Stretch();
            inputRect.gameObject.AddComponent<CanvasRenderer>();
            var input = inputRect.gameObject.AddComponent<BoardInput>();
            input.board = board;
            input.stage = stage;
            input.raycastTarget = true;
            HudView hud = BuildHud(hudCanvas.transform);

            Canvas shootCanvas = MakeCanvas("PhotoShootCanvas", uiRoot.transform, camera, SortOrder.PhotoShootCanvas, 4f);
            PhotoShootView photoShoot = BuildPhotoShoot(shootCanvas.transform);

            Canvas popupCanvas = MakeCanvas("PopupCanvas", uiRoot.transform, camera, SortOrder.PopupCanvas, 3f);
            LookbookView lookbook = BuildLookbook(popupCanvas.transform);
            SettingsView settings = BuildSettings(popupCanvas.transform);
            PopupView popup = BuildPopup(popupCanvas.transform);

            Canvas flashCanvas = MakeCanvas("FlashCanvas", uiRoot.transform, camera, SortOrder.FlashCanvas, 2f);
            Object.DestroyImmediate(flashCanvas.GetComponent<GraphicRaycaster>());
            Image flash = Ui.Image("Flash", flashCanvas.transform, _art.white, Color.white.Alpha(0f));
            flash.rectTransform.Stretch();
            flash.gameObject.AddComponent<ScreenFlash>().image = flash;

            var eventSystem = new GameObject("EventSystem", typeof(EventSystem));
            eventSystem.transform.SetParent(uiRoot.transform, false);
            // Leave the module's actions empty. It then assigns the Input System's default UI actions when it is
            // enabled, which keeps a private copy of that actions asset out of the scene file.
            var inputModule = eventSystem.AddComponent<InputSystemUIInputModule>();
            inputModule.actionsAsset = null;
            inputModule.point = null;
            inputModule.leftClick = null;
            inputModule.middleClick = null;
            inputModule.rightClick = null;
            inputModule.scrollWheel = null;
            inputModule.move = null;
            inputModule.submit = null;
            inputModule.cancel = null;
            inputModule.trackedDevicePosition = null;
            inputModule.trackedDeviceOrientation = null;

            FitCapsules(uiRoot);

            // ---- game
            var gameObject = new GameObject("Game");
            var audio = gameObject.AddComponent<AudioService>();
            AssignSounds(audio);
            var game = gameObject.AddComponent<GameManager>();
            game.config = assets.config;
            game.levels = assets.levels;
            game.palette = assets.palette;
            game.oldPalette = AssetDatabase.LoadAssetAtPath<DressPalette>(BuildPaths.OldDressPalette);
            game.collectTrailPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BuildPaths.CollectTrailFx);
            game.art = assets.art;
            game.board = board;
            game.backdrop = backdrop;
            game.hud = hud;
            game.popup = popup;
            game.lookbook = lookbook;
            game.settings = settings;
            game.photoShoot = photoShoot;
            game.audioService = audio;

            // QA helper, off by default: tick it to watch levels solve themselves.
            var autoPlayer = gameObject.AddComponent<AutoPlayer>();
            autoPlayer.board = board;
            autoPlayer.enabled = false;

            UiV3.Apply(); // UI 2.0 popups, booster tags, lettered words, hint glove and font

            EditorSceneManager.SaveScene(scene, BuildPaths.Scene);
            SplashSceneBuilder.OrderBuildScenes();
            _a = null;
        }

        // ------------------------------------------------------------------ world

        static StageBackdrop BuildBackdrop(Transform parent, StageCamera stage)
        {
            var root = new GameObject("Backdrop");
            root.transform.SetParent(parent, false);
            var backdrop = root.AddComponent<StageBackdrop>();
            backdrop.stage = stage;
            // The painted hall (Art/Backgrounds/gameplay_background.png) when it exists, else the generated gradient.
            var painted = AssetDatabase.LoadAssetAtPath<Sprite>(UiSpriteImporter.BackgroundFolder + "/gameplay_background.png");
            backdrop.background = ProjectBuilder.NewSprite("Background", root.transform, painted != null ? painted : _art.backdrop,
                Color.white, SortOrder.Backdrop, _art.spriteMaterial);
            backdrop.preserveAspect = painted != null;
            backdrop.spotlightColor = BackdropBeam;
            backdrop.spotlights = new SpriteRenderer[3];
            for (int i = 0; i < 3; i++)
                backdrop.spotlights[i] = ProjectBuilder.NewSprite("Spotlight" + i, root.transform, _art.spotlight,
                    backdrop.spotlightColor, SortOrder.Backdrop + 2, _art.additiveSpriteMaterial);
            backdrop.vignette = ProjectBuilder.NewSprite("Vignette", root.transform, _art.vignette, Color.white, SortOrder.Backdrop + 8, _art.spriteMaterial);
            backdrop.bokeh = ProjectBuilder.BuildBokeh(_a, root.transform);
            return backdrop;
        }

        static BoardController BuildBoard(Transform parent, StageCamera stage)
        {
            var root = new GameObject("Board");
            root.transform.SetParent(parent, false);
            var view = root.AddComponent<BoardView>();
            var controller = root.AddComponent<BoardController>();

            view.stage = stage;
            view.config = _a.config;
            view.palette = _a.palette;
            view.rampPrefab = _a.rampPrefab;
            view.modelPrefab = _a.modelPrefab;
            view.rampRoot = Child("Ramps", root.transform);
            view.dragRoot = Child("Dragging", root.transform);
            view.poolRoot = Child("Pool", root.transform);
            view.dragTrail = ProjectBuilder.BuildDragTrail(_a, root.transform);
            view.placementTrailPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BuildPaths.PlacementTrailFx);
            view.pointer = ProjectBuilder.NewSprite("HintPointer", root.transform, _art.pointer, Color.white, SortOrder.Pointer, _art.spriteMaterial);
            view.pointer.enabled = false;

            controller.view = view;
            controller.config = _a.config;
            return controller;
        }

        // ------------------------------------------------------------------ recorded sounds

        internal const string AudioFolder = "Assets/GameData/Audio/";
        internal const string MusicClip = AudioFolder + "BGM - NEW.ogg";

        /// <summary>The recorded clips in GameData/Audio; sounds without one stay synthesized (SfxSynth).</summary>
        internal static void AssignSounds(AudioService audio)
        {
            // Booster and Shutter are made in code (SfxSynth); any slot left empty here is silent.
            audio.overrides = new AudioClip[System.Enum.GetValues(typeof(Sfx)).Length];
            audio.overrides[(int)Sfx.Pick] = Sound("tap on girl.ogg");
            audio.overrides[(int)Sfx.Deselect] = Sound("tap on girl.ogg"); // the select tap, played softer and lower
            audio.overrides[(int)Sfx.Button] = Sound("ui button.ogg");
            audio.overrides[(int)Sfx.Drop] = Sound("girl swipe.2.ogg");
            audio.overrides[(int)Sfx.Invalid] = Sound("negative alert.ogg");
            audio.overrides[(int)Sfx.Reveal] = Sound("item pick sound.ogg");
            audio.overrides[(int)Sfx.Unlock] = Sound("item pick sound.ogg");
            audio.overrides[(int)Sfx.Collect] = Sound("sort complete of a ramp.ogg");
            audio.overrides[(int)Sfx.Win] = Sound("Royal Trumpet Success.mp3");
            audio.overrides[(int)Sfx.Coin] = Sound("coin 3collect..ogg");
            audio.overrides[(int)Sfx.Fail] = Sound("fail.ogg");
        }

        static AudioClip Sound(string file)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioFolder + file);
            if (clip == null) Debug.LogError("Runway Sort: missing sound " + file);
            return clip;
        }

        // ------------------------------------------------------------------ sliced UI art

        /// <summary>A sprite cut from the UI mockups (Assets/GameData/RunwaySort/Art/UI).</summary>
        internal static Sprite Art(string name)
        {
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(UiSpriteImporter.Folder + "/" + name + ".png");
            if (sprite == null) Debug.LogError("Runway Sort: missing UI sprite " + name);
            return sprite;
        }

        /// <summary>The sprite's size on the 1080x1920 canvas, at the mockup's scale.</summary>
        internal static Vector2 Native(string name, float scale = 1f)
        {
            Sprite sprite = Art(name);
            return sprite == null ? Vector2.one * 100f : sprite.rect.size * (100f / UiSpriteImporter.PixelsPerUnit) * scale;
        }

        /// <summary>
        /// Capsules are 9-sliced left and right only, so their round ends would turn oval when drawn taller or
        /// shorter than the art. Scales each one's caps with its height instead (pixels-per-unit multiplier).
        /// </summary>
        internal static void FitCapsules(GameObject root)
        {
            foreach (Image image in root.GetComponentsInChildren<Image>(true))
            {
                Sprite sprite = image.sprite;
                if (image.type != Image.Type.Sliced || sprite == null) continue;
                if (!AssetDatabase.GetAssetPath(sprite).StartsWith(UiSpriteImporter.Folder)) continue;
                Vector4 border = sprite.border;
                if (border.x <= 0f || border.y > 0f || border.w > 0f) continue;
                var element = image.GetComponent<LayoutElement>();
                float height = element != null && element.preferredHeight > 0f ? element.preferredHeight : image.rectTransform.rect.height;
                var bar = image.GetComponent<BarFill>();
                var track = image.rectTransform.parent as RectTransform;
                if (bar != null && track != null) height = track.rect.height - bar.inset * 2f;
                if (height <= 1f) continue;
                float native = sprite.rect.height * (100f / UiSpriteImporter.PixelsPerUnit);
                image.pixelsPerUnitMultiplier = native / height;
            }
        }

        internal static Image ArtImage(string name, Transform parent, string sprite, bool sliced = false)
        {
            Image image = Ui.Image(name, parent, Art(sprite), Color.white, sliced);
            image.preserveAspect = !sliced;
            return image;
        }

        static Button ArtButton(string name, Transform parent, string sprite, Vector2 anchor, Vector2 position, Vector2 size, bool sliced = false)
        {
            Image image = ArtImage(name, parent, sprite, sliced);
            image.rectTransform.Place(anchor, position, size);
            return Ui.Button(image);
        }

        static Transform Child(string name, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        // ------------------------------------------------------------------ canvases

        /// <summary>
        /// A Screen Space - Camera canvas. Rendering UI through the stage camera lets canvases, sprites and particles
        /// interleave by sorting order (confetti over the HUD, the photo shoot over the board), and makes UI and
        /// world positions interchangeable.
        /// </summary>
        static Canvas MakeCanvas(string name, Transform parent, Camera camera, int order, float planeDistance)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.layer = Ui.Layer;
            go.transform.SetParent(parent, false);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = planeDistance;
            canvas.sortingOrder = order;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            scaler.referencePixelsPerUnit = 100f;
            return canvas;
        }

        // ------------------------------------------------------------------ HUD

        static HudView BuildHud(Transform canvas)
        {
            RectTransform safe = Ui.Rect("SafeArea", canvas).Stretch();
            safe.gameObject.AddComponent<SafeArea>();
            RectTransform root = Ui.Rect("Hud", safe).Stretch();
            var hud = root.gameObject.AddComponent<HudView>();

            // ---- top bar
            RectTransform top = Ui.Rect("TopBar", root).Band(true, 300f);
            hud.settingsButton = ArtButton("Settings", top, "hud_button_settings", Ui.TopLeft, new Vector2(80f, -86f), new Vector2(104f, 104f));
            hud.lookbookButton = ArtButton("Lookbook", top, "hud_button_lookbook", Ui.TopLeft, new Vector2(204f, -86f), new Vector2(104f, 104f));

            Image plate = ArtImage("LevelPlate", top, "hud_level_plate", true);
            plate.rectTransform.Place(Ui.Top, new Vector2(0f, -86f), new Vector2(300f, 90f));
            hud.levelLabel = Ui.Text("Level", plate.transform, "SHOW 1", 46f, Ink, FontStyles.Bold, TextAlignmentOptions.Center, 2f);
            hud.levelLabel.rectTransform.Stretch(24f, 4f, 24f, 0f);

            Image hard = ArtImage("Hard", top, "badge_red", true);
            hard.rectTransform.Place(Ui.Top, new Vector2(0f, -152f), new Vector2(200f, 44f));
            Ui.Text("Label", hard.transform, "HARD  ·  x2 COINS", 22f, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, 3f)
                .rectTransform.Stretch();
            hud.hardBadge = hard.gameObject;

            Image coins = ArtImage("Coins", top, "hud_pill_dark", true);
            coins.rectTransform.Place(Ui.TopRight, new Vector2(-132f, -86f), new Vector2(210f, 72f));
            Image coinIcon = ArtImage("Icon", coins.transform, "icon_coin");
            coinIcon.rectTransform.Place(new Vector2(0f, 0.5f), new Vector2(10f, 0f), new Vector2(86f, 86f));
            hud.coinIcon = coinIcon.rectTransform;
            hud.coinLabel = Ui.Text("Label", coins.transform, "0", 40f, Cream, FontStyles.Bold, TextAlignmentOptions.Right);
            hud.coinLabel.rectTransform.Stretch(70f, 0f, 30f, 0f);

            Image streak = Ui.Image("Streak", top, _art.roundRect, PlumDark.Alpha(0.75f), true, 1.6f);
            streak.rectTransform.Place(Ui.TopRight, new Vector2(-114f, -168f), new Vector2(164f, 64f));
            ArtImage("Drop", streak.transform, "icon_drop")
                .rectTransform.Place(new Vector2(0f, 0.5f), new Vector2(38f, 0f), new Vector2(44f, 60f));
            hud.streakLabel = Ui.Text("Label", streak.transform, "2", 36f, Cream, FontStyles.Bold, TextAlignmentOptions.Center);
            hud.streakLabel.rectTransform.Stretch(56f, 0f, 14f, 0f);
            hud.streakChip = streak.gameObject;

            Image goalIcon = ArtImage("GoalIcon", top, "icon_hanger");
            goalIcon.rectTransform.Place(Ui.Top, new Vector2(-322f, -228f), new Vector2(96f, 76f));
            hud.goalIcon = goalIcon.rectTransform;
            Image track = ArtImage("GoalTrack", top, "progress_track", true);
            track.rectTransform.Place(Ui.Top, new Vector2(-30f, -228f), new Vector2(460f, 36f));
            hud.goalFill = ArtImage("Fill", track.transform, "loading_fill", true);
            hud.goalBar = hud.goalFill.gameObject.AddComponent<BarFill>();
            hud.goalBar.inset = 5f;
            hud.goalLabel = Ui.Text("GoalLabel", top, "0 / 6", 40f, Cream, FontStyles.Bold, TextAlignmentOptions.Left);
            hud.goalLabel.rectTransform.Place(Ui.Top, new Vector2(300f, -228f), new Vector2(180f, 60f));

            // ---- booster bar
            RectTransform bottom = Ui.Rect("BoosterBar", root).Band(false, 250f);
            hud.undoButton = Booster("Undo", bottom, -290f, Art("icon_undo"));
            hud.hintButton = Booster("Hint", bottom, 0f, Art("icon_hint"));
            hud.rampButton = Booster("ExtraRamp", bottom, 290f, _art.iconRamp);

            // ---- animated pieces
            // Toast, praise word (added by UiV3) and flying icons tween often. A nested canvas keeps their rebuilds from
            // re-batching the static top bar and booster bar. Nothing here takes input, so it needs no raycaster.
            RectTransform effects = Ui.Rect("Effects", root).Stretch();
            effects.gameObject.AddComponent<Canvas>();

            // ---- toast
            Image toast = Ui.Image("Toast", effects, _art.roundRect, PlumDark.Alpha(0.92f), true);
            toast.rectTransform.Place(Ui.Bottom, new Vector2(0f, 312f), new Vector2(940f, 124f));
            Ui.Image("Outline", toast.transform, _art.roundRectOutline, _gold.Alpha(0.55f), true).rectTransform.Stretch();
            hud.toastGroup = Ui.Group(toast);
            hud.toastGroup.blocksRaycasts = false;
            hud.toastGroup.interactable = false;
            hud.toastLabel = Ui.Text("Label", toast.transform, "", 31f, Cream, FontStyles.Normal, TextAlignmentOptions.Center, 0f, true);
            hud.toastLabel.rectTransform.Stretch(36f, 10f, 36f, 10f);

            // ---- flying icons
            RectTransform flyRoot = Ui.Rect("Flyers", effects).Stretch();
            hud.flyers = new Image[6];
            for (int i = 0; i < hud.flyers.Length; i++)
            {
                hud.flyers[i] = Ui.Image("Flyer" + i, flyRoot, _art.iconHanger, Color.white);
                hud.flyers[i].rectTransform.Place(Ui.Center, Vector2.zero, new Vector2(84f, 84f));
                hud.flyers[i].gameObject.SetActive(false);
            }
            ApplyHudLayout(hud);
            return hud;
        }

        static readonly Color BackdropBeam = new Color(0.8f, 0.62f, 1f, 0.06f);
        static readonly Color SettingsInk = new Color(0.33f, 0.09f, 0.66f, 1f); // the violet row labels (UI 2.0)
        static readonly Color CountPink = new Color(0.93f, 0.15f, 0.55f, 1f); // "x2" on the lookbook name plates
        static readonly Color RewardInk = new Color(0.45f, 0.2f, 0.74f, 1f);      // "+68"
        static readonly Color ShowInk = new Color(0.29f, 0.09f, 0.6f, 1f);   // the deep violet of "SHOW 17" (UI 2.0)

        /// <summary>
        /// The UI 2.0 gameplay HUD (ui 2.0/02_gameplay.png): positions and sizes from the mockup, coloured booster
        /// buttons without name plates. Works on a freshly built HUD and on the hand-kept GamePlay.unity alike; it
        /// only moves, resizes and re-skins existing pieces (the HARD badge keeps whatever size it has).
        /// </summary>
        internal static void ApplyHudLayout(HudView hud)
        {
            ((RectTransform)hud.settingsButton.transform).Place(Ui.TopLeft, new Vector2(113.5f, -75f), new Vector2(92f, 92f));
            ((RectTransform)hud.lookbookButton.transform).Place(Ui.TopLeft, new Vector2(224.5f, -75f), new Vector2(92f, 92f));

            var plate = (RectTransform)hud.levelLabel.transform.parent;
            plate.Place(Ui.Top, new Vector2(0f, -79f), new Vector2(300f, 74f));
            hud.levelLabel.color = ShowInk;
            hud.levelLabel.fontSize = 44f;

            var coins = (RectTransform)hud.coinLabel.transform.parent;
            coins.Place(Ui.TopRight, new Vector2(-146.5f, -76f), new Vector2(187f, 62f));
            hud.coinIcon.Place(new Vector2(0f, 0.5f), new Vector2(31.5f, 8.5f), new Vector2(80f, 74f));
            hud.coinLabel.color = Color.white;
            hud.coinLabel.rectTransform.Stretch(76f, 0f, 26f, 0f);

            var streak = hud.streakChip.GetComponent<Image>();
            streak.sprite = Art("hud_pill_dark");
            streak.type = Image.Type.Sliced;
            streak.color = Color.white;
            streak.rectTransform.Place(Ui.TopRight, new Vector2(-139f, -146f), new Vector2(172f, 62f));
            Transform drop = streak.transform.Find("Drop");
            if (drop != null) ((RectTransform)drop).Place(new Vector2(0f, 0.5f), new Vector2(37f, 0f), new Vector2(40f, 46f));
            hud.streakLabel.color = Color.white;
            hud.streakLabel.rectTransform.Stretch(60f, 0f, 18f, 0f);

            hud.goalIcon.Place(Ui.Top, new Vector2(-296f, -205f), new Vector2(92f, 75f));
            ((RectTransform)hud.goalFill.transform.parent).Place(Ui.Top, new Vector2(-25.5f, -211.5f), new Vector2(439f, 39f));
            hud.goalBar.inset = 5f;
            hud.goalLabel.color = Color.white;
            hud.goalLabel.rectTransform.Place(Ui.Top, new Vector2(300f, -212f), new Vector2(180f, 60f));

            StyleBooster(hud.undoButton, -268f, "booster_disc", "icon_undo");
            StyleBooster(hud.hintButton, 0f, "booster_disc_pink", "icon_hint");
            StyleBooster(hud.rampButton, 268f, "booster_disc_green", "icon_ramp");

            // Tutorial screenshot artwork: stretch the panel, keep the accent at its native proportions.
            var toast = hud.toastGroup.GetComponent<Image>();
            toast.sprite = Art("toast_panel");
            toast.type = Image.Type.Sliced;
            toast.color = Color.white;
            toast.pixelsPerUnitMultiplier = 100f / UiSpriteImporter.PixelsPerUnit;
            toast.rectTransform.Place(Ui.Bottom, new Vector2(0f, 398f), new Vector2(860f, 240f));
            Transform accent = toast.transform.Find("Attention");
            if (accent == null) accent = toast.transform.Find("Outline");
            Image attention = accent != null ? accent.GetComponent<Image>() :
                Ui.Image("Attention", toast.transform, Art("toast_attention"), Color.white);
            attention.name = "Attention";
            attention.sprite = Art("toast_attention");
            attention.type = Image.Type.Simple;
            attention.color = Color.white;
            attention.preserveAspect = true;
            attention.raycastTarget = false;
            attention.rectTransform.Place(Ui.TopRight, new Vector2(-48f, 27f), new Vector2(118.4f, 86.4f));
            hud.toastLabel.color = new Color(0.29f, 0.035f, 0.37f, 1f);
            hud.toastLabel.fontStyle = FontStyles.Bold;
            hud.toastLabel.fontSize = 38f;
            hud.toastLabel.enableAutoSizing = true;
            hud.toastLabel.fontSizeMin = 28f;
            hud.toastLabel.fontSizeMax = 38f;
            hud.toastLabel.rectTransform.Stretch(55f, 30f, 55f, 30f);
            FitCapsules(hud.gameObject);
        }

        static void StyleBooster(BoosterButton booster, float x, string disc, string icon)
        {
            var root = (RectTransform)booster.transform;
            root.Place(Ui.Bottom, new Vector2(x, 128f), new Vector2(230f, 232f));
            var size = new Vector2(204f, 177f);   // the mockup's 211 x 183 buttons, a touch smaller for the banner
            var image = booster.button.GetComponent<Image>();
            image.sprite = Art(disc);
            image.preserveAspect = true;
            image.rectTransform.Place(Ui.Center, new Vector2(0f, 6f), size);
            booster.icon.sprite = Art(icon);
            booster.icon.preserveAspect = true;
            booster.icon.rectTransform.Place(Ui.Center, Vector2.zero, size);
            ((RectTransform)booster.lockMark.transform).Place(Ui.Center, Vector2.zero, new Vector2(150f, 150f));
            ((RectTransform)booster.badge.transform).Place(Ui.Center, new Vector2(74f, 84f), new Vector2(96f, 46f));
        }

        /// <summary>Re-skins the HUD of the open scene (hand-kept GamePlay.unity) to UI 2.0 in place. Saves the scene.</summary>
        [MenuItem("Runway Sort/Build/Restyle HUD for UI 2.0 (open scene)")]
        public static void RestyleHudInOpenScene()
        {
            if (EditorApplication.isPlaying)
            {
                Debug.LogError("Runway Sort: leave Play mode first.");
                return;
            }
            var hud = Object.FindFirstObjectByType<HudView>(FindObjectsInactive.Include);
            if (hud == null)
            {
                Debug.LogError("Runway Sort: the open scene has no HudView.");
                return;
            }
            Undo.RegisterFullObjectHierarchyUndo(hud.gameObject, "Restyle HUD");
            ApplyHudLayout(hud);
            // UI 2.0 backdrop is a plain violet field: the stage beams stay faint until a collection flares them
            foreach (StageBackdrop backdrop in Object.FindObjectsByType<StageBackdrop>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                Undo.RecordObject(backdrop, "Restyle HUD");
                backdrop.spotlightColor = BackdropBeam;
            }
            Scene scene = hud.gameObject.scene;
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("Runway Sort: HUD restyled for UI 2.0 in " + scene.path);
        }

        static Button RoundButton(string name, Transform parent, Vector2 anchor, Vector2 position, float size, Sprite icon)
        {
            Image disc = Ui.Image(name, parent, _art.circle, Plum);
            disc.rectTransform.Place(anchor, position, new Vector2(size, size));
            Ui.Image("Ring", disc.transform, _art.ring, _gold).rectTransform.Stretch(-4f, -4f, -4f, -4f);
            Ui.Image("Icon", disc.transform, icon, Cream).rectTransform.Place(Ui.Center, Vector2.zero, new Vector2(size * 0.56f, size * 0.56f));
            return Ui.Button(disc);
        }

        static BoosterButton Booster(string name, Transform parent, float x, Sprite icon)
        {
            RectTransform root = Ui.Rect(name, parent).Place(Ui.Bottom, new Vector2(x, 128f), new Vector2(230f, 232f));
            var booster = root.gameObject.AddComponent<BoosterButton>();
            booster.group = Ui.Group(root);

            Image disc = ArtImage("Button", root, "booster_disc");
            disc.rectTransform.Place(Ui.Center, new Vector2(0f, 26f), new Vector2(160f, 160f));
            booster.icon = Ui.Image("Icon", disc.transform, icon, Color.white);
            booster.icon.preserveAspect = true;
            // the sliced icons are cut disc-sized (icon centred), the built-in ramp icon is not
            bool discSized = icon != null && AssetDatabase.GetAssetPath(icon).StartsWith(UiSpriteImporter.Folder);
            booster.icon.rectTransform.Place(Ui.Center, Vector2.zero, discSized ? new Vector2(160f, 160f) : new Vector2(84f, 84f));
            Image lockMark = ArtImage("Lock", disc.transform, "icon_lock");
            lockMark.rectTransform.Place(Ui.Center, Vector2.zero, new Vector2(160f, 160f));
            booster.lockMark = lockMark.gameObject;
            booster.button = Ui.Button(disc);

            Image badge = ArtImage("Badge", root, "badge_red", true);
            badge.rectTransform.Place(Ui.Center, new Vector2(60f, 92f), new Vector2(96f, 46f));
            booster.badge = badge.gameObject;
            booster.badgeLabel = Ui.Text("Label", badge.transform, "3", 26f, Color.white, FontStyles.Bold);
            booster.badgeLabel.rectTransform.Stretch(8f, 0f, 10f, 0f);
            booster.adMark = AdMark(badge.transform);
            return booster;
        }

        /// <summary>Video icon on a booster badge: shown when the booster is earned with a rewarded ad.</summary>
        static GameObject AdMark(Transform badge)
        {
            Image video = ArtImage("AdMark", badge, "icon_video");
            video.rectTransform.Place(Ui.Center, new Vector2(0f, 1f), new Vector2(62f, 42f));
            video.gameObject.SetActive(false);
            return video.gameObject;
        }

        /// <summary>
        /// Adds the rewarded-ad video icon to the booster badges of the open scene (for hand-kept scenes such as
        /// GamePlay.unity). Boosters that already have one are left alone. Saves the scene.
        /// </summary>
        [MenuItem("Runway Sort/Build/Add Rewarded Ad Icons (open scene)")]
        public static void AddRewardedIconsToOpenScene()
        {
            if (EditorApplication.isPlaying) return;
            int added = 0;
            foreach (BoosterButton booster in Object.FindObjectsByType<BoosterButton>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (booster.adMark != null || booster.badge == null) continue;
                Undo.RecordObject(booster, "Rewarded ad icon");
                booster.adMark = AdMark(booster.badge.transform);
                Undo.RegisterCreatedObjectUndo(booster.adMark, "Rewarded ad icon");
                added++;
            }
            Scene scene = SceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("Runway Sort: rewarded ad icon added to " + added + " booster(s) in " + scene.path);
        }

        // ------------------------------------------------------------------ popup

        static PopupView BuildPopup(Transform canvas)
        {
            RectTransform root = Ui.Rect("Popup", canvas).Stretch();
            var popup = root.gameObject.AddComponent<PopupView>();
            popup.group = Ui.Group(root);
            Dim(root);
            root.gameObject.AddComponent<BannerInset>();

            Image card = ArtImage("Card", root, "panel_cream", true);
            card.raycastTarget = true;
            card.rectTransform.Place(Ui.Center, Vector2.zero, new Vector2(900f, 800f));
            popup.card = card.rectTransform;
            var layout = card.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(80, 80, 70, 76);
            layout.spacing = 26f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            var fitter = card.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            Image disc = Ui.Image("IconDisc", card.transform, _art.circle, Plum);
            Ui.Layout(disc, 150f, 150f);
            popup.icon = Ui.Image("Icon", disc.transform, _art.iconStar, _gold);
            popup.icon.rectTransform.Place(Ui.Center, Vector2.zero, new Vector2(88f, 88f));

            popup.title = Ui.Text("Title", card.transform, "Title", 62f, Ink, FontStyles.Bold, TextAlignmentOptions.Center, 2f);
            Ui.Layout(popup.title, 740f, -1f);
            popup.body = Ui.Text("Body", card.transform, "Body", 36f, Ink.Alpha(0.85f), FontStyles.Normal, TextAlignmentOptions.Center, 0f, true);
            Ui.Layout(popup.body, 740f, -1f);

            RectTransform gap = Ui.Rect("Gap", card.transform);
            Ui.Layout(gap, 10f, 6f);

            popup.buttons = new Button[3];
            popup.buttonLabels = new TMP_Text[3];
            for (int i = 0; i < 3; i++)
            {
                bool primary = i == 0;
                Image fill = ArtImage("Button" + i, card.transform, "button_purple", true);
                fill.color = primary ? Color.white : new Color(0.86f, 0.82f, 0.92f);
                Ui.Layout(fill, primary ? 620f : 560f, primary ? 118f : 104f);
                popup.buttonLabels[i] = Ui.Text("Label", fill.transform, "OK", primary ? 44f : 38f, Cream, FontStyles.Bold | FontStyles.Italic, TextAlignmentOptions.Center, 2f);
                popup.buttonLabels[i].rectTransform.Stretch();
                popup.buttons[i] = Ui.Button(fill);
            }
            return popup;
        }

        static void Dim(RectTransform root)
        {
            Image dim = Ui.Image("Dim", root, _art.white, Color.black.Alpha(0.68f));
            dim.rectTransform.Stretch();
            dim.raycastTarget = true; // swallows touches so nothing behind the card can be pressed
        }

        // ------------------------------------------------------------------ settings

        /// <summary>
        /// The pause / settings card (art: Graphics/UI/PauseScreen.png): PAUSE ribbon, Music, Sound and Haptics
        /// switches, and Restart. The mockup's Home button is left out until the game has a home screen.
        /// </summary>
        static SettingsView BuildSettings(Transform canvas)
        {
            RectTransform root = Ui.Rect("Settings", canvas).Stretch();
            var view = root.gameObject.AddComponent<SettingsView>();
            view.group = Ui.Group(root);
            Dim(root);
            root.gameObject.AddComponent<BannerInset>();

            // UI 2.0 (ui 2.0/05_settings_pause.png): lilac card, SETTINGS ribbon, pink close, three switch rows between
            // gem dividers, then the pink Restart button. The mockup's Home button is not used, so Restart takes its place.
            Image card = ArtImage("Card", root, "panel_cream", true);
            card.raycastTarget = true;
            card.rectTransform.Place(Ui.Center, new Vector2(0f, -10f), new Vector2(960f, 1140f));
            view.card = card.rectTransform;
            ArtImage("Ribbon", card.transform, "ribbon_pause")
                .rectTransform.Place(Ui.Top, new Vector2(0f, -2f), Native("ribbon_pause"));
            view.closeButton = ArtButton("Close", card.transform, "button_close_red", Ui.TopRight, new Vector2(-66f, -4f), new Vector2(124f, 124f));

            ArtImage("DividerTop", card.transform, "divider_gem")
                .rectTransform.Place(Ui.Top, new Vector2(0f, -137f), Native("divider_gem"));

            string[] names = { "Music", "Sound", "Haptics" };
            string[] icons = { "music", "sound", "vibration" };
            var toggles = new ToggleSwitch[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                Image row = ArtImage(names[i] + "Row", card.transform, "row_plate", true);
                row.rectTransform.Place(Ui.Top, new Vector2(0f, -268f - i * 165.5f), new Vector2(836f, 140f));
                ArtImage("Icon", row.transform, "icon_setting_" + icons[i])
                    .rectTransform.Place(new Vector2(0f, 0.5f), new Vector2(94f, 0f), new Vector2(124f, 124f));
                Ui.Text("Label", row.transform, names[i], 54f, SettingsInk, FontStyles.Bold | FontStyles.Italic, TextAlignmentOptions.Left)
                    .rectTransform.Place(new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(190f, 2f), new Vector2(330f, 80f));

                Image switchImage = ArtImage("Switch", row.transform, "toggle_on");
                switchImage.rectTransform.Place(new Vector2(1f, 0.5f), new Vector2(-157f, 0f), new Vector2(250f, 94f));
                var toggle = switchImage.gameObject.AddComponent<ToggleSwitch>();
                toggle.image = switchImage;
                toggle.onSprite = Art("toggle_on");
                toggle.offSprite = Art("toggle_off");
                toggle.button = Ui.Button(switchImage);
                toggles[i] = toggle;
            }
            view.music = toggles[0];
            view.sound = toggles[1];
            view.vibration = toggles[2];

            ArtImage("Divider", card.transform, "divider_gem")
                .rectTransform.Place(Ui.Top, new Vector2(0f, -763f), Native("divider_gem"));

            Image restart = ArtImage("Restart", card.transform, "button_pink", true);
            restart.rectTransform.Place(Ui.Top, new Vector2(0f, -909f), new Vector2(786f, 196f));
            ArtImage("Icon", restart.transform, "icon_restart")
                .rectTransform.Place(Ui.Center, new Vector2(-190f, 2f), new Vector2(112f, 111f));
            Ui.Text("Label", restart.transform, "Restart", 82f, Color.white, FontStyles.Bold | FontStyles.Italic, TextAlignmentOptions.Center, 1f)
                .rectTransform.Place(Ui.Center, new Vector2(80f, 6f), new Vector2(420f, 120f));
            view.restartButton = Ui.Button(restart);

            view.noteLabel = Ui.Text("Note", card.transform, "", 30f, Ink.Alpha(0.8f), FontStyles.Bold | FontStyles.Italic);
            view.noteLabel.rectTransform.Place(Ui.Bottom, new Vector2(0f, 26f), new Vector2(800f, 40f));
            return view;
        }

        /// <summary>
        /// Rebuilds only the settings (pause) card inside the scene that is open now (GamePlay.unity is kept by hand):
        /// the old Settings object is replaced in place and the GameManager is re-pointed at it.
        /// </summary>
        [MenuItem("Runway Sort/Build/Rebuild Settings Screen (open scene)")]
        public static void RebuildSettingsInOpenScene()
        {
            if (EditorApplication.isPlaying)
            {
                Debug.LogError("Runway Sort: leave Play mode before rebuilding the settings screen.");
                return;
            }
            var old = Object.FindFirstObjectByType<SettingsView>(FindObjectsInactive.Include);
            if (old == null)
            {
                Debug.LogError("Runway Sort: the open scene has no SettingsView to rebuild.");
                return;
            }

            _a = new ProjectBuilder.Assets
            {
                config = AssetDatabase.LoadAssetAtPath<GameConfig>(BuildPaths.GameConfig),
                palette = AssetDatabase.LoadAssetAtPath<DressPalette>(BuildPaths.DressPalette),
                art = AssetDatabase.LoadAssetAtPath<ArtLibrary>(BuildPaths.ArtLibrary),
            };
            _art = _a.art;
            _gold = _a.palette.gold;

            Transform canvas = old.transform.parent;
            int sibling = old.transform.GetSiblingIndex();
            Undo.DestroyObjectImmediate(old.gameObject);
            SettingsView view = BuildSettings(canvas);
            view.transform.SetSiblingIndex(sibling);
            Undo.RegisterCreatedObjectUndo(view.gameObject, "Rebuild settings screen");
            FitCapsules(view.gameObject);

            foreach (GameManager game in Object.FindObjectsByType<GameManager>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                Undo.RecordObject(game, "Rebuild settings screen");
                game.settings = view;
            }
            Scene scene = view.gameObject.scene;
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            _a = null;
            Debug.Log("Runway Sort: settings screen rebuilt in " + scene.path);
        }

        /// <summary>Rebuilds only the lookbook screen in the open scene (GamePlay.unity is kept by hand). Saves the scene.</summary>
        [MenuItem("Runway Sort/Build/Rebuild Lookbook Screen (open scene)")]
        public static void RebuildLookbookInOpenScene()
        {
            if (EditorApplication.isPlaying)
            {
                Debug.LogError("Runway Sort: leave Play mode before rebuilding the lookbook.");
                return;
            }
            var old = Object.FindFirstObjectByType<LookbookView>(FindObjectsInactive.Include);
            if (old == null)
            {
                Debug.LogError("Runway Sort: the open scene has no LookbookView to rebuild.");
                return;
            }
            _a = new ProjectBuilder.Assets
            {
                config = AssetDatabase.LoadAssetAtPath<GameConfig>(BuildPaths.GameConfig),
                palette = AssetDatabase.LoadAssetAtPath<DressPalette>(BuildPaths.DressPalette),
                art = AssetDatabase.LoadAssetAtPath<ArtLibrary>(BuildPaths.ArtLibrary),
            };
            _art = _a.art;
            _gold = _a.palette.gold;

            Transform canvas = old.transform.parent;
            int sibling = old.transform.GetSiblingIndex();
            bool active = old.gameObject.activeSelf;
            Undo.DestroyObjectImmediate(old.gameObject);
            LookbookView view = BuildLookbook(canvas);
            view.transform.SetSiblingIndex(sibling);
            view.gameObject.SetActive(active);
            Undo.RegisterCreatedObjectUndo(view.gameObject, "Rebuild lookbook");
            FitCapsules(view.gameObject);

            foreach (GameManager game in Object.FindObjectsByType<GameManager>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                Undo.RecordObject(game, "Rebuild lookbook");
                game.lookbook = view;
            }
            Scene scene = view.gameObject.scene;
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            _a = null;
            Debug.Log("Runway Sort: lookbook rebuilt in " + scene.path);
        }

        static Button PurpleButton(string name, Transform parent, string label, float y)
        {
            Image fill = ArtImage(name, parent, "button_purple", true);
            fill.rectTransform.Place(Ui.Top, new Vector2(0f, y), new Vector2(720f, 126f));
            Ui.Text("Label", fill.transform, label, 50f, Cream, FontStyles.Bold | FontStyles.Italic, TextAlignmentOptions.Center, 1f)
                .rectTransform.Stretch(40f, 6f, 40f, 0f);
            return Ui.Button(fill);
        }

        // ------------------------------------------------------------------ lookbook

        static LookbookView BuildLookbook(Transform canvas)
        {
            RectTransform root = Ui.Rect("Lookbook", canvas).Stretch();
            var view = root.gameObject.AddComponent<LookbookView>();
            view.group = Ui.Group(root);
            Dim(root);
            root.gameObject.AddComponent<BannerInset>();

            // UI 2.0 (ui 2.0/03_lookbook.png): cream card with a gold and violet rim, the LOOKBOOK ribbon on its hanger,
            // gold close button, "n photos" between gold rules, 3 x 3 pastel photo cards with name plates.
            Image card = ArtImage("Card", root, "panel_lookbook", true);
            card.raycastTarget = true;
            card.rectTransform.Place(Ui.Center, new Vector2(0f, 10f), new Vector2(1000f, 1180f));
            view.card = card.rectTransform;

            ArtImage("Ribbon", card.transform, "ribbon_lookbook")
                .rectTransform.Place(Ui.Top, new Vector2(-8f, -23f), Native("ribbon_lookbook"));
            ArtImage("Rules", card.transform, "lookbook_lines")
                .rectTransform.Place(Ui.Top, new Vector2(0f, -115f), Native("lookbook_lines"));
            view.totalLabel = Ui.Text("Total", card.transform, "0 photos", 40f, SettingsInk, FontStyles.Bold);
            view.totalLabel.rectTransform.Place(Ui.Top, new Vector2(0f, -115f), new Vector2(190f, 52f));
            view.totalLabel.enableAutoSizing = true;
            view.totalLabel.fontSizeMin = 24f;
            view.totalLabel.fontSizeMax = 40f;
            view.closeButton = ArtButton("Close", card.transform, "button_close_gold", Ui.TopRight, new Vector2(-71f, -43f), new Vector2(112f, 112f));

            view.cells = new PolaroidView[DressColors.Count];
            for (int i = 0; i < view.cells.Length; i++)
            {
                int column = i % 3, row = i / 3;
                PolaroidView cell = PhotoCard("Photo" + i, card.transform, 267f, 292f);
                ((RectTransform)cell.transform).Place(Ui.Top, new Vector2((column - 1) * 299f, -311f - row * 316f), new Vector2(267f, 292f));
                view.cells[i] = cell;
            }
            return view;
        }

        /// <summary>A lookbook card: a glossy tile tinted for the star, her portrait clipped to it, and a name plate.</summary>
        static PolaroidView PhotoCard(string name, Transform parent, float width, float height)
        {
            RectTransform root = Ui.Rect(name, parent);
            root.sizeDelta = new Vector2(width, height);
            var view = root.gameObject.AddComponent<PolaroidView>();

            float plateHeight = 57f;
            view.photoBackground = ArtImage("Tile", root, "card_tile", true);
            view.photoBackground.rectTransform.Stretch(0f, plateHeight * 0.5f, 0f, 0f);
            var mask = view.photoBackground.gameObject.AddComponent<Mask>();
            mask.showMaskGraphic = true;

            float photoHeight = height - plateHeight * 0.5f;
            view.portrait = Ui.Image("Portrait", view.photoBackground.transform, _a.palette.stars[0].idle, Color.white);
            float portraitHeight = photoHeight * 1.6f; // head to waist, as on the UI 2.0 cards
            view.portrait.rectTransform.Place(Ui.Top, new Vector2(0.5f, 1f), new Vector2(0f, -photoHeight * 0.02f),
                new Vector2(portraitHeight * 500f / 680f, portraitHeight));

            Image plate = ArtImage("NamePlate", root, "card_nameplate", true);
            plate.rectTransform.Place(Ui.Bottom, new Vector2(0.5f, 0f), Vector2.zero, new Vector2(width + 6f, plateHeight));
            view.caption = Ui.Text("Caption", plate.transform, "Ruby", 34f, SettingsInk, FontStyles.Bold, TextAlignmentOptions.Center);
            view.caption.rectTransform.Stretch(18f, 2f, 76f, 0f);
            view.caption.enableAutoSizing = true;
            view.caption.fontSizeMin = 20f;
            view.caption.fontSizeMax = 34f;
            view.corner = Ui.Text("Count", plate.transform, "x1", 34f, CountPink, FontStyles.Bold, TextAlignmentOptions.Right);
            view.corner.rectTransform.Stretch(24f, 2f, 26f, 0f);
            return view;
        }

        /// <summary>A Polaroid: shadow, white frame, a masked photo showing the star from the hips up, and a caption.</summary>
        static PolaroidView Polaroid(string name, Transform parent, float width, float height, bool withCorner)
        {
            RectTransform root = Ui.Rect(name, parent);
            root.sizeDelta = new Vector2(width, height);
            var view = root.gameObject.AddComponent<PolaroidView>();

            Ui.Image("Shadow", root, _art.softShadow, Color.black.Alpha(0.55f), true).rectTransform.Stretch(-14f, -20f, -14f, -8f);
            Ui.Image("Frame", root, _art.white, Cream).rectTransform.Stretch();

            float margin = width * 0.065f;
            float photoHeight = height - margin - height * 0.2f;
            view.photoBackground = Ui.Image("Photo", root, _art.white, Color.white);
            view.photoBackground.rectTransform.Stretch(margin, height * 0.2f, margin, margin);
            view.photoBackground.gameObject.AddComponent<RectMask2D>();

            view.portrait = Ui.Image("Portrait", view.photoBackground.transform, _a.palette.stars[0].idle, Color.white);
            float portraitHeight = photoHeight * 2.25f;
            view.portrait.rectTransform.Place(Ui.Top, new Vector2(0.5f, 1f), new Vector2(0f, portraitHeight * 0.06f),
                new Vector2(portraitHeight * 500f / 680f, portraitHeight));

            view.caption = Ui.Text("Caption", root, "Ruby", height * 0.1f, Ink, FontStyles.Bold | FontStyles.Italic);
            view.caption.rectTransform.Stretch(margin, 0f, margin, height * 0.8f);

            if (withCorner)
            {
                view.corner = Ui.Text("Count", root, "x1", height * 0.085f, Crimson, FontStyles.Bold, TextAlignmentOptions.Right);
                view.corner.rectTransform.Stretch(margin, 0f, margin * 1.4f, height * 0.8f);
                view.caption.alignment = TextAlignmentOptions.Left;
                view.caption.rectTransform.Stretch(margin * 1.4f, 0f, margin, height * 0.8f);
            }
            return view;
        }

        // ------------------------------------------------------------------ photo shoot

        static PhotoShootView BuildPhotoShoot(Transform canvas)
        {
            // Laid out from Graphics/UI/Photoshoot.png (948 x 1659): mockup pixels x 1.139 = canvas units.
            RectTransform root = Ui.Rect("PhotoShoot", canvas).Stretch();
            var view = root.gameObject.AddComponent<PhotoShootView>();
            view.group = Ui.Group(root);

            // The painted hall fills the screen at its own aspect (cropped, never stretched).
            Sprite hall = AssetDatabase.LoadAssetAtPath<Sprite>(UiSpriteImporter.BackgroundFolder + "/photoshoot_background.png");
            Image background = Ui.Image("Background", root, hall != null ? hall : _art.backdrop, Color.white);
            background.rectTransform.Place(Ui.Center, Vector2.zero, new Vector2(1080f, 1620f));
            if (hall != null)
            {
                var fitter = background.gameObject.AddComponent<AspectRatioFitter>();
                fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                fitter.aspectRatio = hall.rect.width / hall.rect.height;
            }
            else background.rectTransform.Stretch();
            background.raycastTarget = true; // the board underneath must not receive touches

            // Everything but the backdrop and the flash sits above the banner ad strip.
            RectTransform shootRoot = root;
            root = Ui.Rect("Content", shootRoot).Stretch();
            root.gameObject.AddComponent<BannerInset>();

            // ---- UI 2.0 (ui 2.0/04_victory.png): the lettered rating word (UiV3 adds it) under the violet "SHOW n" pill
            view.headlinePlate = Ui.Rect("Headline", root).Place(Ui.Top, new Vector2(0f, -190f), new Vector2(760f, 189f));

            Image masthead = ArtImage("Masthead", root, "shoot_masthead", true);
            masthead.rectTransform.Place(Ui.Top, new Vector2(0f, -79f), new Vector2(246f, 68f));
            view.masthead = masthead.rectTransform;
            view.issueLabel = Ui.Text("Issue", masthead.transform, "SHOW 7", 44f, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, 1f);
            view.issueLabel.rectTransform.Stretch(20f, 4f, 20f, 0f);
            view.issueLabel.enableAutoSizing = true;
            view.issueLabel.fontSizeMin = 24f;
            view.issueLabel.fontSizeMax = 44f;

            // ---- the cast
            view.starsRoot = Ui.Rect("Stars", root).Place(Ui.Bottom, new Vector2(0.5f, 0f), new Vector2(0f, 650f), new Vector2(1080f, 760f));
            view.stars = new Image[DressColors.Count];
            for (int i = 0; i < view.stars.Length; i++)
            {
                view.stars[i] = Ui.Image("Star" + i, view.starsRoot, _a.palette.stars[i].idle, Color.white);
                view.stars[i].rectTransform.Place(Ui.Bottom, new Vector2(0.5f, 12f / 680f), Vector2.zero, new Vector2(470f, 640f));
            }
            view.bulbs = new Image[8];
            for (int i = 0; i < view.bulbs.Length; i++)
            {
                view.bulbs[i] = Ui.Image("Bulb" + i, view.starsRoot, _art.sparkle, Color.white);
                view.bulbs[i].rectTransform.Place(Ui.Bottom, Vector2.zero, new Vector2(260f, 260f));
            }

            // ---- photos for the Lookbook
            view.polaroidRoot = Ui.Rect("Polaroids", root).Place(Ui.Bottom, new Vector2(0f, 552f), new Vector2(1080f, 200f));
            view.polaroids = new PolaroidView[DressColors.Count];
            for (int i = 0; i < view.polaroids.Length; i++)
            {
                view.polaroids[i] = ShootCard("Photo" + i, view.polaroidRoot, 162f, 194f);
                ((RectTransform)view.polaroids[i].transform).Place(Ui.Center, Vector2.zero, new Vector2(162f, 194f));
            }

            // "6 new Lookbook photos": plain violet text under the reward (the pill object only groups and fades it)
            Image pill = ArtImage("LookbookPill", root, "shoot_pill_purple", true);
            pill.rectTransform.Place(Ui.Bottom, new Vector2(0f, 292f), new Vector2(760f, 64f));
            pill.enabled = false;
            view.lookbookGroup = Ui.Group(pill);
            view.lookbookLabel = Ui.Text("Label", pill.transform, "6 new Lookbook photos", 50f, ShowInk, FontStyles.Bold);
            view.lookbookLabel.rectTransform.Stretch();
            view.lookbookLabel.enableAutoSizing = true;
            view.lookbookLabel.fontSizeMin = 28f;
            view.lookbookLabel.fontSizeMax = 50f;

            // ---- reward: the star coin and "+68"
            view.rewardRoot = Ui.Rect("Reward", root).Place(Ui.Bottom, new Vector2(0f, 410f), new Vector2(600f, 150f));
            ArtImage("Coin", view.rewardRoot, "icon_coin_star")
                .rectTransform.Place(Ui.Center, new Vector2(-134f, -4f), new Vector2(142f, 142f));
            view.rewardLabel = ShadowText("Amount", view.rewardRoot, "+68", 136f, RewardInk, Color.white, FontStyles.Bold, new Vector2(0f, -6f));
            view.rewardLabel.rectTransform.Place(Ui.Center, new Vector2(90f, 4f), new Vector2(330f, 150f));

            // ---- the way out (the arrow is part of the button art)
            Image next = ArtImage("Next", root, "button_green", true);
            next.rectTransform.Place(Ui.Bottom, new Vector2(0f, 149f), new Vector2(644f, 188f));
            TMP_Text nextLabel = ShadowText("Label", next.transform, "NEXT SHOW", 86f, Color.white, GreenDark,
                FontStyles.Bold, new Vector2(0f, -5f), 2f);
            nextLabel.rectTransform.Place(Ui.Center, new Vector2(-46f, 4f), new Vector2(480f, 130f)); // clear of the arrow
            nextLabel.enableAutoSizing = true;
            nextLabel.fontSizeMin = 44f;
            nextLabel.fontSizeMax = 86f;
            view.nextButton = Ui.Button(next);

            view.flash = Ui.Image("Flash", shootRoot, _art.white, Color.white.Alpha(0f));
            view.flash.rectTransform.Stretch();
            return view;
        }

        /// <summary>A label with a solid drop shadow (a darker copy behind it), as on the mockups' buttons.</summary>
        static TextMeshProUGUI ShadowText(string name, Transform parent, string text, float size, Color color, Color shadow,
            FontStyles style, Vector2 offset, float spacing = 0f)
        {
            TextMeshProUGUI label = Ui.Text(name, parent, text, size, color, style, TextAlignmentOptions.Center, spacing);
            label.gameObject.AddComponent<TextShadow>().Create(shadow, offset);
            return label;
        }

        /// <summary>The photo shoot's Polaroid: cream frame, pastel photo of the star, her name underneath.</summary>
        static PolaroidView ShootCard(string name, Transform parent, float width, float height)
        {
            RectTransform root = Ui.Rect(name, parent);
            root.sizeDelta = new Vector2(width, height);
            var view = root.gameObject.AddComponent<PolaroidView>();

            Ui.Image("Shadow", root, _art.softShadow, Color.black.Alpha(0.35f), true).rectTransform.Stretch(-12f, -18f, -12f, -6f);
            Ui.Image("Frame", root, _art.roundRect, new Color(1f, 0.98f, 0.95f, 1f), true, 2.2f).rectTransform.Stretch();

            float margin = width * 0.07f;
            float captionHeight = height * 0.22f;
            view.photoBackground = ArtImage("Photo", root, "card_tile", true);
            view.photoBackground.rectTransform.Stretch(margin, captionHeight, margin, margin);
            view.photoBackground.gameObject.AddComponent<Mask>().showMaskGraphic = true;

            float photoHeight = height - margin - captionHeight;
            view.portrait = Ui.Image("Portrait", view.photoBackground.transform, _a.palette.stars[0].idle, Color.white);
            float portraitHeight = photoHeight * 1.75f;
            view.portrait.rectTransform.Place(Ui.Top, new Vector2(0.5f, 1f), new Vector2(0f, portraitHeight * 0.05f),
                new Vector2(portraitHeight * 500f / 680f, portraitHeight));

            view.caption = Ui.Text("Caption", root, "Ruby", captionHeight * 0.62f, Navy, FontStyles.Bold);
            view.caption.enableAutoSizing = true;
            view.caption.fontSizeMin = captionHeight * 0.36f;
            view.caption.fontSizeMax = captionHeight * 0.62f;
            view.caption.rectTransform.Stretch(margin, 0f, margin, height - captionHeight);
            return view;
        }

        /// <summary>
        /// The black strip behind the bottom banner ad (see BannerSpace), added as the last (top-most) child of the
        /// persistent Splash canvas. One for the whole app; GamePlay has none of its own.
        /// </summary>
        internal static Image AddBannerStrip(Transform canvas)
        {
            // No sprite: a plain quad is solid to the edges (a stretched 4 px atlas sprite blurs into its padding).
            Image strip = Ui.Image("BannerBackground", canvas, null, Color.black);
            strip.raycastTarget = true; // taps in the strip never reach the game
            strip.rectTransform.Place(Ui.Bottom, new Vector2(0.5f, 0f), Vector2.zero, new Vector2(1080f, 150f));
            strip.gameObject.AddComponent<BannerBackground>();
            strip.transform.SetAsLastSibling();
            return strip;
        }

        /// <summary>
        /// Fits the open scene (GamePlay, Splash or any hand-kept scene) for the bottom banner ad: adds the black
        /// banner strip, turns on the banner reserve of every SafeArea, keeps popups above the strip and, where the
        /// scene has one, rebuilds the photo shoot screen with its content above it. Saves the scene.
        /// </summary>
        [MenuItem("Runway Sort/Build/Fit Open Scene For Banner Ad")]
        public static void FitOpenSceneForBanner()
        {
            if (EditorApplication.isPlaying)
            {
                Debug.LogError("Runway Sort: leave Play mode first.");
                return;
            }
            Scene scene = SceneManager.GetActiveScene();

            // The strip lives once, on the persistent Splash canvas; other scenes rely on it (or on the editor fallback).
            var splash = Object.FindFirstObjectByType<SplashFlow>(FindObjectsInactive.Include);
            if (splash != null && splash.GetComponentInChildren<BannerBackground>(true) == null)
                Undo.RegisterCreatedObjectUndo(AddBannerStrip(splash.transform).gameObject, "Banner strip");

            foreach (SafeArea safe in Object.FindObjectsByType<SafeArea>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                Undo.RecordObject(safe, "Banner space");
                safe.reserveBanner = true;
            }

            var game = Object.FindFirstObjectByType<GameManager>(FindObjectsInactive.Include);
            if (game != null)
                foreach (Component popup in new Component[] { game.lookbook, game.settings, game.popup })
                    if (popup != null && popup.GetComponent<BannerInset>() == null) Undo.AddComponent<BannerInset>(popup.gameObject);

            if (Object.FindFirstObjectByType<PhotoShootView>(FindObjectsInactive.Include) != null)
            {
                RebuildPhotoShootInOpenScene(); // saves the scene
            }
            else
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
            Debug.Log("Runway Sort: " + scene.path + " fitted for the bottom banner ad.");
        }

        /// <summary>
        /// Rebuilds only the photo shoot screen inside the scene that is open now (for scenes kept by hand, such as
        /// GamePlay.unity): the old PhotoShoot object is replaced in place and the GameManager is re-pointed at it.
        /// </summary>
        [MenuItem("Runway Sort/Build/Rebuild Photo Shoot Screen (open scene)")]
        public static void RebuildPhotoShootInOpenScene()
        {
            if (EditorApplication.isPlaying)
            {
                Debug.LogError("Runway Sort: leave Play mode before rebuilding the photo shoot screen.");
                return;
            }
            var old = Object.FindFirstObjectByType<PhotoShootView>(FindObjectsInactive.Include);
            if (old == null)
            {
                Debug.LogError("Runway Sort: the open scene has no PhotoShootView to rebuild.");
                return;
            }

            _a = new ProjectBuilder.Assets
            {
                config = AssetDatabase.LoadAssetAtPath<GameConfig>(BuildPaths.GameConfig),
                palette = AssetDatabase.LoadAssetAtPath<DressPalette>(BuildPaths.DressPalette),
                art = AssetDatabase.LoadAssetAtPath<ArtLibrary>(BuildPaths.ArtLibrary),
            };
            _art = _a.art;
            _gold = _a.palette.gold;

            Transform canvas = old.transform.parent;
            int sibling = old.transform.GetSiblingIndex();
            Undo.DestroyObjectImmediate(old.gameObject);
            PhotoShootView view = BuildPhotoShoot(canvas);
            view.transform.SetSiblingIndex(sibling);
            Undo.RegisterCreatedObjectUndo(view.gameObject, "Rebuild photo shoot screen");
            FitCapsules(view.gameObject);

            foreach (GameManager game in Object.FindObjectsByType<GameManager>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                Undo.RecordObject(game, "Rebuild photo shoot screen");
                game.photoShoot = view;
            }
            Scene scene = view.gameObject.scene;
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            _a = null;
            Debug.Log("Runway Sort: photo shoot screen rebuilt in " + scene.path);
        }
    }
}
