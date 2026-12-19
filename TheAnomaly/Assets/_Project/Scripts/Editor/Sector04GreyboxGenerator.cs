using System.IO;
using TheAnomaly.Core;
using TheAnomaly.Player;
using TheAnomaly.UI;
using TheAnomaly.Vehicles;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace TheAnomaly.Editor
{
    /// <summary>
    /// Generates the 160m x 160m (2x2 brutalist grid) Sector04_VerticalSlice scene,
    /// palette materials, PlayerRig, Sedan_1999 (4-raycast car), and Cinemachine 3/6 rigs.
    /// </summary>
    public static class Sector04GreyboxGenerator
    {
        private const string ScenePath = "Assets/_Project/Scenes/Sector04_VerticalSlice.unity";
        private const string MaterialsFolder = "Assets/_Project/Art/Materials";

        [MenuItem("The Anomaly/Archive (Legacy)/Setup/Generate M1 Sector_04 Greybox")]
        public static void GenerateSector04()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[Sector04GreyboxGenerator] Stop Play Mode first, then run Generate M1 Sector_04 Greybox.");
                return;
            }

            EnsureFolder(MaterialsFolder);
            EnsureFolder("Assets/_Project/Scenes");

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            scene.name = "Sector04_VerticalSlice";

            // Palette materials matching GAME_PLAN.md
            Material matAsphalt = GetOrCreateMaterial("MAT_Asphalt", "#101614", 0.38f);
            Material matConcreteDark = GetOrCreateMaterial("MAT_Concrete_Dark", "#2E3532", 0.08f);
            Material matConcreteMid = GetOrCreateMaterial("MAT_Concrete_Mid", "#46504B", 0.10f);
            Material matConcreteLight = GetOrCreateMaterial("MAT_Concrete_Light", "#5A635E", 0.12f);
            Material matMatteBlack = GetOrCreateMaterial("MAT_MatteBlack", "#050706", 0.05f);
            Material matSedan = GetOrCreateMaterial("MAT_Sedan_1999", "#24302C", 0.32f);
            Material matPhosphor = GetOrCreateEmissiveMaterial("MAT_PhosphorGreen", "#39FF7A", 2.0f);
            Material matWarnRed = GetOrCreateEmissiveMaterial("MAT_WarningRed", "#FF2A3C", 2.0f);
            Material matRoadLine = GetOrCreateMaterial("MAT_RoadLine", "#7EA88E", 0.1f);

            ConfigureEnvironment();
            BuildSectorGeometry(matAsphalt, matConcreteDark, matConcreteMid, matConcreteLight, matPhosphor, matWarnRed, matRoadLine);

            GameObject player = CreatePlayerRig(new Vector3(-36f, 0.1f, -44f), matMatteBlack, matPhosphor);
            ArcadeCarController sedan = CreateSedan(new Vector3(-24f, 0.8f, -38f), Quaternion.Euler(0f, 90f, 0f), matSedan, matMatteBlack, matPhosphor);

            SetupCamerasAndBootstrap(player.transform, player.GetComponent<VehicleInteraction>());

            EditorSceneManager.SaveScene(scene, ScenePath);
            AddSceneToBuildSettings(ScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Selection.activeGameObject = sedan.gameObject;
            Debug.Log("[Sector04GreyboxGenerator] Generated Sector04_VerticalSlice.unity (160m x 160m 2x2 brutalist block). Press Play or Build And Run!");
        }

        private static void ConfigureEnvironment()
        {
            Color fogColor = Hex("#0D1613");
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = fogColor;
            RenderSettings.fogDensity = 0.014f;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = Hex("#1E3B2B") * 0.65f;

            GameObject sunObj = new GameObject("Directional Light (Overcast 1999)");
            Light sun = sunObj.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = Hex("#7EA88E");
            sun.intensity = 1.15f;
            sun.shadows = LightShadows.Hard;
            sunObj.transform.rotation = Quaternion.Euler(48f, -32f, 0f);
        }

        private static void BuildSectorGeometry(
            Material matAsphalt,
            Material matConcreteDark,
            Material matConcreteMid,
            Material matConcreteLight,
            Material matPhosphor,
            Material matWarnRed,
            Material matRoadLine)
        {
            GameObject worldRoot = new GameObject("Sector04_World");

            // 160m x 160m asphalt ground slab
            CreateBox("Ground_Asphalt_160x160", worldRoot.transform, new Vector3(0f, -0.5f, 0f), new Vector3(160f, 1f, 160f), matAsphalt);

            // Road markings (Central Cross + Perimeter Loop on 8m/4m grid)
            CreateBox("RoadDivider_NS_1", worldRoot.transform, new Vector3(0f, 0.02f, -36f), new Vector3(0.35f, 0.04f, 64f), matRoadLine, false);
            CreateBox("RoadDivider_NS_2", worldRoot.transform, new Vector3(0f, 0.02f, 36f), new Vector3(0.35f, 0.04f, 64f), matRoadLine, false);
            CreateBox("RoadDivider_EW_1", worldRoot.transform, new Vector3(-36f, 0.02f, 0f), new Vector3(64f, 0.04f, 0.35f), matRoadLine, false);
            CreateBox("RoadDivider_EW_2", worldRoot.transform, new Vector3(36f, 0.02f, 0f), new Vector3(64f, 0.04f, 0.35f), matRoadLine, false);

            // Perimeter Brutalist Containment Walls (160m bounds)
            CreateBox("Perimeter_West", worldRoot.transform, new Vector3(-82f, 8f, 0f), new Vector3(4f, 16f, 168f), matConcreteDark);
            CreateBox("Perimeter_East", worldRoot.transform, new Vector3(82f, 8f, 0f), new Vector3(4f, 16f, 168f), matConcreteDark);
            CreateBox("Perimeter_South", worldRoot.transform, new Vector3(0f, 8f, -82f), new Vector3(168f, 16f, 4f), matConcreteDark);
            CreateBox("Perimeter_North_Left", worldRoot.transform, new Vector3(-46f, 8f, 82f), new Vector3(76f, 16f, 4f), matConcreteDark);
            CreateBox("Perimeter_North_Right", worldRoot.transform, new Vector3(46f, 8f, 82f), new Vector3(76f, 16f, 4f), matConcreteDark);

            // --- SW QUADRANT: SPAWN & ALLEY + HARDLINE PAYPHONE #1 ---
            Transform sw = CreateGroup("Quadrant_SW_Spawn", worldRoot.transform);
            CreateBox("SW_Tower_Main", sw, new Vector3(-44f, 10f, -24f), new Vector3(24f, 20f, 16f), matConcreteMid);
            CreateBox("SW_Alley_Slab", sw, new Vector3(-52f, 6f, -52f), new Vector3(16f, 12f, 24f), matConcreteDark);
            CreateBox("SW_Overhang", sw, new Vector3(-36f, 5f, -56f), new Vector3(16f, 2f, 8f), matConcreteLight);
            CreatePayphone("Hardline_Payphone_01", sw, new Vector3(-30f, 0f, -50f), matConcreteDark, matPhosphor);

            // --- SE QUADRANT: MAINTENANCE ALCOVE + LOCKED CONCRETE GATE (M5 TrafficBias node) ---
            Transform se = CreateGroup("Quadrant_SE_Maintenance", worldRoot.transform);
            CreateBox("SE_Block_North", se, new Vector3(40f, 9f, -24f), new Vector3(32f, 18f, 16f), matConcreteMid);
            CreateBox("SE_Block_South", se, new Vector3(44f, 7f, -56f), new Vector3(24f, 14f, 16f), matConcreteDark);
            CreateBox("SE_Alcove_Back", se, new Vector3(58f, 4f, -40f), new Vector3(4f, 8f, 16f), matConcreteDark);
            CreateBox("SE_LockedGate_ColliderTarget", se, new Vector3(26f, 2.5f, -40f), new Vector3(1f, 5f, 14f), matWarnRed);

            // --- NW QUADRANT: ROOFTOP RELAY + WALKABLE STAIRWELL (M5 Dampener node) ---
            Transform nw = CreateGroup("Quadrant_NW_RooftopRelay", worldRoot.transform);
            CreateBox("NW_Relay_Building", nw, new Vector3(-40f, 6f, 40f), new Vector3(28f, 12f, 28f), matConcreteMid);
            CreateBox("NW_Relay_RoofCap", nw, new Vector3(-40f, 12.5f, 40f), new Vector3(30f, 1f, 30f), matConcreteLight);
            // Walkable concrete stair steps up the south face of NW Relay Building
            for (int s = 0; s < 12; s++)
            {
                float stepY = 0.5f + s * 1.0f;
                float stepZ = 14f + s * 1.15f;
                CreateBox($"NW_Stair_{s:00}", nw, new Vector3(-24f, stepY * 0.5f, stepZ), new Vector3(4f, stepY, 1.4f), matConcreteDark);
            }
            // Rooftop relay beacon
            CreateBox("NW_Dampener_Terminal", nw, new Vector3(-36f, 14f, 48f), new Vector3(2f, 2f, 2f), matWarnRed);

            // --- NE QUADRANT: CONCRETE PLAZA + JUMP RAMP + HARDLINE PAYPHONE #2 ---
            Transform ne = CreateGroup("Quadrant_NE_Plaza", worldRoot.transform);
            CreateBox("NE_Plaza_Slab", ne, new Vector3(44f, 0.2f, 40f), new Vector3(36f, 0.4f, 36f), matConcreteLight);
            CreateBox("NE_Pillar_1", ne, new Vector3(32f, 7f, 28f), new Vector3(4f, 14f, 4f), matConcreteDark);
            CreateBox("NE_Pillar_2", ne, new Vector3(56f, 7f, 28f), new Vector3(4f, 14f, 4f), matConcreteDark);
            CreateBox("NE_Pillar_3", ne, new Vector3(56f, 7f, 52f), new Vector3(4f, 14f, 4f), matConcreteDark);
            CreateBox("NE_Overpass_Tower", ne, new Vector3(52f, 11f, 60f), new Vector3(20f, 22f, 12f), matConcreteMid);
            CreatePayphone("Hardline_Payphone_02", ne, new Vector3(26f, 0.4f, 54f), matConcreteDark, matPhosphor);

            // Copyable stunt ramp in NE Plaza
            GameObject ramp = CreateBox("NE_StuntRamp_CopyTarget", ne, new Vector3(20f, 1.1f, 36f), new Vector3(6f, 0.6f, 10f), matConcreteMid);
            ramp.transform.rotation = Quaternion.Euler(-16f, 0f, 0f);

            // --- N INTERSECTION: SMART TRAFFIC LIGHT PROP ---
            Transform nInt = CreateGroup("N_Intersection_Traffic", worldRoot.transform);
            CreateBox("TrafficPole_N", nInt, new Vector3(8f, 3.5f, 10f), new Vector3(0.4f, 7f, 0.4f), matConcreteDark);
            CreateBox("TrafficArm_N", nInt, new Vector3(3f, 6.5f, 10f), new Vector3(10f, 0.35f, 0.35f), matConcreteDark);
            CreateBox("TrafficSignal_N", nInt, new Vector3(0f, 6.1f, 10f), new Vector3(1.2f, 0.8f, 0.6f), matWarnRed);

            // --- BROKEN NORTH EXIT OVERPASS + OUT-OF-BOUNDS DEV ROOM ---
            Transform overpass = CreateGroup("North_Overpass_And_DevRoom", worldRoot.transform);
            GameObject approachRamp = CreateBox("Overpass_ApproachRamp", overpass, new Vector3(0f, 2.2f, 58f), new Vector3(12f, 0.8f, 18f), matConcreteMid);
            approachRamp.transform.rotation = Quaternion.Euler(-15f, 0f, 0f);
            CreateBox("Overpass_Deck_North", overpass, new Vector3(0f, 4.5f, 78f), new Vector3(14f, 1f, 14f), matConcreteLight);

            // Dev Room shell beyond the north gap (reached in Act IV / M5)
            CreateBox("DevRoom_Floor", overpass, new Vector3(0f, 4.5f, 102f), new Vector3(20f, 1f, 20f), matConcreteDark);
            CreateBox("DevRoom_MonitorDesk", overpass, new Vector3(0f, 5.6f, 108f), new Vector3(3f, 1.2f, 1.5f), matConcreteLight);
            CreateBox("DevRoom_MonitorScreen", overpass, new Vector3(0f, 6.8f, 108.2f), new Vector3(2.2f, 1.3f, 0.2f), matPhosphor);
        }

        private static GameObject CreatePlayerRig(Vector3 position, Material matBlack, Material matAccent)
        {
            GameObject player = new GameObject("PlayerRig");
            player.transform.position = position;
            player.tag = "Player";

            CharacterController cc = player.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.35f;
            cc.center = new Vector3(0f, 0.9f, 0f);
            cc.stepOffset = 0.45f;

            player.AddComponent<PlayerMotor>();
            player.AddComponent<VehicleInteraction>();

            // Matte-black neo-noir silhouette proxy
            GameObject visual = new GameObject("Visual");
            visual.transform.SetParent(player.transform, false);

            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "SilhouetteBody";
            body.transform.SetParent(visual.transform, false);
            body.transform.localPosition = new Vector3(0f, 0.9f, 0f);
            body.transform.localScale = new Vector3(0.65f, 0.9f, 0.65f);
            Object.DestroyImmediate(body.GetComponent<Collider>());
            body.GetComponent<Renderer>().sharedMaterial = matBlack;

            // Subtle visor strip so player facing direction reads instantly
            GameObject visor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            visor.name = "Visor";
            visor.transform.SetParent(visual.transform, false);
            visor.transform.localPosition = new Vector3(0f, 1.48f, 0.26f);
            visor.transform.localScale = new Vector3(0.42f, 0.12f, 0.18f);
            Object.DestroyImmediate(visor.GetComponent<Collider>());
            visor.GetComponent<Renderer>().sharedMaterial = matAccent;

            return player;
        }

        private static ArcadeCarController CreateSedan(Vector3 position, Quaternion rotation, Material matBody, Material matWheel, Material matTrim)
        {
            GameObject carObj = new GameObject("Sedan_1999");
            carObj.transform.SetPositionAndRotation(position, rotation);

            Rigidbody rb = carObj.AddComponent<Rigidbody>();
            rb.mass = 1350f;
            rb.useGravity = false;

            // Main chassis box collider
            GameObject chassis = GameObject.CreatePrimitive(PrimitiveType.Cube);
            chassis.name = "Chassis";
            chassis.transform.SetParent(carObj.transform, false);
            chassis.transform.localPosition = new Vector3(0f, 0.45f, 0f);
            chassis.transform.localScale = new Vector3(2.0f, 0.72f, 4.4f);
            chassis.GetComponent<Renderer>().sharedMaterial = matBody;

            // Boxy 1999 cabin
            GameObject cabin = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cabin.name = "Cabin";
            cabin.transform.SetParent(carObj.transform, false);
            cabin.transform.localPosition = new Vector3(0f, 1.05f, -0.2f);
            cabin.transform.localScale = new Vector3(1.75f, 0.62f, 2.2f);
            cabin.GetComponent<Renderer>().sharedMaterial = matBody;

            // Phosphor rear tail strip for instant silhouette readability in fog
            GameObject tailStrip = GameObject.CreatePrimitive(PrimitiveType.Cube);
            tailStrip.name = "TailStrip";
            tailStrip.transform.SetParent(carObj.transform, false);
            tailStrip.transform.localPosition = new Vector3(0f, 0.55f, -2.21f);
            tailStrip.transform.localScale = new Vector3(1.6f, 0.1f, 0.05f);
            Object.DestroyImmediate(tailStrip.GetComponent<Collider>());
            tailStrip.GetComponent<Renderer>().sharedMaterial = matTrim;

            // 4 wheel anchors + visual meshes (no WheelColliders!)
            Vector3[] anchorOffsets =
            {
                new Vector3(-0.92f, 0.35f, 1.38f),  // FL
                new Vector3(0.92f, 0.35f, 1.38f),   // FR
                new Vector3(-0.92f, 0.35f, -1.38f), // RL
                new Vector3(0.92f, 0.35f, -1.38f)   // RR
            };

            Transform[] anchors = new Transform[4];
            Transform[] visuals = new Transform[4];

            for (int i = 0; i < 4; i++)
            {
                GameObject anchor = new GameObject($"WheelAnchor_{i}");
                anchor.transform.SetParent(carObj.transform, false);
                anchor.transform.localPosition = anchorOffsets[i];
                anchors[i] = anchor.transform;

                GameObject wheelVis = new GameObject($"WheelVisual_{i}");
                wheelVis.transform.SetParent(carObj.transform, false);
                wheelVis.transform.localPosition = anchorOffsets[i] - Vector3.up * 0.35f;

                GameObject cyl = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                cyl.name = "TireMesh";
                cyl.transform.SetParent(wheelVis.transform, false);
                cyl.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                cyl.transform.localScale = new Vector3(0.72f, 0.18f, 0.72f);
                Object.DestroyImmediate(cyl.GetComponent<Collider>());
                cyl.GetComponent<Renderer>().sharedMaterial = matWheel;

                visuals[i] = wheelVis.transform;
            }

            GameObject exitPt = new GameObject("ExitPoint");
            exitPt.transform.SetParent(carObj.transform, false);
            exitPt.transform.localPosition = new Vector3(-2.1f, 0.4f, 0f);

            ArcadeCarController car = carObj.AddComponent<ArcadeCarController>();
            SerializedObject so = new SerializedObject(car);
            SetTransformArray(so, "wheelAnchors", anchors);
            SetTransformArray(so, "wheelVisuals", visuals);
            so.FindProperty("exitPoint").objectReferenceValue = exitPt.transform;
            so.ApplyModifiedPropertiesWithoutUndo();

            return car;
        }

        private static void SetupCamerasAndBootstrap(Transform playerTransform, VehicleInteraction vehicleInteraction)
        {
            // Main Camera with CinemachineBrain + FXAA
            GameObject camObj = new GameObject("Main Camera");
            camObj.tag = "MainCamera";
            Camera cam = camObj.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Hex("#0D1613");
            cam.fieldOfView = 60f;
            cam.nearClipPlane = 0.2f;
            cam.farClipPlane = 240f;

            UniversalAdditionalCameraData urpCam = camObj.AddComponent<UniversalAdditionalCameraData>();
            urpCam.antialiasing = AntialiasingMode.FastApproximateAntialiasing;

            camObj.AddComponent<AudioListener>();
            camObj.AddComponent<CinemachineBrain>();

            // Cam_OnFoot
            CinemachineCamera camOnFoot = CreateOrbitalCamera("Cam_OnFoot", playerTransform, radius: 5.2f, fov: 60f, targetOffset: new Vector3(0f, 1.45f, 0f), priority: 10);

            // Cam_Driving
            CinemachineCamera camDriving = CreateOrbitalCamera("Cam_Driving", playerTransform, radius: 8.5f, fov: 60f, targetOffset: new Vector3(0f, 1.3f, 0f), priority: 5);

            // GameBootstrap + Managers
            GameObject bootstrap = new GameObject("GameBootstrap");
            bootstrap.AddComponent<GameState>();
            bootstrap.AddComponent<WebGLPointerLock>();
            bootstrap.AddComponent<WebGLBootGate>();

            CameraStateController camState = bootstrap.AddComponent<CameraStateController>();
            camState.ConfigureReferences(camOnFoot, camDriving, null, playerTransform, vehicleInteraction);

            InteractionPromptHUD hud = bootstrap.AddComponent<InteractionPromptHUD>();
            SerializedObject hudSo = new SerializedObject(hud);
            hudSo.FindProperty("vehicleInteraction").objectReferenceValue = vehicleInteraction;
            hudSo.ApplyModifiedPropertiesWithoutUndo();
        }

        private static CinemachineCamera CreateOrbitalCamera(
            string name,
            Transform target,
            float radius,
            float fov,
            Vector3 targetOffset,
            int priority)
        {
            GameObject obj = new GameObject(name);
            CinemachineCamera cmCam = obj.AddComponent<CinemachineCamera>();
            cmCam.Priority = priority;
            cmCam.Lens.FieldOfView = fov;
            cmCam.Target.TrackingTarget = target;
            cmCam.Target.LookAtTarget = target;

            CinemachineOrbitalFollow orbital = obj.AddComponent<CinemachineOrbitalFollow>();
            orbital.OrbitStyle = CinemachineOrbitalFollow.OrbitStyles.Sphere;
            orbital.Radius = radius;
            orbital.TargetOffset = targetOffset;
            orbital.VerticalAxis.Range = new Vector2(-20f, 65f);
            orbital.VerticalAxis.Value = 18f;

            CinemachineRotationComposer composer = obj.AddComponent<CinemachineRotationComposer>();
            composer.TargetOffset = targetOffset;
            composer.Damping = new Vector2(0.25f, 0.25f);

            obj.AddComponent<CinemachineInputAxisController>();
            return cmCam;
        }

        private static void CreatePayphone(string name, Transform parent, Vector3 pos, Material frameMat, Material glowMat)
        {
            GameObject booth = new GameObject(name);
            booth.transform.SetParent(parent, false);
            booth.transform.position = pos;

            CreateBox("BoothShell", booth.transform, pos + new Vector3(0f, 1.3f, 0f), new Vector3(1.1f, 2.6f, 1.1f), frameMat);
            CreateBox("BoothBeacon", booth.transform, pos + new Vector3(0f, 2.8f, 0f), new Vector3(0.55f, 0.4f, 0.55f), glowMat, false);
        }

        private static GameObject CreateBox(string name, Transform parent, Vector3 worldPos, Vector3 scale, Material mat, bool withCollider = true)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, true);
            go.transform.position = worldPos;
            go.transform.localScale = scale;
            if (!withCollider)
            {
                Object.DestroyImmediate(go.GetComponent<Collider>());
            }
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        private static Transform CreateGroup(string name, Transform parent)
        {
            GameObject g = new GameObject(name);
            g.transform.SetParent(parent, false);
            return g.transform;
        }

        private static Material GetOrCreateMaterial(string name, string hex, float smoothness)
        {
            string path = $"{MaterialsFolder}/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }

            mat.SetColor("_BaseColor", Hex(hex));
            mat.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material GetOrCreateEmissiveMaterial(string name, string hex, float emissionIntensity)
        {
            string path = $"{MaterialsFolder}/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }

            Color c = Hex(hex);
            mat.SetColor("_BaseColor", c);
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", c * emissionIntensity);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out Color c);
            return c;
        }

        private static void SetTransformArray(SerializedObject so, string propName, Transform[] items)
        {
            SerializedProperty prop = so.FindProperty(propName);
            prop.arraySize = items.Length;
            for (int i = 0; i < items.Length; i++)
            {
                prop.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
            }
        }

        private static void AddSceneToBuildSettings(string scenePath)
        {
            EditorBuildSettingsScene[] existing = EditorBuildSettings.scenes;
            foreach (EditorBuildSettingsScene s in existing)
            {
                if (s.path == scenePath)
                {
                    return;
                }
            }

            EditorBuildSettingsScene[] updated = new EditorBuildSettingsScene[existing.Length + 1];
            for (int i = 0; i < existing.Length; i++)
            {
                updated[i] = existing[i];
            }
            updated[existing.Length] = new EditorBuildSettingsScene(scenePath, true);
            EditorBuildSettings.scenes = updated;
        }

        private static void EnsureFolder(string assetFolder)
        {
            if (!Directory.Exists(assetFolder))
            {
                Directory.CreateDirectory(assetFolder);
            }
        }
    }
}
