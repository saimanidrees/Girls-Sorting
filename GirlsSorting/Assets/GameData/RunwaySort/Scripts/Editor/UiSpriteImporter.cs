using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace RunwaySort.EditorTools
{
    /// <summary>
    /// Import rules for the sliced UI art in Assets/GameData/RunwaySort/Art/UI (made from the mockups in
    /// Assets/GameData/Graphics/UI by Slicer~/slice.py): uncompressed single sprites (the UI atlas compresses them),
    /// no mipmaps, and the 9-slice borders listed in ui_borders.json.
    /// </summary>
    sealed class UiSpriteImporter : AssetPostprocessor
    {
        public const string Folder = "Assets/GameData/RunwaySort/Art/UI";
        public const string BordersFile = Folder + "/ui_borders.json";
        public const string BackgroundFolder = "Assets/GameData/RunwaySort/Art/Backgrounds";

        /// <summary>
        /// The pieces are cut at 2x the 941 px mockup; the game canvas is 1080 wide. 174 px per unit keeps every
        /// 9-slice border at its mockup size on the canvas (canvas reference is 100 px per unit).
        /// </summary>
        public const float PixelsPerUnit = 174f;

        void OnPreprocessTexture()
        {
            bool background = assetPath.StartsWith(BackgroundFolder + "/");
            if (!background && !assetPath.StartsWith(Folder + "/")) return;
            var importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.sRGBTexture = true;
            importer.spritePixelsPerUnit = PixelsPerUnit;

            // Full-screen art is not atlased, so it is compressed on its own; pieces stay lossless for the atlas.
            importer.textureCompression = background ? TextureImporterCompression.Compressed : TextureImporterCompression.Uncompressed;
            importer.maxTextureSize = 2048;
            // UI pieces are compressed by the atlas, so their own per-platform overrides are removed. Backgrounds are
            // not atlased: an override set on them by hand (e.g. ASTC for Android) is kept.
            if (!background) ProjectBuilder.ClearPlatformOverrides(importer);

            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            settings.spriteAlignment = (int)SpriteAlignment.Center;
            Vector2 pivot;
            if (Pivots.TryGetValue(Path.GetFileNameWithoutExtension(assetPath), out pivot))
            {
                settings.spriteAlignment = (int)SpriteAlignment.Custom;
                settings.spritePivot = pivot;
            }
            settings.spriteBorder = BorderFor(Path.GetFileNameWithoutExtension(assetPath));
            importer.SetTextureSettings(settings);
        }

        /// <summary>Sprites drawn from a point other than their centre: the hint glove hangs from its fingertip.</summary>
        static readonly Dictionary<string, Vector2> Pivots = new Dictionary<string, Vector2>
        {
            { "hint_hand", new Vector2(0.16f, 0.9f) },
        };

        static Vector4 BorderFor(string name)
        {
            Dictionary<string, Vector4> borders = LoadBorders();
            Vector4 border;
            return borders.TryGetValue(name, out border) ? border : Vector4.zero;
        }

        /// <summary>ui_borders.json: { "name": [left, bottom, right, top], ... } in sprite pixels.</summary>
        static Dictionary<string, Vector4> LoadBorders()
        {
            var result = new Dictionary<string, Vector4>();
            if (!File.Exists(BordersFile)) return result;
            string json = File.ReadAllText(BordersFile);
            int i = 0;
            while (true)
            {
                int q0 = json.IndexOf('"', i);
                if (q0 < 0) break;
                int q1 = json.IndexOf('"', q0 + 1);
                int b0 = json.IndexOf('[', q1);
                int b1 = json.IndexOf(']', b0);
                if (q1 < 0 || b0 < 0 || b1 < 0) break;
                string key = json.Substring(q0 + 1, q1 - q0 - 1);
                string[] parts = json.Substring(b0 + 1, b1 - b0 - 1).Split(',');
                if (parts.Length == 4)
                {
                    var v = new Vector4();
                    for (int k = 0; k < 4; k++) v[k] = float.Parse(parts[k].Trim(), System.Globalization.CultureInfo.InvariantCulture);
                    result[key] = v;
                }
                i = b1 + 1;
            }
            return result;
        }
    }
}
