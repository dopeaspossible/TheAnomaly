using System.Collections.Generic;
using System.IO;
using TheAnomaly.Vehicles;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using VehicleBehaviour;
using VehicleBehaviour.Trails;

namespace TheAnomaly.Editor
{
    /// <summary>
    /// One-click installer for the CC0 Grab3D 1990s-sedan.fbx (~19.4k tris) on Sedan_1999:
    /// - Converts embedded materials to URP/Lit (glossy clearcoat paint + dark glass, never pink)
    /// - Auto-orients (+Z forward) & scales to realistic 4.35m length next to 1.78m human
    /// - Discovers the 4 separate wheel meshes and aligns WheelColliders + Suspension.cs to their exact centers & radius
    /// - Tunes soft, visibly reactive GTA IV suspension + VehicleSuspensionJuice (dive/squat/roll + brake lights)
    /// - Applies MIT rvp_tiremark.png grooved rubber texture to skid marks
    /// - Adds 3 subtle test speed bumps near spawn so you can immediately feel the suspension
    /// </summary>
    public static class RealisticSedanSetup
    {
        private const string SedanFbxPath = "Assets/_Project/Art/Meshes/Cars/1990s-sedan.fbx";
        private const string ExtractedMatsFolder = "Assets/_Project/Art/Materials/Sedan1990s";
        private const string ExtractedTexFolder = "Assets/_Project/Art/Textures/Sedan1990s";
        private const string MaterialsFolder = "Assets/_Project/Art/Materials";
        private const string TireMarkTexPath = "Assets/_Project/Art/Textures/PBR/rvp_tiremark.png";
        private const string CarAudioFolder = "Assets/_Project/Art/Audio/Car";

        [MenuItem("The Anomaly/Archive (Legacy)/Setup/Install 1990s Realistic Sedan & GTA IV Suspension")]
        public static void InstallRealisticSedan()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[RealisticSedanSetup] Stop Play Mode first.");
                return;
            }

            if (!File.Exists(SedanFbxPath))
            {
                Debug.LogError($"[RealisticSedanSetup] Not found: {SedanFbxPath}");
                return;
            }

            GameObject car = GameObject.Find("Sedan_1999");
            if (car == null)
            {
                Debug.LogError("[RealisticSedanSetup] Sedan_1999 not found in open scene.");
                return;
            }

            EnsureFolder(ExtractedMatsFolder);
            EnsureFolder(ExtractedTexFolder);

