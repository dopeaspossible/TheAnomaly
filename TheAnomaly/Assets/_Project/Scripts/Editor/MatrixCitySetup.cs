using System;
using System.Collections.Generic;
using System.IO;
using TheAnomaly.Simulation;
using TheAnomaly.SystemLocks;
using Unity.AI.Navigation;
using Unity.Cinemachine;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace TheAnomaly.Editor
{
    /// <summary>
    /// Comprehensive one-click Matrix-inspired realistic city + car detail builder for Sector_04:
    /// - Proper Poly Haven asphalt roads (N-S, E-W, intersection) with double-yellow center lines,
    ///   dashed white lane lines, stop bars, zebra crosswalks, and curb storm drains
    /// - Raised tiled-concrete pedestrian pavements (sidewalks) + granite curbstones + updated NPC
    ///   sidewalk patrol loops + automatic NavMesh rebake
    /// - Matrix-inspired 1999 downtown architecture (6 crisp 512x512 procedural facade sets, stone/glass
    ///   ground colonnade podiums, entrance canopies, pilasters, cornices, stepped towers, water towers,
    ///   HVAC, antennas, and dense 360-degree downtown skyline)
    /// - Realistic urban street furniture: 24 multi-branch street trees in iron grates, 20 hooded rubbish bins,
    ///   4-corner traffic signal gantries, arched streetlamps, bollards, benches, bus shelters, hydrants,
    ///   and 1990s newspaper vending boxes
    /// - Sedan_1999 upgrades: white front & rear "THE ANOMALY" license plates, smoked transparent glass,
    ///   and dark interior cabin silhouette
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class MatrixCitySetup
    {
        private const string MaterialsFolder = "Assets/_Project/Art/Materials";
        private const string CityTexturesFolder = "Assets/_Project/Art/Textures/MatrixCity";
        private const string PbrFolder = "Assets/_Project/Art/Textures/PBR";
        private const string SedanMatsFolder = "Assets/_Project/Art/Materials/Sedan1990s";
        private const string SkyShaderName = "TheAnomaly/AtmosphericSky";
        private const string RootName = "Sector04_MatrixCity";

        private static readonly Dictionary<char, string[]> Glyph5x7 = new Dictionary<char, string[]>
        {
            ['A'] = new[] { "01110", "10001", "10001", "11111", "10001", "10001", "10001" },
            ['E'] = new[] { "11111", "10000", "10000", "11110", "10000", "10000", "11111" },
            ['H'] = new[] { "10001", "10001", "10001", "11111", "10001", "10001", "10001" },
            ['L'] = new[] { "10000", "10000", "10000", "10000", "10000", "10000", "11111" },
            ['M'] = new[] { "10001", "11011", "10101", "10101", "10001", "10001", "10001" },
            ['N'] = new[] { "10001", "11001", "10101", "10011", "10001", "10001", "10001" },
            ['O'] = new[] { "01110", "10001", "10001", "10001", "10001", "10001", "01110" },
            ['T'] = new[] { "11111", "00100", "00100", "00100", "00100", "00100", "00100" },
            ['Y'] = new[] { "10001", "10001", "01010", "00100", "00100", "00100", "00100" },
            [' '] = new[] { "00000", "00000", "00000", "00000", "00000", "00000", "00000" }
        };

        private struct CityPalette
        {
            public Material[] Facades;
            public Material RoadNS;
            public Material RoadEW;
            public Material RoadInter;
            public Material PavementNS;
            public Material PavementEW;
            public Material Curb;
            public Material LineYellow;
            public Material LineWhite;
            public Material Grate;
            public Material RoofGravel;
            public Material StoneTrim;
            public Material LobbyGlass;
            public Material LobbyLit;
            public Material DarkSteel;
            public Material Bark;
            public Material[] Foliage;
            public Material BinBody;
            public Material BinDark;
            public Material WoodBench;
            public Material HydrantRed;
            public Material LampGlow;
            public Material SignalRed;
            public Material SignalAmber;
            public Material SignalGreen;
            public Material ShelterGlass;
            public Material[] NewsBoxMats;
            public Material OuterGround;
        }

        [MenuItem("The Anomaly/Wire Destructible Street Props", priority = 24)]
        public static void WireDestructiblePropsInScene()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;

            GameObject root = GameObject.Find(RootName);
            Transform furniture = root != null ? root.transform.Find("Street_Furniture") : null;
            if (furniture == null)
            {
                Debug.LogWarning("[MatrixCitySetup] Street_Furniture not found under Sector04_MatrixCity.");
                return;
            }

            int count = 0;
            foreach (Transform ch in furniture)
            {
                string n = ch.name.ToLowerInvariant();
                DestructiblePropKind kind;
                float mass;
                if (n.StartsWith("rubbishbin")) { kind = DestructiblePropKind.RubbishBin; mass = 16f; }
                else if (n.StartsWith("bench")) { kind = DestructiblePropKind.Bench; mass = 32f; }
                else if (n.StartsWith("bollard")) { kind = DestructiblePropKind.Bollard; mass = 22f; }
                else if (n.StartsWith("hydrant")) { kind = DestructiblePropKind.Hydrant; mass = 24f; }
                else if (n.StartsWith("newsrow")) { kind = DestructiblePropKind.NewsBox; mass = 30f; }
                else if (n.StartsWith("streetlamp")) { kind = DestructiblePropKind.Streetlamp; mass = 48f; }
                else continue;

                // Size a clean trigger BoxCollider around the prop's visual bounds
                Renderer[] rends = ch.GetComponentsInChildren<Renderer>(true);
                if (rends.Length == 0) continue;

                Bounds wb = rends[0].bounds;
                for (int i = 1; i < rends.Length; i++) wb.Encapsulate(rends[i].bounds);

                BoxCollider bc = ch.GetComponent<BoxCollider>();
                if (bc == null) bc = ch.gameObject.AddComponent<BoxCollider>();
                bc.isTrigger = true;
                bc.center = ch.InverseTransformPoint(wb.center);
                Vector3 ls = ch.lossyScale;
                bc.size = new Vector3(
                    wb.size.x / Mathf.Max(0.05f, Mathf.Abs(ls.x)) + 0.18f,
                    Mathf.Min(wb.size.y / Mathf.Max(0.05f, Mathf.Abs(ls.y)), 2.2f),
                    wb.size.z / Mathf.Max(0.05f, Mathf.Abs(ls.z)) + 0.18f);

                DestructibleStreetProp prop = ch.GetComponent<DestructibleStreetProp>();
                if (prop == null) prop = ch.gameObject.AddComponent<DestructibleStreetProp>();
                prop.Configure(kind, mass);

                EditorUtility.SetDirty(ch.gameObject);
                count++;
            }

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            Debug.Log($"[MatrixCitySetup] Wired {count} destructible street props (bins, benches, bollards, hydrants, newsboxes, streetlamps)!");
        }

        [MenuItem("The Anomaly/Rebuild Matrix City & Car Plates", priority = 20)]
        public static void BuildRealisticMatrixCity()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[MatrixCitySetup] Stop Play Mode first, then run Build Realistic Matrix City & Car Plates.");
                return;
            }

            EnsureFolder(MaterialsFolder);
            EnsureFolder(CityTexturesFolder);

            ConfigureMatrixSkyAndLighting();
            CityPalette pal = BuildPalette();

            // Clean up previous expansion / duplicate curbs & strips
            DestroyIfFound(RootName);
            DestroyIfFound("Sector04_CityExpansion");
            CleanupLegacyStreetClutter();
            ExpandPlayableGround();
            DisableRoadObstacles();

            GameObject root = new GameObject(RootName);

            BuildOuterGround(root.transform, pal);
            BuildRoadsAndMarkings(root.transform, pal);
            BuildPavementsAndCurbs(root.transform, pal);
            DressExistingSectorBuildings(root.transform, pal);
            BuildInnerMatrixBuildings(root.transform, pal);
            BuildExpanded4x4CityDistrict(root.transform, pal);
            BuildOuterMatrixSkyline(root.transform, pal);
            BuildStreetTrees(root.transform, pal);
            BuildStreetFurnitureAndProps(root.transform, pal);

            // Wire destructible physics onto all street furniture (bins, benches, bollards, hydrants, newsboxes, lamps)
            WireDestructiblePropsInScene();

            // Upgrade Sedan_1999: smoked transparent windows + interior cabin + "THE ANOMALY" plates
            UpgradeSedanPlatesAndWindows();

            // Align NPCs to walk on the new pavements & rebake NavMesh
            AlignNPCsToPavementsAndRebakeNavMesh();

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[MatrixCitySetup] Built expanded 4x4 Matrix city (350m x 350m, 16 blocks, 9 intersections, realistic rooftops w/ helipads & solar panels, clear obstacle-free roads) + Sedan plates & smoked windows!");
        }

        // =========================================================================
        // 1. MATRIX DAYLIGHT SKY, SUN & CLOUDS
        // =========================================================================
        private static void ConfigureMatrixSkyAndLighting()
        {
            Shader skyShader = Shader.Find(SkyShaderName);
            if (skyShader != null)
            {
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

                // Subtle 1999 Matrix steel-cyan daylight sky with bright sun and drifting clouds
                Color horizon = new Color(0.60f, 0.72f, 0.74f, 1f);
                skyMat.SetColor("_ZenithColor", new Color(0.14f, 0.34f, 0.50f, 1f));
                skyMat.SetColor("_MidSkyColor", new Color(0.35f, 0.55f, 0.65f, 1f));
                skyMat.SetColor("_HorizonColor", horizon);
                skyMat.SetColor("_GroundColor", new Color(0.14f, 0.18f, 0.18f, 1f));
                skyMat.SetColor("_SunColor", new Color(1.0f, 0.97f, 0.89f, 1f));
                skyMat.SetColor("_SunHaloColor", new Color(0.98f, 0.88f, 0.68f, 1f));
                skyMat.SetFloat("_SunSize", 0.9989f);
                skyMat.SetFloat("_SunIntensity", 3.0f);
                skyMat.SetFloat("_HaloPower", 18f);
                skyMat.SetColor("_CloudColorLit", new Color(0.95f, 0.96f, 0.94f, 1f));
                skyMat.SetColor("_CloudColorShadow", new Color(0.45f, 0.55f, 0.59f, 1f));
                skyMat.SetFloat("_CloudCoverage", 0.46f);
                skyMat.SetFloat("_CloudSoftness", 0.22f);
                skyMat.SetFloat("_CloudScale", 1.65f);
                skyMat.SetFloat("_CloudSpeed", 0.011f);
                skyMat.SetFloat("_CloudOpacity", 0.90f);
                EditorUtility.SetDirty(skyMat);

                RenderSettings.skybox = skyMat;
                RenderSettings.fogColor = horizon;
            }

            Light sun = null;
            foreach (Light l in UnityEngine.Object.FindObjectsByType<Light>())
            {
                if (l.type == LightType.Directional) { sun = l; break; }
            }
            if (sun == null)
            {
                GameObject sunObj = new GameObject("Directional Light (Sun)");
                sun = sunObj.AddComponent<Light>();
                sun.type = LightType.Directional;
            }
            sun.name = "Directional Light (Sun)";
            sun.color = new Color(0.97f, 0.95f, 0.88f, 1f);
            sun.intensity = 1.85f;
            sun.shadows = LightShadows.Hard;
            sun.shadowStrength = 0.72f;
            sun.transform.rotation = Quaternion.Euler(36f, -38f, 0f);

            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.36f, 0.50f, 0.56f, 1f);
            RenderSettings.ambientEquatorColor = new Color(0.40f, 0.48f, 0.48f, 1f);
            RenderSettings.ambientGroundColor = new Color(0.14f, 0.17f, 0.17f, 1f);
            RenderSettings.ambientIntensity = 1.0f;

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.0024f;

            Camera mainCam = Camera.main;
            if (mainCam != null)
            {
                mainCam.clearFlags = CameraClearFlags.Skybox;
                mainCam.farClipPlane = 1100f;
                EditorUtility.SetDirty(mainCam);
            }
            foreach (CinemachineCamera vcam in UnityEngine.Object.FindObjectsByType<CinemachineCamera>())
            {
                if (vcam.Lens.FarClipPlane < 1100f)
                {
                    vcam.Lens.FarClipPlane = 1100f;
                    EditorUtility.SetDirty(vcam);
                }
            }

            DynamicGI.UpdateEnvironment();
        }

        // =========================================================================
        // 2. CLEAN UP DUPLICATE LEGACY CURBS / GREEN STRIPS
        // =========================================================================
        private static void CleanupLegacyStreetClutter()
        {
            string[] hideNames = { "RoadDivider_NS_1", "RoadDivider_NS_2", "RoadDivider_EW_1", "RoadDivider_EW_2" };
            foreach (string n in hideNames)
            {
                GameObject go = GameObject.Find(n);
                if (go != null) go.SetActive(false);
            }

            // Replace old Sector04_ArtDress curbs, crosswalks & streetlamps cleanly (keep Overpass rails & payphones!)
            GameObject artDress = GameObject.Find("Sector04_ArtDress");
            if (artDress != null)
            {
                List<GameObject> toDisable = new List<GameObject>();
                foreach (Transform ch in artDress.transform)
                {
                    string ln = ch.name.ToLowerInvariant();
                    if (ln.StartsWith("curb_") || ln.StartsWith("cw_") || ln.StartsWith("streetlamp") ||
                        ln.Contains("_plinth") || ln.Contains("_cornice") || ln.Contains("_belt") ||
                        ln.Contains("_corner") || ln.Contains("_hvac") || ln.Contains("_antenna") || ln.Contains("_beacon"))
                    {
                        toDisable.Add(ch.gameObject);
                    }
                }
                foreach (GameObject g in toDisable) UnityEngine.Object.DestroyImmediate(g);
            }
        }

        // =========================================================================
        // 3. ROADS, LANE MARKINGS, CROSSWALKS & STORM DRAINS
        // =========================================================================
        private static void BuildOuterGround(Transform parent, CityPalette pal)
        {
            GameObject g = MakeBox("OuterCity_Ground_1100x1100", parent, new Vector3(0f, -0.62f, 0f), new Vector3(1100f, 0.2f, 1100f), pal.OuterGround, false, false);
            g.GetComponent<Renderer>().receiveShadows = false;
        }

        private static void BuildRoadsAndMarkings(Transform parent, CityPalette pal)
        {
            Transform group = CreateGroup("Roads_And_Markings", parent);

            // Dedicated crisp asphalt road surfaces (no extra colliders -> silky smooth driving on Ground_Asphalt_160x160!)
            MakeBox("Road_Avenue_EW", group, new Vector3(0f, 0.011f, 0f), new Vector3(158f, 0.01f, 16f), pal.RoadEW, false, false);
            MakeBox("Road_Avenue_NS", group, new Vector3(0f, 0.013f, 0f), new Vector3(16f, 0.01f, 158f), pal.RoadNS, false, false);
            MakeBox("Road_Intersection_Center", group, new Vector3(0f, 0.016f, 0f), new Vector3(16.2f, 0.01f, 16.2f), pal.RoadInter, false, false);

            // Double yellow center lines (stopping cleanly before central intersection crosswalks)
            float[] doubleOff = { -0.22f, 0.22f };
            foreach (float o in doubleOff)
            {
                MakeBox($"Yellow_N_{o:0.00}", group, new Vector3(o, 0.024f, 45.5f), new Vector3(0.14f, 0.008f, 65f), pal.LineYellow, false, false);
                MakeBox($"Yellow_S_{o:0.00}", group, new Vector3(o, 0.024f, -45.5f), new Vector3(0.14f, 0.008f, 65f), pal.LineYellow, false, false);
                MakeBox($"Yellow_E_{o:0.00}", group, new Vector3(45.5f, 0.024f, o), new Vector3(65f, 0.008f, 0.14f), pal.LineYellow, false, false);
                MakeBox($"Yellow_W_{o:0.00}", group, new Vector3(-45.5f, 0.024f, o), new Vector3(65f, 0.008f, 0.14f), pal.LineYellow, false, false);
            }

            // White dashed lane dividers (2 lanes per direction: ±4m)
            float[] laneOffsets = { -4.0f, 4.0f };
            for (float d = 16f; d <= 74f; d += 7.5f)
            {
                foreach (float lo in laneOffsets)
                {
                    MakeBox("Dash_N", group, new Vector3(lo, 0.024f, d), new Vector3(0.14f, 0.008f, 3.2f), pal.LineWhite, false, false);
                    MakeBox("Dash_S", group, new Vector3(lo, 0.024f, -d), new Vector3(0.14f, 0.008f, 3.2f), pal.LineWhite, false, false);
                    MakeBox("Dash_E", group, new Vector3(d, 0.024f, lo), new Vector3(3.2f, 0.008f, 0.14f), pal.LineWhite, false, false);
                    MakeBox("Dash_W", group, new Vector3(-d, 0.024f, lo), new Vector3(3.2f, 0.008f, 0.14f), pal.LineWhite, false, false);
                }
            }

            // Crisp white stop bars (right-hand traffic lanes)
            MakeBox("StopBar_N", group, new Vector3(-4f, 0.025f, 12.2f), new Vector3(7.2f, 0.008f, 0.55f), pal.LineWhite, false, false);
            MakeBox("StopBar_S", group, new Vector3(4f, 0.025f, -12.2f), new Vector3(7.2f, 0.008f, 0.55f), pal.LineWhite, false, false);
            MakeBox("StopBar_E", group, new Vector3(12.2f, 0.025f, 4f), new Vector3(0.55f, 0.008f, 7.2f), pal.LineWhite, false, false);
            MakeBox("StopBar_W", group, new Vector3(-12.2f, 0.025f, -4f), new Vector3(0.55f, 0.008f, 7.2f), pal.LineWhite, false, false);

            // Zebra crosswalks at central intersection (±9.8m)
            for (int i = -5; i <= 5; i++)
            {
                float off = i * 1.35f;
                MakeBox("Crosswalk_N", group, new Vector3(off, 0.026f, 9.8f), new Vector3(0.62f, 0.008f, 3.0f), pal.LineWhite, false, false);
                MakeBox("Crosswalk_S", group, new Vector3(off, 0.026f, -9.8f), new Vector3(0.62f, 0.008f, 3.0f), pal.LineWhite, false, false);
                MakeBox("Crosswalk_E", group, new Vector3(9.8f, 0.026f, off), new Vector3(3.0f, 0.008f, 0.62f), pal.LineWhite, false, false);
                MakeBox("Crosswalk_W", group, new Vector3(-9.8f, 0.026f, off), new Vector3(3.0f, 0.008f, 0.62f), pal.LineWhite, false, false);
            }

            // Secondary mid-block crosswalks (±46m on N-S & E-W)
            for (int i = -5; i <= 5; i++)
            {
                float off = i * 1.35f;
                MakeBox("Crosswalk_MidN", group, new Vector3(off, 0.026f, 46f), new Vector3(0.62f, 0.008f, 2.8f), pal.LineWhite, false, false);
                MakeBox("Crosswalk_MidS", group, new Vector3(off, 0.026f, -46f), new Vector3(0.62f, 0.008f, 2.8f), pal.LineWhite, false, false);
                MakeBox("Crosswalk_MidE", group, new Vector3(46f, 0.026f, off), new Vector3(2.8f, 0.008f, 0.62f), pal.LineWhite, false, false);
                MakeBox("Crosswalk_MidW", group, new Vector3(-46f, 0.026f, off), new Vector3(2.8f, 0.008f, 0.62f), pal.LineWhite, false, false);
            }

            // Curbside metal storm drain grates
            Vector3[] drains =
            {
                new Vector3(-7.4f, 0.022f, -15f), new Vector3(7.4f, 0.022f, -15f),
                new Vector3(-7.4f, 0.022f,  15f), new Vector3(7.4f, 0.022f,  15f),
                new Vector3(-15f, 0.022f, -7.4f), new Vector3(15f, 0.022f, -7.4f),
                new Vector3(-15f, 0.022f,  7.4f), new Vector3(15f, 0.022f,  7.4f),
                new Vector3(-7.4f, 0.022f, -40f), new Vector3(7.4f, 0.022f, -40f),
                new Vector3(-7.4f, 0.022f,  40f), new Vector3(7.4f, 0.022f,  40f)
            };
            foreach (Vector3 dp in drains)
            {
                MakeBox("StormDrain", group, dp, new Vector3(0.85f, 0.015f, 0.85f), pal.Grate, false, false);
            }
        }

        // =========================================================================
        // 4. RAISED PEDESTRIAN PAVEMENTS (SIDEWALKS) & GRANITE CURBSTONES
        // =========================================================================
        private static void BuildPavementsAndCurbs(Transform parent, CityPalette pal)
        {
            Transform group = CreateGroup("Pedestrian_Pavements", parent);

            // Height = 0.14m -> crisp realistic curb step, easily walkable by Player & NavMesh NPCs and drivable by Sedan_1999!
            const float h = 0.14f;
            const float hy = h * 0.5f;
            const float swWidth = 5.8f; // Covers ±8.0m to ±13.8m along all 4 avenues

            // 4 Quadrant L-shaped sidewalks (inner avenue edges + outer corners)
            float[] sx = { -1f, 1f };
            float[] sz = { -1f, 1f };
            foreach (float ix in sx)
            {
                foreach (float iz in sz)
                {
                    string q = (iz > 0 ? "N" : "S") + (ix > 0 ? "E" : "W");

                    // Strip parallel to N-S avenue (x from 8.0 to 13.8, z from 8.0 to 78.0)
                    MakeBox($"Pavement_{q}_NS", group,
                        new Vector3(ix * (8.0f + swWidth * 0.5f), hy, iz * 43.0f),
                        new Vector3(swWidth, h, 70.0f), pal.PavementNS, true, false);

                    // Strip parallel to E-W avenue (x from 13.8 to 78.0, z from 8.0 to 13.8)
                    MakeBox($"Pavement_{q}_EW", group,
                        new Vector3(ix * 45.9f, hy, iz * (8.0f + swWidth * 0.5f)),
                        new Vector3(64.2f, h, swWidth), pal.PavementEW, true, false);

                    // Granite curbstones along road edge (slightly lighter, crisp lip)
                    MakeBox($"Curb_{q}_NS", group,
                        new Vector3(ix * 8.15f, hy + 0.008f, iz * 43.0f),
                        new Vector3(0.32f, h + 0.016f, 70.0f), pal.Curb, false, false);

                    MakeBox($"Curb_{q}_EW", group,
                        new Vector3(ix * 43.0f, hy + 0.008f, iz * 8.15f),
                        new Vector3(70.0f, h + 0.016f, 0.32f), pal.Curb, false, false);
                }
            }
        }

        // =========================================================================
        // 5. MATRIX-INSPIRED ARCHITECTURE (EXISTING + INNER + 360 SKYLINE)
        // =========================================================================
        private static void DressExistingSectorBuildings(Transform parent, CityPalette pal)
        {
            Transform group = CreateGroup("Upgraded_Sector_Buildings", parent);
            System.Random rng = new System.Random(1999);

            var upgrades = new (string name, int style, bool addRoofProps)[]
            {
                ("SW_Tower_Main",     0, true),
                ("SW_Alley_Slab",     4, true),
                ("SE_Block_North",    2, true),
                ("SE_Block_South",    3, true),
                ("NW_Relay_Building", 2, false), // Keep playable rooftop clear!
                ("NE_Overpass_Tower", 1, true)
            };

            foreach (var u in upgrades)
            {
                GameObject obj = GameObject.Find(u.name);
                if (obj == null) continue;

                Renderer r = obj.GetComponent<Renderer>();
                if (r != null) r.sharedMaterial = pal.Facades[u.style % pal.Facades.Length];

                Vector3 pos = obj.transform.position;
                Vector3 sz = obj.transform.localScale;
                float baseY = pos.y - sz.y * 0.5f;
                float topY = pos.y + sz.y * 0.5f;

                // Architectural plinth, cornice, corner pilasters & belt band
                AddArchitecturalTrim(group, u.name, pos, sz, baseY, topY, pal, u.addRoofProps, rng);
            }
        }

        private static void BuildInnerMatrixBuildings(Transform parent, CityPalette pal)
        {
            Transform group = CreateGroup("Matrix_Inner_Buildings", parent);
            System.Random rng = new System.Random(19990331);

            // Rich multi-part downtown towers placed inside open quadrant interiors
            // (100% clear of 16m roads, 5.8m sidewalks, spawn, car, payphones, SE gate, NW stairs, NE plaza/ramp)
            var specs = new (string name, float x, float z, float w, float h, float d, int style, bool antenna, bool canopy)[]
            {
                // SW Quadrant (behind spawn alley & west edge)
                ("Matrix_SW_Metacortex",   -67f, -66f, 16f, 44f, 16f, 0, true,  true),
                ("Matrix_SW_WestBank",     -68f, -34f, 14f, 30f, 18f, 3, false, true),
                ("Matrix_SW_SouthLoft",    -40f, -69f, 18f, 24f, 12f, 4, false, false),
                ("Matrix_SW_MidOffice",    -68f, -19f, 12f, 22f, 10f, 1, false, true),

                // SE Quadrant
                ("Matrix_SE_GraniteHQ",     68f, -24f, 14f, 48f, 18f, 1, true,  true),
                ("Matrix_SE_CornerTower",   67f, -62f, 16f, 34f, 18f, 0, true,  false),
                ("Matrix_SE_Limestone",     38f, -70f, 20f, 26f, 12f, 3, false, true),

                // NW Quadrant (framing NW Relay)
                ("Matrix_NW_GlassSpire",   -67f,  34f, 14f, 52f, 20f, 0, true,  true),
                ("Matrix_NW_BrickLoft",    -66f,  64f, 16f, 32f, 16f, 4, false, false),
                ("Matrix_NW_NorthAnnex",   -40f,  68f, 22f, 26f, 14f, 2, false, true),
                ("Matrix_NW_WestMid",      -68f,  19f, 12f, 24f, 10f, 5, false, false),

                // NE Quadrant (framing Concrete Plaza)
                ("Matrix_NE_CorpTower",     69f,  28f, 14f, 50f, 20f, 0, true,  true),
                ("Matrix_NE_GraniteBlock",  68f,  62f, 14f, 36f, 16f, 1, false, false),
                ("Matrix_NE_NorthLoft",     28f,  68f, 16f, 28f, 14f, 4, false, true)
            };

            foreach (var s in specs)
            {
                CreateMatrixBuilding(
                    group, s.name, new Vector3(s.x, 0f, s.z), s.w, s.h, s.d,
                    pal.Facades[s.style % pal.Facades.Length], pal,
                    withCollider: true, castShadows: true, addAntenna: s.antenna, addPodium: s.canopy, rng: rng);
            }
        }

        private static void ExpandPlayableGround()
        {
            GameObject ground = GameObject.Find("Ground_Asphalt_160x160");
            if (ground != null)
            {
                ground.transform.position = new Vector3(0f, -0.5f, 0f);
                ground.transform.localScale = new Vector3(360f, 1f, 360f);
                EditorUtility.SetDirty(ground);
            }

            // Hide old tight 160m perimeter containment walls so roads expand cleanly into the 4x4 grid
            string[] oldWalls = { "Perimeter_West", "Perimeter_East", "Perimeter_South", "Perimeter_North_Left", "Perimeter_North_Right" };
            foreach (string w in oldWalls)
            {
                GameObject go = GameObject.Find(w);
                if (go != null) go.SetActive(false);
            }
        }

        private static void DisableRoadObstacles()
        {
            // Temporarily disable speed bumps, intercept box truck, and road dampening barrier for clean free driving
            string[] obstacles = { "M6_SpeedBumps", "BoxTruck_TrafficBias", "PlayerDampeningZone_Volume" };
            foreach (string name in obstacles)
            {
                GameObject go = GameObject.Find(name);
                if (go != null)
                {
                    go.SetActive(false);
                    EditorUtility.SetDirty(go);
                }
            }

            foreach (TrafficBiasController tbc in UnityEngine.Object.FindObjectsByType<TrafficBiasController>())
            {
                tbc.enabled = false;
                EditorUtility.SetDirty(tbc);
            }
        }

        private static void BuildExpanded4x4CityDistrict(Transform parent, CityPalette pal)
        {
            Transform group = CreateGroup("Expanded_4x4_District", parent);
            System.Random rng = new System.Random(19990515);

            // Extend central avenues (x=0, z=0) from ±79 out to ±172 and add outer avenues at ±92 (16m wide)
            float[] extStarts = { -172f, 79f };
            foreach (float s in extStarts)
            {
                float mid = s + 46.5f;
                MakeBox("Road_Ext_NS", group, new Vector3(0f, 0.013f, mid), new Vector3(16f, 0.01f, 93f), pal.RoadNS, false, false);
                MakeBox("Road_Ext_EW", group, new Vector3(mid, 0.011f, 0f), new Vector3(93f, 0.01f, 16f), pal.RoadEW, false, false);
            }

            float[] outerAxes = { -92f, 92f };
            foreach (float ax in outerAxes)
            {
                MakeBox($"Road_Outer_NS_{ax:0}", group, new Vector3(ax, 0.012f, 0f), new Vector3(16f, 0.01f, 344f), pal.RoadNS, false, false);
                MakeBox($"Road_Outer_EW_{ax:0}", group, new Vector3(0f, 0.010f, ax), new Vector3(344f, 0.01f, 16f), pal.RoadEW, false, false);
            }

            // Intersection aprons + zebra crosswalks + traffic lights at the 8 new intersections
            float[] allAxes = { -92f, 0f, 92f };
            foreach (float ix in allAxes)
            {
                foreach (float iz in allAxes)
                {
                    if (Mathf.Approximately(ix, 0f) && Mathf.Approximately(iz, 0f)) continue;
                    MakeBox($"Inter_{ix:0}_{iz:0}", group, new Vector3(ix, 0.016f, iz), new Vector3(16.2f, 0.01f, 16.2f), pal.RoadInter, false, false);

                    for (int i = -4; i <= 4; i++)
                    {
                        float off = i * 1.55f;
                        MakeBox("CW", group, new Vector3(ix + off, 0.025f, iz + 9.6f), new Vector3(0.62f, 0.008f, 2.8f), pal.LineWhite, false, false);
                        MakeBox("CW", group, new Vector3(ix + off, 0.025f, iz - 9.6f), new Vector3(0.62f, 0.008f, 2.8f), pal.LineWhite, false, false);
                        MakeBox("CW", group, new Vector3(ix + 9.6f, 0.025f, iz + off), new Vector3(2.8f, 0.008f, 0.62f), pal.LineWhite, false, false);
                        MakeBox("CW", group, new Vector3(ix - 9.6f, 0.025f, iz + off), new Vector3(2.8f, 0.008f, 0.62f), pal.LineWhite, false, false);
                    }

                    // Diagonal pair of traffic signals per outer intersection
                    CreateTrafficSignal(group, $"Sig_{ix:0}_{iz:0}_A", new Vector3(ix - 9.0f, 0.14f, iz - 9.0f), 0f, pal);
                    CreateTrafficSignal(group, $"Sig_{ix:0}_{iz:0}_B", new Vector3(ix + 9.0f, 0.14f, iz + 9.0f), 180f, pal);
                }
            }

            // Double-yellow center lines on the outer avenues (stopping before each intersection)
            float[] segCenters = { -137f, -46f, 46f, 137f };
            float[] segLengths = { 66f, 68f, 68f, 66f };
            float[] dOff = { -0.22f, 0.22f };
            for (int si = 0; si < segCenters.Length; si++)
            {
                float sc = segCenters[si];
                float sl = segLengths[si];
                foreach (float ax in outerAxes)
                {
                    foreach (float o in dOff)
                    {
                        MakeBox("YL", group, new Vector3(ax + o, 0.023f, sc), new Vector3(0.14f, 0.008f, sl), pal.LineYellow, false, false);
                        MakeBox("YL", group, new Vector3(sc, 0.023f, ax + o), new Vector3(sl, 0.008f, 0.14f), pal.LineYellow, false, false);
                    }
                }
                // Central avenue outer segments (-137 and +137)
                if (si == 0 || si == 3)
                {
                    foreach (float o in dOff)
                    {
                        MakeBox("YL", group, new Vector3(o, 0.023f, sc), new Vector3(0.14f, 0.008f, sl), pal.LineYellow, false, false);
                        MakeBox("YL", group, new Vector3(sc, 0.023f, o), new Vector3(sl, 0.008f, 0.14f), pal.LineYellow, false, false);
                    }
                }
            }

            // Low outer perimeter guard curbs at ±176m (keeps car inside the 4x4 city while Neo can fly freely above!)
            MakeBox("OuterBarrier_N", group, new Vector3(0f, 0.6f, 176f), new Vector3(356f, 1.2f, 1.8f), pal.StoneTrim, true, false);
            MakeBox("OuterBarrier_S", group, new Vector3(0f, 0.6f, -176f), new Vector3(356f, 1.2f, 1.8f), pal.StoneTrim, true, false);
            MakeBox("OuterBarrier_E", group, new Vector3(176f, 0.6f, 0f), new Vector3(1.8f, 1.2f, 356f), pal.StoneTrim, true, false);
            MakeBox("OuterBarrier_W", group, new Vector3(-176f, 0.6f, 0f), new Vector3(1.8f, 1.2f, 356f), pal.StoneTrim, true, false);

            // Populate the 12 new outer playable blocks around the 4 central Sector_04 blocks!
            // Block intervals: [-172..-100], [-84..-8], [8..84], [100..172]
            var blockRanges = new (float min, float max)[]
            {
                (-170f, -100f),
                (-84f, -8f),
                (8f, 84f),
                (100f, 170f)
            };

            const float swH = 0.14f;
            int bIdx = 0;
            for (int bx = 0; bx < 4; bx++)
            {
                for (int bz = 0; bz < 4; bz++)
                {
                    // Skip the 4 original central Sector_04 blocks (already detailed with gameplay landmarks!)
                    if ((bx == 1 || bx == 2) && (bz == 1 || bz == 2)) continue;

                    float minX = blockRanges[bx].min;
                    float maxX = blockRanges[bx].max;
                    float minZ = blockRanges[bz].min;
                    float maxZ = blockRanges[bz].max;
                    float bw = maxX - minX;
                    float bd = maxZ - minZ;
                    float cx = (minX + maxX) * 0.5f;
                    float cz = (minZ + maxZ) * 0.5f;

                    // Full raised tiled-concrete block pavement pad (with collider for landing/walking)
                    MakeBox($"BlockPad_{bx}_{bz}", group, new Vector3(cx, swH * 0.5f, cz), new Vector3(bw, swH, bd), pal.PavementNS, true, false);

                    // 4 crisp granite curbstones framing the block
                    MakeBox("BCurb", group, new Vector3(cx, swH * 0.5f + 0.008f, minZ + 0.16f), new Vector3(bw, swH + 0.016f, 0.32f), pal.Curb, false, false);
                    MakeBox("BCurb", group, new Vector3(cx, swH * 0.5f + 0.008f, maxZ - 0.16f), new Vector3(bw, swH + 0.016f, 0.32f), pal.Curb, false, false);
                    MakeBox("BCurb", group, new Vector3(minX + 0.16f, swH * 0.5f + 0.008f, cz), new Vector3(0.32f, swH + 0.016f, bd), pal.Curb, false, false);
                    MakeBox("BCurb", group, new Vector3(maxX - 0.16f, swH * 0.5f + 0.008f, cz), new Vector3(0.32f, swH + 0.016f, bd), pal.Curb, false, false);

                    // 2 streetlamps + 2 urban trees on the inner-facing sidewalk edge of each outer block
                    float edgeX = cx < 0 ? maxX - 1.2f : minX + 1.2f;
                    float edgeZ = cz < 0 ? maxZ - 1.2f : minZ + 1.2f;
                    if (bx == 0 || bx == 3)
                    {
                        float yaw = cx < 0 ? 90f : -90f;
                        CreateStreetlamp(group, $"ExtLamp_{bIdx}_A", new Vector3(edgeX, swH, cz - 14f), yaw, pal);
                        CreateStreetlamp(group, $"ExtLamp_{bIdx}_B", new Vector3(edgeX, swH, cz + 14f), yaw, pal);
                        CreateUrbanTree(group, $"ExtTree_{bIdx}", new Vector3(edgeX + (cx < 0 ? -1.4f : 1.4f), swH, cz), pal, rng);
                    }
                    else
                    {
                        float yaw = cz < 0 ? 0f : 180f;
                        CreateStreetlamp(group, $"ExtLamp_{bIdx}_A", new Vector3(cx - 14f, swH, edgeZ), yaw, pal);
                        CreateStreetlamp(group, $"ExtLamp_{bIdx}_B", new Vector3(cx + 14f, swH, edgeZ), yaw, pal);
                        CreateUrbanTree(group, $"ExtTree_{bIdx}", new Vector3(cx, swH, edgeZ + (cz < 0 ? -1.4f : 1.4f)), pal, rng);
                    }

                    // Place 2-3 varied Matrix skyscrapers/mid-rises inside the block (leaving generous 5m sidewalk margins)
                    int layout = (bx + bz) % 2;
                    if (layout == 0)
                    {
                        // Hero tall tower + twin lower annex
                        float tw = bw * 0.44f;
                        float td = bd * 0.72f;
                        float th = Mathf.Lerp(46f, 88f, (float)rng.NextDouble());
                        float tx = cx - bw * 0.18f;
                        if (!(Mathf.Abs(tx) < 22f && cz > 88f && cz < 130f))
                        {
                            CreateMatrixBuilding(group, $"ExtTower_{bIdx}_Main", new Vector3(tx, swH, cz), tw, th, td,
                                pal.Facades[rng.Next(pal.Facades.Length)], pal, true, false, th > 58f, true, rng);
                        }

                        float aw = bw * 0.30f;
                        float ad = bd * 0.34f;
                        float ax = cx + bw * 0.24f;
                        CreateMatrixBuilding(group, $"ExtTower_{bIdx}_A", new Vector3(ax, swH, cz - bd * 0.19f), aw, Mathf.Lerp(24f, 44f, (float)rng.NextDouble()), ad,
                            pal.Facades[rng.Next(pal.Facades.Length)], pal, true, false, false, true, rng);
                        CreateMatrixBuilding(group, $"ExtTower_{bIdx}_B", new Vector3(ax, swH, cz + bd * 0.19f), aw, Mathf.Lerp(28f, 54f, (float)rng.NextDouble()), ad,
                            pal.Facades[rng.Next(pal.Facades.Length)], pal, true, false, rng.NextDouble() > 0.5, true, rng);
                    }
                    else
                    {
                        // Two broad corporate skyscrapers separated by a narrow pedestrian alley
                        float w1 = bw * 0.74f;
                        float d1 = bd * 0.34f;
                        CreateMatrixBuilding(group, $"ExtBlock_{bIdx}_S", new Vector3(cx, swH, cz - bd * 0.20f), w1, Mathf.Lerp(32f, 68f, (float)rng.NextDouble()), d1,
                            pal.Facades[rng.Next(pal.Facades.Length)], pal, true, false, rng.NextDouble() > 0.45, true, rng);
                        CreateMatrixBuilding(group, $"ExtBlock_{bIdx}_N", new Vector3(cx, swH, cz + bd * 0.20f), w1, Mathf.Lerp(38f, 82f, (float)rng.NextDouble()), d1,
                            pal.Facades[rng.Next(pal.Facades.Length)], pal, true, false, rng.NextDouble() > 0.45, true, rng);
                    }

                    bIdx++;
                }
            }
        }

        private static void BuildOuterMatrixSkyline(Transform parent, CityPalette pal)
        {
            Transform group = CreateGroup("Matrix_Downtown_Skyline", parent);
            System.Random rng = new System.Random(2099);

            Vector3 sunDir = -(Quaternion.Euler(36f, -38f, 0f) * Vector3.forward);
            Vector2 toSun = new Vector2(sunDir.x, sunDir.z).normalized;

            int idx = 0;
            for (int ring = 0; ring < 2; ring++)
            {
                int count = ring == 0 ? 34 : 34;
                float minDist = ring == 0 ? 198f : 268f;
                float maxDist = ring == 0 ? 242f : 365f;

                for (int i = 0; i < count; i++)
                {
                    float angle = (i / (float)count) * Mathf.PI * 2f + (float)(rng.NextDouble() - 0.5) * 0.13f;
                    float dist = Mathf.Lerp(minDist, maxDist, (float)rng.NextDouble());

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
                        ? Mathf.Lerp(38f, 88f, (float)rng.NextDouble())
                        : Mathf.Lerp(64f, 152f, (float)rng.NextDouble());

                    // Keep a low skyline window along the sun azimuth so sunlight & sun disc shine freely
                    Vector2 toBldg = new Vector2(x, z).normalized;
                    if (Vector2.Dot(toBldg, toSun) > 0.90f)
                    {
                        h *= 0.48f;
                    }

                    int style = rng.Next(pal.Facades.Length);
                    bool spire = h > 80f && rng.NextDouble() > 0.40;
                    CreateMatrixBuilding(
                        group, $"Skyline_Tower_{idx:00}", new Vector3(x, 0f, z), w, h, d,
                        pal.Facades[style], pal,
                        withCollider: false, castShadows: false, addAntenna: spire, addPodium: false, rng: rng);
                    idx++;
                }
            }
        }

        private static void CreateMatrixBuilding(
            Transform parent,
            string name,
            Vector3 basePos,
            float w,
            float h,
            float d,
            Material facade,
            CityPalette pal,
            bool withCollider,
            bool castShadows,
            bool addAntenna,
            bool addPodium,
            System.Random rng)
        {
            Transform root = CreateGroup(name, parent);
            root.position = basePos;

            float lobbyH = (addPodium && h > 18f) ? 4.4f : 0f;
            if (lobbyH > 0f)
            {
                // Recessed dark glazed lobby core + stone structural colonnade columns + steel awning
                MakeBox("LobbyCore", root, new Vector3(0f, lobbyH * 0.5f, 0f), new Vector3(w - 0.6f, lobbyH, d - 0.6f), pal.LobbyGlass, withCollider, castShadows);
                // Warm/emerald illuminated interior lobby strip
                MakeBox("LobbyGlow", root, new Vector3(0f, lobbyH * 0.42f, 0f), new Vector3(w - 0.52f, 1.3f, d - 0.52f), pal.LobbyLit, false, false);

                // Structural podium corner & mid columns
                float hx = w * 0.5f - 0.25f;
                float hz = d * 0.5f - 0.25f;
                float[] cx = { -hx, 0f, hx };
                float[] cz = { -hz, 0f, hz };
                foreach (float px in cx)
                {
                    foreach (float pz in cz)
                    {
                        if (Mathf.Approximately(px, 0f) && Mathf.Approximately(pz, 0f)) continue;
                        MakeBox("Col", root, new Vector3(px, lobbyH * 0.5f, pz), new Vector3(0.75f, lobbyH, 0.75f), pal.StoneTrim, false, false);
                    }
                }

                // Projecting steel entrance canopy & podium cornice
                MakeBox("PodiumCornice", root, new Vector3(0f, lobbyH + 0.35f, 0f), new Vector3(w + 0.9f, 0.7f, d + 0.9f), pal.StoneTrim, false, false);
                MakeBox("SteelCanopy", root, new Vector3(0f, 3.3f, 0f), new Vector3(w + 1.4f, 0.22f, d + 1.4f), pal.DarkSteel, false, false);
            }

            // Main tower shaft
            float shaftH = h - lobbyH;
            MakeBox("Shaft", root, new Vector3(0f, lobbyH + shaftH * 0.5f, 0f), new Vector3(w, shaftH, d), facade, withCollider, castShadows);

            // Expressive corner pilasters & mid-height architectural belt on inner buildings
            if (withCollider)
            {
                float px = w * 0.5f;
                float pz = d * 0.5f;
                MakeBox("Pilaster_FL", root, new Vector3(-px, lobbyH + shaftH * 0.5f, pz), new Vector3(0.85f, shaftH, 0.85f), pal.StoneTrim, false, false);
                MakeBox("Pilaster_FR", root, new Vector3(px, lobbyH + shaftH * 0.5f, pz), new Vector3(0.85f, shaftH, 0.85f), pal.StoneTrim, false, false);
                MakeBox("Pilaster_BL", root, new Vector3(-px, lobbyH + shaftH * 0.5f, -pz), new Vector3(0.85f, shaftH, 0.85f), pal.StoneTrim, false, false);
                MakeBox("Pilaster_BR", root, new Vector3(px, lobbyH + shaftH * 0.5f, -pz), new Vector3(0.85f, shaftH, 0.85f), pal.StoneTrim, false, false);

                if (h > 26f)
                {
                    MakeBox("BeltCourse", root, new Vector3(0f, lobbyH + shaftH * 0.52f, 0f), new Vector3(w + 0.55f, 0.65f, d + 0.55f), pal.StoneTrim, false, false);
                }
            }

            // Corporate stepped upper tier on tall skyscrapers
            float topY = h;
            float topW = w;
            float topD = d;
            if (h > 38f && rng.NextDouble() > 0.30)
            {
                float tierH = Mathf.Lerp(7f, h * 0.24f, (float)rng.NextDouble());
                float tierW = w * 0.72f;
                float tierD = d * 0.72f;
                AddRoofParapet(root, "MidRoof", 0f, topY, 0f, w, d, pal);
                MakeBox("UpperTier", root, new Vector3(0f, topY + tierH * 0.5f, 0f), new Vector3(tierW, tierH, tierD), facade, false, castShadows);
                topY += tierH;
                topW = tierW;
                topD = tierD;
            }

            AddRoofParapet(root, "TopRoof", 0f, topY, 0f, topW, topD, pal);
            AddRooftopEquipment(root, name, 0f, topY + 0.5f, 0f, topW, topD, pal, rng, addAntenna);
        }

        private static void AddArchitecturalTrim(Transform parent, string name, Vector3 pos, Vector3 sz, float baseY, float topY, CityPalette pal, bool addRoofProps, System.Random rng)
        {
            MakeBox($"{name}_Plinth", parent, new Vector3(pos.x, baseY + 1.4f, pos.z), new Vector3(sz.x + 0.8f, 2.8f, sz.z + 0.8f), pal.StoneTrim, false, false);
            MakeBox($"{name}_LobbyGlass", parent, new Vector3(pos.x, baseY + 1.5f, pos.z), new Vector3(sz.x + 0.88f, 1.8f, sz.z + 0.88f), pal.LobbyGlass, false, false);
            if (sz.y >= 14f)
            {
                MakeBox($"{name}_Belt", parent, new Vector3(pos.x, pos.y, pos.z), new Vector3(sz.x + 0.65f, 0.7f, sz.z + 0.65f), pal.StoneTrim, false, false);
            }

            float[] sx = { -sz.x * 0.5f, sz.x * 0.5f };
            float[] szz = { -sz.z * 0.5f, sz.z * 0.5f };
            foreach (float ox in sx)
            {
                foreach (float oz in szz)
                {
                    MakeBox($"{name}_Pilaster", parent, new Vector3(pos.x + ox, pos.y, pos.z + oz), new Vector3(1.05f, sz.y + 0.3f, 1.05f), pal.StoneTrim, false, false);
                }
            }

            if (addRoofProps)
            {
                AddRoofParapet(parent, $"{name}_Roof", pos.x, topY, pos.z, sz.x, sz.z, pal);
                AddRooftopEquipment(parent, name, pos.x, topY + 0.5f, pos.z, sz.x, sz.z, pal, rng, addAntenna: true);
            }
        }

        private static void AddRoofParapet(Transform parent, string prefix, float cx, float topY, float cz, float w, float d, CityPalette pal)
        {
            // Recessed tar-gravel roof deck (with collider so Neo can land cleanly on every skyscraper roof!)
            bool playable = parent != null && !parent.name.StartsWith("Skyline_");
            MakeBox($"{prefix}_TarDeck", parent, new Vector3(cx, topY + 0.08f, cz), new Vector3(w + 0.4f, 0.16f, d + 0.4f), pal.RoofGravel, playable, false);

            // 4 distinct perimeter parapet walls framing a realistic recessed rooftop
            const float wallH = 1.05f;
            const float wallT = 0.55f;
            float wy = topY + wallH * 0.5f;
            MakeBox($"{prefix}_ParN", parent, new Vector3(cx, wy, cz + d * 0.5f + 0.08f), new Vector3(w + 0.7f, wallH, wallT), pal.StoneTrim, false, false);
            MakeBox($"{prefix}_ParS", parent, new Vector3(cx, wy, cz - d * 0.5f - 0.08f), new Vector3(w + 0.7f, wallH, wallT), pal.StoneTrim, false, false);
            MakeBox($"{prefix}_ParE", parent, new Vector3(cx + w * 0.5f + 0.08f, wy, cz), new Vector3(wallT, wallH, d + 0.7f), pal.StoneTrim, false, false);
            MakeBox($"{prefix}_ParW", parent, new Vector3(cx - w * 0.5f - 0.08f, wy, cz), new Vector3(wallT, wallH, d + 0.7f), pal.StoneTrim, false, false);
        }

        private static void AddRooftopEquipment(Transform parent, string prefix, float cx, float baseY, float cz, float w, float d, CityPalette pal, System.Random rng, bool addAntenna)
        {
            // Lower baseY to sit directly on the recessed tar-gravel deck
            float deckY = baseY - 0.34f;
            bool isLarge = w >= 16f && d >= 16f;
            bool addHelipad = isLarge && rng.NextDouble() > 0.58;

            // 1. Elevator penthouse / stairhouse with recessed steel access door
            float pw = Mathf.Clamp(w * 0.24f, 2.4f, 5.8f);
            float pd = Mathf.Clamp(d * 0.24f, 2.4f, 5.8f);
            float ph = Mathf.Lerp(2.4f, 4.2f, (float)rng.NextDouble());
            float px = cx + (addHelipad ? -w * 0.28f : (float)(rng.NextDouble() - 0.5) * (w - pw) * 0.48f);
            float pz = cz + (addHelipad ? -d * 0.28f : (float)(rng.NextDouble() - 0.5) * (d - pd) * 0.48f);
            MakeBox($"{prefix}_Penthouse", parent, new Vector3(px, deckY + ph * 0.5f, pz), new Vector3(pw, ph, pd), pal.StoneTrim, false, false);
            MakeBox($"{prefix}_Door", parent, new Vector3(px, deckY + 1.05f, pz + pd * 0.5f + 0.03f), new Vector3(1.0f, 2.0f, 0.08f), pal.DarkSteel, false, false);

            // 2. Center feature: Helipad OR Solar Panel Array OR Glass Skylight Atrium
            if (addHelipad)
            {
                float hx = cx + w * 0.08f;
                float hz = cz + d * 0.08f;
                float pad = Mathf.Min(9.5f, Mathf.Min(w, d) * 0.50f);
                MakeBox($"{prefix}_Helipad", parent, new Vector3(hx, deckY + 0.12f, hz), new Vector3(pad, 0.22f, pad), pal.BinDark, false, false);
                // Bold yellow "H" marking
                float hs = pad * 0.52f;
                MakeBox($"{prefix}_H_L", parent, new Vector3(hx - hs * 0.34f, deckY + 0.25f, hz), new Vector3(pad * 0.10f, 0.04f, hs), pal.LineYellow, false, false);
                MakeBox($"{prefix}_H_R", parent, new Vector3(hx + hs * 0.34f, deckY + 0.25f, hz), new Vector3(pad * 0.10f, 0.04f, hs), pal.LineYellow, false, false);
                MakeBox($"{prefix}_H_M", parent, new Vector3(hx, deckY + 0.25f, hz), new Vector3(hs * 0.72f, 0.04f, pad * 0.10f), pal.LineYellow, false, false);
                // 4 corner glowing green perimeter marker lights
                float co = pad * 0.44f;
                MakeBox($"{prefix}_HL1", parent, new Vector3(hx - co, deckY + 0.28f, hz - co), new Vector3(0.45f, 0.16f, 0.45f), pal.SignalGreen, false, false);
                MakeBox($"{prefix}_HL2", parent, new Vector3(hx + co, deckY + 0.28f, hz - co), new Vector3(0.45f, 0.16f, 0.45f), pal.SignalGreen, false, false);
                MakeBox($"{prefix}_HL3", parent, new Vector3(hx - co, deckY + 0.28f, hz + co), new Vector3(0.45f, 0.16f, 0.45f), pal.SignalGreen, false, false);
                MakeBox($"{prefix}_HL4", parent, new Vector3(hx + co, deckY + 0.28f, hz + co), new Vector3(0.45f, 0.16f, 0.45f), pal.SignalGreen, false, false);
            }
            else if (w >= 13f && d >= 13f && rng.NextDouble() > 0.52)
            {
                // Tilted solar panel array (2x2 or 3x2 dark glass racks)
                int cols = w > 18f ? 3 : 2;
                float sxBase = cx + (px < cx ? w * 0.12f : -w * 0.12f);
                for (int r = 0; r < 2; r++)
                {
                    for (int c = 0; c < cols; c++)
                    {
                        float ox = sxBase + (c - (cols - 1) * 0.5f) * 2.5f;
                        float oz = cz + (r - 0.5f) * 2.2f;
                        GameObject panel = MakeBox($"{prefix}_Solar_{r}_{c}", parent, new Vector3(ox, deckY + 0.65f, oz), new Vector3(2.1f, 0.10f, 1.5f), pal.LobbyGlass, false, false);
                        panel.transform.localRotation = Quaternion.Euler(24f, 0f, 0f);
                    }
                }
            }
            else if (w >= 12f && d >= 12f && rng.NextDouble() > 0.45)
            {
                // Raised glass skylight atrium with soft glowing interior
                float sw = Mathf.Clamp(w * 0.34f, 3.5f, 7.5f);
                float sd = Mathf.Clamp(d * 0.30f, 3.0f, 6.5f);
                float sx = cx + (px < cx ? w * 0.14f : -w * 0.14f);
                MakeBox($"{prefix}_SkylightFrame", parent, new Vector3(sx, deckY + 0.55f, cz), new Vector3(sw + 0.4f, 1.1f, sd + 0.4f), pal.DarkSteel, false, false);
                MakeBox($"{prefix}_SkylightGlass", parent, new Vector3(sx, deckY + 1.12f, cz), new Vector3(sw, 0.12f, sd), pal.LobbyLit, false, false);
            }

            // 3. Paired HVAC cooling tower units with dark recessed fan grilles + silver ductwork pipe
            int hvacCount = rng.Next(2, 4);
            for (int i = 0; i < hvacCount; i++)
            {
                float hw = Mathf.Lerp(1.5f, 2.8f, (float)rng.NextDouble());
                float hd = Mathf.Lerp(1.3f, 2.4f, (float)rng.NextDouble());
                float hh = Mathf.Lerp(0.95f, 1.65f, (float)rng.NextDouble());
                float hx = cx + (addHelipad ? -w * 0.32f + i * 2.2f : (float)(rng.NextDouble() - 0.5) * (w - hw) * 0.65f);
                float hz = cz + (addHelipad ? d * 0.30f : (float)(rng.NextDouble() - 0.5) * (d - hd) * 0.65f);
                hx = Mathf.Clamp(hx, cx - w * 0.40f, cx + w * 0.40f);
                hz = Mathf.Clamp(hz, cz - d * 0.40f, cz + d * 0.40f);
                MakeBox($"{prefix}_HVAC_{i}", parent, new Vector3(hx, deckY + hh * 0.5f, hz), new Vector3(hw, hh, hd), pal.DarkSteel, false, false);
                MakeBox($"{prefix}_Fan_{i}", parent, new Vector3(hx, deckY + hh + 0.04f, hz), new Vector3(hw * 0.66f, 0.06f, hd * 0.66f), pal.BinDark, false, false);
                if (i == 0)
                {
                    // Horizontal metal duct connecting HVAC toward penthouse
                    Vector3 a = new Vector3(hx, deckY + 0.55f, hz);
                    Vector3 b = new Vector3(px, deckY + 0.55f, pz);
                    float dist = Vector3.Distance(a, b);
                    if (dist > 1.5f && dist < 14f)
                    {
                        GameObject duct = MakeBox($"{prefix}_Duct", parent, (a + b) * 0.5f, new Vector3(0.45f, 0.40f, dist), pal.Curb, false, false);
                        duct.transform.localRotation = Quaternion.LookRotation((b - a).normalized, Vector3.up);
                    }
                }
            }

            // 4. Satellite dish on a steel mast
            if (rng.NextDouble() > 0.42 && w > 10f)
            {
                float dx = cx + (px < cx ? -w * 0.34f : w * 0.34f);
                float dz = cz + (pz < cz ? d * 0.32f : -d * 0.32f);
                MakeBox($"{prefix}_DishMast", parent, new Vector3(dx, deckY + 0.9f, dz), new Vector3(0.18f, 1.8f, 0.18f), pal.DarkSteel, false, false);
                GameObject dish = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                dish.name = $"{prefix}_SatDish";
                dish.transform.SetParent(parent, false);
                dish.transform.localPosition = new Vector3(dx, deckY + 1.95f, dz);
                dish.transform.localRotation = Quaternion.Euler(48f, (float)(rng.NextDouble() * 360.0), 0f);
                dish.transform.localScale = new Vector3(1.65f, 0.14f, 1.65f);
                UnityEngine.Object.DestroyImmediate(dish.GetComponent<Collider>());
                Renderer dr = dish.GetComponent<Renderer>();
                dr.sharedMaterial = pal.Curb;
                dr.shadowCastingMode = ShadowCastingMode.Off;
            }

            // 5. Classic wooden water tower on steel trestle
            if (!addHelipad && rng.NextDouble() > 0.58 && w > 12f)
            {
                float wx = cx + (float)(rng.NextDouble() - 0.5) * (w - 5f) * 0.48f;
                float wz = cz + (float)(rng.NextDouble() - 0.5) * (d - 5f) * 0.48f;
                MakeBox($"{prefix}_Trestle", parent, new Vector3(wx, deckY + 1.0f, wz), new Vector3(2.2f, 2.0f, 2.2f), pal.DarkSteel, false, false);
                GameObject tank = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                tank.name = $"{prefix}_WaterTank";
                tank.transform.SetParent(parent, false);
                tank.transform.localPosition = new Vector3(wx, deckY + 3.6f, wz);
                tank.transform.localScale = new Vector3(3.0f, 1.65f, 3.0f);
                UnityEngine.Object.DestroyImmediate(tank.GetComponent<Collider>());
                Renderer tr = tank.GetComponent<Renderer>();
                tr.sharedMaterial = pal.WoodBench;
                tr.shadowCastingMode = ShadowCastingMode.Off;
            }

            // 6. Tall radio spire with red aviation beacon
            if (addAntenna)
            {
                float ah = Mathf.Lerp(10f, 22f, (float)rng.NextDouble());
                MakeBox($"{prefix}_Spire", parent, new Vector3(px, deckY + ph + ah * 0.5f, pz), new Vector3(0.28f, ah, 0.28f), pal.DarkSteel, false, false);
                MakeBox($"{prefix}_Beacon", parent, new Vector3(px, deckY + ph + ah + 0.35f, pz), new Vector3(0.62f, 0.62f, 0.62f), pal.SignalRed, false, false);
            }
        }

        // =========================================================================
        // 6. REALISTIC URBAN STREET TREES IN IRON GRATES
        // =========================================================================
        private static void BuildStreetTrees(Transform parent, CityPalette pal)
        {
            Transform group = CreateGroup("Street_Trees", parent);
            System.Random rng = new System.Random(777);

            // Placed neatly along the outer pavement belt (±9.6m from road center), spaced clear of
            // crosswalks, corners, streetlamps, payphones, and driveway entries!
            Vector3[] treeCoords =
            {
                // Along N-S avenue pavements
                new Vector3(-9.7f, 0.14f, -26f), new Vector3(-9.7f, 0.14f, -54f), new Vector3(-9.7f, 0.14f, -68f),
                new Vector3( 9.7f, 0.14f, -26f), new Vector3( 9.7f, 0.14f, -54f), new Vector3( 9.7f, 0.14f, -68f),
                new Vector3(-9.7f, 0.14f,  26f), new Vector3(-9.7f, 0.14f,  54f), new Vector3(-9.7f, 0.14f,  68f),
                new Vector3( 9.7f, 0.14f,  26f), new Vector3( 9.7f, 0.14f,  54f), new Vector3( 9.7f, 0.14f,  68f),

                // Along E-W avenue pavements
                new Vector3(-28f, 0.14f, -9.7f), new Vector3(-54f, 0.14f, -9.7f), new Vector3(-68f, 0.14f, -9.7f),
                new Vector3( 28f, 0.14f, -9.7f), new Vector3( 54f, 0.14f, -9.7f), new Vector3( 68f, 0.14f, -9.7f),
                new Vector3(-32f, 0.14f,  9.7f), new Vector3(-54f, 0.14f,  9.7f), new Vector3(-68f, 0.14f,  9.7f),
                new Vector3( 28f, 0.14f,  9.7f), new Vector3( 54f, 0.14f,  9.7f), new Vector3( 68f, 0.14f,  9.7f)
            };

            for (int i = 0; i < treeCoords.Length; i++)
            {
                CreateUrbanTree(group, $"UrbanTree_{i:00}", treeCoords[i], pal, rng);
            }
        }

        private static void CreateUrbanTree(Transform parent, string name, Vector3 pos, CityPalette pal, System.Random rng)
        {
            Transform root = CreateGroup(name, parent);
            root.position = pos;
            root.rotation = Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f);

            // Recessed iron tree grate flush on pavement
            MakeBox("TreeGrate", root, new Vector3(0f, 0.015f, 0f), new Vector3(1.65f, 0.03f, 1.65f), pal.Grate, false, false);

            float scale = Mathf.Lerp(0.88f, 1.18f, (float)rng.NextDouble());
            float trunkH = 2.9f * scale;

            // Main bark trunk (thin capsule collider so player/car can't walk straight through trunk)
            GameObject trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            trunk.name = "Trunk";
            trunk.transform.SetParent(root, false);
            trunk.transform.localPosition = new Vector3(0f, trunkH * 0.5f, 0f);
            trunk.transform.localScale = new Vector3(0.32f * scale, trunkH * 0.5f, 0.32f * scale);
            Renderer tr = trunk.GetComponent<Renderer>();
            tr.sharedMaterial = pal.Bark;
            tr.shadowCastingMode = ShadowCastingMode.On;

            // 3 angled primary branches
            for (int b = 0; b < 3; b++)
            {
                float ang = b * 120f + (float)(rng.NextDouble() * 25.0);
                GameObject br = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                br.name = $"Branch_{b}";
                br.transform.SetParent(root, false);
                br.transform.localPosition = Quaternion.Euler(0f, ang, 0f) * new Vector3(0.38f * scale, trunkH * 0.88f, 0f);
                br.transform.localRotation = Quaternion.Euler(0f, ang, -34f);
                br.transform.localScale = new Vector3(0.14f * scale, 0.85f * scale, 0.14f * scale);
                UnityEngine.Object.DestroyImmediate(br.GetComponent<Collider>());
                Renderer brR = br.GetComponent<Renderer>();
                brR.sharedMaterial = pal.Bark;
                brR.shadowCastingMode = ShadowCastingMode.Off;
            }

            // Organic 6-cluster asymmetric foliage canopy (muted realistic urban greens)
            Vector3[] clusterOffsets =
            {
                new Vector3( 0.00f,  1.25f,  0.00f),
                new Vector3( 0.95f,  0.65f,  0.35f),
                new Vector3(-0.92f,  0.58f,  0.42f),
                new Vector3( 0.20f,  0.62f, -0.95f),
                new Vector3(-0.35f,  0.98f, -0.55f),
                new Vector3( 0.45f,  1.05f,  0.65f)
            };
            float[] clusterRadii = { 2.35f, 1.85f, 1.80f, 1.85f, 1.65f, 1.60f };

            for (int c = 0; c < clusterOffsets.Length; c++)
            {
                GameObject leaf = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                leaf.name = $"Canopy_{c}";
                leaf.transform.SetParent(root, false);
                leaf.transform.localPosition = new Vector3(0f, trunkH, 0f) + clusterOffsets[c] * scale;
                float r = clusterRadii[c] * scale * Mathf.Lerp(0.92f, 1.08f, (float)rng.NextDouble());
                leaf.transform.localScale = new Vector3(r * 1.12f, r * 0.82f, r * 1.06f);
                UnityEngine.Object.DestroyImmediate(leaf.GetComponent<Collider>());
                Renderer lr = leaf.GetComponent<Renderer>();
                lr.sharedMaterial = pal.Foliage[(c + rng.Next(pal.Foliage.Length)) % pal.Foliage.Length];
                // Cast shadows from the primary center canopy for realistic dappled shade at low GPU cost
                lr.shadowCastingMode = c == 0 ? ShadowCastingMode.On : ShadowCastingMode.Off;
            }
        }

        // =========================================================================
        // 7. RUBBISH BINS, TRAFFIC LIGHTS, LAMPS, BENCHES, SHELTERS, HYDRANTS, BOLLARDS
        // =========================================================================
        private static void BuildStreetFurnitureAndProps(Transform parent, CityPalette pal)
        {
            Transform group = CreateGroup("Street_Furniture", parent);

            // A) 20 Hooded Urban Rubbish Bins (near crosswalks, lobbies, benches, bus stops)
            Vector3[] binCoords =
            {
                new Vector3(-11.8f, 0.14f, -13.2f), new Vector3( 11.8f, 0.14f, -13.2f),
                new Vector3(-11.8f, 0.14f,  13.2f), new Vector3( 11.8f, 0.14f,  13.2f),
                new Vector3(-12.6f, 0.14f, -34f),   new Vector3( 12.6f, 0.14f, -34f),
                new Vector3(-12.6f, 0.14f,  34f),   new Vector3( 12.6f, 0.14f,  34f),
                new Vector3(-12.6f, 0.14f, -60f),   new Vector3( 12.6f, 0.14f, -60f),
                new Vector3(-12.6f, 0.14f,  60f),   new Vector3( 12.6f, 0.14f,  60f),
                new Vector3(-22f,   0.14f, -12.6f), new Vector3( 22f,   0.14f, -12.6f),
                new Vector3(-22f,   0.14f,  12.6f), new Vector3( 22f,   0.14f,  12.6f),
                new Vector3(-44f,   0.14f, -12.6f), new Vector3( 44f,   0.14f, -12.6f),
                new Vector3(-44f,   0.14f,  12.6f), new Vector3( 44f,   0.14f,  12.6f)
            };
            for (int i = 0; i < binCoords.Length; i++)
            {
                float yaw = Mathf.Abs(binCoords[i].x) < 14f ? (binCoords[i].x < 0 ? 90f : -90f) : (binCoords[i].z < 0 ? 0f : 180f);
                CreateRubbishBin(group, $"RubbishBin_{i:00}", binCoords[i], yaw, pal);
            }

            // B) 4-Corner Central Intersection Traffic Signal Gantries
            CreateTrafficSignal(group, "TrafficSignal_SW", new Vector3(-9.0f, 0.14f, -9.0f),   0f, pal);
            CreateTrafficSignal(group, "TrafficSignal_NE", new Vector3( 9.0f, 0.14f,  9.0f), 180f, pal);
            CreateTrafficSignal(group, "TrafficSignal_NW", new Vector3(-9.0f, 0.14f,  9.0f),  90f, pal);
            CreateTrafficSignal(group, "TrafficSignal_SE", new Vector3( 9.0f, 0.14f, -9.0f), -90f, pal);

            // C) 16 Tall Urban Streetlamps
            Vector3[] lampCoords =
            {
                new Vector3(-8.8f, 0.14f, -18f), new Vector3( 8.8f, 0.14f, -18f),
                new Vector3(-8.8f, 0.14f, -40f), new Vector3( 8.8f, 0.14f, -40f),
                new Vector3(-8.8f, 0.14f, -62f), new Vector3( 8.8f, 0.14f, -62f),
                new Vector3(-8.8f, 0.14f,  18f), new Vector3( 8.8f, 0.14f,  18f),
                new Vector3(-8.8f, 0.14f,  40f), new Vector3( 8.8f, 0.14f,  40f),
                new Vector3(-8.8f, 0.14f,  62f), new Vector3( 8.8f, 0.14f,  62f),
                new Vector3(-18f,  0.14f, -8.8f), new Vector3( 18f, 0.14f, -8.8f),
                new Vector3(-40f,  0.14f,  8.8f), new Vector3( 40f, 0.14f,  8.8f)
            };
            for (int i = 0; i < lampCoords.Length; i++)
            {
                Vector3 p = lampCoords[i];
                float yaw = Mathf.Abs(p.x) < 12f ? (p.x < 0 ? 90f : -90f) : (p.z < 0 ? 0f : 180f);
                CreateStreetlamp(group, $"Streetlamp_{i:00}", p, yaw, pal);
            }

            // D) Corner Sidewalk Safety Bollards around central intersection
            float[] signs = { -1f, 1f };
            foreach (float sx in signs)
            {
                foreach (float sz in signs)
                {
                    CreateBollard(group, new Vector3(sx * 8.6f, 0.14f, sz * 11.4f), pal);
                    CreateBollard(group, new Vector3(sx * 8.6f, 0.14f, sz * 12.8f), pal);
                    CreateBollard(group, new Vector3(sx * 11.4f, 0.14f, sz * 8.6f), pal);
                    CreateBollard(group, new Vector3(sx * 12.8f, 0.14f, sz * 8.6f), pal);
                }
            }

            // E) 8 Sidewalk Park Benches
            var benches = new (Vector3 pos, float yaw)[]
            {
                (new Vector3(-12.5f, 0.14f, -22f),  90f),
                (new Vector3( 12.5f, 0.14f, -22f), -90f),
                (new Vector3(-12.5f, 0.14f,  30f),  90f),
                (new Vector3( 12.5f, 0.14f,  30f), -90f),
                (new Vector3(-34f,   0.14f, -12.5f), 0f),
                (new Vector3( 34f,   0.14f, -12.5f), 0f),
                (new Vector3(-38f,   0.14f,  12.5f), 180f),
                (new Vector3( 34f,   0.14f,  12.5f), 180f)
            };
            for (int i = 0; i < benches.Length; i++)
            {
                CreateBench(group, $"Bench_{i:00}", benches[i].pos, benches[i].yaw, pal);
            }

            // F) 2 Glass & Steel Bus Shelters
            CreateBusShelter(group, "BusShelter_SW", new Vector3(-12.4f, 0.14f, -38f),  90f, pal);
            CreateBusShelter(group, "BusShelter_NE", new Vector3( 12.4f, 0.14f,  38f), -90f, pal);

            // G) 8 Cast-Iron Fire Hydrants
            Vector3[] hydrants =
            {
                new Vector3(-8.8f, 0.14f, -13.8f), new Vector3( 8.8f, 0.14f, -13.8f),
                new Vector3(-8.8f, 0.14f,  13.8f), new Vector3( 8.8f, 0.14f,  13.8f),
                new Vector3(-8.8f, 0.14f, -49f),   new Vector3( 8.8f, 0.14f,  49f),
                new Vector3(-49f,  0.14f, -8.8f),  new Vector3( 49f,  0.14f,  8.8f)
            };
            for (int i = 0; i < hydrants.Length; i++)
            {
                CreateFireHydrant(group, $"Hydrant_{i:00}", hydrants[i], pal);
            }

            // H) 1990s Newspaper Vending Box Clusters near intersections
            CreateNewsBoxRow(group, "NewsRow_SW", new Vector3(-13.1f, 0.14f, -15.6f),  90f, pal);
            CreateNewsBoxRow(group, "NewsRow_SE", new Vector3( 13.1f, 0.14f, -15.6f), -90f, pal);
            CreateNewsBoxRow(group, "NewsRow_NW", new Vector3(-15.6f, 0.14f,  13.1f), 180f, pal);
            CreateNewsBoxRow(group, "NewsRow_NE", new Vector3( 15.6f, 0.14f,  13.1f), 180f, pal);
        }

        private static void CreateRubbishBin(Transform parent, string name, Vector3 pos, float yaw, CityPalette pal)
        {
            Transform root = CreateGroup(name, parent);
            root.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));

            // Concrete base plinth
            MakeBox("Base", root, new Vector3(0f, 0.05f, 0f), new Vector3(0.56f, 0.10f, 0.56f), pal.StoneTrim, false, false);
            // Main ribbed steel cylindrical bin body
            GameObject drum = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            drum.name = "Body";
            drum.transform.SetParent(root, false);
            drum.transform.localPosition = new Vector3(0f, 0.48f, 0f);
            drum.transform.localScale = new Vector3(0.52f, 0.40f, 0.52f);
            UnityEngine.Object.DestroyImmediate(drum.GetComponent<Collider>());
            Renderer dr = drum.GetComponent<Renderer>();
            dr.sharedMaterial = pal.BinBody;
            dr.shadowCastingMode = ShadowCastingMode.Off;

            // Sloped rain-hood lid + dark recessed trash slot
            MakeBox("Hood", root, new Vector3(0f, 0.96f, 0f), new Vector3(0.56f, 0.24f, 0.56f), pal.BinBody, false, false);
            MakeBox("TopCap", root, new Vector3(0f, 1.10f, 0f), new Vector3(0.58f, 0.06f, 0.58f), pal.DarkSteel, false, false);
            MakeBox("Slot", root, new Vector3(0f, 0.95f, 0.265f), new Vector3(0.36f, 0.14f, 0.06f), pal.BinDark, false, false);
        }

        private static void CreateTrafficSignal(Transform parent, string name, Vector3 pos, float yaw, CityPalette pal)
        {
            Transform root = CreateGroup(name, parent);
            root.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));

            MakeBox("Base", root, new Vector3(0f, 0.25f, 0f), new Vector3(0.45f, 0.5f, 0.45f), pal.DarkSteel, false, false);
            MakeBox("Pole", root, new Vector3(0f, 3.1f, 0f), new Vector3(0.24f, 6.2f, 0.24f), pal.DarkSteel, true, false);
            MakeBox("Arm", root, new Vector3(2.8f, 5.95f, 0f), new Vector3(5.6f, 0.20f, 0.20f), pal.DarkSteel, false, false);

            // Signal housing hanging over traffic lane (lenses visible from both directions)
            MakeBox("Housing", root, new Vector3(4.5f, 5.45f, 0f), new Vector3(0.42f, 1.15f, 0.36f), pal.BinDark, false, false);
            float[] zSides = { 0.18f, -0.18f };
            foreach (float zs in zSides)
            {
                MakeBox("RedLight", root, new Vector3(4.5f, 5.80f, zs), new Vector3(0.22f, 0.22f, 0.04f), pal.SignalRed, false, false);
                MakeBox("AmberLight", root, new Vector3(4.5f, 5.45f, zs), new Vector3(0.22f, 0.22f, 0.04f), pal.SignalAmber, false, false);
                MakeBox("GreenLight", root, new Vector3(4.5f, 5.10f, zs), new Vector3(0.22f, 0.22f, 0.04f), pal.SignalGreen, false, false);
            }
        }

        private static void CreateStreetlamp(Transform parent, string name, Vector3 pos, float yaw, CityPalette pal)
        {
            Transform root = CreateGroup(name, parent);
            root.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));

            MakeBox("Base", root, new Vector3(0f, 0.35f, 0f), new Vector3(0.36f, 0.7f, 0.36f), pal.DarkSteel, false, false);
            MakeBox("Pole", root, new Vector3(0f, 3.7f, 0f), new Vector3(0.18f, 7.4f, 0.18f), pal.DarkSteel, false, false);
            MakeBox("Arm", root, new Vector3(0f, 7.3f, 1.05f), new Vector3(0.14f, 0.14f, 2.2f), pal.DarkSteel, false, false);
            MakeBox("Fixture", root, new Vector3(0f, 7.22f, 2.05f), new Vector3(0.50f, 0.14f, 0.72f), pal.DarkSteel, false, false);
            MakeBox("Lens", root, new Vector3(0f, 7.13f, 2.05f), new Vector3(0.40f, 0.05f, 0.56f), pal.LampGlow, false, false);
        }

        private static void CreateBollard(Transform parent, Vector3 pos, CityPalette pal)
        {
            GameObject b = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            b.name = "Bollard";
            b.transform.SetParent(parent, false);
            b.transform.position = pos + new Vector3(0f, 0.45f, 0f);
            b.transform.localScale = new Vector3(0.18f, 0.45f, 0.18f);
            UnityEngine.Object.DestroyImmediate(b.GetComponent<Collider>());
            Renderer r = b.GetComponent<Renderer>();
            r.sharedMaterial = pal.DarkSteel;
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        private static void CreateBench(Transform parent, string name, Vector3 pos, float yaw, CityPalette pal)
        {
            Transform root = CreateGroup(name, parent);
            root.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));

            // Cast iron legs + armrests
            MakeBox("LegL", root, new Vector3(-0.78f, 0.24f, 0f), new Vector3(0.10f, 0.48f, 0.56f), pal.DarkSteel, false, false);
            MakeBox("LegR", root, new Vector3( 0.78f, 0.24f, 0f), new Vector3(0.10f, 0.48f, 0.56f), pal.DarkSteel, false, false);
            // Slatted wood seat & backrest
            MakeBox("Seat", root, new Vector3(0f, 0.46f, 0.04f), new Vector3(1.80f, 0.08f, 0.52f), pal.WoodBench, false, false);
            MakeBox("Back", root, new Vector3(0f, 0.80f, -0.22f), new Vector3(1.80f, 0.40f, 0.08f), pal.WoodBench, false, false);
        }

        private static void CreateBusShelter(Transform parent, string name, Vector3 pos, float yaw, CityPalette pal)
        {
            Transform root = CreateGroup(name, parent);
            root.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));

            // Steel frame posts & roof canopy
            MakeBox("PostBL", root, new Vector3(-1.9f, 1.35f, -0.7f), new Vector3(0.12f, 2.7f, 0.12f), pal.DarkSteel, false, false);
            MakeBox("PostBR", root, new Vector3( 1.9f, 1.35f, -0.7f), new Vector3(0.12f, 2.7f, 0.12f), pal.DarkSteel, false, false);
            MakeBox("PostFL", root, new Vector3(-1.9f, 1.35f,  0.7f), new Vector3(0.12f, 2.7f, 0.12f), pal.DarkSteel, false, false);
            MakeBox("PostFR", root, new Vector3( 1.9f, 1.35f,  0.7f), new Vector3(0.12f, 2.7f, 0.12f), pal.DarkSteel, false, false);
            MakeBox("Roof", root, new Vector3(0f, 2.72f, 0.05f), new Vector3(4.2f, 0.14f, 1.9f), pal.DarkSteel, false, false);
            // Smoked glass back & side windbreak
            MakeBox("BackGlass", root, new Vector3(0f, 1.35f, -0.7f), new Vector3(3.65f, 2.3f, 0.05f), pal.ShelterGlass, false, false);
            MakeBox("SideAdBox", root, new Vector3(1.9f, 1.35f, 0f), new Vector3(0.16f, 2.2f, 1.32f), pal.DarkSteel, false, false);
            MakeBox("SideAdGlow", root, new Vector3(1.80f, 1.35f, 0f), new Vector3(0.04f, 1.85f, 1.05f), pal.LobbyLit, false, false);
            // Bench inside shelter
            MakeBox("Bench", root, new Vector3(-0.35f, 0.46f, -0.35f), new Vector3(2.4f, 0.10f, 0.45f), pal.WoodBench, false, false);
        }

        private static void CreateFireHydrant(Transform parent, string name, Vector3 pos, CityPalette pal)
        {
            Transform root = CreateGroup(name, parent);
            root.position = pos;

            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            body.name = "Body";
            body.transform.SetParent(root, false);
            body.transform.localPosition = new Vector3(0f, 0.38f, 0f);
            body.transform.localScale = new Vector3(0.24f, 0.38f, 0.24f);
            UnityEngine.Object.DestroyImmediate(body.GetComponent<Collider>());
            Renderer r = body.GetComponent<Renderer>();
            r.sharedMaterial = pal.HydrantRed;
            r.shadowCastingMode = ShadowCastingMode.Off;

            MakeBox("Nozzles", root, new Vector3(0f, 0.56f, 0f), new Vector3(0.36f, 0.12f, 0.14f), pal.HydrantRed, false, false);
            MakeBox("Cap", root, new Vector3(0f, 0.78f, 0f), new Vector3(0.28f, 0.08f, 0.28f), pal.HydrantRed, false, false);
        }

        private static void CreateNewsBoxRow(Transform parent, string name, Vector3 pos, float yaw, CityPalette pal)
        {
            Transform root = CreateGroup(name, parent);
            root.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));

            for (int i = 0; i < 3; i++)
            {
                float ox = (i - 1) * 0.62f;
                Material m = pal.NewsBoxMats[i % pal.NewsBoxMats.Length];
                MakeBox($"Box_{i}", root, new Vector3(ox, 0.55f, 0f), new Vector3(0.52f, 1.10f, 0.44f), m, false, false);
                MakeBox($"Win_{i}", root, new Vector3(ox, 0.78f, 0.225f), new Vector3(0.36f, 0.32f, 0.02f), pal.LineWhite, false, false);
            }
        }

        // =========================================================================
        // 8. SEDAN_1999: WHITE "THE ANOMALY" LICENSE PLATES + SMOKED GLASS + INTERIOR
        // =========================================================================
        private static void UpgradeSedanPlatesAndWindows()
        {
            // Ensure smoked transparent glass material is set cleanly
            Material glassMat = AssetDatabase.LoadAssetAtPath<Material>($"{SedanMatsFolder}/MAT_Sedan90_1990s-sedan_window_glass_x.mat");
            if (glassMat != null)
            {
                glassMat.SetFloat("_Surface", 1f);
                glassMat.SetFloat("_Blend", 0f);
                glassMat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                glassMat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                glassMat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                glassMat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
                glassMat.SetFloat("_ZWrite", 0f);
                glassMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                glassMat.SetOverrideTag("RenderType", "Transparent");
                glassMat.renderQueue = (int)RenderQueue.Transparent;
                glassMat.SetColor("_BaseColor", new Color(0.04f, 0.055f, 0.06f, 0.56f));
                glassMat.SetFloat("_Smoothness", 0.96f);
                glassMat.SetFloat("_Metallic", 0.25f);
                EditorUtility.SetDirty(glassMat);
            }

            GameObject car = GameObject.Find("Sedan_1999");
            if (car == null) return;

            Transform oldPlates = car.transform.Find("Sedan_LicensePlates");
            if (oldPlates != null) UnityEngine.Object.DestroyImmediate(oldPlates.gameObject);
            Transform oldInt = car.transform.Find("Sedan_Interior");
            if (oldInt != null) UnityEngine.Object.DestroyImmediate(oldInt.gameObject);

            // Measure Sedan_Visual body bounds in car local space (temporarily at identity rotation if needed)
            Transform vis = car.transform.Find("Sedan_Visual");
            Bounds localBounds = new Bounds(new Vector3(0f, 0.70f, 0f), new Vector3(1.76f, 1.38f, 4.35f));
            if (vis != null)
            {
                Quaternion savedRot = car.transform.rotation;
                Vector3 savedPos = car.transform.position;
                car.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

                bool hasB = false;
                Bounds b = new Bounds();
                foreach (Renderer r in vis.GetComponentsInChildren<Renderer>(true))
                {
                    string rn = r.name.ToLowerInvariant();
                    if (rn.Contains("wheel") || rn.Contains("tire") || rn.Contains("rim") || rn.Contains("hubcap")) continue;
                    if (!hasB) { b = r.bounds; hasB = true; }
                    else b.Encapsulate(r.bounds);
                }
                if (hasB && b.size.z > 2.0f) localBounds = b;

                car.transform.SetPositionAndRotation(savedPos, savedRot);
            }

            // Generate crisp white "THE ANOMALY" plate texture & material
            Material plateMat = CreateLicensePlateMaterial();
            Material plateBackMat = CreateOrUpdateLit("MAT_PlateBacking", new Color(0.10f, 0.11f, 0.11f), 0.35f, 0.5f);
            Material interiorMat = CreateOrUpdateLit("MAT_SedanInteriorDark", new Color(0.08f, 0.09f, 0.09f), 0.14f, 0.05f);

            // Mount front & rear license plates flush on bumpers (outside Sedan_Visual so CarDamageController won't warp them!)
            Transform platesRoot = CreateGroup("Sedan_LicensePlates", car.transform);
            float frontZ = localBounds.max.z + 0.015f;
            float rearZ = localBounds.min.z - 0.015f;
            float frontY = localBounds.min.y + localBounds.size.y * 0.25f;
            float rearY = localBounds.min.y + localBounds.size.y * 0.34f;

            CreateLicensePlate(platesRoot, "LicensePlate_Front", new Vector3(0f, frontY, frontZ), Quaternion.Euler(0f, 180f, 0f), plateMat, plateBackMat);
            CreateLicensePlate(platesRoot, "LicensePlate_Rear",  new Vector3(0f, rearY,  rearZ),  Quaternion.identity,              plateMat, plateBackMat);

            // Add dark interior cabin silhouette so looking through smoked transparent windows looks realistic!
            Transform cabin = CreateGroup("Sedan_Interior", car.transform);
            float cy = localBounds.min.y + localBounds.size.y * 0.40f;
            float cw = localBounds.size.x * 0.64f;
            // Floor pan, dashboard, steering wheel, 2 front seats + headrests, rear bench
            MakeBox("CabinFloor",     cabin, new Vector3(0f, cy - 0.14f, -0.05f), new Vector3(cw, 0.08f, 1.75f), interiorMat, false, false);
            MakeBox("Dashboard",      cabin, new Vector3(0f, cy + 0.15f,  0.58f), new Vector3(cw, 0.24f, 0.38f), interiorMat, false, false);
            MakeBox("SteeringWheel",  cabin, new Vector3(-0.30f, cy + 0.25f, 0.34f), new Vector3(0.30f, 0.30f, 0.05f), plateBackMat, false, false);
            MakeBox("FrontSeat_L",    cabin, new Vector3(-0.31f, cy + 0.10f, -0.08f), new Vector3(0.42f, 0.46f, 0.20f), interiorMat, false, false);
            MakeBox("Headrest_FL",    cabin, new Vector3(-0.31f, cy + 0.41f, -0.10f), new Vector3(0.22f, 0.15f, 0.10f), interiorMat, false, false);
            MakeBox("FrontSeat_R",    cabin, new Vector3( 0.31f, cy + 0.10f, -0.08f), new Vector3(0.42f, 0.46f, 0.20f), interiorMat, false, false);
            MakeBox("Headrest_FR",    cabin, new Vector3( 0.31f, cy + 0.41f, -0.10f), new Vector3(0.22f, 0.15f, 0.10f), interiorMat, false, false);
            MakeBox("RearBench",      cabin, new Vector3(0f, cy + 0.12f, -0.74f), new Vector3(cw * 0.94f, 0.44f, 0.24f), interiorMat, false, false);
            MakeBox("Headrest_RL",    cabin, new Vector3(-0.31f, cy + 0.40f, -0.76f), new Vector3(0.22f, 0.14f, 0.10f), interiorMat, false, false);
            MakeBox("Headrest_RR",    cabin, new Vector3( 0.31f, cy + 0.40f, -0.76f), new Vector3(0.22f, 0.14f, 0.10f), interiorMat, false, false);

            EditorUtility.SetDirty(car);
        }

        private static void CreateLicensePlate(Transform parent, string name, Vector3 localPos, Quaternion localRot, Material faceMat, Material backMat)
        {
            Transform p = CreateGroup(name, parent);
            p.localPosition = localPos;
            p.localRotation = localRot;

            // Thin metallic backing frame
            MakeBox("Frame", p, Vector3.zero, new Vector3(0.50f, 0.13f, 0.016f), backMat, false, false);

            // Front face quad (Quad faces local -Z, UVs read left-to-right when viewed from -Z)
            GameObject face = GameObject.CreatePrimitive(PrimitiveType.Quad);
            face.name = "PlateFace";
            face.transform.SetParent(p, false);
            face.transform.localPosition = new Vector3(0f, 0f, -0.010f);
            face.transform.localScale = new Vector3(0.48f, 0.115f, 1f);
            UnityEngine.Object.DestroyImmediate(face.GetComponent<Collider>());
            Renderer r = face.GetComponent<Renderer>();
            r.sharedMaterial = faceMat;
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        private static Material CreateLicensePlateMaterial()
        {
            const int w = 512;
            const int h = 128;
            string texPath = $"{CityTexturesFolder}/TEX_LicensePlate_TheAnomaly.png";

            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, true);
            Color[] pix = new Color[w * h];

            Color white = new Color(0.95f, 0.96f, 0.94f, 1f);
            Color border = new Color(0.11f, 0.13f, 0.12f, 1f);
            Color accent = new Color(0.12f, 0.26f, 0.20f, 1f);
            Color ink = new Color(0.08f, 0.10f, 0.09f, 1f);

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    bool isBorder = x < 7 || x >= w - 7 || y < 7 || y >= h - 7;
                    bool isTopStripe = !isBorder && y >= h - 22 && y < h - 10;
                    pix[y * w + x] = isBorder ? border : (isTopStripe ? accent : white);
                }
            }

            // Corner mounting screw dots
            int[,] bolts = { { 28, 22 }, { w - 28, 22 }, { 28, h - 28 }, { w - 28, h - 28 } };
            for (int b = 0; b < 4; b++)
            {
                int bx = bolts[b, 0];
                int by = bolts[b, 1];
                for (int dy = -4; dy <= 4; dy++)
                {
                    for (int dx = -4; dx <= 4; dx++)
                    {
                        if (dx * dx + dy * dy <= 16)
                            pix[(by + dy) * w + (bx + dx)] = new Color(0.55f, 0.58f, 0.56f, 1f);
                    }
                }
            }

            // Crisp centered small lettering: "THE ANOMALY"
            const string text = "THE ANOMALY";
            const int cell = 6; // 5*6 = 30px per char, 7*6 = 42px tall -> clean small-medium plate text
            const int charStride = 6 * cell; // 5 cols + 1 col spacing
            int totalW = text.Length * charStride - cell;
            int startX = (w - totalW) / 2;
            int startY = (h - 7 * cell) / 2 - 4;

            for (int ci = 0; ci < text.Length; ci++)
            {
                if (!Glyph5x7.TryGetValue(text[ci], out string[] rows)) continue;
                int ox = startX + ci * charStride;
                for (int ry = 0; ry < 7; ry++)
                {
                    string row = rows[ry];
                    int pyBase = startY + (6 - ry) * cell;
                    for (int rx = 0; rx < 5; rx++)
                    {
                        if (row[rx] != '1') continue;
                        int pxBase = ox + rx * cell;
                        for (int sy = 0; sy < cell; sy++)
                        {
                            for (int sx = 0; sx < cell; sx++)
                            {
                                int px = pxBase + sx;
                                int py = pyBase + sy;
                                if (px >= 0 && px < w && py >= 0 && py < h)
                                {
                                    pix[py * w + px] = ink;
                                }
                            }
                        }
                    }
                }
            }

            tex.SetPixels(pix);
            tex.Apply();
            File.WriteAllBytes(texPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(texPath, ImportAssetOptions.ForceSynchronousImport);
            TextureImporter ti = AssetImporter.GetAtPath(texPath) as TextureImporter;
            if (ti != null)
            {
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.filterMode = FilterMode.Bilinear;
                ti.anisoLevel = 8;
                ti.maxTextureSize = 512;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.SaveAndReimport();
            }

            Texture2D loaded = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            Material mat = CreateOrUpdateLit("MAT_LicensePlate_TheAnomaly", Color.white, 0.55f, 0.08f);
            mat.SetTexture("_BaseMap", loaded);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // =========================================================================
        // 9. ALIGN NPC PEDESTRIANS TO PAVEMENTS & REBAKE NAVMESH
        // =========================================================================
        private static void AlignNPCsToPavementsAndRebakeNavMesh()
        {
            // Rebake NavMeshSurface first so raised 0.14m sidewalks are baked into walkable surface
            NavMeshSurface nav = UnityEngine.Object.FindAnyObjectByType<NavMeshSurface>();
            if (nav != null)
            {
                nav.collectObjects = CollectObjects.All;
                nav.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
                nav.BuildNavMesh();
                EditorUtility.SetDirty(nav);
            }

            // Update the 8 pedestrians to walk naturally along the new raised sidewalks (±10.8m) & crosswalks
            Vector3[][] sidewalkLoops =
            {
                new[] { new Vector3(-11.0f, 0.16f, -52f), new Vector3(-11.0f, 0.16f, -11.0f), new Vector3(-48f, 0.16f, -11.0f), new Vector3(-11.0f, 0.16f, -11.0f) },
                new[] { new Vector3(-11.0f, 0.16f, -10.5f), new Vector3(11.0f, 0.16f, -10.5f), new Vector3(11.0f, 0.16f, -44f), new Vector3(-11.0f, 0.16f, -44f) },
                new[] { new Vector3( 11.0f, 0.16f, -52f), new Vector3( 11.0f, 0.16f, -11.0f), new Vector3( 52f, 0.16f, -11.0f), new Vector3( 11.0f, 0.16f, -11.0f) },
                new[] { new Vector3( 11.0f, 0.16f,  10.5f), new Vector3( 52f,  0.16f,  10.5f), new Vector3( 52f, 0.16f,  12.0f), new Vector3( 11.0f, 0.16f,  12.0f) },
                new[] { new Vector3(-11.0f, 0.16f,  11.0f), new Vector3(-11.0f, 0.16f,  52f), new Vector3(-12.2f, 0.16f,  52f), new Vector3(-12.2f, 0.16f,  11.0f) },
                new[] { new Vector3(-52f,   0.16f,  11.0f), new Vector3(-11.0f, 0.16f,  11.0f), new Vector3(-11.0f, 0.16f,  12.2f), new Vector3(-52f, 0.16f,  12.2f) },
                new[] { new Vector3( 11.0f, 0.16f,  11.0f), new Vector3( 11.0f, 0.16f,  52f), new Vector3( 12.2f, 0.16f,  52f), new Vector3( 12.2f, 0.16f,  11.0f) },
                new[] { new Vector3(-10.5f, 0.16f, -10.5f), new Vector3( 10.5f, 0.16f, -10.5f), new Vector3( 10.5f, 0.16f,  10.5f), new Vector3(-10.5f, 0.16f,  10.5f) }
            };

            NPCStateMachine[] npcs = UnityEngine.Object.FindObjectsByType<NPCStateMachine>();
            Array.Sort(npcs, (a, b) => string.CompareOrdinal(a.name, b.name));
            for (int i = 0; i < npcs.Length; i++)
            {
                Vector3[] loop = sidewalkLoops[i % sidewalkLoops.Length];
                npcs[i].transform.position = loop[0];

                SerializedObject so = new SerializedObject(npcs[i]);
                SerializedProperty wpProp = so.FindProperty("waypoints");
                if (wpProp != null)
                {
                    wpProp.arraySize = loop.Length;
                    for (int w = 0; w < loop.Length; w++)
                    {
                        wpProp.GetArrayElementAtIndex(w).vector3Value = loop[w];
                    }
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
                EditorUtility.SetDirty(npcs[i]);
            }
        }

        // =========================================================================
        // 10. MATERIALS & PROCEDURAL MATRIX ARCHITECTURAL TEXTURES
        // =========================================================================
        private static CityPalette BuildPalette()
        {
            Texture2D asphaltDiff = AssetDatabase.LoadAssetAtPath<Texture2D>($"{PbrFolder}/asphalt_04_diff.jpg");
            if (asphaltDiff == null) asphaltDiff = AssetDatabase.LoadAssetAtPath<Texture2D>($"{PbrFolder}/asphalt_02_diff.jpg");
            Texture2D asphaltNorm = AssetDatabase.LoadAssetAtPath<Texture2D>($"{PbrFolder}/asphalt_04_nor_gl.jpg");
            if (asphaltNorm == null) asphaltNorm = AssetDatabase.LoadAssetAtPath<Texture2D>($"{PbrFolder}/asphalt_02_nor_gl.jpg");
            Texture2D conc1Norm = AssetDatabase.LoadAssetAtPath<Texture2D>($"{PbrFolder}/concrete_wall_008_nor_gl.jpg");
            Texture2D conc2Norm = AssetDatabase.LoadAssetAtPath<Texture2D>($"{PbrFolder}/concrete_layers_02_nor_gl.jpg");
            Texture2D factNorm = AssetDatabase.LoadAssetAtPath<Texture2D>($"{PbrFolder}/factory_wall_nor_gl.jpg");
            Texture2D roofDiff = AssetDatabase.LoadAssetAtPath<Texture2D>($"{PbrFolder}/asphalt_02_diff.jpg");

            CityPalette p = new CityPalette();

            // Roads (square tiling matching each strip's exact dimensions!)
            p.RoadNS = CreateRoadMat("MAT_Matrix_Road_NS", asphaltDiff, asphaltNorm, new Vector2(2.6f, 26f));
            p.RoadEW = CreateRoadMat("MAT_Matrix_Road_EW", asphaltDiff, asphaltNorm, new Vector2(26f, 2.6f));
            p.RoadInter = CreateRoadMat("MAT_Matrix_Road_Inter", asphaltDiff, asphaltNorm, new Vector2(2.6f, 2.6f));

            // Tiled urban pedestrian pavements (matched square tiling for both N-S & E-W orientations)
            Texture2D paveTex = GeneratePavementTexture($"{CityTexturesFolder}/TEX_Matrix_Pavement.png");
            p.PavementNS = CreatePavementMat("MAT_Matrix_Pavement_NS", paveTex, conc2Norm, new Vector2(2.2f, 24f));
            p.PavementEW = CreatePavementMat("MAT_Matrix_Pavement_EW", paveTex, conc2Norm, new Vector2(24f, 2.2f));

            p.Curb = CreateOrUpdateLit("MAT_Matrix_Curb", new Color(0.56f, 0.60f, 0.58f), 0.14f, 0f);
            p.LineYellow = CreateOrUpdateLit("MAT_Matrix_LineYellow", new Color(0.82f, 0.64f, 0.22f), 0.18f, 0f);
            p.LineWhite = CreateOrUpdateLit("MAT_Matrix_LineWhite", new Color(0.84f, 0.87f, 0.85f), 0.16f, 0f);
            p.Grate = CreateOrUpdateLit("MAT_Matrix_Grate", new Color(0.14f, 0.16f, 0.16f), 0.35f, 0.65f);

            p.RoofGravel = CreateOrUpdateLit("MAT_Matrix_RoofGravel", new Color(0.24f, 0.27f, 0.26f), 0.08f, 0f);
            if (roofDiff != null)
            {
                p.RoofGravel.SetTexture("_BaseMap", roofDiff);
                p.RoofGravel.SetTextureScale("_BaseMap", new Vector2(3f, 3f));
                EditorUtility.SetDirty(p.RoofGravel);
            }

            p.StoneTrim = CreateOrUpdateLit("MAT_Matrix_StoneTrim", new Color(0.32f, 0.36f, 0.35f), 0.18f, 0.08f);
            p.LobbyGlass = CreateOrUpdateLit("MAT_Matrix_LobbyGlass", new Color(0.06f, 0.11f, 0.12f), 0.88f, 0.48f);
            p.LobbyLit = CreateOrUpdateEmissive("MAT_Matrix_LobbyLit", new Color(0.68f, 0.80f, 0.72f), 0.85f);
            p.DarkSteel = CreateOrUpdateLit("MAT_Matrix_DarkSteel", new Color(0.16f, 0.19f, 0.19f), 0.46f, 0.72f);

            // Trees (natural urban bark + 3 muted foliage greens)
            p.Bark = CreateOrUpdateLit("MAT_Matrix_Bark", new Color(0.24f, 0.20f, 0.16f), 0.06f, 0f);
            if (conc1Norm != null)
            {
                p.Bark.SetTexture("_BumpMap", conc1Norm);
                p.Bark.SetFloat("_BumpScale", 0.9f);
                p.Bark.EnableKeyword("_NORMALMAP");
                EditorUtility.SetDirty(p.Bark);
            }
            p.Foliage = new[]
            {
                CreateOrUpdateLit("MAT_Matrix_Foliage_A", new Color(0.16f, 0.30f, 0.20f), 0.08f, 0f),
                CreateOrUpdateLit("MAT_Matrix_Foliage_B", new Color(0.20f, 0.36f, 0.23f), 0.08f, 0f),
                CreateOrUpdateLit("MAT_Matrix_Foliage_C", new Color(0.14f, 0.26f, 0.18f), 0.08f, 0f)
            };

            p.BinBody = CreateOrUpdateLit("MAT_Matrix_BinBody", new Color(0.19f, 0.25f, 0.22f), 0.32f, 0.45f);
            p.BinDark = CreateOrUpdateLit("MAT_Matrix_BinDark", new Color(0.05f, 0.06f, 0.06f), 0.15f, 0.2f);
            p.WoodBench = CreateOrUpdateLit("MAT_Matrix_WoodBench", new Color(0.32f, 0.23f, 0.16f), 0.18f, 0f);
            p.HydrantRed = CreateOrUpdateLit("MAT_Matrix_HydrantRed", new Color(0.56f, 0.16f, 0.14f), 0.36f, 0.25f);
            p.LampGlow = CreateOrUpdateEmissive("MAT_Matrix_LampGlow", new Color(0.84f, 0.96f, 0.88f), 2.4f);
            p.SignalRed = CreateOrUpdateEmissive("MAT_Matrix_SignalRed", new Color(1.0f, 0.16f, 0.14f), 2.6f);
            p.SignalAmber = CreateOrUpdateEmissive("MAT_Matrix_SignalAmber", new Color(1.0f, 0.68f, 0.12f), 1.0f);
            p.SignalGreen = CreateOrUpdateEmissive("MAT_Matrix_SignalGreen", new Color(0.22f, 1.0f, 0.48f), 2.4f);

            // Transparent smoked glass for bus shelters
            p.ShelterGlass = CreateOrUpdateLit("MAT_Matrix_ShelterGlass", new Color(0.08f, 0.14f, 0.14f, 0.46f), 0.92f, 0.2f);
            p.ShelterGlass.SetFloat("_Surface", 1f);
            p.ShelterGlass.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            p.ShelterGlass.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            p.ShelterGlass.SetFloat("_ZWrite", 0f);
            p.ShelterGlass.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            p.ShelterGlass.SetOverrideTag("RenderType", "Transparent");
            p.ShelterGlass.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(p.ShelterGlass);

            p.NewsBoxMats = new[]
            {
                CreateOrUpdateLit("MAT_Matrix_NewsTeal", new Color(0.14f, 0.34f, 0.32f), 0.35f, 0.2f),
                CreateOrUpdateLit("MAT_Matrix_NewsRed",  new Color(0.52f, 0.18f, 0.16f), 0.35f, 0.2f),
                CreateOrUpdateLit("MAT_Matrix_NewsBlue", new Color(0.18f, 0.26f, 0.40f), 0.35f, 0.2f)
            };
            p.OuterGround = CreateOrUpdateLit("MAT_Matrix_OuterGround", new Color(0.15f, 0.18f, 0.18f), 0.10f, 0f);

            // 6 Matrix-inspired downtown architectural facades (crisp 512x512 Diffuse + Emissive)
            p.Facades = new[]
            {
                // 0: Metacortex Dark Emerald-Slate Curtain-Wall Glass Skyscraper
                CreateMatrixFacade("MAT_Matrix_DarkGlass",
                    wallCol: new Color(0.13f, 0.19f, 0.20f),
                    mullionCol: new Color(0.08f, 0.11f, 0.12f),
                    winDark: new Color(0.07f, 0.15f, 0.18f),
                    winLitA: new Color(0.62f, 0.84f, 0.76f),
                    winLitB: new Color(0.90f, 0.86f, 0.68f),
                    cols: 12, rows: 18, padX: 3, padY: 5, litChance: 0.24f,
                    smoothness: 0.84f, metallic: 0.52f, emisPower: 0.42f, normal: null, seed: 1001),

                // 1: Dark Polished Granite Financial Tower
                CreateMatrixFacade("MAT_Matrix_GraniteTower",
                    wallCol: new Color(0.22f, 0.26f, 0.25f),
                    mullionCol: new Color(0.10f, 0.12f, 0.12f),
                    winDark: new Color(0.06f, 0.11f, 0.13f),
                    winLitA: new Color(0.76f, 0.86f, 0.78f),
                    winLitB: new Color(0.92f, 0.82f, 0.60f),
                    cols: 8, rows: 16, padX: 7, padY: 6, litChance: 0.20f,
                    smoothness: 0.52f, metallic: 0.22f, emisPower: 0.36f, normal: conc1Norm, seed: 1002),

                // 2: Brutalist Precast Concrete Coffered Office
                CreateMatrixFacade("MAT_Matrix_BrutalistConcrete",
                    wallCol: new Color(0.45f, 0.49f, 0.47f),
                    mullionCol: new Color(0.22f, 0.25f, 0.24f),
                    winDark: new Color(0.08f, 0.12f, 0.14f),
                    winLitA: new Color(0.70f, 0.84f, 0.78f),
                    winLitB: new Color(0.88f, 0.82f, 0.66f),
                    cols: 8, rows: 14, padX: 8, padY: 8, litChance: 0.18f,
                    smoothness: 0.22f, metallic: 0.04f, emisPower: 0.30f, normal: conc1Norm, seed: 1003),

                // 3: Early-1900s Downtown Stone Bank / Hotel Block
                CreateMatrixFacade("MAT_Matrix_LimestoneClassic",
                    wallCol: new Color(0.56f, 0.54f, 0.48f),
                    mullionCol: new Color(0.28f, 0.27f, 0.24f),
                    winDark: new Color(0.09f, 0.12f, 0.13f),
                    winLitA: new Color(0.94f, 0.84f, 0.60f),
                    winLitB: new Color(0.76f, 0.84f, 0.80f),
                    cols: 7, rows: 11, padX: 12, padY: 8, litChance: 0.17f,
                    smoothness: 0.18f, metallic: 0.0f, emisPower: 0.30f, normal: conc2Norm, seed: 1004),

                // 4: Gritty Urban Dark Brick Apartment / Loft
                CreateMatrixFacade("MAT_Matrix_BrickLoft",
                    wallCol: new Color(0.36f, 0.23f, 0.19f),
                    mullionCol: new Color(0.18f, 0.14f, 0.12f),
                    winDark: new Color(0.07f, 0.09f, 0.10f),
                    winLitA: new Color(0.96f, 0.80f, 0.52f),
                    winLitB: new Color(0.84f, 0.74f, 0.54f),
                    cols: 8, rows: 12, padX: 11, padY: 9, litChance: 0.19f,
                    smoothness: 0.16f, metallic: 0.0f, emisPower: 0.34f, normal: conc1Norm, seed: 1005),

                // 5: Dark Industrial Steel & Clerestory Facade
                CreateMatrixFacade("MAT_Matrix_Industrial",
                    wallCol: new Color(0.26f, 0.30f, 0.29f),
                    mullionCol: new Color(0.14f, 0.16f, 0.16f),
                    winDark: new Color(0.07f, 0.10f, 0.11f),
                    winLitA: new Color(0.68f, 0.86f, 0.74f),
                    winLitB: new Color(0.86f, 0.78f, 0.56f),
                    cols: 6, rows: 10, padX: 6, padY: 14, litChance: 0.16f,
                    smoothness: 0.32f, metallic: 0.35f, emisPower: 0.28f, normal: factNorm, seed: 1006)
            };

            return p;
        }

        private static Material CreatePavementMat(string name, Texture2D diff, Texture2D norm, Vector2 tiling)
        {
            Material mat = CreateOrUpdateLit(name, new Color(0.84f, 0.87f, 0.85f), 0.16f, 0.02f);
            if (diff != null)
            {
                mat.SetTexture("_BaseMap", diff);
                mat.SetTextureScale("_BaseMap", tiling);
            }
            if (norm != null)
            {
                mat.SetTexture("_BumpMap", norm);
                mat.SetTextureScale("_BumpMap", tiling);
                mat.SetFloat("_BumpScale", 0.45f);
                mat.EnableKeyword("_NORMALMAP");
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateRoadMat(string name, Texture2D diff, Texture2D norm, Vector2 tiling)
        {
            Material mat = CreateOrUpdateLit(name, new Color(0.46f, 0.50f, 0.49f), 0.44f, 0.04f);
            if (diff != null)
            {
                mat.SetTexture("_BaseMap", diff);
                mat.SetTextureScale("_BaseMap", tiling);
            }
            if (norm != null)
            {
                mat.SetTexture("_BumpMap", norm);
                mat.SetTextureScale("_BumpMap", tiling);
                mat.SetFloat("_BumpScale", 1.15f);
                mat.EnableKeyword("_NORMALMAP");
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Texture2D GeneratePavementTexture(string path)
        {
            const int size = 512;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            Color[] pix = new Color[size * size];
            System.Random rng = new System.Random(303);

            int grid = 4;
            int cell = size / grid;
            float[,] tileShade = new float[grid, grid];
            for (int gx = 0; gx < grid; gx++)
                for (int gy = 0; gy < grid; gy++)
                    tileShade[gx, gy] = Mathf.Lerp(0.92f, 1.07f, (float)rng.NextDouble());

            Color baseConcrete = new Color(0.50f, 0.53f, 0.51f, 1f);
            for (int y = 0; y < size; y++)
            {
                int gy = Math.Min(grid - 1, y / cell);
                int ly = y - gy * cell;
                for (int x = 0; x < size; x++)
                {
                    int gx = Math.Min(grid - 1, x / cell);
                    int lx = x - gx * cell;

                    bool seam = lx < 4 || ly < 4 || lx >= cell - 2 || ly >= cell - 2;
                    float speckle = 0.94f + (((x * 41 + y * 23) ^ (x * 13)) & 15) * 0.008f;
                    Color c = baseConcrete * tileShade[gx, gy] * speckle;
                    if (seam) c *= 0.58f;
                    c.a = 1f;
                    pix[y * size + x] = c;
                }
            }

            tex.SetPixels(pix);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            TextureImporter ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti != null)
            {
                ti.wrapMode = TextureWrapMode.Repeat;
                ti.maxTextureSize = 512;
                ti.anisoLevel = 8;
                ti.textureCompression = TextureImporterCompression.Compressed;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Material CreateMatrixFacade(
            string matName,
            Color wallCol,
            Color mullionCol,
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
            float emisPower,
            Texture2D normal,
            int seed)
        {
            const int size = 512;
            string diffPath = $"{CityTexturesFolder}/{matName}_Diff.png";
            string emisPath = $"{CityTexturesFolder}/{matName}_Emis.png";

            Texture2D diff = new Texture2D(size, size, TextureFormat.RGBA32, true);
            Texture2D emis = new Texture2D(size, size, TextureFormat.RGBA32, true);
            Color[] dPix = new Color[size * size];
            Color[] ePix = new Color[size * size];

            System.Random rng = new System.Random(seed);
            int cellW = size / cols;
            int cellH = size / rows;

            bool[,] isLit = new bool[cols, rows];
            Color[,] litCol = new Color[cols, rows];
            float[,] shadeVar = new float[cols, rows];
            float[,] blindHeight = new float[cols, rows];

            for (int c = 0; c < cols; c++)
            {
                for (int r = 0; r < rows; r++)
                {
                    isLit[c, r] = rng.NextDouble() < litChance;
                    litCol[c, r] = Color.Lerp(winLitA, winLitB, (float)rng.NextDouble()) * Mathf.Lerp(0.75f, 1.05f, (float)rng.NextDouble());
                    shadeVar[c, r] = Mathf.Lerp(0.84f, 1.18f, (float)rng.NextDouble());
                    blindHeight[c, r] = rng.NextDouble() < 0.45 ? Mathf.Lerp(0.45f, 0.85f, (float)rng.NextDouble()) : 1.05f;
                }
            }

            for (int y = 0; y < size; y++)
            {
                int r = Math.Min(rows - 1, y / cellH);
                int ly = y - r * cellH;
                bool floorSpandrel = ly < 4;
                float vGrad = Mathf.Lerp(0.90f, 1.06f, (float)y / size);

                for (int x = 0; x < size; x++)
                {
                    int c = Math.Min(cols - 1, x / cellW);
                    int lx = x - c * cellW;
                    int idx = y * size + x;

                    bool inWin = lx >= padX && lx < cellW - padX && ly >= padY && ly < cellH - padY;
                    bool inFrame = !inWin && lx >= padX - 2 && lx < cellW - padX + 2 && ly >= padY - 2 && ly < cellH - padY + 2;

                    if (inWin)
                    {
                        int winW = Math.Max(1, cellW - padX * 2);
                        int winH = Math.Max(1, cellH - padY * 2);
                        int wx = lx - padX;
                        int wy = ly - padY;
                        float wyNorm = (float)wy / winH;

                        // Fine center vertical mullion bar inside wider windows
                        bool midMullion = winW >= 18 && Math.Abs(wx - winW / 2) == 0;
                        bool sillShadow = wy >= winH - 2;

                        if (midMullion || sillShadow)
                        {
                            dPix[idx] = mullionCol * 0.8f;
                            ePix[idx] = Color.black;
                        }
                        else if (isLit[c, r])
                        {
                            bool behindBlind = wyNorm > blindHeight[c, r];
                            float blindMul = behindBlind ? 0.42f : Mathf.Lerp(0.78f, 1.04f, wyNorm);
                            Color lc = litCol[c, r] * blindMul;
                            dPix[idx] = lc;
                            ePix[idx] = lc;
                        }
                        else
                        {
                            // Subtle architectural sky/horizon reflection gradient inside dark glass
                            float refl = Mathf.Lerp(0.76f, 1.28f, wyNorm);
                            bool behindBlind = wyNorm > blindHeight[c, r];
                            Color dc = winDark * shadeVar[c, r] * refl * (behindBlind ? 0.72f : 1.0f);
                            dPix[idx] = dc;
                            ePix[idx] = Color.black;
                        }
                    }
                    else if (inFrame)
                    {
                        dPix[idx] = mullionCol;
                        ePix[idx] = Color.black;
                    }
                    else
                    {
                        float rainStreak = 0.94f + (((x * 29) ^ (x * 7)) & 7) * 0.012f;
                        float grain = 0.96f + ((x * 37 + y * 17) & 7) * 0.01f;
                        float spandrel = floorSpandrel ? 0.76f : 1.0f;
                        dPix[idx] = wallCol * rainStreak * grain * spandrel * vGrad;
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
            UnityEngine.Object.DestroyImmediate(diff);
            UnityEngine.Object.DestroyImmediate(emis);

            ImportCityTex(diffPath);
            ImportCityTex(emisPath);

            Texture2D diffTex = AssetDatabase.LoadAssetAtPath<Texture2D>(diffPath);
            Texture2D emisTex = AssetDatabase.LoadAssetAtPath<Texture2D>(emisPath);

            Material mat = CreateOrUpdateLit(matName, Color.white, smoothness, metallic);
            mat.SetTexture("_BaseMap", diffTex);
            mat.SetTexture("_EmissionMap", emisTex);
            mat.SetColor("_EmissionColor", Color.white * emisPower);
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

        private static void ImportCityTex(string path)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            TextureImporter ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) return;
            ti.wrapMode = TextureWrapMode.Repeat;
            ti.maxTextureSize = 512;
            ti.anisoLevel = 4;
            ti.textureCompression = TextureImporterCompression.Compressed;
            ti.SaveAndReimport();
        }

        // =========================================================================
        // HELPERS
        // =========================================================================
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
                if (col != null) UnityEngine.Object.DestroyImmediate(col);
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

        private static void DestroyIfFound(string name)
        {
            GameObject g = GameObject.Find(name);
            if (g != null) UnityEngine.Object.DestroyImmediate(g);
        }

        private static Material CreateOrUpdateLit(string name, Color col, float smoothness, float metallic)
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

        private static Material CreateOrUpdateEmissive(string name, Color col, float intensity)
        {
            Material mat = CreateOrUpdateLit(name, col, 0.25f, 0f);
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
