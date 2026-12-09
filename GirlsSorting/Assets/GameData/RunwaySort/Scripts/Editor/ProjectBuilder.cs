using System;
using System.IO;
using System.Reflection;
using RunwaySort.Core;
using TMPro;
using UnityEditor;
using UnityEditor.U2D;
using UnityEngine;

namespace RunwaySort.EditorTools
{
    /// <summary>
    /// One-click project setup. "Build Everything" bakes the placeholder art, fixes the model sprite import
    /// settings, packs the atlases, creates the materials, data assets, prefabs and effects, bakes the 50 levels and
    /// builds the Game scene. Each step is also its own menu item, and all of them are safe to re-run: tuned
    /// GameConfig values are kept, everything else is regenerated.
    /// </summary>
    public static class ProjectBuilder
    {
        /// <summary>The assets the scene and prefabs are wired to.</summary>
        public sealed class Assets
        {
            public GameConfig config;
            public DressPalette palette;
            public ArtLibrary art;
            public LevelDatabase levels;
            public Material sparkleAdd;
            public Material softAdd;
            public Material softAlpha;
            public Material confetti;
            public ModelView modelPrefab;
            public RampView rampPrefab;
            public ParticleSystem[] vfx;
        }

        static readonly string[] StarFiles = { "ruby", "amber", "goldie", "jade", "sky", "sapphire", "violet", "lilac", "rosa" };

        // Dress colors: distinct in lightness as well as hue, so they stay apart for color-blind players.
        static readonly Color[] DressTints =
        {
            Hex(0xE0262D), // Red
            Hex(0xF5861F), // Orange
            Hex(0xFFD43A), // Yellow
            Hex(0x1FA35A), // Green
            Hex(0x56D4F7), // Light Blue
            Hex(0x2A46D2), // Blue
            Hex(0x8F2FC2), // Purple
            Hex(0xCBA9F7), // Lavender
            Hex(0xF24C9E)  // Pink
        };

        [MenuItem("Runway Sort/Build/Build Everything", priority = 0)]
        public static void BuildEverything()
        {
            // Atlases go first: while one exists, every sprite re-import below would re-pack it.
            AssetDatabase.DeleteAsset(BuildPaths.Atlases + "/Models.spriteatlasv2");
            AssetDatabase.DeleteAsset(BuildPaths.Atlases + "/Stage.spriteatlasv2");
            AssetDatabase.DeleteAsset(BuildPaths.Atlases + "/UI.spriteatlasv2");
            ArtBaker.Bake();
            ConfigureModelSprites();
            BuildAtlases();
            Assets assets = BuildDataAssets();
            assets.levels = LevelBaker.Bake(true);
            BuildPrefabs(assets);
            SceneBuilder.Build(assets);
            SplashSceneBuilder.Build();
            ConfigurePlayerSettings();
            AssetDatabase.SaveAssets();
            Debug.Log("Runway Sort: build complete. Open " + BuildPaths.Scene + " and press Play.");
        }

        [MenuItem("Runway Sort/Build/Rebuild Prefabs and Scene")]
        public static void RebuildPrefabsAndScene()
        {
            Assets assets = BuildDataAssets();
            assets.levels = AssetDatabase.LoadAssetAtPath<LevelDatabase>(BuildPaths.LevelDatabase) ?? LevelBaker.Bake(true);
            BuildPrefabs(assets);
            SceneBuilder.Build(assets);
            SplashSceneBuilder.Build();
            AssetDatabase.SaveAssets();
        }

        [MenuItem("Runway Sort/Clear Saved Progress")]
        public static void ClearProgress()
        {
            SaveService.Wipe();
            Debug.Log("Runway Sort: saved progress cleared.");
        }

        // ------------------------------------------------------------------ sprites and atlases

        /// <summary>Applies the settings from the art README: feet pivot, 100 px per unit, tight mesh.</summary>
        public static void ConfigureModelSprites()
        {
            var pivot = new Vector2(0.5f, 12f / 680f);
            AssetDatabase.StartAssetEditing(); // import the whole batch once, not file by file
            try
            {
                ConfigureModelSprites(pivot);
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            }
        }