            // 1. Ensure FBX import settings are clean & extract any embedded textures
            ModelImporter importer = AssetImporter.GetAtPath(SedanFbxPath) as ModelImporter;
            if (importer != null)
            {
                if (!importer.isReadable) { importer.isReadable = true; importer.SaveAndReimport(); }
                importer.ExtractTextures(ExtractedTexFolder);
                AssetDatabase.Refresh();
            }

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SedanFbxPath);
            if (prefab == null)
            {
                Debug.LogError("[RealisticSedanSetup] Could not load 1990s-sedan.fbx.");
                return;
            }

            // 2. Remove old visuals & hide proxy cube renderers
            for (int i = car.transform.childCount - 1; i >= 0; i--)
            {
                Transform ch = car.transform.GetChild(i);
                if (ch.name == "Sedan_Visual" || ch.name == "TailStrip") Object.DestroyImmediate(ch.gameObject);
            }
            string[] proxies = { "Chassis", "Cabin", "WheelVisual_0", "WheelVisual_1", "WheelVisual_2", "WheelVisual_3" };
            foreach (string p in proxies)
            {
                Transform pt = car.transform.Find(p);
                if (pt == null) continue;
                foreach (Renderer r in pt.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            }

            // 3. Temporarily reset parent rotation to identity so bounds measurement never flips sideways
            Quaternion savedRot = car.transform.rotation;
            car.transform.rotation = Quaternion.identity;

            // Wrap inside an unscaled Sedan_Visual pivot so Blender Z-up rotation & centering stay clean
            GameObject visWrapper = new GameObject("Sedan_Visual");
            visWrapper.transform.SetParent(car.transform, false);
            visWrapper.transform.localPosition = Vector3.zero;
            visWrapper.transform.localRotation = Quaternion.identity;
            visWrapper.transform.localScale = Vector3.one;

            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, visWrapper.transform);
            inst.name = "Model";
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localScale = Vector3.one;

            // Grab3D 1990s-sedan.fbx is Blender Z-up (front = -Y, roof = +Z, wheels = -Z).
            // Rotate -90 deg on X so front -> +Z, roof -> +Y, wheels -> -Y.
            inst.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);

            ConvertSedanMaterialsToURP(inst);

            Renderer[] allRends = inst.GetComponentsInChildren<Renderer>(true);
            float targetLength = 4.35f; // Classic realistic 1990s mid-size sedan vs 1.78m human
            if (allRends.Length > 0)
            {
                // Ensure Z is the longest axis (length) and Y is the shortest (height)
                Bounds b = ComputeBounds(allRends);
                if (b.size.y > b.size.x && b.size.y > b.size.z)
                {
                    inst.transform.localRotation = Quaternion.identity;
                    b = ComputeBounds(allRends);
                }
                if (b.size.x > b.size.z * 1.15f)
                {
                    visWrapper.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                    b = ComputeBounds(allRends);
                }

                // Scale uniformly using the car's TRUE length (longest axis) -> 4.35m
                float trueLength = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
                if (trueLength > 0.05f)
                {
                    visWrapper.transform.localScale = Vector3.one * (targetLength / trueLength);
                }

                // Center XZ at 0 and ground bottom of tires flush at local y = 0
                b = ComputeBounds(allRends);
                Vector3 localCenter = car.transform.InverseTransformPoint(b.center);
                float localMinY = b.min.y - car.transform.position.y;
                visWrapper.transform.localPosition += new Vector3(-localCenter.x, -localMinY, -localCenter.z);
            }

            // 4. Discover the 4 wheel meshes & sort them into FL, FR, RL, RR by local (x, z)
            Transform[] wheelMeshes = FindAndSortFourWheels(car.transform, visWrapper.transform, out Vector3[] wheelLocalCenters, out float[] wheelRadii);

            // 5. Update colliders & CenterOfMass
            Bounds finalB = ComputeBounds(allRends);
            Vector3 finalSize = finalB.size;
            Transform chassis = car.transform.Find("Chassis");
            if (chassis != null)
            {
                chassis.localPosition = new Vector3(0f, finalSize.y * 0.34f, 0f);
                chassis.localScale = new Vector3(finalSize.x * 0.94f, finalSize.y * 0.42f, finalSize.z * 0.96f);
            }
            Transform cabin = car.transform.Find("Cabin");
            if (cabin != null)
            {
                cabin.localPosition = new Vector3(0f, finalSize.y * 0.72f, -finalSize.z * 0.04f);
                cabin.localScale = new Vector3(finalSize.x * 0.80f, finalSize.y * 0.36f, finalSize.z * 0.48f);
            }
            Transform exitPt = car.transform.Find("ExitPoint");
            if (exitPt != null) exitPt.localPosition = new Vector3(-(finalSize.x * 0.5f + 0.95f), 0.4f, 0f);

            // 6. Install / update soft GTA IV WheelColliders + Suspension.cs + textured TrailEmitter
            SetupWheelCollidersAndSaarg(car, wheelMeshes, wheelLocalCenters, wheelRadii, finalSize);

            // Attach GTA IV weight transfer & brake lights juice
            if (car.GetComponent<VehicleSuspensionJuice>() == null)
            {
                Undo.AddComponent<VehicleSuspensionJuice>(car);
            }

            WireRealAudioAndDamage(car);

            car.transform.rotation = savedRot;

            // Reset car height softly so suspension settles cleanly onto asphalt
            Vector3 cp = car.transform.position;
            car.transform.position = new Vector3(cp.x, 0.35f, cp.z);

            // 7. Spawn 3 subtle speed bumps near spawn/intersection to immediately show off suspension
            SpawnTestSpeedBumps();

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[RealisticSedanSetup] Installed 1990s-sedan.fbx ({finalSize.x:0.00}m W x {finalSize.y:0.00}m H x {finalSize.z:0.00}m L), bound {CountNonNull(wheelMeshes)}/4 wheels to soft GTA IV WheelColliders!");
        }

        [MenuItem("The Anomaly/Archive (Legacy)/Setup/Wire Real Car Audio & Body Destruction")]
        public static void WireAudioAndDamageMenu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[RealisticSedanSetup] Stop Play Mode first.");
                return;
            }
            GameObject car = GameObject.Find("Sedan_1999");
            if (car == null) { Debug.LogError("[RealisticSedanSetup] Sedan_1999 not found."); return; }
            WireRealAudioAndDamage(car);
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            Debug.Log("[RealisticSedanSetup] Wired real RVP MIT car audio (engine, skid, 5 crash clips, glass break) & CarDamageController! Press Ctrl+S!");
        }

        private static void WireRealAudioAndDamage(GameObject car)
        {
            // Compress downloaded WAVs cleanly for WebGL
            if (Directory.Exists(CarAudioFolder))
            {
                foreach (string f in Directory.GetFiles(CarAudioFolder, "*.wav"))
                {
                    string ap = f.Replace("\\", "/");
                    AudioImporter ai = AssetImporter.GetAtPath(ap) as AudioImporter;
                    if (ai == null) continue;
                    AudioImporterSampleSettings ss = ai.defaultSampleSettings;
                    if (ss.compressionFormat != AudioCompressionFormat.Vorbis || ss.quality > 0.72f)
                    {
                        ss.compressionFormat = AudioCompressionFormat.Vorbis;
                        ss.quality = 0.7f;
                        ai.defaultSampleSettings = ss;
                        ai.SaveAndReimport();
                    }
                }
            }

            AudioClip eng1 = AssetDatabase.LoadAssetAtPath<AudioClip>($"{CarAudioFolder}/engine.wav");
            AudioClip eng2 = AssetDatabase.LoadAssetAtPath<AudioClip>($"{CarAudioFolder}/engine2.wav");
            AudioClip skid = AssetDatabase.LoadAssetAtPath<AudioClip>($"{CarAudioFolder}/tirescreech.wav");
            AudioClip land = AssetDatabase.LoadAssetAtPath<AudioClip>($"{CarAudioFolder}/tireland0.wav");
            AudioClip glass = AssetDatabase.LoadAssetAtPath<AudioClip>($"{CarAudioFolder}/glassbreak.wav");
            AudioClip[] hits =
            {
                AssetDatabase.LoadAssetAtPath<AudioClip>($"{CarAudioFolder}/carhit0.wav"),
                AssetDatabase.LoadAssetAtPath<AudioClip>($"{CarAudioFolder}/carhit1.wav"),
                AssetDatabase.LoadAssetAtPath<AudioClip>($"{CarAudioFolder}/carhit2.wav"),
                AssetDatabase.LoadAssetAtPath<AudioClip>($"{CarAudioFolder}/carhit3.wav"),
                AssetDatabase.LoadAssetAtPath<AudioClip>($"{CarAudioFolder}/carhit4.wav")
            };

            ArcadeCarController ctrl = car.GetComponent<ArcadeCarController>();
            if (ctrl != null)
            {
                SerializedObject so = new SerializedObject(ctrl);
                so.FindProperty("engineIdleClip").objectReferenceValue = eng1;
                so.FindProperty("engineLoadClip").objectReferenceValue = eng2 != null ? eng2 : eng1;
                so.FindProperty("skidLoopClip").objectReferenceValue = skid;
                so.FindProperty("doorSlamOverride").objectReferenceValue = land;
                so.FindProperty("impactOverride").objectReferenceValue = hits[0];
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            CarDamageController dmg = car.GetComponent<CarDamageController>();
            if (dmg == null) dmg = Undo.AddComponent<CarDamageController>(car);
            SerializedObject dSo = new SerializedObject(dmg);
            dSo.FindProperty("glassBreakClip").objectReferenceValue = glass;
            SerializedProperty arr = dSo.FindProperty("crashClips");
            arr.arraySize = hits.Length;
            for (int i = 0; i < hits.Length; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = hits[i];
            dSo.ApplyModifiedPropertiesWithoutUndo();
        }

        [MenuItem("The Anomaly/Archive (Legacy)/Setup/Flip Sedan Front-Back 180°")]
        public static void FlipSedan180()
        {
            GameObject car = GameObject.Find("Sedan_1999");
            Transform vis = car != null ? car.transform.Find("Sedan_Visual") : null;
            if (vis == null) return;
            Undo.RecordObject(vis, "Flip Sedan 180");
            vis.localRotation *= Quaternion.Euler(0f, 180f, 0f);
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log("[RealisticSedanSetup] Flipped Sedan_Visual 180° around Y. Press Ctrl+S!");
        }

        private static void SetupWheelCollidersAndSaarg(GameObject car, Transform[] wheelMeshes, Vector3[] centers, float[] radii, Vector3 carSize)
        {
            Rigidbody rb = car.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.mass = 1320f;
                rb.useGravity = true;
                rb.linearDamping = 0.04f;
                rb.angularDamping = 0.42f;
                rb.interpolation = RigidbodyInterpolation.Interpolate;
            }

            Transform oldCom = car.transform.Find("CenterOfMass");
            if (oldCom != null) Object.DestroyImmediate(oldCom.gameObject);
            GameObject comObj = new GameObject("CenterOfMass");
            comObj.transform.SetParent(car.transform, false);
            // Slightly elevated CoM -> real GTA IV body roll & nose dive!
            comObj.transform.localPosition = new Vector3(0f, 0.14f, 0.12f);

            Transform oldWc = car.transform.Find("WheelColliders");
            if (oldWc != null) Object.DestroyImmediate(oldWc.gameObject);
            GameObject wcRoot = new GameObject("WheelColliders");
            wcRoot.transform.SetParent(car.transform, false);

            Material skidMat = GetOrCreateSkidMarkMaterial();

            string[] names = { "WC_FL", "WC_FR", "WC_RL", "WC_RR" };
            Vector3[] fallbackCenters =
            {
                new Vector3(-carSize.x * 0.42f, 0.34f,  carSize.z * 0.31f),
                new Vector3( carSize.x * 0.42f, 0.34f,  carSize.z * 0.31f),
                new Vector3(-carSize.x * 0.42f, 0.34f, -carSize.z * 0.31f),
                new Vector3( carSize.x * 0.42f, 0.34f, -carSize.z * 0.31f)
            };

            WheelCollider[] wcs = new WheelCollider[4];
            for (int i = 0; i < 4; i++)
            {
                bool isFront = i < 2;
                float r = radii[i] > 0.1f ? radii[i] : 0.33f;
                Vector3 pos = wheelMeshes[i] != null ? centers[i] : fallbackCenters[i];
                pos.y = Mathf.Max(pos.y, r + 0.08f);

                GameObject wObj = new GameObject(names[i]);
                wObj.transform.SetParent(wcRoot.transform, false);
                wObj.transform.localPosition = pos;

                WheelCollider wc = wObj.AddComponent<WheelCollider>();
                wc.mass = 24f;
                wc.radius = r;
                wc.wheelDampingRate = 0.28f;
                wc.suspensionDistance = 0.28f;      // Plush GTA IV vertical travel
                wc.forceAppPointDistance = 0.18f;

                JointSpring spring = wc.suspensionSpring;
                spring.spring = 19500f;             // Soft weighted 1990s sedan springs
                spring.damper = 2500f;
                spring.targetPosition = 0.45f;
                wc.suspensionSpring = spring;

                WheelFrictionCurve fwd = wc.forwardFriction;
                fwd.stiffness = 1.9f;
                wc.forwardFriction = fwd;

                WheelFrictionCurve side = wc.sidewaysFriction;
                side.stiffness = isFront ? 1.65f : 0.92f; // True RWD feel: sharp front grip, loose driftable rear
                wc.sidewaysFriction = side;

                if (wheelMeshes[i] != null)
                {
                    Suspension susp = wObj.AddComponent<Suspension>();
                    susp.wheelModel = wheelMeshes[i].gameObject;
                    susp.cancelSteerAngle = !isFront;
                }

                TrailEmitter emitter = wObj.AddComponent<TrailEmitter>();
                emitter.width = Mathf.Clamp(r * 0.68f, 0.18f, 0.28f);
                emitter.decayTime = 12f;
                emitter.material = skidMat;
                emitter.parent = wObj.transform;
                emitter.offset = new Vector3(0f, -(r - 0.02f), 0f);

                wcs[i] = wc;
            }

            WheelVehicle wv = car.GetComponent<WheelVehicle>();
            if (wv == null) wv = Undo.AddComponent<WheelVehicle>(car);

            SerializedObject so = new SerializedObject(wv);
            so.FindProperty("isPlayer").boolValue = false;
            so.FindProperty("centerOfMass").objectReferenceValue = comObj.transform;
            SetWheelArray(so, "driveWheel", new[] { wcs[2], wcs[3] });
            SetWheelArray(so, "turnWheel", new[] { wcs[0], wcs[1] });
            so.FindProperty("motorTorque").animationCurveValue = new AnimationCurve(
                new Keyframe(0f, 495f),
                new Keyframe(55f, 680f),
                new Keyframe(145f, 340f),
                new Keyframe(195f, 0f)
            );
            so.FindProperty("diffGearing").floatValue = 15.8f;
            so.FindProperty("brakeForce").floatValue = 3200f;
            so.FindProperty("steerAngle").floatValue = 36f;
            so.FindProperty("steerSpeed").floatValue = 0.20f;
            so.FindProperty("driftIntensity").floatValue = 1.45f;
            so.FindProperty("downforce").floatValue = 0.9f;
            so.FindProperty("allowBoost").boolValue = false;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static Transform[] FindAndSortFourWheels(Transform carRoot, Transform visualRoot, out Vector3[] centers, out float[] radii)
        {
            Transform[] result = new Transform[4]; // FL, FR, RL, RR
            centers = new Vector3[4];
            radii = new float[4];

            List<(Transform t, Vector3 localCenter, float radius)> candidates = new List<(Transform, Vector3, float)>();
            foreach (Transform t in visualRoot.GetComponentsInChildren<Transform>(true))
            {
                if (t == visualRoot) continue;
                string n = t.name.ToLowerInvariant();
                if (!n.Contains("wheel") && !n.Contains("tire") && !n.Contains("rim") && !n.Contains("tyre")) continue;
                // Skip tiny child sub-parts if parent already matched as wheel
                if (t.parent != null && (t.parent.name.ToLowerInvariant().Contains("wheel") || t.parent.name.ToLowerInvariant().Contains("tire"))) continue;

                Renderer[] rs = t.GetComponentsInChildren<Renderer>(true);
                if (rs.Length == 0) continue;
                Bounds b = ComputeBounds(rs);
                float radius = b.extents.y;
                if (radius < 0.15f || radius > 0.65f) continue; // Ignore steering wheel or huge chassis

                Vector3 lc = carRoot.InverseTransformPoint(b.center);
                if (Mathf.Abs(lc.x) < 0.35f) continue; // Ignore centered steering wheel
                candidates.Add((t, lc, radius));
            }

            foreach (var c in candidates)
            {
                bool front = c.localCenter.z >= 0f;
                bool right = c.localCenter.x >= 0f;
                int slot = (front ? 0 : 2) + (right ? 1 : 0);
                if (result[slot] == null || c.radius > radii[slot])
                {
                    result[slot] = c.t;
                    centers[slot] = c.localCenter;
                    radii[slot] = c.radius;
                }
            }

            return result;
        }

        private static void ConvertSedanMaterialsToURP(GameObject root)
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null) return;

            // Ensure extracted *_normal.jpg textures are imported as NormalMap
            Texture2D bodyDiff = AssetDatabase.LoadAssetAtPath<Texture2D>($"{ExtractedTexFolder}/1990s-sedan_body_basecolor.jpg");
            Texture2D bodyNorm = LoadNormalMap($"{ExtractedTexFolder}/1990s-sedan_body_normal.jpg");
            Texture2D tireDiff = AssetDatabase.LoadAssetAtPath<Texture2D>($"{ExtractedTexFolder}/1990s-sedan_tire_color.jpg");
            Texture2D tireNorm = LoadNormalMap($"{ExtractedTexFolder}/1990s-sedan_tire_normal.jpg");

            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                Material[] mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    Material src = mats[i];
                    if (src == null) continue;
                    string safeName = string.Join("_", src.name.Split(Path.GetInvalidFileNameChars()));
                    string path = $"{ExtractedMatsFolder}/MAT_Sedan90_{safeName}.mat";
                    Material urp = AssetDatabase.LoadAssetAtPath<Material>(path);
                    if (urp == null)
                    {
                        urp = new Material(urpLit);
                        AssetDatabase.CreateAsset(urp, path);
                    }
                    else
                    {
                        urp.shader = urpLit;
                    }

                    string lower = src.name.ToLowerInvariant();
                    if (lower.Contains("body"))
                    {
                        urp.SetColor("_BaseColor", new Color(0.08f, 0.085f, 0.095f, 1f));
                        if (bodyDiff != null) urp.SetTexture("_BaseMap", bodyDiff);
                        if (bodyNorm != null) { urp.SetTexture("_BumpMap", bodyNorm); urp.EnableKeyword("_NORMALMAP"); }
                        urp.SetFloat("_Smoothness", 0.86f);
                        urp.SetFloat("_Metallic", 0.55f);
                    }
                    else if (lower.Contains("tire") || lower.Contains("rubber"))
                    {
                        urp.SetColor("_BaseColor", Color.white);
                        if (tireDiff != null) urp.SetTexture("_BaseMap", tireDiff);
                        if (tireNorm != null) { urp.SetTexture("_BumpMap", tireNorm); urp.EnableKeyword("_NORMALMAP"); }
                        urp.SetFloat("_Smoothness", 0.12f);
                        urp.SetFloat("_Metallic", 0f);
                    }
                    else if (lower.Contains("glass") || lower.Contains("window") || lower.Contains("windshield"))
                    {
                        urp.SetFloat("_Surface", 1f);
                        urp.SetFloat("_Blend", 0f);
                        urp.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                        urp.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                        urp.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
                        urp.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                        urp.SetFloat("_ZWrite", 0f);
                        urp.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                        urp.SetOverrideTag("RenderType", "Transparent");
                        urp.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                        urp.SetColor("_BaseColor", new Color(0.04f, 0.055f, 0.06f, 0.56f));
                        urp.SetFloat("_Smoothness", 0.96f);
                        urp.SetFloat("_Metallic", 0.25f);
                    }
                    else if (lower.Contains("rim") || lower.Contains("hubcap") || lower.Contains("chrome") || lower.Contains("alloy"))
                    {
                        urp.SetColor("_BaseColor", new Color(0.78f, 0.82f, 0.80f, 1f));
                        urp.SetFloat("_Smoothness", 0.86f);
                        urp.SetFloat("_Metallic", 0.88f);
                    }
                    else if (lower.Contains("trim") || lower.Contains("charcoal"))
                    {
                        urp.SetColor("_BaseColor", new Color(0.11f, 0.13f, 0.12f, 1f));
                        urp.SetFloat("_Smoothness", 0.18f);
                        urp.SetFloat("_Metallic", 0.08f);
                    }
                    else
                    {
                        urp.SetColor("_BaseColor", Color.white);
                        urp.SetFloat("_Smoothness", 0.35f);
                    }

                    EditorUtility.SetDirty(urp);
                    mats[i] = urp;
                    changed = true;
                }
                if (changed) r.sharedMaterials = mats;
            }
        }

        private static Texture2D LoadNormalMap(string assetPath)
        {
            TextureImporter ti = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (ti != null && ti.textureType != TextureImporterType.NormalMap)
            {
                ti.textureType = TextureImporterType.NormalMap;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static Material GetOrCreateSkidMarkMaterial()
        {
            string path = $"{MaterialsFolder}/MAT_SaargSkidMark.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Sprites/Default"));
                AssetDatabase.CreateAsset(mat, path);
            }
            Texture2D tread = AssetDatabase.LoadAssetAtPath<Texture2D>(TireMarkTexPath);
            if (tread != null) mat.SetTexture("_MainTex", tread);
            mat.color = new Color(0.05f, 0.06f, 0.055f, 0.78f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void SpawnTestSpeedBumps()
        {
            GameObject old = GameObject.Find("M6_SpeedBumps");
            if (old != null) Object.DestroyImmediate(old);
            GameObject root = new GameObject("M6_SpeedBumps");
            Undo.RegisterCreatedObjectUndo(root, "Create M6_SpeedBumps");

            Material matCurb = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsFolder}/MAT_SidewalkCurb.mat");
            Vector3[] positions =
            {
                new Vector3(0f, 0.04f, -26f),
                new Vector3(0f, 0.04f, -18f),
                new Vector3(0f, 0.04f, 18f)
            };
            for (int i = 0; i < positions.Length; i++)
            {
                GameObject bump = GameObject.CreatePrimitive(PrimitiveType.Cube);
                bump.name = $"SpeedBump_{i + 1:00}";
                bump.transform.SetParent(root.transform, false);
                bump.transform.position = positions[i];
                bump.transform.localScale = new Vector3(13.5f, 0.14f, 1.35f);
                if (matCurb != null) bump.GetComponent<Renderer>().sharedMaterial = matCurb;
            }
        }

        private static Bounds ComputeBounds(Renderer[] renderers)
        {
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
            return b;
        }

        private static int CountNonNull(Transform[] arr)
        {
            int c = 0;
            foreach (Transform t in arr) if (t != null) c++;
            return c;
        }

        private static void SetWheelArray(SerializedObject so, string propName, WheelCollider[] items)
        {
            SerializedProperty prop = so.FindProperty(propName);
            prop.arraySize = items.Length;
            for (int i = 0; i < items.Length; i++) prop.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
        }

        private static void EnsureFolder(string path)
        {
            if (!Directory.Exists(path)) Directory.CreateDirectory(path);
        }
    }
}
