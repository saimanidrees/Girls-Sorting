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
    /// UI 2.0, second pass (mockups 02_gameplay, 04_victory, 06_hint, 07_Failed, 08_level goal, popup): the crowned
    /// popup card, the new booster icons with their count badge and price tag, the lettered rating and praise words,
    /// the glove hint pointer and the rounded Fredoka font. Applied in place to the open scene, like the other
    /// "(open scene)" restyles, because GamePlay.unity is kept by hand.
    /// </summary>
    static class UiV3
    {
        const string FontPath = "Assets/GameData/RunwaySort/Art/Fonts/Fredoka-Bold SDF.asset";
        const string FontFile = "Assets/GameData/RunwaySort/Art/Fonts/Fredoka-Bold.ttf";

        static readonly Color Ink = new Color(0.36f, 0.12f, 0.62f, 1f);         // "Collect 8 Outfits", "GOAL"
        static readonly Color TitleCream = new Color(1f, 0.97f, 0.9f, 1f);      // letters on the violet ribbon
        static readonly Color TitleShade = new Color(0.27f, 0.04f, 0.5f, 1f);
        static readonly Color GreenShade = new Color(0.13f, 0.4f, 0.02f, 1f);
        static readonly Color VioletShade = new Color(0.25f, 0.08f, 0.55f, 1f);
        static readonly Color PriceInk = new Color(0.42f, 0.2f, 0.02f, 1f);     // "100" on the gold tag

        [MenuItem("Runway Sort/Build/Apply UI 2.0 Popups, Words and Font (open scene)")]
        public static void ApplyToOpenScene()
        {
            if (EditorApplication.isPlaying)
            {
                Debug.LogError("Runway Sort: leave Play mode first.");
                return;
            }
            Scene scene = SceneManager.GetActiveScene();
            string report = Apply();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("Runway Sort: UI 2.0 pass applied to " + scene.path + "\n" + report);
        }

        internal static string Apply()
        {
            var log = new List<string>();
            TMP_FontAsset font = EnsureFont();
            log.Add("font: " + SwapFonts(font) + " labels");

            var popup = Find<PopupView>();
            if (popup != null) { RebuildPopup(popup); log.Add("popup rebuilt"); }
            var hud = Find<HudView>();
            if (hud != null) { RestyleHud(hud); log.Add("hud restyled"); }
            var shoot = Find<PhotoShootView>();
            if (shoot != null) { AddHeadlineArt(shoot); log.Add("victory words"); }
            var game = Find<GameManager>();
            if (game != null) { AssignArt(game); log.Add("game art: " + game.words.Length + " words"); }
            int removed = RemoveUnused(hud, shoot);
            if (removed > 0) log.Add("removed " + removed + " unused UI objects");
            var board = Find<BoardView>();
            if (board != null && board.pointer != null)
            {
                Undo.RecordObject(board.pointer, "UI 2.0");
                board.pointer.sprite = SceneBuilder.Art("hint_hand");
                log.Add("hint glove");
            }
            return string.Join(", ", log);
        }

        /// <summary>
        /// Deletes UI the game no longer shows, left in older scenes: the victory banner's text (the rating is now a
        /// lettered word), the hidden reward-details strip and the clear veil; the praise text (also a lettered word);
        /// the boosters' hidden name plates and badge coins (the price has its own gold tag).
        /// </summary>
        internal static int RemoveUnused(HudView hud, PhotoShootView shoot)
        {
            var doomed = new List<Object>();
            if (shoot != null)
            {
                Transform plate = shoot.headlinePlate;
                Add(doomed, plate, "Label");
                Add(doomed, plate, "LabelShadow");
                Add(doomed, plate != null ? plate.parent : null, "Details");
                Add(doomed, shoot.transform, "BackgroundDim");
                // the pink banner under the old text; the Headline stays as the word's holder
                Image banner = plate != null ? plate.GetComponent<Image>() : null;
                if (banner != null)
                {
                    doomed.Add(banner);
                    doomed.Add(plate.GetComponent<CanvasRenderer>()); // after its Graphic, which requires it
                }
            }
            if (hud != null)
            {
                Add(doomed, hud.toastGroup.transform.parent, "Praise");
                foreach (BoosterButton booster in new[] { hud.undoButton, hud.hintButton, hud.rampButton })
                {
                    if (booster == null) continue;
                    Add(doomed, booster.transform, "NamePlate");
                    Add(doomed, booster.badge.transform, "Coin");
                }
            }
            foreach (Object o in doomed)
                if (o != null) Undo.DestroyObjectImmediate(o);
            return doomed.Count;
        }

        static void Add(List<Object> list, Transform parent, string child)
        {
            Transform t = parent != null ? parent.Find(child) : null;
            if (t != null) list.Add(t.gameObject);
        }

        static T Find<T>() where T : Object
        {
            return Object.FindFirstObjectByType<T>(FindObjectsInactive.Include);
        }

        // ------------------------------------------------------------------ font

        /// <summary>Fredoka Bold (SIL OFL) as a dynamic TMP font, made once and set as the TMP default.</summary>
        internal static TMP_FontAsset EnsureFont()
        {
            var asset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            if (asset == null)
            {
                var source = AssetDatabase.LoadAssetAtPath<Font>(FontFile);
                asset = TMP_FontAsset.CreateFontAsset(source, 90, 9, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 2048, 2048,
                    AtlasPopulationMode.Dynamic, true);
                asset.name = Path.GetFileNameWithoutExtension(FontPath);
                AssetDatabase.CreateAsset(asset, FontPath);
                asset.material.name = asset.name + " Material";
                AssetDatabase.AddObjectToAsset(asset.material, asset);
                asset.atlasTextures[0].name = asset.name + " Atlas";
                AssetDatabase.AddObjectToAsset(asset.atlasTextures[0], asset);
                asset.TryAddCharacters(" !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~·×…’“”");
                EditorUtility.SetDirty(asset);
                AssetDatabase.SaveAssets();
            }
            var settings = TMP_Settings.instance;
            if (settings != null && TMP_Settings.defaultFontAsset != asset)
            {
                var so = new SerializedObject(settings);
                so.FindProperty("m_defaultFontAsset").objectReferenceValue = asset;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(settings);
            }
            return asset;
        }

        /// <summary>Every label that used the old serif (Caladea) now uses Fredoka; the mockups have no italics.</summary>
        internal static int SwapFonts(TMP_FontAsset font)
        {
            int n = 0;
            foreach (TMP_Text label in Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (label.font == font && (label.fontStyle & (FontStyles.Italic | FontStyles.Bold)) == 0) continue;
                if (label.font != null && !label.font.name.StartsWith("Caladea") && !label.font.name.StartsWith("LiberationSans") && !label.font.name.StartsWith("Fredoka")) continue;
                Undo.RecordObject(label, "UI 2.0 font");
                label.font = font;
                label.fontSharedMaterial = font.material;
                label.fontStyle &= ~(FontStyles.Italic | FontStyles.Bold); // Fredoka Bold is heavy enough; faux bold also spreads the letters
                EditorUtility.SetDirty(label);
                n++;
            }
            return n;
        }

        // ------------------------------------------------------------------ popup

        static TextMeshProUGUI Label(string name, Transform parent, string text, float size, Color color, TextAlignmentOptions align = TextAlignmentOptions.Center)
        {
            TextMeshProUGUI label = Ui.Text(name, parent, text, size, color, FontStyles.Normal, align); // the font itself is bold
            label.font = EnsureFont();
            label.fontSharedMaterial = label.font.material;
            return label;
        }

        static TextMeshProUGUI ShadowLabel(string name, Transform parent, string text, float size, Color color, Color shade, Vector2 offset)
        {
            TextMeshProUGUI label = Label(name, parent, text, size, color);
            var shadow = label.gameObject.AddComponent<TextShadow>();
            shadow.Create(shade, offset);
            shadow.shadow.font = label.font;
            shadow.shadow.fontSharedMaterial = label.font.material;
            shadow.shadow.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            return label;
        }

        /// <summary>Rebuilds the popup card in place (keeps the PopupView, its object and its references from the game).</summary>
        internal static void RebuildPopup(PopupView popup)
        {
            Undo.RegisterFullObjectHierarchyUndo(popup.gameObject, "UI 2.0 popup");
            Transform root = popup.transform;
            for (int i = root.childCount - 1; i >= 0; i--) Object.DestroyImmediate(root.GetChild(i).gameObject);

            Image dim = Ui.Image("Dim", root, null, new Color(0.07f, 0.02f, 0.14f, 0.72f));
            dim.rectTransform.Stretch();
            dim.raycastTarget = true;

            // the card: violet rim, pink inner line, cream (popup_frame, 9-sliced), grows with its contents
            Image card = SceneBuilder.ArtImage("Card", root, "popup_frame", true);
            card.raycastTarget = true;
            card.rectTransform.Place(Ui.Center, new Vector2(0f, -40f), new Vector2(922f, 900f));
            popup.card = card.rectTransform;
            var layout = card.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(70, 70, 150, 84);
            layout.spacing = 30f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            var fitter = card.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // ribbon + crown on the top edge, close button on the top-right corner (outside the layout)
            Image ribbon = SceneBuilder.ArtImage("Ribbon", card.transform, "popup_ribbon");
            ribbon.rectTransform.Place(Ui.Top, new Vector2(0f, -31f), SceneBuilder.Native("popup_ribbon"));
            Ui.Layout(ribbon, -1f, -1f).ignoreLayout = true;
            popup.title = ShadowLabel("Title", ribbon.transform, "SHOW 17", 86f, TitleCream, TitleShade, new Vector2(0f, -6f));
            popup.title.rectTransform.Stretch(80f, 24f, 80f, 14f);
            popup.title.enableAutoSizing = true;
            popup.title.fontSizeMin = 48f;
            popup.title.fontSizeMax = 86f;
            popup.title.characterSpacing = 1f;

            Image crown = SceneBuilder.ArtImage("Crown", card.transform, "popup_crown");
            crown.rectTransform.Place(Ui.Top, new Vector2(0f, 110f), SceneBuilder.Native("popup_crown"));
            Ui.Layout(crown, -1f, -1f).ignoreLayout = true;

            Image close = SceneBuilder.ArtImage("Close", card.transform, "button_close_pink");
            close.rectTransform.Place(Ui.TopRight, new Vector2(-28f, -33f), new Vector2(117f, 117f));
            Ui.Layout(close, -1f, -1f).ignoreLayout = true;
            popup.closeButton = Ui.Button(close);

            popup.subtitle = Label("Subtitle", card.transform, "GOAL", 74f, Ink);
            Ui.Layout(popup.subtitle, 780f, -1f);

            // big icon (hanger) with a small badge (sad face) on its top-right corner
            Image icon = Ui.Image("Icon", card.transform, SceneBuilder.Art("icon_hanger_big"), Color.white);
            icon.preserveAspect = true;
            Ui.Layout(icon, 360f, 260f);
            popup.icon = icon;
            Image badge = SceneBuilder.ArtImage("Badge", icon.transform, "icon_sad");
            badge.rectTransform.Place(Ui.TopRight, new Vector2(-22f, -78f), new Vector2(124f, 124f));
            popup.badge = badge;

            popup.body = Label("Body", card.transform, "Collect 8 Outfits", 62f, Ink);
            popup.body.textWrappingMode = TextWrappingModes.Normal;
            Ui.Layout(popup.body, 760f, -1f);

            // progress: pink-rimmed track, pink fill, the count on it and a hanger over the left end
            RectTransform progress = Ui.Rect("Progress", card.transform);
            Ui.Layout(progress, 640f, 92f);
            popup.progressRoot = progress.gameObject;
            Image track = SceneBuilder.ArtImage("Track", progress, "progress_track2", true);
            track.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(30f, 0f), new Vector2(560f, 82f));
            Image fill = SceneBuilder.ArtImage("Fill", track.transform, "progress_fill2", true);
            popup.progressFill = fill.gameObject.AddComponent<BarFill>();
            popup.progressFill.inset = 12f;
            popup.progressFill.value = 0.75f;
            popup.progressLabel = ShadowLabel("Count", track.transform, "0 / 8", 50f, Color.white, new Color(0.45f, 0.06f, 0.3f, 0.75f), new Vector2(0f, -3f));
            popup.progressLabel.rectTransform.Stretch();
            Image hanger = SceneBuilder.ArtImage("Hanger", progress, "icon_hanger_big");
            hanger.rectTransform.Place(new Vector2(0f, 0.5f), new Vector2(30f, 6f), new Vector2(150f, 118f));

            RectTransform gap = Ui.Rect("Gap", card.transform);
            Ui.Layout(gap, 10f, 4f);

            // buttons in a row: violet ones first, the green one last (on the right)
            RectTransform row = Ui.Rect("Buttons", card.transform);
            var rowLayout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            rowLayout.spacing = 34f;
            rowLayout.childAlignment = TextAnchor.MiddleCenter;
            rowLayout.childControlWidth = true;
            rowLayout.childControlHeight = true;
            rowLayout.childForceExpandWidth = false;
            rowLayout.childForceExpandHeight = false;
            popup.buttons = new Button[3];
            popup.buttonLabels = new TMP_Text[3];
            popup.buttonIcons = new Image[3];
            popup.primarySprite = SceneBuilder.Art("button_green2");
            popup.secondarySprite = SceneBuilder.Art("button_purple2");
            popup.videoIcon = SceneBuilder.Art("icon_video");
            for (int i = 0; i < 3; i++)
            {
                bool primary = i == 0;
                Image face = SceneBuilder.ArtImage("Button" + i, row, primary ? "button_green2" : "button_purple2", true);
                Ui.Layout(face, 352f, 140f);
                var inner = face.gameObject.AddComponent<HorizontalLayoutGroup>();
                inner.childAlignment = TextAnchor.MiddleCenter;
                inner.spacing = 12f;
                inner.padding = new RectOffset(30, 30, 0, 12);
                inner.childControlWidth = true;
                inner.childControlHeight = true;
                inner.childForceExpandWidth = false;
                inner.childForceExpandHeight = false;
                Image glyph = SceneBuilder.ArtImage("Icon", face.transform, "icon_retry");
                Ui.Layout(glyph, 72f, 72f);
                glyph.gameObject.SetActive(false);
                popup.buttonIcons[i] = glyph;
                popup.buttonLabels[i] = ShadowLabel("Label", face.transform, "OK", 62f, Color.white, primary ? GreenShade : VioletShade, new Vector2(0f, -4f));
                Ui.Layout(popup.buttonLabels[i], -1f, 90f);
                popup.buttons[i] = Ui.Button(face);
            }
            SceneBuilder.FitCapsules(popup.gameObject);
            if (popup.group == null) popup.group = popup.GetComponent<CanvasGroup>();
            EditorUtility.SetDirty(popup);
        }

        // ------------------------------------------------------------------ HUD

        internal static void RestyleHud(HudView hud)
        {
            Undo.RegisterFullObjectHierarchyUndo(hud.gameObject, "UI 2.0 hud");
            StyleBooster(hud.undoButton, "icon_undo2", new Vector2(0f, 8f));
            StyleBooster(hud.hintButton, "icon_hint2", new Vector2(0f, 10f));
            StyleBooster(hud.rampButton, "icon_ramp2", new Vector2(2f, 6f));

            // lettered praise words pop over the stage, on the effects canvas with the toast
            if (hud.praiseArt == null)
            {
                Transform parent = hud.toastGroup.transform.parent;
                Image word = Ui.Image("PraiseWord", parent, SceneBuilder.Art("text_gorgeous"), Color.white);
                word.preserveAspect = true;
                word.rectTransform.Place(Ui.Center, new Vector2(0f, 300f), new Vector2(720f, 260f));
                word.gameObject.SetActive(false);
                hud.praiseArt = word;
            }
            EditorUtility.SetDirty(hud);
        }

        static void StyleBooster(BoosterButton booster, string iconName, Vector2 offset)
        {
            if (booster == null) return;
            var face = (RectTransform)booster.button.transform;
            booster.icon.sprite = SceneBuilder.Art(iconName);
            booster.icon.preserveAspect = true;
            booster.icon.rectTransform.Place(Ui.Center, offset, SceneBuilder.Native(iconName) * 0.97f);

            // red count badge ("x3") on the top-right of the button
            var badge = booster.badge.GetComponent<Image>();
            badge.sprite = SceneBuilder.Art("badge_count");
            badge.type = Image.Type.Simple;
            badge.preserveAspect = true;
            ((RectTransform)booster.badge.transform).Place(Ui.Center, face.anchoredPosition + new Vector2(76f, 60f), new Vector2(66f, 66f));
            booster.badgeLabel.rectTransform.Stretch(0f, 2f, 0f, 0f);
            booster.badgeLabel.fontSize = 30f;
            booster.badgeLabel.enableAutoSizing = true;
            booster.badgeLabel.fontSizeMin = 18f;
            booster.badgeLabel.fontSizeMax = 30f;
            booster.badgeLabel.alignment = TextAlignmentOptions.Center;
            if (booster.adMark != null)
                ((RectTransform)booster.adMark.transform).Place(Ui.Center, new Vector2(0f, 1f), new Vector2(46f, 32f));

            // gold price tag under the button, shown when the booster is bought with coins
            if (booster.pricePill == null)
            {
                Image pill = SceneBuilder.ArtImage("PriceTag", booster.transform, "price_pill", true);
                pill.rectTransform.Place(Ui.Center, face.anchoredPosition + new Vector2(0f, -86f), new Vector2(140f, 38f));
                Image coin = SceneBuilder.ArtImage("Coin", pill.transform, "icon_coin_small");
                coin.rectTransform.Place(new Vector2(0f, 0.5f), new Vector2(35f, 0f), new Vector2(31f, 31f));
                booster.priceLabel = Label("Price", pill.transform, "100", 32f, PriceInk);
                booster.priceLabel.rectTransform.Stretch(54f, 0f, 12f, 2f);
                booster.pricePill = pill.gameObject;
                pill.gameObject.SetActive(false);
                SceneBuilder.FitCapsules(pill.gameObject);
            }
            EditorUtility.SetDirty(booster);
        }

        // ------------------------------------------------------------------ victory

        internal static void AddHeadlineArt(PhotoShootView view)
        {
            Undo.RegisterFullObjectHierarchyUndo(view.gameObject, "UI 2.0 victory");
            Image word = view.headlineArt;
            if (word == null)
            {
                word = Ui.Image("Word", view.headlinePlate, SceneBuilder.Art("text_flawless"), Color.white);
                word.preserveAspect = true;
                word.gameObject.SetActive(false);
                view.headlineArt = word;
            }
            // under the SHOW pill, about as wide as the mockup's banner
            word.rectTransform.Place(Ui.Center, new Vector2(0f, -48f), new Vector2(720f, 260f));
            EditorUtility.SetDirty(view);
        }

        internal static void AssignArt(GameManager game)
        {
            Undo.RecordObject(game, "UI 2.0 art");
            var words = new List<Sprite>();
            foreach (string guid in AssetDatabase.FindAssets("text_ t:Sprite", new[] { UiSpriteImporter.Folder }))
            {
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(AssetDatabase.GUIDToAssetPath(guid));
                if (sprite != null && sprite.name.StartsWith("text_")) words.Add(sprite);
            }
            game.words = words.ToArray();
            game.goalIcon = SceneBuilder.Art("icon_hanger_big");
            game.failBadge = SceneBuilder.Art("icon_sad");
            game.retryIcon = SceneBuilder.Art("icon_retry");
            game.noInternetIcon = SceneBuilder.Art("icon_no_internet");
            EditorUtility.SetDirty(game);
        }
    }
}
