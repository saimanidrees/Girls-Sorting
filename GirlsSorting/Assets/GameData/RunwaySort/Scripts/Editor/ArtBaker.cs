using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace RunwaySort.EditorTools
{
    /// <summary>
    /// Draws the placeholder stage, UI and effect art from signed-distance shapes and saves it as PNG sprites.
    /// The project ships model sprites only, so this gives the game a complete, consistent "Neon Night" look with
    /// nothing downloaded and nothing hand-made. Most shapes are white so they can be tinted at runtime.
    /// Each sprite is a named entry below; replace any PNG with final art and keep the name.
    /// </summary>
    public static class ArtBaker
    {
        delegate float Sdf(float x, float y);
        delegate Color Shade(float x, float y);

        sealed class Entry
        {
            public string name;
            public int width;
            public int height;
            public Vector2 pivot = new Vector2(0.5f, 0.5f);
            /// <summary>9-slice border: left, bottom, right, top.</summary>
            public Vector4 border;
            public Action<Art> draw;
        }

        static readonly Color White = Color.white;
        static readonly Color Ink = new Color(0.14f, 0.08f, 0.24f, 1f);

        [MenuItem("Runway Sort/Build/Bake Placeholder Art")]
        public static void BakeMenu()
        {
            Bake();
            Debug.Log("Runway Sort: placeholder art baked to " + BuildPaths.GeneratedArt);
        }

        public static void Bake()
        {
            Directory.CreateDirectory(BuildPaths.GeneratedArt);
            List<Entry> entries = Entries();
            try
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    Entry e = entries[i];
                    EditorUtility.DisplayProgressBar("Runway Sort", "Drawing " + e.name, i / (float)entries.Count);
                    // UI 2.0 board pieces sliced from the mockups replace the drawn ones of the same name.
                    string sliced = BuildPaths.SlicedBoardArt + "/" + e.name + ".png";
                    if (File.Exists(sliced))
                    {
                        File.Copy(sliced, BuildPaths.GeneratedArt + "/" + e.name + ".png", true);
                        continue;
                    }
                    var art = new Art(e.width, e.height);
                    e.draw(art);
                    File.WriteAllBytes(BuildPaths.GeneratedArt + "/" + e.name + ".png", art.Encode());
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            AssetDatabase.StartAssetEditing(); // import the whole batch once, not file by file
            try
            {
                for (int i = 0; i < entries.Count; i++) ApplyImportSettings(entries[i]);
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            }
            AssetDatabase.SaveAssets();
        }

        static void ApplyImportSettings(Entry e)
        {
            string path = BuildPaths.GeneratedArt + "/" + e.name + ".png";
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) return;

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = 100f;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.maxTextureSize = 1024;
            ProjectBuilder.ClearPlatformOverrides(importer);

            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteAlignment = (int)SpriteAlignment.Custom;
            settings.spritePivot = e.pivot;
            settings.spriteBorder = e.border;
            settings.spriteMeshType = SpriteMeshType.FullRect; // needed for sliced sprites and UI images
            settings.spriteGenerateFallbackPhysicsShape = false;
            importer.SetTextureSettings(settings);
            importer.SaveAndReimport();
        }

        // ------------------------------------------------------------------ the sprites

        static List<Entry> Entries()
        {
            var list = new List<Entry>();

            // ---- basic shapes
            Add(list, "white", 4, 4, a => a.Each((x, y) => White));
            Add(list, "softCircle", 128, 128, a => a.Each((x, y) =>
            {
                float t = Mathf.Clamp01(1f - Dist(x, y, 64f, 64f) / 64f);
                return new Color(1f, 1f, 1f, t * t * (3f - 2f * t));
            }));
            Add(list, "sparkle", 128, 128, a => a.Each((x, y) =>
            {
                float nx = Mathf.Abs(x - 64f) / 64f, ny = Mathf.Abs(y - 64f) / 64f;
                float star = Mathf.Clamp01(1f - (Mathf.Pow(nx, 0.55f) + Mathf.Pow(ny, 0.55f)));
                float core = Mathf.Clamp01(1f - Mathf.Sqrt(nx * nx + ny * ny) / 0.3f);
                return new Color(1f, 1f, 1f, Mathf.Clamp01(Mathf.Pow(star, 1.5f) * 1.6f + core * core * 0.9f));
            }));
            Add(list, "circle", 128, 128, a => a.Fill((x, y) => Circle(x, y, 64f, 64f, 61f), White));
            Add(list, "ring", 128, 128, a => a.Fill((x, y) => Mathf.Abs(Circle(x, y, 64f, 64f, 54f)) - 5f, White));
            Add(list, "roundRect", 96, 96, a => a.Fill((x, y) => Box(x, y, 48f, 48f, 46f, 46f, 30f), White), Border(36));
            Add(list, "roundRectOutline", 96, 96, a => a.Fill((x, y) => Mathf.Abs(Box(x, y, 48f, 48f, 43.5f, 43.5f, 27.5f)) - 3f, White), Border(36));
            Add(list, "softShadow", 96, 96, a => a.Each((x, y) =>
            {
                float d = Box(x, y, 48f, 48f, 28f, 28f, 14f);
                return new Color(1f, 1f, 1f, 1f - Smooth(-4f, 20f, d));
            }), Border(40));
            Add(list, "glowRect", 128, 128, a => a.Each((x, y) =>
            {
                // Brightest on the outline, fading outwards and, more gently, inwards.
                float d = Box(x, y, 64f, 64f, 34f, 34f, 14f);
                float alpha = d > 0f ? Mathf.Exp(-(d / 12f) * (d / 12f)) : 0.07f + 0.93f * Mathf.Exp(-(d / 9f) * (d / 9f));
                return new Color(1f, 1f, 1f, alpha);
            }), Border(52));

            // ---- stage
            Add(list, "backdrop", 32, 512, a => a.Each((x, y) =>
            {
                float v = y / 511f;
                var bottom = new Color(0.13f, 0.055f, 0.24f);
                var middle = new Color(0.25f, 0.1f, 0.42f);
                var top = new Color(0.075f, 0.04f, 0.18f);
                Color c = v < 0.42f ? Color.Lerp(bottom, middle, v / 0.42f) : Color.Lerp(middle, top, (v - 0.42f) / 0.58f);
                c.a = 1f;
                return c;
            }));
            Add(list, "vignette", 256, 256, a => a.Each((x, y) =>
            {
                float r = Dist((x - 128f) / 128f, (y - 128f) / 128f, 0f, 0f);
                return new Color(0f, 0f, 0f, Smooth(0.7f, 1.45f, r) * 0.7f);
            }));
            Add(list, "spotlight", 256, 512, a => a.Each((x, y) =>
            {
                float v = 1f - y / 512f; // 0 at the lamp, 1 at the floor
                float half = Mathf.Lerp(10f, 124f, v);
                float edge = Mathf.Clamp01(1f - Mathf.Abs(x - 128f) / half);
                float alpha = Mathf.Pow(edge, 1.4f) * Mathf.Pow(1f - v, 0.6f) * Smooth(0f, 0.03f, v);
                return new Color(1f, 1f, 1f, alpha);
            }), default(Vector4), new Vector2(0.5f, 1f));

            // The runway carpet, 9-sliced: its shading only varies across the width, so stretching it to any length
            // costs nothing and shows no seams. Velvet sheen down the middle, darker edges, a shadow under the door
            // and a hem at the far end. White so it takes the door's carpet tint.
            // UI 2.0 (sliced, see BuildPaths.SlicedBoardArt): a white column with a rounded foot; borders fit that art.
            Vector4 carpetBorder = new Vector4(30f, 30f, 30f, 2f);
            Add(list, "carpet", 128, 128, a => a.Fill((x, y) => Box(x, y, 64f, 70f, 64f, 58f, 0f), (x, y) =>
            {
                float c = Mathf.Abs(x - 64f) / 64f;
                float lum = 0.78f + 0.16f * (1f - c * c);
                lum *= Mathf.Lerp(1f, 0.6f, Smooth(0.84f, 1f, c));
                lum *= 1f - 0.28f * Smooth(116f, 128f, y);
                if (y < 17f) lum *= 0.72f;
                return new Color(lum, lum, lum, 1f);
            }), carpetBorder, new Vector2(0.5f, 1f));
            // Gold pinstripes down both sides, a band across the hem and a fringe of tassels below it.
            Add(list, "carpetTrim", 128, 128, a =>
            {
                a.Fill((x, y) => Box(x, y, 10.5f, 72f, 1.4f, 56f, 0f), White);
                a.Fill((x, y) => Box(x, y, 117.5f, 72f, 1.4f, 56f, 0f), White);
                a.Fill((x, y) => Box(x, y, 64f, 17.5f, 55f, 1.4f, 0f), White);
                for (int k = 0; k < 19; k++)
                {
                    float sx = 10f + k * 6f;
                    float length = k % 2 == 0 ? 10f : 8f;
                    a.Fill((x, y) => Segment(x, y, sx, 12f, sx, 12f - length, 0.95f), White);
                    a.Fill((x, y) => Circle(x, y, sx, 12.5f, 1.7f), White);
                }
            }, carpetBorder, new Vector2(0.5f, 1f));
            // The rolled-up end of the carpet: a tube seen side on, with spiral ends. Tinted like the carpet.
            Add(list, "carpetRoll", 160, 64, a => a.Fill(
                (x, y) => Mathf.Min(Box(x, y, 80f, 32f, 66f, 28f, 0f),
                    Mathf.Min(Ellipse(x, y, 14f, 32f, 9f, 28f), Ellipse(x, y, 146f, 32f, 9f, 28f))),
                (x, y) =>
                {
                    float lum;
                    if (x < 14f || x > 146f)
                    {
                        float dx = (x - (x < 14f ? 14f : 146f)) / 9f, dy = (y - 32f) / 28f;
                        float r = Mathf.Sqrt(dx * dx + dy * dy);
                        lum = 0.52f + 0.3f * (0.5f + 0.5f * Mathf.Cos(r * 21f));
                    }
                    else
                    {
                        float n = Mathf.Clamp((y - 32f) / 28f, -1f, 1f);
                        lum = 0.42f + 0.45f * Mathf.Sqrt(1f - n * n) + 0.24f * Mathf.Exp(-((n - 0.42f) / 0.14f) * ((n - 0.42f) / 0.14f));
                        if (Mathf.Abs(x - 24f) < 2f || Mathf.Abs(x - 136f) < 2f) lum = Mathf.Max(lum, 1f);
                    }
                    lum = Mathf.Clamp01(lum);
                    return new Color(lum, lum, lum, 1f);
                }));

            Add(list, "doorFrame", 256, 256, a =>
            {
                Sdf outer = (x, y) => Mathf.Min(Box(x, y, 128f, 74f, 104f, 74f, 0f), Circle(x, y, 128f, 148f, 104f));
                Sdf inner = (x, y) => Mathf.Min(Box(x, y, 128f, 70f, 86f, 80f, 0f), Circle(x, y, 128f, 148f, 86f));
                a.Fill((x, y) => Mathf.Min(Mathf.Max(outer(x, y), -inner(x, y)), Circle(x, y, 128f, 243f, 10f)), (x, y) =>
                {
                    float lum = 0.82f + 0.18f * Mathf.Clamp01((y - 20f) / 220f);
                    return new Color(lum, lum, lum, 1f);
                });
                a.Fill((x, y) => Box(x, y, 128f, 5f, 118f, 5f, 2f), White);
            }, default(Vector4), new Vector2(0.5f, 0f));
            Add(list, "doorPanel", 256, 256, a => a.Fill((x, y) => Mathf.Max(ArchInside(x, y, 88f), -y), (x, y) =>
            {
                float lum = 1f - 0.14f * Smooth(110f, 236f, y);
                float side = x < 128f ? 84f : 172f;
                if (Mathf.Abs(Box(x, y, side, 78f, 30f, 60f, 8f)) < 1.6f) lum *= 0.8f;
                if (Mathf.Abs(x - 128f) < 2f) lum *= 0.55f;
                if (Circle(x, y, x < 128f ? 116f : 140f, 80f, 6f) < 0f) lum *= 0.5f;
                return new Color(lum, lum, lum, 1f);
            }), default(Vector4), new Vector2(0.5f, 0f));
            Add(list, "doorLight", 256, 256, a => a.Fill((x, y) => Mathf.Max(ArchInside(x, y, 88f), -y), (x, y) =>
            {
                float t = Mathf.Clamp01(1f - Dist(x, y, 128f, 70f) / 190f);
                Color c = Color.Lerp(new Color(1f, 0.86f, 0.62f), White, t);
                c.a = 0.55f + 0.45f * t;
                return c;
            }), default(Vector4), new Vector2(0.5f, 0f));

            Add(list, "ropePost", 48, 160, a => a.Fill((x, y) => Mathf.Min(
                Mathf.Min(Box(x, y, 24f, 7f, 20f, 7f, 4f), Box(x, y, 24f, 72f, 5f, 62f, 2f)),
                Mathf.Min(Circle(x, y, 24f, 143f, 13f), Box(x, y, 24f, 126f, 9f, 4f, 2f))), (x, y) =>
            {
                float t = (x - 4f) / 40f;
                float lum = 0.72f + 0.4f * Mathf.Exp(-((t - 0.35f) / 0.2f) * ((t - 0.35f) / 0.2f));
                return new Color(Mathf.Clamp01(1f * lum), Mathf.Clamp01(0.79f * lum), Mathf.Clamp01(0.34f * lum), 1f);
            }), default(Vector4), new Vector2(0.5f, 0f));
            Add(list, "ropeSwag", 256, 96, a => a.Fill((x, y) =>
            {
                float u = Mathf.Clamp((x - 128f) / 118f, -1f, 1f);
                float curve = 86f - 54f * (1f - u * u);
                float slope = 54f * 2f * u / 118f;
                float d = Mathf.Abs(y - curve) / Mathf.Sqrt(1f + slope * slope);
                if (Mathf.Abs(x - 128f) > 118f) d = Dist(x, y, x < 128f ? 10f : 246f, 86f);
                return d - 6.5f;
            }, (x, y) =>
            {
                float u = Mathf.Clamp((x - 128f) / 118f, -1f, 1f);
                float curve = 86f - 54f * (1f - u * u);
                float lum = 0.82f + 0.3f * Mathf.Clamp01((y - curve) / 13f + 0.5f);
                return new Color(Mathf.Clamp01(0.8f * lum), 0.1f * lum, 0.24f * lum, 1f);
            }), default(Vector4), new Vector2(0.5f, 1f));
            Add(list, "badge", 128, 128, a => a.Fill((x, y) => Circle(x, y, 64f, 64f, 60f), (x, y) =>
            {
                float d = Circle(x, y, 64f, 64f, 60f);
                float lum = d > -7f ? 0.7f : 0.9f + 0.1f * (y / 128f);
                return new Color(lum, lum, lum, 1f);
            }));
            Add(list, "pointer", 128, 128, a =>
            {
                Sdf hand = (x, y) => Mathf.Min(
                    Mathf.Min(Segment(x, y, 46f, 102f, 46f, 60f, 11f), Box(x, y, 62f, 40f, 30f, 25f, 14f)),
                    Mathf.Min(Mathf.Min(Segment(x, y, 67f, 64f, 67f, 56f, 10f), Segment(x, y, 85f, 58f, 85f, 50f, 9f)),
                        Segment(x, y, 32f, 42f, 23f, 58f, 9f)));
                a.Fill((x, y) => hand(x, y) - 5f, Ink);
                a.Fill(hand, White);
            }, default(Vector4), new Vector2(46f / 128f, 0.9f));

            // ---- icons
            Add(list, "iconUndo", 128, 128, a =>
            {
                a.Fill((x, y) => Arc(x, y, 64f, 58f, 30f, 12f, -35f, 200f), White);
                Arrowhead(a, 64f, 58f, 30f, 200f, 19f, 24f);
            });
            Add(list, "iconRestart", 128, 128, a =>
            {
                a.Fill((x, y) => Arc(x, y, 64f, 62f, 32f, 12f, 60f, 350f), White);
                Arrowhead(a, 64f, 62f, 32f, 350f, 19f, 24f);
            });
            Add(list, "iconHint", 128, 128, a => a.Fill((x, y) => Mathf.Min(
                Mathf.Min(Circle(x, y, 64f, 78f, 32f), Box(x, y, 64f, 46f, 15f, 10f, 3f)),
                Mathf.Min(Box(x, y, 64f, 27f, 13f, 4f, 3f), Box(x, y, 64f, 15f, 9f, 3.5f, 3f))), White));
            Add(list, "iconRamp", 128, 128, a => a.Fill((x, y) => Mathf.Min(
                Mathf.Abs(Box(x, y, 64f, 64f, 27f, 47f, 9f)) - 4.5f,
                Mathf.Min(Box(x, y, 64f, 64f, 16f, 4.5f, 2f), Box(x, y, 64f, 64f, 4.5f, 16f, 2f))), White));
            Add(list, "iconGear", 128, 128, a => a.Fill((x, y) =>
            {
                float angle = Mathf.Atan2(y - 64f, x - 64f);
                float tooth = Smooth(-0.3f, 0.3f, Mathf.Cos(angle * 8f));
                float body = Dist(x, y, 64f, 64f) - (38f + 11f * tooth);
                return Mathf.Max(body, -Circle(x, y, 64f, 64f, 15f));
            }, White));
            Add(list, "iconCoin", 128, 128, a =>
            {
                Vector2[] star = Star(64f, 62f, 27f, 12f);
                a.Fill((x, y) => Circle(x, y, 64f, 64f, 58f), (x, y) =>
                {
                    float d = Circle(x, y, 64f, 64f, 58f);
                    float shine = 0.92f + 0.14f * Mathf.Clamp01((y - x + 128f) / 256f);
                    Color c = d > -7f || Mathf.Abs(d + 14f) < 1.6f
                        ? new Color(0.88f, 0.56f, 0.08f)
                        : new Color(1f, 0.79f, 0.22f) * shine;
                    c.a = 1f;
                    return c;
                });
                a.Fill((x, y) => Polygon(x, y, star) - 1.5f, new Color(1f, 0.95f, 0.66f));
            });
            Add(list, "iconCamera", 128, 128, a => a.Fill((x, y) =>
            {
                float body = Mathf.Min(Box(x, y, 64f, 56f, 48f, 32f, 10f), Box(x, y, 46f, 92f, 16f, 8f, 4f));
                body = Mathf.Max(body, -Circle(x, y, 64f, 56f, 20f));
                body = Mathf.Max(body, -Circle(x, y, 98f, 76f, 5f));
                return Mathf.Min(body, Circle(x, y, 64f, 56f, 12f));
            }, White));
            Add(list, "iconFlame", 128, 128, a =>
            {
                Vector2[] outerTip = { new Vector2(64f, 122f), new Vector2(34f, 60f), new Vector2(94f, 60f) };
                Vector2[] innerTip = { new Vector2(64f, 80f), new Vector2(51f, 46f), new Vector2(77f, 46f) };
                a.Fill((x, y) =>
                {
                    float outer = Mathf.Min(Circle(x, y, 64f, 50f, 34f), Polygon(x, y, outerTip)) - 2f;
                    float inner = Mathf.Min(Circle(x, y, 64f, 40f, 14f), Polygon(x, y, innerTip));
                    return Mathf.Max(outer, -inner);
                }, White);
            });
            Add(list, "iconLock", 128, 128, a => a.Fill((x, y) =>
            {
                float shackle = Mathf.Min(Arc(x, y, 64f, 78f, 22f, 11f, 0f, 180f),
                    Mathf.Min(Box(x, y, 42f, 72f, 5.5f, 8f, 0f), Box(x, y, 86f, 72f, 5.5f, 8f, 0f)));
                float body = Box(x, y, 64f, 44f, 36f, 30f, 9f);
                float keyhole = Mathf.Min(Circle(x, y, 64f, 50f, 8f), Box(x, y, 64f, 38f, 3.5f, 9f, 1f));
                return Mathf.Max(Mathf.Min(body, shackle), -keyhole);
            }, White));
            Add(list, "iconHanger", 128, 128, a => a.Fill((x, y) => Mathf.Min(
                Mathf.Min(Arc(x, y, 64f, 104f, 10f, 7f, -90f, 180f), Segment(x, y, 64f, 94f, 64f, 84f, 3.5f)),
                Mathf.Min(Mathf.Min(Segment(x, y, 64f, 84f, 14f, 46f, 3.8f), Segment(x, y, 64f, 84f, 114f, 46f, 3.8f)),
                    Segment(x, y, 14f, 46f, 114f, 46f, 3.8f))), White));
            Add(list, "iconClose", 128, 128, a => a.Fill((x, y) => Mathf.Min(
                Segment(x, y, 36f, 36f, 92f, 92f, 8f), Segment(x, y, 36f, 92f, 92f, 36f, 8f)), White));
            Add(list, "iconBook", 128, 128, a => a.Fill((x, y) =>
            {
                float frame = Mathf.Max(Box(x, y, 64f, 64f, 40f, 50f, 7f), -Box(x, y, 64f, 76f, 30f, 30f, 3f));
                return Mathf.Min(frame, Circle(x, y, 64f, 74f, 11f));
            }, White));
            Add(list, "iconStar", 128, 128, a =>
            {
                Vector2[] star = Star(64f, 60f, 54f, 23f);
                a.Fill((x, y) => Polygon(x, y, star) - 2f, White);
            });
            Add(list, "iconSound", 128, 128, a =>
            {
                Vector2[] cone = { new Vector2(42f, 50f), new Vector2(70f, 26f), new Vector2(70f, 102f), new Vector2(42f, 78f) };
                a.Fill((x, y) => Mathf.Min(
                    Mathf.Min(Box(x, y, 32f, 64f, 12f, 14f, 3f), Polygon(x, y, cone) - 2f),
                    Mathf.Min(Arc(x, y, 70f, 64f, 22f, 7f, -45f, 45f), Arc(x, y, 70f, 64f, 38f, 7f, -45f, 45f))), White);
            });

            return list;
        }

        static void Add(List<Entry> list, string name, int width, int height, Action<Art> draw,
            Vector4 border = default(Vector4), Vector2? pivot = null)
        {
            list.Add(new Entry
            {
                name = name,
                width = width,
                height = height,
                draw = draw,
                border = border,
                pivot = pivot ?? new Vector2(0.5f, 0.5f)
            });
        }

        static Vector4 Border(float b)
        {
            return new Vector4(b, b, b, b);
        }

        static void Arrowhead(Art a, float cx, float cy, float radius, float degrees, float halfWidth, float length)
        {
            float r = degrees * Mathf.Deg2Rad;
            var normal = new Vector2(Mathf.Cos(r), Mathf.Sin(r));
            var tangent = new Vector2(-normal.y, normal.x); // direction of travel, counter-clockwise
            Vector2 end = new Vector2(cx, cy) + normal * radius;
            Vector2[] tri = { end + normal * halfWidth, end - normal * halfWidth, end + tangent * length };
            a.Fill((x, y) => Polygon(x, y, tri) - 1.5f, White);
        }

        static Vector2[] Star(float cx, float cy, float outer, float inner)
        {
            var points = new Vector2[10];
            for (int i = 0; i < 10; i++)
            {
                float angle = (90f + i * 36f) * Mathf.Deg2Rad;
                float r = (i & 1) == 0 ? outer : inner;
                points[i] = new Vector2(cx + Mathf.Cos(angle) * r, cy + Mathf.Sin(angle) * r);
            }
            return points;
        }

        /// <summary>
        /// Shader-style smoothstep: 0 below edge0, 1 above edge1, eased in between.
        /// (Not Mathf.SmoothStep, which interpolates between its first two arguments.)
        /// </summary>
        static float Smooth(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        // ------------------------------------------------------------------ signed distances (pixels, negative inside)

        static float Dist(float x, float y, float cx, float cy)
        {
            float dx = x - cx, dy = y - cy;
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        static float Circle(float x, float y, float cx, float cy, float r)
        {
            return Dist(x, y, cx, cy) - r;
        }

        /// <summary>Approximate signed distance to an ellipse (exact enough for anti-aliased edges).</summary>
        static float Ellipse(float x, float y, float cx, float cy, float rx, float ry)
        {
            float nx = (x - cx) / rx, ny = (y - cy) / ry;
            return (Mathf.Sqrt(nx * nx + ny * ny) - 1f) * Mathf.Min(rx, ry);
        }

        static float Box(float x, float y, float cx, float cy, float hx, float hy, float r)
        {
            float dx = Mathf.Abs(x - cx) - (hx - r);
            float dy = Mathf.Abs(y - cy) - (hy - r);
            float ox = Mathf.Max(dx, 0f), oy = Mathf.Max(dy, 0f);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(dx, dy), 0f) - r;
        }

        static float Segment(float x, float y, float ax, float ay, float bx, float by, float r)
        {
            float pax = x - ax, pay = y - ay, bax = bx - ax, bay = by - ay;
            float h = Mathf.Clamp01((pax * bax + pay * bay) / (bax * bax + bay * bay));
            float dx = pax - bax * h, dy = pay - bay * h;
            return Mathf.Sqrt(dx * dx + dy * dy) - r;
        }

        /// <summary>A stroked circular arc, counter-clockwise from a0 to a1 degrees, with round caps.</summary>
        static float Arc(float x, float y, float cx, float cy, float radius, float thickness, float a0, float a1)
        {
            float angle = Mathf.Atan2(y - cy, x - cx) * Mathf.Rad2Deg;
            float rel = Mathf.Repeat(angle - a0, 360f);
            if (rel <= a1 - a0) return Mathf.Abs(Dist(x, y, cx, cy) - radius) - thickness * 0.5f;
            float r0 = a0 * Mathf.Deg2Rad, r1 = a1 * Mathf.Deg2Rad;
            float d0 = Dist(x, y, cx + Mathf.Cos(r0) * radius, cy + Mathf.Sin(r0) * radius);
            float d1 = Dist(x, y, cx + Mathf.Cos(r1) * radius, cy + Mathf.Sin(r1) * radius);
            return Mathf.Min(d0, d1) - thickness * 0.5f;
        }

        /// <summary>Inside of the door arch: a rectangle with a semicircle on top, of the given half-width.</summary>
        static float ArchInside(float x, float y, float half)
        {
            return Mathf.Min(Box(x, y, 128f, 74f, half, 74f, 0f), Circle(x, y, 128f, 148f, half));
        }

        static float Polygon(float x, float y, Vector2[] v)
        {
            var p = new Vector2(x, y);
            float d = Vector2.Dot(p - v[0], p - v[0]);
            float sign = 1f;
            for (int i = 0, j = v.Length - 1; i < v.Length; j = i, i++)
            {
                Vector2 e = v[j] - v[i];
                Vector2 w = p - v[i];
                Vector2 b = w - e * Mathf.Clamp01(Vector2.Dot(w, e) / Vector2.Dot(e, e));
                d = Mathf.Min(d, Vector2.Dot(b, b));
                bool c1 = p.y >= v[i].y, c2 = p.y < v[j].y, c3 = e.x * w.y > e.y * w.x;
                if ((c1 && c2 && c3) || (!c1 && !c2 && !c3)) sign = -sign;
            }
            return sign * Mathf.Sqrt(d);
        }

        // ------------------------------------------------------------------ canvas

        /// <summary>An RGBA pixel buffer; (0,0) is bottom-left. Shapes are anti-aliased from their distance field.</summary>
        sealed class Art
        {
            readonly int _width;
            readonly int _height;
            readonly Color[] _pixels;

            public Art(int width, int height)
            {
                _width = width;
                _height = height;
                _pixels = new Color[width * height];
                // Transparent white, not transparent black, so bilinear filtering never darkens an edge.
                for (int i = 0; i < _pixels.Length; i++) _pixels[i] = new Color(1f, 1f, 1f, 0f);
            }

            public void Each(Shade shade)
            {
                for (int y = 0; y < _height; y++)
                    for (int x = 0; x < _width; x++)
                        _pixels[y * _width + x] = shade(x + 0.5f, y + 0.5f);
            }

            public void Fill(Sdf sdf, Color color)
            {
                Fill(sdf, (x, y) => color);
            }

            public void Fill(Sdf sdf, Shade shade)
            {
                for (int y = 0; y < _height; y++)
                {
                    for (int x = 0; x < _width; x++)
                    {
                        float px = x + 0.5f, py = y + 0.5f;
                        float coverage = Mathf.Clamp01(0.5f - sdf(px, py));
                        if (coverage <= 0f) continue;
                        Color src = shade(px, py);
                        float a = coverage * src.a;
                        int i = y * _width + x;
                        Color dst = _pixels[i];
                        float outA = a + dst.a * (1f - a);
                        if (outA <= 0f) continue;
                        dst.r = (src.r * a + dst.r * dst.a * (1f - a)) / outA;
                        dst.g = (src.g * a + dst.g * dst.a * (1f - a)) / outA;
                        dst.b = (src.b * a + dst.b * dst.a * (1f - a)) / outA;
                        dst.a = outA;
                        _pixels[i] = dst;
                    }
                }
            }

            public byte[] Encode()
            {
                var texture = new Texture2D(_width, _height, TextureFormat.RGBA32, false);
                texture.SetPixels(_pixels);
                texture.Apply();
                byte[] png = texture.EncodeToPNG();
                UnityEngine.Object.DestroyImmediate(texture);
                return png;
            }
        }
    }
}
