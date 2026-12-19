using System.IO;
using TheAnomaly.Vehicles;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TheAnomaly.Editor
{
    /// <summary>
    /// One-click setup applying downloaded Poly Haven 1K CC0 PBR textures (Diffuse + NormalMap)
    /// to roads and brutalist buildings, syncing GTA IV driving physics onto Sedan_1999,
    /// and upgrading Sedan_1999 to either a user-dropped custom FBX/OBJ in Art/Meshes/Cars/
    /// or a high-detail sculpted 1990s Mercedes W124 / Lincoln luxury sedan.
    /// </summary>
    public static class PBRAndCarSetup
    {
        private const string PbrFolder = "Assets/_Project/Art/Textures/PBR";
        private const string CarsFolder = "Assets/_Project/Art/Meshes/Cars";
        private const string MaterialsFolder = "Assets/_Project/Art/Materials";
        private const string BakedFolder = "Assets/_Project/Art/Meshes/Baked";

        [MenuItem("The Anomaly/Archive (Legacy)/Setup/Apply Real PBR Textures & Realistic Sedan")]
        public static void ApplyAll()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[PBRAndCarSetup] Stop Play Mode first, then run Apply Real PBR Textures & Realistic Sedan.");
                return;
            }

            if (!Directory.Exists(CarsFolder)) Directory.CreateDirectory(CarsFolder);
            if (!Directory.Exists(MaterialsFolder)) Directory.CreateDirectory(MaterialsFolder);

            ConfigurePBRTextureImporters();
            ApplyPBRToMaterials();
            UpgradeSedanWithGTAIVPhysicsAndModel();
            UpgradeBoxTruckWithKenney();
            TightenCharacterGrounding();

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[PBRAndCarSetup] Applied Poly Haven PBR textures, Kenney Car Kit sedan (4.05m realistic scale) & delivery truck, GTA IV physics, and grounded characters. Press Ctrl+S!");
        }

        private static void ConfigurePBRTextureImporters()
        {
            if (!Directory.Exists(PbrFolder)) return;

            string[] files = Directory.GetFiles(PbrFolder, "*.jpg");
            foreach (string f in files)
            {
                string assetPath = f.Replace("\\", "/");
                TextureImporter ti = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                if (ti == null) continue;

                bool isNormal = assetPath.ToLowerInvariant().Contains("nor_gl");
                bool changed = false;

                TextureImporterType desiredType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                if (ti.textureType != desiredType) { ti.textureType = desiredType; changed = true; }
                if (ti.wrapMode != TextureWrapMode.Repeat) { ti.wrapMode = TextureWrapMode.Repeat; changed = true; }
                if (ti.anisoLevel != 4) { ti.anisoLevel = 4; changed = true; }
                if (ti.maxTextureSize != 1024) { ti.maxTextureSize = 1024; changed = true; }
                if (ti.textureCompression != TextureImporterCompression.Compressed) { ti.textureCompression = TextureImporterCompression.Compressed; changed = true; }

                if (changed) ti.SaveAndReimport();
            }
        }

        private static void ApplyPBRToMaterials()
        {
            Texture2D asphaltDiff = LoadTex("asphalt_04_diff.jpg");
            if (asphaltDiff == null) asphaltDiff = LoadTex("asphalt_02_diff.jpg");
            Texture2D asphaltNorm = LoadTex("asphalt_04_nor_gl.jpg");
            if (asphaltNorm == null) asphaltNorm = LoadTex("asphalt_02_nor_gl.jpg");
            Texture2D conc1Diff = LoadTex("concrete_wall_008_diff.jpg");
            Texture2D conc1Norm = LoadTex("concrete_wall_008_nor_gl.jpg");
            Texture2D conc2Diff = LoadTex("concrete_layers_02_diff.jpg");
            Texture2D conc2Norm = LoadTex("concrete_layers_02_nor_gl.jpg");
            Texture2D factDiff = LoadTex("factory_wall_diff.jpg");
            Texture2D factNorm = LoadTex("factory_wall_nor_gl.jpg");

            // Subtle cool 1999 Matrix neo-noir tint over photorealistic PBR albedo
            SetMatPBR("MAT_Asphalt", asphaltDiff, asphaltNorm, new Vector2(22f, 22f), new Color(0.52f, 0.58f, 0.55f), 0.44f, 1.15f);
            SetMatPBR("MAT_Concrete_Dark", conc1Diff, conc1Norm, new Vector2(3f, 2f), new Color(0.68f, 0.74f, 0.70f), 0.14f, 1.25f);
            SetMatPBR("MAT_Concrete_Light", conc2Diff, conc2Norm, new Vector2(2f, 2f), new Color(0.76f, 0.82f, 0.78f), 0.16f, 1.15f);
            SetMatPBR("MAT_Concrete_Trim", factDiff != null ? factDiff : conc1Diff, factNorm != null ? factNorm : conc1Norm, new Vector2(4f, 1f), new Color(0.52f, 0.58f, 0.54f), 0.12f, 1.2f);
            SetMatPBR("MAT_SidewalkCurb", conc2Diff, conc2Norm, new Vector2(14f, 1f), new Color(0.78f, 0.84f, 0.80f), 0.15f, 1.0f);

            // Add weathered concrete normal map onto the office-window tower material (keep its lit windows albedo)
            Material winMat = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsFolder}/MAT_Concrete_Mid.mat");
            if (winMat != null && conc1Norm != null)
            {
                winMat.SetTexture("_BumpMap", conc1Norm);
                winMat.SetFloat("_BumpScale", 0.55f);
                winMat.EnableKeyword("_NORMALMAP");
                EditorUtility.SetDirty(winMat);
            }
        }

        private static void UpgradeSedanWithGTAIVPhysicsAndModel()
        {
            GameObject car = GameObject.Find("Sedan_1999");
            if (car == null) return;

            // Sync GTA IV weighted suspension & mass into serialized component overrides
            ArcadeCarController ctrl = car.GetComponent<ArcadeCarController>();
            if (ctrl != null)
            {
                SerializedObject so = new SerializedObject(ctrl);
                SetFloatIfFound(so, "restLength", 0.62f);
                SetFloatIfFound(so, "springTravel", 0.34f);
                SetFloatIfFound(so, "springStiffness", 22000f);
                SetFloatIfFound(so, "damperStiffness", 2850f);
                SetFloatIfFound(so, "wheelRadius", 0.38f);
                SetFloatIfFound(so, "antiRollForce", 2400f);
                SetFloatIfFound(so, "defaultMass", 1680f);
                SetFloatIfFound(so, "maxSpeed", 34f);
                SetFloatIfFound(so, "motorForce", 16500f);
                SetFloatIfFound(so, "brakeForce", 26000f);
                SetFloatIfFound(so, "lowSpeedSteerAngle", 34f);
                SetFloatIfFound(so, "highSpeedSteerAngle", 14f);
                SetFloatIfFound(so, "frontLateralGrip", 8.2f);
                SetFloatIfFound(so, "rearLateralGrip", 6.8f);
                SetFloatIfFound(so, "handbrakeRearGrip", 1.35f);
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            Rigidbody rb = car.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.mass = 1680f;
                rb.angularDamping = 0.65f;
                rb.linearDamping = 0.08f;
            }

            // Check if user dropped a custom FBX/OBJ car into Assets/_Project/Art/Meshes/Cars/
            string customCarPath = FindFirstCustomCar();
            if (!string.IsNullOrEmpty(customCarPath))
            {
                AttachCustomCarModel(car, customCarPath);
                return;
            }

            // Otherwise build a high-detail sculpted 1990s Mercedes W124 / Lincoln luxury sedan
            BuildDetailed1990sSedan(car);
        }

        private static string FindFirstCustomCar()
        {
            string[] preferred =
            {
                $"{CarsFolder}/Kenney/sedan.fbx",
                $"{CarsFolder}/Kenney/sedan-sports.fbx",
                $"{CarsFolder}/Kenney/suv-luxury.fbx"
            };
            foreach (string p in preferred)
            {
                if (File.Exists(p)) return p;
            }

            if (!Directory.Exists(CarsFolder)) return null;
            foreach (string ext in new[] { "*.fbx", "*.obj" })
            {
                string[] files = Directory.GetFiles(CarsFolder, ext, SearchOption.AllDirectories);
                if (files.Length > 0) return files[0].Replace("\\", "/");
            }
            return null;
        }

        private static void AttachCustomCarModel(GameObject car, string assetPath)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (prefab == null) return;

            // Remove ALL previous Sedan_Visual children so nothing can ever fuse/duplicate
            for (int i = car.transform.childCount - 1; i >= 0; i--)
            {
                Transform ch = car.transform.GetChild(i);
                if (ch.name == "Sedan_Visual" || ch.name == "TailStrip")
                {
                    Object.DestroyImmediate(ch.gameObject);
                }
            }

            // Explicitly hide MeshRenderers on original physics proxy cubes & procedural cylinder wheels
            string[] proxyNames = { "Chassis", "Cabin", "WheelVisual_0", "WheelVisual_1", "WheelVisual_2", "WheelVisual_3" };
            foreach (string pName in proxyNames)
            {
                Transform pt = car.transform.Find(pName);
                if (pt == null) continue;
                foreach (Renderer r in pt.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            }

            // Temporarily reset parent rotation to identity when measuring bounds so parked car yaw
            // never causes a false 90-degree sideways flip!
            Quaternion savedCarRot = car.transform.rotation;
            car.transform.rotation = Quaternion.identity;

            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, car.transform);
            inst.name = "Sedan_Visual";
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity; // Kenney FBX cars face +Z natively

            // Convert Kenney materials to URP/Lit using Textures/colormap.png
            ApplyKenneyCarMaterial(inst, new Color(0.55f, 0.62f, 0.58f, 1f));

            Renderer[] rends = inst.GetComponentsInChildren<Renderer>(true);
            if (rends.Length > 0)
            {
                Bounds b = rends[0].bounds;
                for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);

                // Realistic compact/mid-size sedan length vs 1.78m human (~4.05m long)
                float maxHoriz = Mathf.Max(b.size.x, b.size.z);
                if (maxHoriz > 0.05f)
                {
                    float scale = 4.05f / maxHoriz;
                    inst.transform.localScale = Vector3.one * scale;
                }

                // Only rotate 90 deg if the unrotated source mesh itself is wider along X than Z
                if (b.size.x > b.size.z * 1.15f)
                {
                    inst.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                }

                // Ground bottom of tires at y = -0.32m relative to car root (matches suspension ride height)
                b = rends[0].bounds;
                for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
                float desiredMinY = car.transform.position.y - 0.32f;
                inst.transform.localPosition += Vector3.up * (desiredMinY - b.min.y);
            }

            car.transform.rotation = savedCarRot;

            // Resize physics colliders & wheel anchors to match the 4.05m sedan
            Transform chassis = car.transform.Find("Chassis");
            if (chassis != null) { chassis.localPosition = new Vector3(0f, 0.38f, 0f); chassis.localScale = new Vector3(1.78f, 0.62f, 3.95f); }
            Transform cabin = car.transform.Find("Cabin");
            if (cabin != null) { cabin.localPosition = new Vector3(0f, 0.92f, -0.15f); cabin.localScale = new Vector3(1.52f, 0.56f, 2.0f); }
            Transform exitPt = car.transform.Find("ExitPoint");
            if (exitPt != null) exitPt.localPosition = new Vector3(-2.05f, 0.4f, 0f);

            Vector3[] anchors =
            {
                new Vector3(-0.78f, 0.32f, 1.24f),
                new Vector3(0.78f, 0.32f, 1.24f),
                new Vector3(-0.78f, 0.32f, -1.24f),
                new Vector3(0.78f, 0.32f, -1.24f)
            };
            for (int i = 0; i < 4; i++)
            {
                Transform a = car.transform.Find($"WheelAnchor_{i}");
                if (a != null) a.localPosition = anchors[i];
            }

            Debug.Log($"[PBRAndCarSetup] Attached Kenney/custom car model: {assetPath} (scaled to 4.05m realistic proportion).");
        }

        private static void UpgradeBoxTruckWithKenney()
        {
            string deliveryPath = $"{CarsFolder}/Kenney/delivery.fbx";
            if (!File.Exists(deliveryPath)) return;
            GameObject truck = GameObject.Find("BoxTruck_TrafficBias");
            if (truck == null) return;

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(deliveryPath);
            if (prefab == null) return;

            Transform oldVis = truck.transform.Find("Truck_Visual");
            if (oldVis != null) Object.DestroyImmediate(oldVis.gameObject);
            MeshRenderer rootRend = truck.GetComponent<MeshRenderer>();
            if (rootRend != null) rootRend.enabled = false;

            Vector3 ps = truck.transform.localScale;
            GameObject wrapper = new GameObject("Truck_Visual");
            wrapper.transform.SetParent(truck.transform, false);
            wrapper.transform.localPosition = Vector3.zero;
            wrapper.transform.localScale = new Vector3(1f / ps.x, 1f / ps.y, 1f / ps.z);

            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, wrapper.transform);
            inst.name = "Kenney_Delivery";
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.Euler(0f, 90f, 0f); // Drives along +X
            inst.transform.localScale = Vector3.one * 1.65f;
            ApplyKenneyCarMaterial(inst, new Color(0.62f, 0.68f, 0.64f, 1f));

            Renderer[] rends = inst.GetComponentsInChildren<Renderer>(true);
            if (rends.Length > 0)
            {
                Bounds b = rends[0].bounds;
                for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
                wrapper.transform.position += Vector3.up * (0f - b.min.y);
            }
        }

        private static void ApplyKenneyCarMaterial(GameObject root, Color tint)
        {
            string texPath = $"{CarsFolder}/Kenney/Textures/colormap.png";
            Texture2D colormap = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            string matPath = $"{MaterialsFolder}/MAT_KenneyCar_Noir.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, matPath);
            }
            if (colormap != null) mat.SetTexture("_BaseMap", colormap);
            mat.SetColor("_BaseColor", tint);
            mat.SetFloat("_Smoothness", 0.62f);
            mat.SetFloat("_Metallic", 0.25f);
            EditorUtility.SetDirty(mat);

            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                Material[] mats = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = mat;
                r.sharedMaterials = mats;
            }
        }

        private static void TightenCharacterGrounding()
        {
            CharacterController cc = Object.FindAnyObjectByType<CharacterController>();
            if (cc != null)
            {
                cc.skinWidth = 0.01f;
                cc.center = new Vector3(0f, 0.88f, 0f);
                EditorUtility.SetDirty(cc);
            }

            UnityEngine.AI.NavMeshAgent[] agents = Object.FindObjectsByType<UnityEngine.AI.NavMeshAgent>(FindObjectsSortMode.None);
            foreach (UnityEngine.AI.NavMeshAgent a in agents)
            {
                a.baseOffset = -0.02f;
                // Remove leftover floating Visor cube from early M4 greybox NPCs
                Transform visor = a.transform.Find("Visor");
                if (visor != null) Object.DestroyImmediate(visor.gameObject);
                EditorUtility.SetDirty(a);
            }
        }

        private static void BuildDetailed1990sSedan(GameObject car)
        {
            Transform oldVis = car.transform.Find("Sedan_Visual");
            if (oldVis != null) Object.DestroyImmediate(oldVis.gameObject);

            Mesh cube = AssetDatabase.LoadAssetAtPath<Mesh>($"{BakedFolder}/Cube_WireBaked.asset") ?? Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            Mesh cyl = AssetDatabase.LoadAssetAtPath<Mesh>($"{BakedFolder}/Cylinder_WireBaked.asset") ?? Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");

            Material paint = GetOrCreateLit("MAT_Sedan_Clearcoat", "#111A17", 0.80f, 0.58f);
            Material trim = GetOrCreateLit("MAT_CarTrim", "#0B0E0D", 0.22f, 0.12f);
            Material glass = GetOrCreateLit("MAT_CarGlass", "#06100E", 0.94f, 0.35f);
            Material chrome = GetOrCreateLit("MAT_ChromeRim", "#B4C4BC", 0.88f, 0.92f);
            Material interior = GetOrCreateLit("MAT_CarInterior", "#181B1A", 0.15f, 0f);
            Material headlight = GetOrCreateEmissive("MAT_Headlight", "#E4FFEF", 2.8f);
            Material amber = GetOrCreateEmissive("MAT_AmberSignal", "#FF9E22", 2.2f);
            Material taillight = GetOrCreateEmissive("MAT_TailLight", "#FF2A3C", 2.4f);
            Material plate = GetOrCreateLit("MAT_LicensePlate", "#D6DDD8", 0.2f, 0f);

            GameObject vis = new GameObject("Sedan_Visual");
            vis.transform.SetParent(car.transform, false);
            vis.transform.localScale = Vector3.one;

            // Main sculpted tub (5.05m long x 1.98m wide x 1.48m tall roof)
            Part("LowerTub", vis.transform, new Vector3(0f, 0.48f, 0f), new Vector3(1.96f, 0.48f, 4.92f), paint, cube);
            Part("UpperBeltline", vis.transform, new Vector3(0f, 0.72f, 0.05f), new Vector3(1.90f, 0.14f, 4.78f), paint, cube);

            // Recessed dark wheel wells & flared fender arches
            float[] archZ = { 1.54f, -1.54f };
            float[] archX = { -0.94f, 0.94f };
            foreach (float z in archZ)
            {
                foreach (float x in archX)
                {
                    Part("WheelWell", vis.transform, new Vector3(x * 0.92f, 0.38f, z), new Vector3(0.28f, 0.56f, 0.94f), trim, cube);
                    Part("FenderFlare", vis.transform, new Vector3(x * 1.04f, 0.60f, z), new Vector3(0.10f, 0.14f, 0.98f), paint, cube);
                }
            }

            // Wraparound bumpers, lower lip spoiler & rocker side skirts
            Part("FrontBumper", vis.transform, new Vector3(0f, 0.30f, 2.50f), new Vector3(2.02f, 0.26f, 0.26f), trim, cube);
            Part("FrontBumperChrome", vis.transform, new Vector3(0f, 0.37f, 2.63f), new Vector3(1.92f, 0.035f, 0.02f), chrome, cube);
            Part("RearBumper", vis.transform, new Vector3(0f, 0.31f, -2.50f), new Vector3(2.02f, 0.27f, 0.26f), trim, cube);
            Part("RearBumperChrome", vis.transform, new Vector3(0f, 0.38f, -2.63f), new Vector3(1.92f, 0.035f, 0.02f), chrome, cube);
            Part("Rocker_L", vis.transform, new Vector3(-0.99f, 0.26f, 0f), new Vector3(0.08f, 0.14f, 2.24f), trim, cube);
            Part("Rocker_R", vis.transform, new Vector3(0.99f, 0.26f, 0f), new Vector3(0.08f, 0.14f, 2.24f), trim, cube);

            // Chrome side rub-strip molding & 4 door handles
            Part("Molding_L", vis.transform, new Vector3(-0.99f, 0.50f, 0f), new Vector3(0.03f, 0.04f, 4.45f), chrome, cube);
            Part("Molding_R", vis.transform, new Vector3(0.99f, 0.50f, 0f), new Vector3(0.03f, 0.04f, 4.45f), chrome, cube);
            Part("Handle_FL", vis.transform, new Vector3(-0.97f, 0.72f, 0.22f), new Vector3(0.05f, 0.04f, 0.16f), chrome, cube);
            Part("Handle_FR", vis.transform, new Vector3(0.97f, 0.72f, 0.22f), new Vector3(0.05f, 0.04f, 0.16f), chrome, cube);
            Part("Handle_RL", vis.transform, new Vector3(-0.97f, 0.72f, -0.78f), new Vector3(0.05f, 0.04f, 0.16f), chrome, cube);
            Part("Handle_RR", vis.transform, new Vector3(0.97f, 0.72f, -0.78f), new Vector3(0.05f, 0.04f, 0.16f), chrome, cube);

            // Long tapered hood + chrome radiator grille with vertical slats + hood star emblem
            Part("Hood", vis.transform, new Vector3(0f, 0.80f, 1.62f), new Vector3(1.80f, 0.10f, 1.68f), paint, cube, Quaternion.Euler(2.8f, 0f, 0f));
            Part("GrilleBack", vis.transform, new Vector3(0f, 0.58f, 2.48f), new Vector3(0.86f, 0.28f, 0.06f), trim, cube);
            Part("GrilleFrameTop", vis.transform, new Vector3(0f, 0.72f, 2.51f), new Vector3(0.90f, 0.035f, 0.03f), chrome, cube);
            Part("GrilleFrameBot", vis.transform, new Vector3(0f, 0.44f, 2.51f), new Vector3(0.90f, 0.035f, 0.03f), chrome, cube);
            for (int s = -3; s <= 3; s++)
                Part($"GrilleSlat_{s}", vis.transform, new Vector3(s * 0.11f, 0.58f, 2.51f), new Vector3(0.02f, 0.26f, 0.03f), chrome, cube);
            Part("HoodOrnament", vis.transform, new Vector3(0f, 0.86f, 2.38f), new Vector3(0.05f, 0.08f, 0.02f), chrome, cube);

            // Dual headlights + amber corner turn signals + front plate
            Part("Headlight_L", vis.transform, new Vector3(-0.62f, 0.58f, 2.48f), new Vector3(0.32f, 0.18f, 0.05f), headlight, cube);
            Part("Headlight_R", vis.transform, new Vector3(0.62f, 0.58f, 2.48f), new Vector3(0.32f, 0.18f, 0.05f), headlight, cube);
            Part("Signal_FL", vis.transform, new Vector3(-0.88f, 0.58f, 2.44f), new Vector3(0.18f, 0.17f, 0.12f), amber, cube);
            Part("Signal_FR", vis.transform, new Vector3(0.88f, 0.58f, 2.44f), new Vector3(0.18f, 0.17f, 0.12f), amber, cube);
            Part("PlateFront", vis.transform, new Vector3(0f, 0.29f, 2.64f), new Vector3(0.36f, 0.12f, 0.02f), plate, cube);

            // Greenhouse cabin (roof top at 1.48m), interior seats, wipers, A/B/C pillars
            Part("Roof", vis.transform, new Vector3(0f, 1.43f, -0.22f), new Vector3(1.62f, 0.10f, 2.02f), paint, cube);
            Part("CabinGlass", vis.transform, new Vector3(0f, 1.11f, -0.22f), new Vector3(1.66f, 0.58f, 2.08f), glass, cube);
            Part("InteriorDash", vis.transform, new Vector3(0f, 0.92f, 0.45f), new Vector3(1.48f, 0.28f, 0.42f), interior, cube);
            Part("SeatHeadrest_L", vis.transform, new Vector3(-0.42f, 1.18f, -0.10f), new Vector3(0.28f, 0.24f, 0.14f), interior, cube);
            Part("SeatHeadrest_R", vis.transform, new Vector3(0.42f, 1.18f, -0.10f), new Vector3(0.28f, 0.24f, 0.14f), interior, cube);

            Part("Windshield", vis.transform, new Vector3(0f, 1.11f, 0.92f), new Vector3(1.64f, 0.62f, 0.08f), glass, cube, Quaternion.Euler(-31f, 0f, 0f));
            Part("RearWindow", vis.transform, new Vector3(0f, 1.11f, -1.36f), new Vector3(1.64f, 0.60f, 0.08f), glass, cube, Quaternion.Euler(29f, 0f, 0f));
            Part("Wiper_L", vis.transform, new Vector3(-0.35f, 0.87f, 1.05f), new Vector3(0.55f, 0.02f, 0.02f), trim, cube, Quaternion.Euler(-28f, 0f, 8f));
            Part("Wiper_R", vis.transform, new Vector3(0.32f, 0.87f, 1.05f), new Vector3(0.55f, 0.02f, 0.02f), trim, cube, Quaternion.Euler(-28f, 0f, 8f));

            Part("Pillar_A_L", vis.transform, new Vector3(-0.82f, 1.11f, 0.90f), new Vector3(0.08f, 0.64f, 0.12f), paint, cube, Quaternion.Euler(-31f, 0f, 0f));
            Part("Pillar_A_R", vis.transform, new Vector3(0.82f, 1.11f, 0.90f), new Vector3(0.08f, 0.64f, 0.12f), paint, cube, Quaternion.Euler(-31f, 0f, 0f));
            Part("Pillar_B_L", vis.transform, new Vector3(-0.84f, 1.11f, -0.18f), new Vector3(0.07f, 0.60f, 0.15f), trim, cube);
            Part("Pillar_B_R", vis.transform, new Vector3(0.84f, 1.11f, -0.18f), new Vector3(0.07f, 0.60f, 0.15f), trim, cube);
            Part("Pillar_C_L", vis.transform, new Vector3(-0.82f, 1.11f, -1.30f), new Vector3(0.11f, 0.60f, 0.28f), paint, cube, Quaternion.Euler(29f, 0f, 0f));
            Part("Pillar_C_R", vis.transform, new Vector3(0.82f, 1.11f, -1.30f), new Vector3(0.11f, 0.60f, 0.28f), paint, cube, Quaternion.Euler(29f, 0f, 0f));

            // Side mirrors & rear antenna
            Part("Mirror_L", vis.transform, new Vector3(-1.08f, 0.94f, 0.62f), new Vector3(0.20f, 0.12f, 0.14f), paint, cube);
            Part("Mirror_R", vis.transform, new Vector3(1.08f, 0.94f, 0.62f), new Vector3(0.20f, 0.12f, 0.14f), paint, cube);
            Part("Antenna", vis.transform, new Vector3(-0.78f, 1.12f, -2.05f), new Vector3(0.02f, 0.65f, 0.02f), chrome, cyl, Quaternion.Euler(-12f, 0f, 0f));

            // Trunk, lip spoiler, multi-segment tail lights, rear plate & twin chrome exhausts
            Part("Trunk", vis.transform, new Vector3(0f, 0.80f, -1.94f), new Vector3(1.80f, 0.10f, 1.06f), paint, cube);
            Part("LipSpoiler", vis.transform, new Vector3(0f, 0.87f, -2.42f), new Vector3(1.78f, 0.05f, 0.10f), trim, cube);
            Part("TailBrake_L", vis.transform, new Vector3(-0.68f, 0.62f, -2.48f), new Vector3(0.46f, 0.16f, 0.06f), taillight, cube);
            Part("TailBrake_R", vis.transform, new Vector3(0.68f, 0.62f, -2.48f), new Vector3(0.46f, 0.16f, 0.06f), taillight, cube);
            Part("TailAmber_L", vis.transform, new Vector3(-0.88f, 0.69f, -2.47f), new Vector3(0.18f, 0.08f, 0.08f), amber, cube);
            Part("TailAmber_R", vis.transform, new Vector3(0.88f, 0.69f, -2.47f), new Vector3(0.18f, 0.08f, 0.08f), amber, cube);
            Part("PlateRear", vis.transform, new Vector3(0f, 0.56f, -2.49f), new Vector3(0.38f, 0.14f, 0.02f), plate, cube);
            Part("Exhaust_L", vis.transform, new Vector3(-0.54f, 0.22f, -2.62f), new Vector3(0.09f, 0.18f, 0.09f), chrome, cyl, Quaternion.Euler(90f, 0f, 0f));
            Part("Exhaust_R", vis.transform, new Vector3(0.54f, 0.22f, -2.62f), new Vector3(0.09f, 0.18f, 0.09f), chrome, cyl, Quaternion.Euler(90f, 0f, 0f));

            // Upgrade WheelVisuals to deep-dish chrome rims
            for (int i = 0; i < 4; i++)
            {
                Transform wv = car.transform.Find($"WheelVisual_{i}");
                if (wv == null) continue;
                wv.localScale = new Vector3(1.08f, 1.08f, 1.08f);
                Transform oldRim = wv.Find("AlloyRim");
                if (oldRim != null) Object.DestroyImmediate(oldRim.gameObject);
                float side = (i % 2 == 0) ? -0.17f : 0.17f;
                Part("AlloyRim", wv, new Vector3(side, 0f, 0f), new Vector3(0.46f, 0.05f, 0.46f), chrome, cyl, Quaternion.Euler(0f, 0f, 90f));
                Part("HubCap", wv, new Vector3(side * 1.12f, 0f, 0f), new Vector3(0.16f, 0.04f, 0.16f), trim, cyl, Quaternion.Euler(0f, 0f, 90f));
            }
        }

        private static Texture2D LoadTex(string fileName) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{PbrFolder}/{fileName}");

        private static void SetMatPBR(string matName, Texture2D diff, Texture2D norm, Vector2 tiling, Color tint, float smoothness, float bumpScale)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsFolder}/{matName}.mat");
            if (mat == null) return;
            if (diff != null) { mat.SetTexture("_BaseMap", diff); mat.SetTextureScale("_BaseMap", tiling); }
            if (norm != null) { mat.SetTexture("_BumpMap", norm); mat.SetTextureScale("_BumpMap", tiling); mat.SetFloat("_BumpScale", bumpScale); mat.EnableKeyword("_NORMALMAP"); }
            mat.SetColor("_BaseColor", tint);
            mat.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(mat);
        }

        private static void SetFloatIfFound(SerializedObject so, string propName, float val)
        {
            SerializedProperty p = so.FindProperty(propName);
            if (p != null) p.floatValue = val;
        }

        private static void Part(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat, Mesh mesh, Quaternion? rot = null)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot ?? Quaternion.identity;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        }

        private static Material GetOrCreateLit(string name, string hex, float smoothness, float metallic)
        {
            string path = $"{MaterialsFolder}/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, path); }
            ColorUtility.TryParseHtmlString(hex, out Color c);
            mat.SetColor("_BaseColor", c);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", metallic);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material GetOrCreateEmissive(string name, string hex, float intensity)
        {
            string path = $"{MaterialsFolder}/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, path); }
            ColorUtility.TryParseHtmlString(hex, out Color c);
            mat.SetColor("_BaseColor", c);
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", c * intensity);
            EditorUtility.SetDirty(mat);
            return mat;
        }
    }
}
