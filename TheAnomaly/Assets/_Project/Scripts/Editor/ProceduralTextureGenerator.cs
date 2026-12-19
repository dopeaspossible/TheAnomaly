using System.IO;
using UnityEditor;
using UnityEngine;

namespace TheAnomaly.Editor
{
    /// <summary>
    /// Generates authentic late-90s 256x256 tileable low-res textures (brutalist concrete,
    /// wet asphalt, and repeating office window grids) with Point/Bilinear filtering for
    /// tiny WebGL 2.0 bundle sizes.
    /// </summary>
    public static class ProceduralTextureGenerator
    {
        public const string TexturesFolder = "Assets/_Project/Art/Textures";

        [MenuItem("The Anomaly/Archive (Legacy)/Tools/Generate 1999 Procedural Textures")]
        public static void GenerateAll()
        {
            if (!Directory.Exists(TexturesFolder))
            {
                Directory.CreateDirectory(TexturesFolder);
            }

            CreateConcreteTexture($"{TexturesFolder}/TEX_BrutalistConcrete.png");
            CreateAsphaltTexture($"{TexturesFolder}/TEX_WetAsphalt.png");
            CreateWindowGridTexture($"{TexturesFolder}/TEX_OfficeWindows.png");

            AssetDatabase.Refresh();
            ConfigureImportSettings($"{TexturesFolder}/TEX_BrutalistConcrete.png", FilterMode.Bilinear);
            ConfigureImportSettings($"{TexturesFolder}/TEX_WetAsphalt.png", FilterMode.Bilinear);
            ConfigureImportSettings($"{TexturesFolder}/TEX_OfficeWindows.png", FilterMode.Point);
        }

        private static void CreateConcreteTexture(string path)
        {
            const int size = 256;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGB24, false);
            System.Random rng = new System.Random(101);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float n = (float)(rng.NextDouble() * 0.08 - 0.04);
                    float baseVal = 0.34f + n;

                    // Subtle poured-concrete panel seams every 64px
                    bool seam = (x % 64 == 0) || (y % 64 == 0);
                    if (seam) baseVal -= 0.08f;

                    // Tiny form-tie holes inside each panel
                    int lx = x % 64;
                    int ly = y % 64;
                    bool tie = (lx == 12 || lx == 52) && (ly == 12 || ly == 52);
                    if (tie) baseVal -= 0.12f;

                    float v = Mathf.Clamp01(baseVal);
                    // Slight cool green-grey brutalist tint
                    tex.SetPixel(x, y, new Color(v * 0.90f, v * 0.98f, v * 0.93f));
                }
            }

            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        private static void CreateAsphaltTexture(string path)
        {
            const int size = 256;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGB24, false);
            System.Random rng = new System.Random(202);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float grit = (float)(rng.NextDouble() * 0.06);
                    float puddle = Mathf.PerlinNoise(x * 0.035f, y * 0.035f);
                    float baseVal = 0.07f + grit - (puddle > 0.62f ? 0.03f : 0f);
                    float v = Mathf.Clamp01(baseVal);
                    tex.SetPixel(x, y, new Color(v * 0.85f, v * 1.0f, v * 0.92f));
                }
            }

            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        private static void CreateWindowGridTexture(string path)
        {
            const int size = 256;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGB24, false);
            System.Random rng = new System.Random(303);

            Color wall = new Color(0.24f, 0.28f, 0.26f);
            Color darkGlass = new Color(0.05f, 0.08f, 0.07f);
            Color litGlass = new Color(0.18f, 0.34f, 0.25f);
            Color dimLit = new Color(0.32f, 0.48f, 0.39f);

            for (int wy = 0; wy < 8; wy++)
            {
                for (int wx = 0; wx < 8; wx++)
                {
                    double roll = rng.NextDouble();
                    Color pane = roll > 0.88 ? dimLit : (roll > 0.72 ? litGlass : darkGlass);

                    for (int y = 0; y < 32; y++)
                    {
                        for (int x = 0; x < 32; x++)
                        {
                            bool border = x < 5 || x >= 27 || y < 6 || y >= 26;
                            tex.SetPixel(wx * 32 + x, wy * 32 + y, border ? wall : pane);
                        }
                    }
                }
            }

            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        private static void ConfigureImportSettings(string path, FilterMode filterMode)
        {
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) return;

            importer.textureType = TextureImporterType.Default;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.filterMode = filterMode;
            importer.mipmapEnabled = true;
            importer.maxTextureSize = 256;
            importer.textureCompression = TextureImporterCompression.Compressed;
            importer.SaveAndReimport();
        }
    }
}
