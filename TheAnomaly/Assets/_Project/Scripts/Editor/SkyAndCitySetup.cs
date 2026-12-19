using System.Collections.Generic;
using System.IO;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace TheAnomaly.Editor
{
    /// <summary>
    /// Idempotent one-click environment upgrade for Sector_04:
    /// - Procedural URP atmospheric skybox with visible sun disc, halo, and drifting FBM clouds
    /// - Crisp directional sunlight + trilight ambient + matched horizon fog
    /// - Procedural 512x512 architectural window-facade PBR textures (glass, brick, concrete, limestone)
    /// - New detailed infill buildings inside open quadrant corners (zero road/spawn/M5 overlap)
    /// - Rooftop crowns, parapets, HVAC units, water towers, and red-tipped antennas
    /// - 360-degree outer city skyline ring + extended ground plane (keeping DevRoom corridor clear)
    /// </summary>
    public static class SkyAndCitySetup
    {
        private const string MaterialsFolder = "Assets/_Project/Art/Materials";
        private const string TexturesFolder = "Assets/_Project/Art/Textures/Buildings";
        private const string PbrFolder = "Assets/_Project/Art/Textures/PBR";
        private const string SkyShaderName = "TheAnomaly/AtmosphericSky";
        private const string ExpansionRootName = "Sector04_CityExpansion";

        [MenuItem("The Anomaly/Archive (Legacy)/Setup/Upgrade Sky, Sun, Clouds & City Buildings")]
        public static void ApplySkyAndCity()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[SkyAndCitySetup] Stop Play Mode first, then run Upgrade Sky, Sun, Clouds & City Buildings.");
                return;
            }

            EnsureFolder(MaterialsFolder);
            EnsureFolder(TexturesFolder);

            ConfigureSkyAndLighting();
            UpdateCamerasForSky();

            Material[] facades = BuildFacadeMaterials();
            Material matRoof = CreateOrUpdateRoofMaterial();
            Material matTrim = CreateOrUpdateSimpleMat("MAT_Bldg_Trim", new Color(0.24f, 0.27f, 0.28f), 0.25f, 0.15f);
            Material matStore = CreateOrUpdateSimpleMat("MAT_Bldg_Storefront", new Color(0.09f, 0.13f, 0.16f), 0.78f, 0.45f);
            Material matSteel = CreateOrUpdateSimpleMat("MAT_Bldg_Steel", new Color(0.32f, 0.35f, 0.36f), 0.45f, 0.75f);
            Material matBeacon = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsFolder}/MAT_WarningRed.mat");
            if (matBeacon == null)
            {
                matBeacon = CreateOrUpdateEmissiveMat("MAT_Bldg_Beacon", new Color(1f, 0.16f, 0.2f), 2.5f);
            }

            GameObject existing = GameObject.Find(ExpansionRootName);
            if (existing != null)
            {
                Object.DestroyImmediate(existing);
            }

            GameObject root = new GameObject(ExpansionRootName);

            BuildOuterGround(root.transform);
            DressExistingBuildings(root.transform, facades, matRoof, matTrim, matSteel, matBeacon);
            BuildInnerInfillBuildings(root.transform, facades, matRoof, matTrim, matStore, matSteel, matBeacon);
            BuildOuterSkylineRing(root.transform, facades, matRoof, matTrim, matSteel, matBeacon);

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[SkyAndCitySetup] Added atmospheric sky, glowing sun, drifting clouds, and detailed city buildings + skyline. Press Ctrl+S to save!");
        }

        private static void ConfigureSkyAndLighting()
        {
            Shader skyShader = Shader.Find(SkyShaderName);
            if (skyShader == null)
            {
                Debug.LogError($"[SkyAndCitySetup] Could not find shader '{SkyShaderName}'. Make sure Unity finished compiling HLSL_AtmosphericSky.shader.");
                return;
            }

            string skyMatPath = $"{MaterialsFolder}/MAT_AtmosphericSky.mat";
            Material skyMat = AssetDatabase.LoadAssetAtPath<Material>(skyMatPath);
            if (skyMat == null)
            {
                skyMat = new Material(skyShader);
                AssetDatabase.CreateAsset(skyMat, skyMatPath);
            }
            else
            {
                skyMat.shader = skyShader;
            }

            // Crisp daylight 1999 cinematic palette (cool steel-blue zenith, soft sunlit horizon)
            Color horizon = new Color(0.64f, 0.75f, 0.80f, 1f);
            skyMat.SetColor("_ZenithColor", new Color(0.16f, 0.36f, 0.58f, 1f));
            skyMat.SetColor("_MidSkyColor", new Color(0.38f, 0.58f, 0.72f, 1f));
            skyMat.SetColor("_HorizonColor", horizon);
            skyMat.SetColor("_GroundColor", new Color(0.16f, 0.20f, 0.21f, 1f));
            skyMat.SetColor("_SunColor", new Color(1.0f, 0.97f, 0.88f, 1f));
            skyMat.SetColor("_SunHaloColor", new Color(1.0f, 0.86f, 0.64f, 1f));
            skyMat.SetFloat("_SunSize", 0.9989f);
            skyMat.SetFloat("_SunIntensity", 3.2f);
            skyMat.SetFloat("_HaloPower", 18f);
            skyMat.SetColor("_CloudColorLit", new Color(0.98f, 0.97f, 0.94f, 1f));
            skyMat.SetColor("_CloudColorShadow", new Color(0.48f, 0.57f, 0.64f, 1f));
            skyMat.SetFloat("_CloudCoverage", 0.48f);
            skyMat.SetFloat("_CloudSoftness", 0.22f);
            skyMat.SetFloat("_CloudScale", 1.65f);
            skyMat.SetFloat("_CloudSpeed", 0.012f);
            skyMat.SetFloat("_CloudOpacity", 0.92f);
            EditorUtility.SetDirty(skyMat);

            Light sun = FindDirectionalLight();
            if (sun == null)
            {
                GameObject sunObj = new GameObject("Directional Light (Sun)");
                sun = sunObj.AddComponent<Light>();
                sun.type = LightType.Directional;
            }
            sun.name = "Directional Light (Sun)";
            sun.color = new Color(1.0f, 0.95f, 0.86f, 1f);
            sun.intensity = 1.85f;
            sun.shadows = LightShadows.Hard;
            sun.shadowStrength = 0.72f;
            // Elevated afternoon angle so the glowing sun disc sits clearly above the skyline
            sun.transform.rotation = Quaternion.Euler(34f, -38f, 0f);

            RenderSettings.skybox = skyMat;
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.38f, 0.52f, 0.62f, 1f);
            RenderSettings.ambientEquatorColor = new Color(0.44f, 0.50f, 0.52f, 1f);
            RenderSettings.ambientGroundColor = new Color(0.16f, 0.19f, 0.20f, 1f);
            RenderSettings.ambientIntensity = 1.0f;

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = horizon;
            RenderSettings.fogDensity = 0.0038f;

            DynamicGI.UpdateEnvironment();
        }

        private static void UpdateCamerasForSky()
        {
            Camera mainCam = Camera.main;
            if (mainCam != null)
            {
                mainCam.clearFlags = CameraClearFlags.Skybox;
                mainCam.farClipPlane = 850f;
                EditorUtility.SetDirty(mainCam);
            }

            foreach (CinemachineCamera vcam in Object.FindObjectsByType<CinemachineCamera>())
            {
                if (vcam.Lens.FarClipPlane < 850f)
                {
                    vcam.Lens.FarClipPlane = 850f;
                    EditorUtility.SetDirty(vcam);
                }
            }
        }

        private static Light FindDirectionalLight()
        {
            foreach (Light l in Object.FindObjectsByType<Light>())
            {
                if (l.type == LightType.Directional) return l;
            }
            return null;
        }

        private static void BuildOuterGround(Transform parent)
        {
            Material matGround = CreateOrUpdateSimpleMat("MAT_OuterCityGround", new Color(0.18f, 0.21f, 0.22f), 0.12f, 0f);
            GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name = "OuterCity_Ground_900x900";
            g.transform.SetParent(parent, false);
            g.transform.position = new Vector3(0f, -0.6f, 0f);
            g.transform.localScale = new Vector3(900f, 0.2f, 900f);
            Object.DestroyImmediate(g.GetComponent<Collider>());
            Renderer r = g.GetComponent<Renderer>();
            r.sharedMaterial = matGround;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        private static void DressExistingBuildings(
            Transform parent,
            Material[] facades,
            Material matRoof,
            Material matTrim,
            Material matSteel,
            Material matBeacon)
        {
            Transform group = CreateGroup("Existing_Building_Crowns", parent);
            System.Random rng = new System.Random(1999);

            // Add crowns, parapets & rooftop details on existing solid greybox towers
            // (Skip NW_Relay_Building so the playable Dampener rooftop stays clear!)
            var targets = new (string name, Material facade)[]
            {
                ("SW_Tower_Main", facades[0]),
                ("SE_Block_North", facades[2]),
                ("SE_Block_South", facades[1]),
                ("NE_Overpass_Tower", facades[3])
            };

            foreach (var t in targets)
            {
                GameObject obj = GameObject.Find(t.name);
                if (obj == null) continue;

                Vector3 pos = obj.transform.position;
                Vector3 sz = obj.transform.localScale;
                float topY = pos.y + sz.y * 0.5f;

                // Upgrade existing box material to crisp window facade
                Renderer r = obj.GetComponent<Renderer>();
                if (r != null) r.sharedMaterial = t.facade;

                // Parapet cap + rooftop props
                AddRoofCap(group, $"{t.name}_Roof", pos.x, topY, pos.z, sz.x, sz.z, matRoof, matTrim, false);
                AddRooftopDetails(group, t.name, pos.x, topY + 0.5f, pos.z, sz.x, sz.z, matTrim, matSteel, matBeacon, rng, true);
            }
        }

        private static void BuildInnerInfillBuildings(
            Transform parent,
            Material[] facades,
            Material matRoof,
            Material matTrim,
            Material matStore,
            Material matSteel,
            Material matBeacon)
        {
            Transform group = CreateGroup("Inner_City_Buildings", parent);
            System.Random rng = new System.Random(404);

            // Carefully positioned inside open quadrant corners (clear of roads, spawn, car, payphones, M5 gates/stairs/plaza)
            var specs = new (string name, float x, float z, float w, float h, float d, int style, bool antenna)[]
            {
                // SW Quadrant (behind spawn alley)
                ("SW_Corner_Tower",   -67f, -66f, 16f, 34f, 16f, 1, true),
                ("SW_West_Office",    -68f, -34f, 14f, 26f, 18f, 3, false),
                ("SW_South_Loft",     -40f, -69f, 18f, 22f, 12f, 1, false),

                // SE Quadrant
                ("SE_East_Tower",      68f, -24f, 14f, 38f, 18f, 0, true),
                ("SE_Corner_Block",    67f, -62f, 16f, 28f, 18f, 2, false),
                ("SE_South_Midrise",   38f, -70f, 20f, 24f, 12f, 3, false),

                // NW Quadrant (behind relay building)
                ("NW_West_Tower",     -67f,  34f, 14f, 40f, 20f, 0, true),
                ("NW_Corner_Loft",    -66f,  64f, 16f, 30f, 16f, 1, false),
                ("NW_North_Office",   -40f,  68f, 22f, 24f, 14f, 2, false),

                // NE Quadrant (framing concrete plaza)
                ("NE_East_Tower",      69f,  28f, 14f, 42f, 20f, 0, true),
                ("NE_Corner_Block",    68f,  62f, 14f, 32f, 16f, 3, false),
                ("NE_North_Loft",      30f,  68f, 16f, 26f, 14f, 1, false)
            };

            foreach (var s in specs)
            {
                CreateDetailedBuilding(
                    group, s.name, new Vector3(s.x, 0f, s.z), s.w, s.h, s.d,
                    facades[s.style % facades.Length], matRoof, matTrim, matStore, matSteel, matBeacon,
                    withCollider: true, castShadows: true, addAntenna: s.antenna, rng: rng);
            }
        }

        private static void BuildOuterSkylineRing(
            Transform parent,
            Material[] facades,
            Material matRoof,
            Material matTrim,
            Material matSteel,
            Material matBeacon)
        {
            Transform group = CreateGroup("Outer_Skyline_Ring", parent);
            System.Random rng = new System.Random(2026);

            // Inner ring (105-145m) and outer skyscraper ring (165-255m)
            int count = 0;
            for (int ring = 0; ring < 2; ring++)
            {
                int numBuildings = ring == 0 ? 28 : 26;
                float minDist = ring == 0 ? 106f : 165f;
                float maxDist = ring == 0 ? 138f : 245f;

                for (int i = 0; i < numBuildings; i++)
                {
                    float angle = (i / (float)numBuildings) * Mathf.PI * 2f + (float)(rng.NextDouble() - 0.5) * 0.14f;
                    float dist = Mathf.Lerp(minDist, maxDist, (float)rng.NextDouble());

                    // Square-ish city block distribution
                    float cos = Mathf.Cos(angle);
                    float sin = Mathf.Sin(angle);
                    float maxAxis = Mathf.Max(Mathf.Abs(cos), Mathf.Abs(sin));
                    float x = (cos / maxAxis) * dist;
                    float z = (sin / maxAxis) * dist;

                    // Keep north DevRoom corridor completely unobstructed
                    if (Mathf.Abs(x) < 34f && z > 70f && z < 155f) continue;

                    float w = Mathf.Lerp(18f, 34f, (float)rng.NextDouble());
                    float d = Mathf.Lerp(18f, 34f, (float)rng.NextDouble());
                    float h = ring == 0
                        ? Mathf.Lerp(32f, 78f, (float)rng.NextDouble())
                        : Mathf.Lerp(56f, 138f, (float)rng.NextDouble());

                    // Slightly lower right along the sun's azimuth (SE/SW sky) so the glowing sun shines freely
                    Vector3 sunDir = -(Quaternion.Euler(34f, -38f, 0f) * Vector3.forward);
                    Vector2 toBldg = new Vector2(x, z).normalized;
                    Vector2 toSun = new Vector2(sunDir.x, sunDir.z).normalized;
                    if (Vector2.Dot(toBldg, toSun) > 0.90f)
                    {
                        h *= 0.52f;
                    }

                    int style = rng.Next(facades.Length);
                    bool tallAntenna = h > 82f && rng.NextDouble() > 0.45;
                    CreateDetailedBuilding(
                        group, $"Skyline_{count:00}", new Vector3(x, 0f, z), w, h, d,
                        facades[style], matRoof, matTrim, null, matSteel, matBeacon,
                        withCollider: false, castShadows: false, addAntenna: tallAntenna, rng: rng);
                    count++;
                }
            }
        }

        private static void CreateDetailedBuilding(
            Transform parent,
            string name,
            Vector3 basePos,
            float w,
            float h,
            float d,
            Material facade,
            Material matRoof,
            Material matTrim,
            Material matStore,
            Material matSteel,
            Material matBeacon,
            bool withCollider,
            bool castShadows,
            bool addAntenna,
            System.Random rng)
        {
            Transform bRoot = CreateGroup(name, parent);
            bRoot.position = basePos;

            float groundFloorH = (matStore != null && h > 16f) ? 3.8f : 0f;
            if (groundFloorH > 0f)
            {
                MakeBox("Lobby", bRoot, new Vector3(0f, groundFloorH * 0.5f, 0f), new Vector3(w + 0.25f, groundFloorH, d + 0.25f), matStore, withCollider, castShadows);
                MakeBox("Ledge", bRoot, new Vector3(0f, groundFloorH + 0.25f, 0f), new Vector3(w + 0.6f, 0.5f, d + 0.6f), matTrim, false, false);
            }

            float mainH = h - groundFloorH;
            GameObject body = MakeBox("Body", bRoot, new Vector3(0f, groundFloorH + mainH * 0.5f, 0f), new Vector3(w, mainH, d), facade, withCollider, castShadows);

            // Tile window UV via MaterialPropertyBlock? Better: leave sharedMaterial for SRP Batcher, keep clean scale!
            // Optional stepped upper tier on taller towers
            float topY = h;
            float topW = w;
            float topD = d;
            if (h > 36f && rng.NextDouble() > 0.35)
            {
                float tierH = Mathf.Lerp(6f, h * 0.22f, (float)rng.NextDouble());
                float tierW = w * 0.72f;
                float tierD = d * 0.72f;
                AddRoofCap(bRoot, "MidRoof", 0f, topY, 0f, w, d, matRoof, matTrim, false);
                MakeBox("UpperTier", bRoot, new Vector3(0f, topY + tierH * 0.5f, 0f), new Vector3(tierW, tierH, tierD), facade, false, castShadows);
                topY += tierH;
                topW = tierW;
                topD = tierD;
            }

            AddRoofCap(bRoot, "Roof", 0f, topY, 0f, topW, topD, matRoof, matTrim, false);
            AddRooftopDetails(bRoot, name, 0f, topY + 0.5f, 0f, topW, topD, matTrim, matSteel, matBeacon, rng, addAntenna);
        }

        private static void AddRoofCap(Transform parent, string name, float x, float topY, float z, float w, float d, Material matRoof, Material matTrim, bool castShadows)
        {
            MakeBox($"{name}_Rim", parent, new Vector3(x, topY + 0.45f, z), new Vector3(w + 0.55f, 0.9f, d + 0.55f), matTrim, false, castShadows);
            MakeBox($"{name}_Slab", parent, new Vector3(x, topY + 0.92f, z), new Vector3(w - 0.2f, 0.1f, d - 0.2f), matRoof, false, false);
        }

        private static void AddRooftopDetails(
            Transform parent,
            string prefix,
            float cx,
            float baseY,
            float cz,
            float w,
            float d,
            Material matTrim,
            Material matSteel,
            Material matBeacon,
            System.Random rng,
            bool addAntenna)
        {
            // Elevator penthouse box
            float pw = Mathf.Clamp(w * 0.28f, 2.4f, 6.5f);
            float pd = Mathf.Clamp(d * 0.28f, 2.4f, 6.5f);
            float ph = Mathf.Lerp(2.2f, 4.2f, (float)rng.NextDouble());
            float px = cx + (float)(rng.NextDouble() - 0.5) * (w - pw) * 0.55f;
            float pz = cz + (float)(rng.NextDouble() - 0.5) * (d - pd) * 0.55f;
            MakeBox($"{prefix}_Penthouse", parent, new Vector3(px, baseY + ph * 0.5f, pz), new Vector3(pw, ph, pd), matTrim, false, false);

            // 1-2 HVAC units
            int hvacCount = rng.Next(1, 3);
            for (int i = 0; i < hvacCount; i++)
            {
                float hw = Mathf.Lerp(1.6f, 3.0f, (float)rng.NextDouble());
                float hd = Mathf.Lerp(1.4f, 2.6f, (float)rng.NextDouble());
                float hh = Mathf.Lerp(0.9f, 1.5f, (float)rng.NextDouble());
                float hx = cx + (float)(rng.NextDouble() - 0.5) * (w - hw) * 0.65f;
                float hz = cz + (float)(rng.NextDouble() - 0.5) * (d - hd) * 0.65f;
                MakeBox($"{prefix}_HVAC_{i}", parent, new Vector3(hx, baseY + hh * 0.5f, hz), new Vector3(hw, hh, hd), matSteel, false, false);
            }

            // Occasional classic rooftop water tower
            if (rng.NextDouble() > 0.62 && w > 12f)
            {
                float wx = cx + (float)(rng.NextDouble() - 0.5) * (w - 5f) * 0.5f;
                float wz = cz + (float)(rng.NextDouble() - 0.5) * (d - 5f) * 0.5f;
                MakeBox($"{prefix}_WaterBase", parent, new Vector3(wx, baseY + 1.0f, wz), new Vector3(2.2f, 2.0f, 2.2f), matSteel, false, false);
                GameObject tank = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                tank.name = $"{prefix}_WaterTank";
                tank.transform.SetParent(parent, false);
                tank.transform.localPosition = new Vector3(wx, baseY + 3.6f, wz);
                tank.transform.localScale = new Vector3(3.1f, 1.7f, 3.1f);
                Object.DestroyImmediate(tank.GetComponent<Collider>());
                Renderer tr = tank.GetComponent<Renderer>();
                tr.sharedMaterial = matTrim;
                tr.shadowCastingMode = ShadowCastingMode.Off;
            }

            // Tall radio spire with red warning beacon
            if (addAntenna)
            {
                float ah = Mathf.Lerp(8f, 18f, (float)rng.NextDouble());
                MakeBox($"{prefix}_Spire", parent, new Vector3(px, baseY + ph + ah * 0.5f, pz), new Vector3(0.28f, ah, 0.28f), matSteel, false, false);
                MakeBox($"{prefix}_Beacon", parent, new Vector3(px, baseY + ph + ah + 0.35f, pz), new Vector3(0.6f, 0.6f, 0.6f), matBeacon, false, false);
            }
        }

        private static GameObject MakeBox(string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat, bool withCollider, bool castShadows)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            if (!withCollider)
            {
                Collider col = go.GetComponent<Collider>();
                if (col != null) Object.DestroyImmediate(col);
            }
            Renderer r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return go;
        }

        private static Transform CreateGroup(string name, Transform parent)
        {
            GameObject g = new GameObject(name);
            g.transform.SetParent(parent, false);
            return g.transform;
        }

        private static Material[] BuildFacadeMaterials()
        {
            Texture2D concNorm = AssetDatabase.LoadAssetAtPath<Texture2D>($"{PbrFolder}/concrete_wall_008_nor_gl.jpg");
            var list = new List<Material>
            {
                CreateFacade("MAT_Bldg_GlassTower",
                    wallCol: new Color(0.18f, 0.24f, 0.28f),
                    winDark: new Color(0.08f, 0.17f, 0.23f),
                    winLitA: new Color(0.55f, 0.72f, 0.78f),
                    winLitB: new Color(0.86f, 0.78f, 0.58f),
                    cols: 10, rows: 16, padX: 3, padY: 5, litChance: 0.22f,
                    smoothness: 0.78f, metallic: 0.42f, emissionStrength: 0.35f, normal: null, seed: 101),

                CreateFacade("MAT_Bldg_BrickLoft",
                    wallCol: new Color(0.42f, 0.27f, 0.22f),
                    winDark: new Color(0.09f, 0.11f, 0.13f),
                    winLitA: new Color(0.95f, 0.82f, 0.56f),
                    winLitB: new Color(0.82f, 0.74f, 0.58f),
                    cols: 8, rows: 12, padX: 11, padY: 9, litChance: 0.18f,
                    smoothness: 0.18f, metallic: 0.0f, emissionStrength: 0.32f, normal: concNorm, seed: 202),

                CreateFacade("MAT_Bldg_ConcreteOffice",
                    wallCol: new Color(0.54f, 0.57f, 0.56f),
                    winDark: new Color(0.10f, 0.15f, 0.18f),
                    winLitA: new Color(0.72f, 0.86f, 0.82f),
                    winLitB: new Color(0.90f, 0.85f, 0.70f),
                    cols: 8, rows: 14, padX: 6, padY: 8, litChance: 0.20f,
                    smoothness: 0.24f, metallic: 0.05f, emissionStrength: 0.28f, normal: concNorm, seed: 303),

                CreateFacade("MAT_Bldg_LimestoneMid",
                    wallCol: new Color(0.66f, 0.62f, 0.55f),
                    winDark: new Color(0.11f, 0.14f, 0.16f),
                    winLitA: new Color(0.92f, 0.84f, 0.64f),
                    winLitB: new Color(0.74f, 0.82f, 0.86f),
                    cols: 7, rows: 11, padX: 12, padY: 8, litChance: 0.16f,
                    smoothness: 0.22f, metallic: 0.0f, emissionStrength: 0.26f, normal: concNorm, seed: 404)
            };
            return list.ToArray();
        }

        private static Material CreateFacade(
            string matName,
            Color wallCol,
            Color winDark,
            Color winLitA,
            Color winLitB,
            int cols,
            int rows,
            int padX,
            int padY,
            float litChance,
            float smoothness,
            float metallic,
            float emissionStrength,
            Texture2D normal,
            int seed)
        {
            const int size = 512;
            string diffPath = $"{TexturesFolder}/{matName}_Diff.png";
            string emisPath = $"{TexturesFolder}/{matName}_Emis.png";

            GenerateFacadeTextures(diffPath, emisPath, size, wallCol, winDark, winLitA, winLitB, cols, rows, padX, padY, litChance, seed);

            Texture2D diffTex = AssetDatabase.LoadAssetAtPath<Texture2D>(diffPath);
            Texture2D emisTex = AssetDatabase.LoadAssetAtPath<Texture2D>(emisPath);

            string matPath = $"{MaterialsFolder}/{matName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (mat == null)
            {
                mat = new Material(urpLit);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else
            {
                mat.shader = urpLit;
            }

            mat.SetTexture("_BaseMap", diffTex);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", metallic);
            mat.SetTexture("_EmissionMap", emisTex);
            mat.SetColor("_EmissionColor", Color.white * emissionStrength);
            mat.EnableKeyword("_EMISSION");

            if (normal != null)
            {
                mat.SetTexture("_BumpMap", normal);
                mat.SetFloat("_BumpScale", 0.35f);
                mat.EnableKeyword("_NORMALMAP");
            }

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void GenerateFacadeTextures(
            string diffPath,
            string emisPath,
            int size,
            Color wallCol,
            Color winDark,
            Color winLitA,
            Color winLitB,
            int cols,
            int rows,
            int padX,
            int padY,
            float litChance,
            int seed)
        {
            Texture2D diff = new Texture2D(size, size, TextureFormat.RGBA32, true);
            Texture2D emis = new Texture2D(size, size, TextureFormat.RGBA32, true);
            Color[] dPix = new Color[size * size];
            Color[] ePix = new Color[size * size];

            System.Random rng = new System.Random(seed);
            int cellW = size / cols;
            int cellH = size / rows;

            // Pre-roll window lighting per cell
            bool[,] isLit = new bool[cols, rows];
            Color[,] litCol = new Color[cols, rows];
            float[,] shadeVar = new float[cols, rows];
            for (int c = 0; c < cols; c++)
            {
                for (int r = 0; r < rows; r++)
                {
                    isLit[c, r] = rng.NextDouble() < litChance;
                    litCol[c, r] = Color.Lerp(winLitA, winLitB, (float)rng.NextDouble()) * Mathf.Lerp(0.75f, 1.05f, (float)rng.NextDouble());
                    shadeVar[c, r] = Mathf.Lerp(0.86f, 1.14f, (float)rng.NextDouble());
                }
            }

            for (int y = 0; y < size; y++)
            {
                int r = Mathf.Min(rows - 1, y / cellH);
                int ly = y - r * cellH;
                bool inFloorBand = ly < 3;
                float verticalGrad = Mathf.Lerp(0.92f, 1.05f, (float)y / size);

                for (int x = 0; x < size; x++)
                {
                    int c = Mathf.Min(cols - 1, x / cellW);
                    int lx = x - c * cellW;
                    int idx = y * size + x;

                    bool inWin = lx >= padX && lx < cellW - padX && ly >= padY && ly < cellH - padY;
                    bool inFrame = !inWin && lx >= padX - 2 && lx < cellW - padX + 2 && ly >= padY - 2 && ly < cellH - padY + 2;

                    if (inWin)
                    {
                        // Subtle curtain/blind gradient inside window
                        float wy = (float)(ly - padY) / Mathf.Max(1, cellH - padY * 2);
                        if (isLit[c, r])
                        {
                            Color lc = litCol[c, r] * Mathf.Lerp(0.78f, 1.0f, wy);
                            dPix[idx] = lc;
                            ePix[idx] = lc;
                        }
                        else
                        {
                            Color dc = winDark * shadeVar[c, r] * Mathf.Lerp(0.82f, 1.18f, wy);
                            dPix[idx] = dc;
                            ePix[idx] = Color.black;
                        }
                    }
                    else if (inFrame)
                    {
                        dPix[idx] = wallCol * 0.55f;
                        ePix[idx] = Color.black;
                    }
                    else
                    {
                        float grain = 0.96f + ((x * 37 + y * 17) & 7) * 0.01f;
                        float band = inFloorBand ? 0.80f : 1.0f;
                        dPix[idx] = wallCol * grain * band * verticalGrad;
                        ePix[idx] = Color.black;
                    }
                }
            }

            diff.SetPixels(dPix);
            diff.Apply();
            emis.SetPixels(ePix);
            emis.Apply();

            File.WriteAllBytes(diffPath, diff.EncodeToPNG());
            File.WriteAllBytes(emisPath, emis.EncodeToPNG());
            Object.DestroyImmediate(diff);
            Object.DestroyImmediate(emis);

            AssetDatabase.ImportAsset(diffPath, ImportAssetOptions.ForceSynchronousImport);
            AssetDatabase.ImportAsset(emisPath, ImportAssetOptions.ForceSynchronousImport);
            ConfigureImporter(diffPath);
            ConfigureImporter(emisPath);
        }

        private static void ConfigureImporter(string path)
        {
            TextureImporter ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) return;
            ti.wrapMode = TextureWrapMode.Repeat;
            ti.maxTextureSize = 512;
            ti.anisoLevel = 4;
            ti.textureCompression = TextureImporterCompression.Compressed;
            ti.SaveAndReimport();
        }

        private static Material CreateOrUpdateRoofMaterial()
        {
            Material mat = CreateOrUpdateSimpleMat("MAT_Bldg_RoofGravel", new Color(0.28f, 0.30f, 0.30f), 0.08f, 0f);
            Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{PbrFolder}/asphalt_02_diff.jpg");
            if (tex != null)
            {
                mat.SetTexture("_BaseMap", tex);
                mat.SetTextureScale("_BaseMap", new Vector2(3f, 3f));
                EditorUtility.SetDirty(mat);
            }
            return mat;
        }

        private static Material CreateOrUpdateSimpleMat(string name, Color col, float smoothness, float metallic)
        {
            string path = $"{MaterialsFolder}/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (mat == null)
            {
                mat = new Material(urpLit);
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.shader = urpLit;
            }
            mat.SetColor("_BaseColor", col);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", metallic);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateOrUpdateEmissiveMat(string name, Color col, float intensity)
        {
            Material mat = CreateOrUpdateSimpleMat(name, col, 0.2f, 0f);
            mat.SetColor("_EmissionColor", col * intensity);
            mat.EnableKeyword("_EMISSION");
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void EnsureFolder(string path)
        {
            if (!Directory.Exists(path))
            {
                Directory.CreateDirectory(path);
                AssetDatabase.Refresh();
            }
        }
    }
}