        static void ConfigureModelSprites(Vector2 pivot)
        {
            foreach (string folder in new[] { BuildPaths.ModelSprites, BuildPaths.EndingSprites })
            {
                foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { folder }))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                    if (importer == null) continue;

                    var settings = new TextureImporterSettings();
                    importer.ReadTextureSettings(settings);
                    bool ok = importer.textureType == TextureImporterType.Sprite
                              && importer.spriteImportMode == SpriteImportMode.Single
                              && settings.spriteAlignment == (int)SpriteAlignment.Custom
                              && (settings.spritePivot - pivot).sqrMagnitude < 1e-8f
                              && settings.spriteMeshType == SpriteMeshType.Tight
                              && !importer.mipmapEnabled
                              && importer.textureCompression == TextureImporterCompression.Uncompressed
                              && !HasPlatformOverride(importer)
                              && Mathf.Approximately(importer.spritePixelsPerUnit, 100f);
                    if (ok) continue;

                    importer.textureType = TextureImporterType.Sprite;
                    importer.spriteImportMode = SpriteImportMode.Single;
                    importer.spritePixelsPerUnit = 100f;
                    importer.mipmapEnabled = false;
                    importer.alphaIsTransparency = true;
                    importer.wrapMode = TextureWrapMode.Clamp;
                    importer.filterMode = FilterMode.Bilinear;
                    importer.maxTextureSize = 1024;
                    // The atlas does the compressing; compressing the sources first would compress twice.
                    importer.textureCompression = TextureImporterCompression.Uncompressed;
                    ClearPlatformOverrides(importer);
                    settings.spriteAlignment = (int)SpriteAlignment.Custom;
                    settings.spritePivot = pivot;
                    settings.spriteMeshType = SpriteMeshType.Tight; // less overdraw than a full quad
                    settings.spriteGenerateFallbackPhysicsShape = false;
                    importer.SetTextureSettings(settings);
                    importer.SaveAndReimport();
                }
            }
        }

        static readonly string[] OverridePlatforms = { "Android", "iPhone", "Standalone", "WebGL" };

        /// <summary>
        /// Removes per-platform texture overrides (the project's import preset adds one for Android), so a source
        /// sprite stays uncompressed everywhere and only its atlas is compressed.
        /// </summary>
        public static void ClearPlatformOverrides(TextureImporter importer)
        {
            foreach (string platform in OverridePlatforms)
            {
                TextureImporterPlatformSettings ps = importer.GetPlatformTextureSettings(platform);
                if (!ps.overridden) continue;
                ps.overridden = false;
                importer.SetPlatformTextureSettings(ps);
            }
        }

        static bool HasPlatformOverride(TextureImporter importer)
        {
            foreach (string platform in OverridePlatforms)
                if (importer.GetPlatformTextureSettings(platform).overridden) return true;
            return false;
        }

        /// <summary>One atlas for the cast and one for the stage and UI, so each draws in a single batch.</summary>
        public static void BuildAtlases()
        {
            Directory.CreateDirectory(BuildPaths.Atlases);
            BuildAtlas(BuildPaths.Atlases + "/Models.spriteatlasv2", 4096, BuildPaths.ModelSprites);
            BuildAtlas(BuildPaths.Atlases + "/Stage.spriteatlasv2", 2048, BuildPaths.GeneratedArt);
            BuildAtlas(BuildPaths.Atlases + "/UI.spriteatlasv2", 2048, UiSpriteImporter.Folder);
        }

        static void BuildAtlas(string path, int maxSize, params string[] folders)
        {
            if (File.Exists(path)) AssetDatabase.DeleteAsset(path);
            var atlas = new SpriteAtlasAsset();
            var packables = new UnityEngine.Object[folders.Length];
            for (int i = 0; i < folders.Length; i++) packables[i] = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(folders[i]);
            atlas.Add(packables);
            SpriteAtlasAsset.Save(atlas, path);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);

            var importer = AssetImporter.GetAtPath(path) as SpriteAtlasImporter;
            if (importer == null) return;
            SpriteAtlasPackingSettings packing = importer.packingSettings;
            packing.padding = 4;
            packing.enableRotation = false;
            packing.enableTightPacking = false;
            packing.enableAlphaDilation = true;
            importer.packingSettings = packing;

            SpriteAtlasTextureSettings texture = importer.textureSettings;
            texture.generateMipMaps = false;
            texture.readable = false;
            texture.filterMode = FilterMode.Bilinear;
            texture.sRGB = true;
            importer.textureSettings = texture;

            TextureImporterPlatformSettings platform = importer.GetPlatformSettings("DefaultTexturePlatform");
            platform.maxTextureSize = maxSize;
            platform.textureCompression = TextureImporterCompression.Compressed;
            importer.SetPlatformSettings(platform);
            // ASTC 6x6 on phones: about a third of the memory of ETC2 RGBA at near-identical quality.
            foreach (string target in new[] { "Android", "iPhone" })
            {
                TextureImporterPlatformSettings mobile = importer.GetPlatformSettings(target);
                mobile.overridden = true;
                mobile.maxTextureSize = maxSize;
                mobile.format = TextureImporterFormat.ASTC_6x6;
                importer.SetPlatformSettings(mobile);
            }
            importer.includeInBuild = true;
            importer.SaveAndReimport();
        }

        // ------------------------------------------------------------------ data assets

        public static Assets BuildDataAssets()
        {
            Directory.CreateDirectory(BuildPaths.Data);
            Directory.CreateDirectory(BuildPaths.Materials);
            var assets = new Assets();

            assets.config = LoadOrCreate<GameConfig>(BuildPaths.GameConfig);
            assets.palette = LoadOrCreate<DressPalette>(BuildPaths.DressPalette);
            assets.art = LoadOrCreate<ArtLibrary>(BuildPaths.ArtLibrary);
            assets.levels = AssetDatabase.LoadAssetAtPath<LevelDatabase>(BuildPaths.LevelDatabase);

            // Art library: every Sprite field is filled from the PNG of the same name.
            foreach (FieldInfo field in typeof(ArtLibrary).GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (field.FieldType != typeof(Sprite)) continue;
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(BuildPaths.GeneratedArt + "/" + field.Name + ".png");
                if (sprite == null) Debug.LogWarning("Runway Sort: no sprite for ArtLibrary." + field.Name);
                field.SetValue(assets.art, sprite);
            }
            assets.art.spriteMaterial = AssetDatabase.LoadAssetAtPath<Material>(BuildPaths.UrpSpriteUnlit);
            assets.art.additiveSpriteMaterial = MaterialAsset("SpriteAdditive", "Runway Sort/Sprite Additive", null, false);
            EditorUtility.SetDirty(assets.art);

            assets.sparkleAdd = MaterialAsset("ParticleSparkle", "Runway Sort/Particle", "sparkle", true);
            assets.softAdd = MaterialAsset("ParticleGlow", "Runway Sort/Particle", "softCircle", true);
            assets.softAlpha = MaterialAsset("ParticleSmoke", "Runway Sort/Particle", "softCircle", false);
            assets.confetti = MaterialAsset("ParticleConfetti", "Runway Sort/Particle", "white", false);

            // Palette: the nine stars and their sprites.
            DressPalette palette = assets.palette;
            if (palette.stars == null || palette.stars.Length != DressColors.Count) palette.stars = new StarLook[DressColors.Count];
            for (int i = 0; i < DressColors.Count; i++)
            {
                var color = (DressColor)(i + 1);
                StarLook look = palette.stars[i] ?? new StarLook();
                look.color = color;
                look.starName = DressColors.StarName(color);
                look.dress = DressTints[i];
                look.carpet = CarpetShade(DressTints[i]);
                look.idle = ModelSprite(StarFiles[i] + "_idle");
                look.drag = ModelSprite(StarFiles[i] + "_drag");
                look.walkout = ModelSprite(StarFiles[i] + "_walkout");
                look.celebrate = ModelSprite(StarFiles[i] + "_celebrate");
                // The old cast's caped photo-shoot outfits do not match the UI 2.0 cast: the victory screen uses her own sprites.
                look.endingIdle = null;
                look.endingDrag = null;
                look.endingCelebrate = null;
                palette.stars[i] = look;
            }
            palette.covered = ModelSprite("covered_idle");
            EditorUtility.SetDirty(palette);

            AssetDatabase.SaveAssets();
            return assets;
        }

        static Color CarpetShade(Color dress)
        {
            // UI 2.0: a pastel of the dress color fills the white column, light enough for the models to stand out.
            return Color.Lerp(dress, Color.white, 0.62f);
        }

        static Sprite ModelSprite(string name)
        {
            return AssetDatabase.LoadAssetAtPath<Sprite>(BuildPaths.ModelSprites + "/" + name + ".png");
        }

        static Sprite EndingSprite(string name)
        {
            return AssetDatabase.LoadAssetAtPath<Sprite>(BuildPaths.EndingSprites + "/" + name + ".png");
        }

        static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) return asset;
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        static Material MaterialAsset(string name, string shaderName, string texture, bool additive)
        {
            string path = BuildPaths.Materials + "/" + name + ".mat";
            Shader shader = Shader.Find(shaderName);
            if (shader == null) throw new InvalidOperationException("Runway Sort: shader '" + shaderName + "' not found.");
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            material.shader = shader;
            if (texture != null)
            {
                material.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(BuildPaths.GeneratedArt + "/" + texture + ".png");
                material.SetFloat("_DstBlend", additive
                    ? (float)UnityEngine.Rendering.BlendMode.One
                    : (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            }
            EditorUtility.SetDirty(material);
            return material;
        }

        // ------------------------------------------------------------------ prefabs

        public static void BuildPrefabs(Assets a)
        {
            Directory.CreateDirectory(BuildPaths.Prefabs);
            Directory.CreateDirectory(BuildPaths.VfxPrefabs);
            a.modelPrefab = BuildModelPrefab(a);
            a.rampPrefab = BuildRampPrefab(a);
            a.vfx = BuildVfxPrefabs(a);
        }

        static ModelView BuildModelPrefab(Assets a)
        {
            var root = new GameObject("Model");
            var view = root.AddComponent<ModelView>();

            view.shadow = NewSprite("Shadow", root.transform, a.art.softCircle, new Color(0f, 0f, 0f, 0.38f), SortOrder.Shadow, a.art.spriteMaterial);
            view.shadow.transform.localPosition = new Vector3(0f, 0.04f, 0f);
            view.shadow.transform.localScale = new Vector3(2.1f, 0.42f, 1f);

            var visual = new GameObject("Visual");
            visual.transform.SetParent(root.transform, false);
            view.visual = visual.transform;
            view.body = NewSprite("Body", visual.transform, a.palette.stars[0].idle, Color.white, SortOrder.Models, a.art.spriteMaterial);

            return SavePrefab<ModelView>(root, BuildPaths.Prefabs + "/Model.prefab");
        }

        static RampView BuildRampPrefab(Assets a)
        {
            ArtLibrary art = a.art;
            var root = new GameObject("Ramp");
            var view = root.AddComponent<RampView>();

            view.highlight = NewSprite("Highlight", root.transform, art.glowRect, new Color(1f, 0.85f, 0.45f, 0f), SortOrder.Highlight, art.additiveSpriteMaterial);
            Slice(view.highlight, new Vector2(2f, 6f));

            var carpetRoot = new GameObject("Carpet");
            carpetRoot.transform.SetParent(root.transform, false);
            view.carpetRoot = carpetRoot.transform;
            view.carpet = NewSprite("Fill", carpetRoot.transform, art.carpet, a.palette.neutralCarpet, SortOrder.Carpet, art.spriteMaterial);
            Slice(view.carpet, new Vector2(1.3f, 6f));
            view.carpetTrim = NewSprite("Trim", carpetRoot.transform, art.carpetTrim, a.palette.whiteTrim, SortOrder.Carpet + 1, art.spriteMaterial);
            Slice(view.carpetTrim, new Vector2(1.3f, 6f));
            view.slotMarkers = new SpriteRenderer[BoardState.MaxCapacity];
            for (int i = 0; i < view.slotMarkers.Length; i++)
                view.slotMarkers[i] = NewSprite("Slot" + i, carpetRoot.transform, art.softCircle, new Color(1f, 1f, 1f, 0.2f), SortOrder.Carpet + 2, art.spriteMaterial);
            view.curtain = NewSprite("Curtain", carpetRoot.transform, art.carpet, new Color(0.13f, 0.08f, 0.21f, 0.97f), SortOrder.Carpet + 3, art.spriteMaterial);
            Slice(view.curtain, new Vector2(1.3f, 6f));
            view.curtain.enabled = false;
            // Above the curtain and trim, below the models: the carpet's rolled-up end, shown only while it rolls.
            view.roll = NewSprite("Roll", carpetRoot.transform, art.carpetRoll, a.palette.neutralCarpet, SortOrder.Carpet + 4, art.spriteMaterial);
            view.roll.enabled = false;

            var doorRoot = new GameObject("Door");
            doorRoot.transform.SetParent(root.transform, false);
            view.doorRoot = doorRoot.transform;
            view.doorGlow = NewSprite("Glow", doorRoot.transform, art.softCircle, new Color(1f, 0.85f, 0.45f, 0.2f), SortOrder.Door - 1, art.additiveSpriteMaterial);
            view.doorGlow.transform.localPosition = new Vector3(0f, 1.25f, 0f);
            view.doorGlow.transform.localScale = new Vector3(3.6f, 3.4f, 1f);
            view.doorLight = NewSprite("Light", doorRoot.transform, art.doorLight, new Color(1f, 1f, 1f, 0f), SortOrder.Door, art.spriteMaterial);
            view.doorPanel = NewSprite("Panel", doorRoot.transform, art.doorPanel, a.palette.whiteDoor, SortOrder.Door + 1, art.spriteMaterial);
            view.doorFrame = NewSprite("Frame", doorRoot.transform, art.doorFrame, Color.white, SortOrder.Door + 2, art.spriteMaterial);

            var models = new GameObject("Models");
            models.transform.SetParent(root.transform, false);
            view.modelRoot = models.transform;

            var lockRoot = new GameObject("Lock");
            lockRoot.transform.SetParent(root.transform, false);
            view.lockRoot = lockRoot.transform;
            view.postLeft = NewSprite("PostLeft", lockRoot.transform, art.ropePost, Color.white, SortOrder.Lock, art.spriteMaterial);
            view.postRight = NewSprite("PostRight", lockRoot.transform, art.ropePost, Color.white, SortOrder.Lock, art.spriteMaterial);
            view.rope = NewSprite("Rope", lockRoot.transform, art.ropeSwag, Color.white, SortOrder.Lock + 1, art.spriteMaterial);
            view.badge = NewSprite("Badge", lockRoot.transform, art.badge, Color.white, SortOrder.Lock + 2, art.spriteMaterial);
            view.badgeIcon = NewSprite("Icon", view.badge.transform, art.iconHanger, Color.white, SortOrder.Lock + 3, art.spriteMaterial);
            view.badgeIcon.transform.localScale = new Vector3(0.62f, 0.62f, 1f);

            var textObject = new GameObject("Count");
            textObject.transform.SetParent(view.badge.transform, false);
            var text = textObject.AddComponent<TextMeshPro>();
            text.font = TMP_Settings.defaultFontAsset;
            text.text = "2";
            text.fontSize = 9f;
            text.fontStyle = FontStyles.Bold;
            text.alignment = TextAlignmentOptions.Center;
            text.color = a.palette.gold;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.rectTransform.sizeDelta = new Vector2(1.2f, 1.2f);
            text.sortingOrder = SortOrder.Lock + 3;
            view.badgeText = text;
            lockRoot.SetActive(false);

            return SavePrefab<RampView>(root, BuildPaths.Prefabs + "/Ramp.prefab");
        }

        static void Slice(SpriteRenderer renderer, Vector2 size)
        {
            renderer.drawMode = SpriteDrawMode.Sliced;
            renderer.size = size;
        }

        public static SpriteRenderer NewSprite(string name, Transform parent, Sprite sprite, Color color, int order, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.color = color;
            renderer.sortingOrder = order;
            if (material != null) renderer.sharedMaterial = material;
            return renderer;
        }

        static T SavePrefab<T>(GameObject root, string path) where T : Component
        {
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            UnityEngine.Object.DestroyImmediate(root);
            return prefab.GetComponent<T>();
        }

        // ------------------------------------------------------------------ effects

        static ParticleSystem[] BuildVfxPrefabs(Assets a)
        {
            var result = new ParticleSystem[Enum.GetValues(typeof(Vfx)).Length];

            result[(int)Vfx.Sparkle] = Effect("Sparkle", a.sparkleAdd, SortOrder.WorldVfx, ps =>
            {
                Basics(ps, 0.7f, 0.3f, 0.7f, 1.6f, 4.6f, 0.16f, 0.5f, 0.4f, 24);
                Burst(ps, 14);
                Circle(ps, 0.25f);
                FadeOut(ps, 1f);
                Shrink(ps, 1f, 0.15f);
                Spin(ps, 120f);
                Drag(ps, 0.1f);
            });

            result[(int)Vfx.Confetti] = Effect("Confetti", a.confetti, SortOrder.WorldVfx + 1, ps =>
            {
                Basics(ps, 1.9f, 1.1f, 1.9f, 4f, 9f, 0.1f, 0.2f, 1.7f, 64);
                ParticleSystem.MainModule main = ps.main;
                main.startSize3D = true;
                main.startSizeX = new ParticleSystem.MinMaxCurve(0.08f, 0.15f);
                main.startSizeY = new ParticleSystem.MinMaxCurve(0.16f, 0.3f);
                main.startSizeZ = 1f;
                Burst(ps, 48);
                ParticleSystem.ShapeModule shape = ps.shape;
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.angle = 34f;
                shape.radius = 0.3f;
                shape.rotation = new Vector3(-90f, 0f, 0f); // fire upwards
                FadeOut(ps, 0.8f);
                Spin(ps, 420f);
                Drag(ps, 0.06f);
            });

            result[(int)Vfx.Poof] = Effect("Poof", a.softAlpha, SortOrder.WorldVfx, ps =>
            {
                Basics(ps, 0.7f, 0.35f, 0.6f, 0.8f, 2.2f, 0.5f, 1.1f, 0f, 12);
                Burst(ps, 9);
                Circle(ps, 0.3f);
                FadeOut(ps, 0.85f);
                Shrink(ps, 0.6f, 1.5f);
                Drag(ps, 0.12f);
            });

            result[(int)Vfx.Dust] = Effect("Dust", a.softAlpha, SortOrder.Shadow + 1, ps =>
            {
                Basics(ps, 0.5f, 0.25f, 0.42f, 0.5f, 1.4f, 0.22f, 0.48f, -0.1f, 8);
                Burst(ps, 5);
                Circle(ps, 0.3f);
                ParticleSystem.ShapeModule shape = ps.shape;
                shape.scale = new Vector3(1f, 0.25f, 1f);
                FadeOut(ps, 0.7f);
                Shrink(ps, 0.7f, 1.4f);
            });

            result[(int)Vfx.DoorBurst] = Effect("DoorBurst", a.softAdd, SortOrder.WorldVfx, ps =>
            {
                Basics(ps, 0.8f, 0.4f, 0.75f, 0.8f, 2.6f, 0.6f, 1.3f, 0f, 14);
                Burst(ps, 10);
                ParticleSystem.ShapeModule shape = ps.shape;
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.angle = 40f;
                shape.radius = 0.25f;
                shape.rotation = new Vector3(90f, 0f, 0f); // spill down the carpet
                FadeOut(ps, 0.6f);
                Shrink(ps, 0.7f, 1.3f);
            });

            result[(int)Vfx.FlashBulb] = Effect("FlashBulb", a.sparkleAdd, SortOrder.WorldVfx + 2, ps =>
            {
                Basics(ps, 0.3f, 0.2f, 0.26f, 0f, 0f, 2.2f, 3.2f, 0f, 2);
                Burst(ps, 1);
                Circle(ps, 0.01f);
                FadeOut(ps, 1f);
                ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.2f), new Keyframe(0.25f, 1f), new Keyframe(1f, 0.1f)));
            });

            result[(int)Vfx.ConfettiRain] = Effect("ConfettiRain", a.confetti, SortOrder.HudCanvas + 500, ps =>
            {
                Basics(ps, 2.2f, 2.6f, 3.6f, 0f, 0f, 0.1f, 0.2f, 0.35f, 160);
                ParticleSystem.MainModule main = ps.main;
                main.startSize3D = true;
                main.startSizeX = new ParticleSystem.MinMaxCurve(0.09f, 0.17f);
                main.startSizeY = new ParticleSystem.MinMaxCurve(0.18f, 0.32f);
                main.startSizeZ = 1f;
                ParticleSystem.EmissionModule emission = ps.emission;
                emission.rateOverTime = 55f;
                ParticleSystem.ShapeModule shape = ps.shape;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = new Vector3(13f, 0.3f, 0.1f);
                ParticleSystem.VelocityOverLifetimeModule velocity = ps.velocityOverLifetime;
                velocity.enabled = true;
                velocity.space = ParticleSystemSimulationSpace.World;
                velocity.x = new ParticleSystem.MinMaxCurve(-0.9f, 0.9f);
                velocity.y = new ParticleSystem.MinMaxCurve(-3.4f, -1.6f);
                velocity.z = new ParticleSystem.MinMaxCurve(0f, 0f);
                FadeOut(ps, 0.85f);
                Spin(ps, 360f);
            });

            result[(int)Vfx.PlaceBurst] = AssetDatabase.LoadAssetAtPath<ParticleSystem>(BuildPaths.PlaceBurstFx);
            result[(int)Vfx.BarGlow] = AssetDatabase.LoadAssetAtPath<ParticleSystem>(BuildPaths.BarGlowFx);
            result[(int)Vfx.WinConfetti] = BuildWinConfettiRain();
            return result;
        }

        /// <summary>
        /// The level-win confetti: the old rain's fall (a band across the top of the stage, drifting down and fading),
        /// drawn with the hand-made confetti pieces (VFX/Prefabs/Paint the flag/Confetti: curved paper meshes with a
        /// shaded 4x4 texture sheet, random bright colors, tumbling in 3D). Null if that prefab is missing.
        /// </summary>
        internal static ParticleSystem BuildWinConfettiRain()
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(BuildPaths.WinConfettiFx);
            Transform pieces = source != null ? source.transform.Find("ToonConfetti (1)") : null;
            if (pieces == null) return null;

            // Copy the pieces' particle system alone (renderer, texture sheet, colors, spin), without its burst sparks.
            GameObject go = UnityEngine.Object.Instantiate(pieces.gameObject);
            go.name = "WinConfettiRain";
            for (int i = go.transform.childCount - 1; i >= 0; i--) UnityEngine.Object.DestroyImmediate(go.transform.GetChild(i).gameObject);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            var ps = go.GetComponent<ParticleSystem>();
            go.GetComponent<ParticleSystemRenderer>().sortingOrder = SortOrder.HudCanvas + 500;

            ParticleSystem.MainModule main = ps.main;
            main.duration = 2.2f;
            main.loop = false;
            main.playOnAwake = false;
            main.startDelay = 0f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(3.8f, 4.8f); // long enough to cross the whole stage
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.3f, 0.55f); // the source drew them at 0.04-0.08 on a 6x transform
            main.gravityModifier = 0f;
            main.maxParticles = 250;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Local;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.SetBursts(new ParticleSystem.Burst[0]);
            emission.rateOverTime = 70f;
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.position = Vector3.zero;
            shape.rotation = Vector3.zero;
            shape.scale = new Vector3(13f, 0.3f, 0.1f);
            ParticleSystem.VelocityOverLifetimeModule velocity = ps.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(-0.9f, 0.9f);
            velocity.y = new ParticleSystem.MinMaxCurve(-6.5f, -3.8f); // top to bottom of the 19-unit stage in 3-5 s
            velocity.z = new ParticleSystem.MinMaxCurve(0f, 0f);
            ParticleSystem.LimitVelocityOverLifetimeModule limit = ps.limitVelocityOverLifetime;
            limit.enabled = false; // the cannon's air drag would stop the fall
            ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
            size.enabled = false;
            FadeOut(ps, 0.92f);
            return SavePrefab<ParticleSystem>(go, BuildPaths.VfxPrefabs + "/WinConfettiRain.prefab");
        }

        /// <summary>The sparkle trail that follows a dragged group (a scene object, not pooled).</summary>
        public static ParticleSystem BuildDragTrail(Assets a, Transform parent)
        {
            GameObject go = EffectObject("DragTrail", a.sparkleAdd, SortOrder.Dragged - 1, out ParticleSystem ps);
            go.transform.SetParent(parent, false);
            Basics(ps, 1f, 0.3f, 0.55f, 0.2f, 0.9f, 0.12f, 0.32f, 0.15f, 48);
            ParticleSystem.MainModule main = ps.main;
            main.loop = true;
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.9f, 0.6f), Color.white);
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.rateOverDistance = 7f;
            Circle(ps, 0.3f);
            FadeOut(ps, 1f);
            Shrink(ps, 1f, 0.1f);
            Spin(ps, 90f);
            return ps;
        }

        /// <summary>Slow, faint bokeh drifting across the backdrop.</summary>
        public static ParticleSystem BuildBokeh(Assets a, Transform parent)
        {
            GameObject go = EffectObject("Bokeh", a.softAdd, SortOrder.Backdrop + 5, out ParticleSystem ps);
            go.transform.SetParent(parent, false);
            Basics(ps, 10f, 8f, 14f, 0.1f, 0.35f, 0.5f, 1.9f, 0f, 30);
            ParticleSystem.MainModule main = ps.main;
            main.loop = true;
            main.prewarm = true;
            main.playOnAwake = true;
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.75f, 1f, 0.09f), new Color(0.55f, 0.7f, 1f, 0.14f));
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 2.4f;
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(11f, 19f, 0.1f);
            shape.randomDirectionAmount = 1f;
            ParticleSystem.ColorOverLifetimeModule color = ps.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.3f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
            color.color = gradient;
            return ps;
        }

        static ParticleSystem Effect(string name, Material material, int order, Action<ParticleSystem> configure)
        {
            GameObject go = EffectObject(name, material, order, out ParticleSystem ps);
            configure(ps);
            return SavePrefab<ParticleSystem>(go, BuildPaths.VfxPrefabs + "/" + name + ".prefab");
        }

        static GameObject EffectObject(string name, Material material, int order, out ParticleSystem ps)
        {
            var go = new GameObject(name);
            ps = go.AddComponent<ParticleSystem>();
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.sortingOrder = order;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 0f;
            return go;
        }

        static void Basics(ParticleSystem ps, float duration, float lifeMin, float lifeMax, float speedMin, float speedMax,
            float sizeMin, float sizeMax, float gravity, int maxParticles)
        {
            ParticleSystem.MainModule main = ps.main;
            main.duration = duration;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = gravity;
            main.maxParticles = maxParticles;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Local;
        }

        static void Burst(ParticleSystem ps, int count)
        {
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
        }

        static void Circle(ParticleSystem ps, float radius)
        {
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = radius;
        }

        static void FadeOut(ParticleSystem ps, float holdUntil)
        {
            ParticleSystem.ColorOverLifetimeModule color = ps.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, Mathf.Clamp(holdUntil * 0.5f, 0.01f, 0.95f)), new GradientAlphaKey(0f, 1f) });
            color.color = gradient;
        }

        static void Shrink(ParticleSystem ps, float from, float to)
        {
            ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, from, 1f, to));
        }

        static void Spin(ParticleSystem ps, float degreesPerSecond)
        {
            ParticleSystem.RotationOverLifetimeModule rotation = ps.rotationOverLifetime;
            rotation.enabled = true;
            rotation.z = new ParticleSystem.MinMaxCurve(-degreesPerSecond * Mathf.Deg2Rad, degreesPerSecond * Mathf.Deg2Rad);
        }

        static void Drag(ParticleSystem ps, float dampen)
        {
            ParticleSystem.LimitVelocityOverLifetimeModule limit = ps.limitVelocityOverLifetime;
            limit.enabled = true;
            limit.limit = 0.5f;
            limit.dampen = dampen;
        }

        // ------------------------------------------------------------------ player settings

        /// <summary>Portrait only. Product name, bundle id, icons and signing are left to you.</summary>
        public static void ConfigurePlayerSettings()
        {
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            PlayerSettings.allowedAutorotateToPortrait = true;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = false;
            PlayerSettings.allowedAutorotateToLandscapeRight = false;
        }

        static Color Hex(int rgb)
        {
            return new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);
        }
    }
}
