using System.IO;
using TheAnomaly.Hacking;
using TheAnomaly.SystemLocks;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TheAnomaly.Editor
{
    /// <summary>
    /// One-click menu utility to wire Milestone M5:
    /// - SystemLockManager on GameBootstrap
    /// - Lock 01 Layer A: TrafficBiasController + BoxTruck_TrafficBias + SE_TrafficBias_Terminal + red Inspector spline
    /// - Lock 01 Layer B: PlayerDampeningZone + NW_Dampener_Terminal + red Inspector spline
    /// - Out-of-Bounds Dev Room: prototype cubes, DevRoomTrigger, and live RenderTexture Recursive Mirror monitor
    /// </summary>
    public static class M5SceneSetup
    {
        private const string MaterialsFolder = "Assets/_Project/Art/Materials";
        private const string TexturesFolder = "Assets/_Project/Art/Textures";
        private const string BakedFolder = "Assets/_Project/Art/Meshes/Baked";

        [MenuItem("The Anomaly/Archive (Legacy)/Setup/Wire M5 System Lock & Dev Room into Open Scene")]
        public static void WireM5Systems()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[M5SceneSetup] Stop Play Mode first, then run Wire M5 System Lock & Dev Room into Open Scene.");
                return;
            }

            GameObject bootstrap = GameObject.Find("GameBootstrap");
            if (bootstrap == null)
            {
                Debug.LogError("[M5SceneSetup] GameBootstrap not found. Open Sector04_VerticalSlice.unity first.");
                return;
            }

            if (bootstrap.GetComponent<SystemLockManager>() == null)
            {
                Undo.AddComponent<SystemLockManager>(bootstrap);
            }

            Material matRed = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsFolder}/MAT_WarningRed.mat");
            Material matGreen = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsFolder}/MAT_PhosphorGreen.mat");
            Material matWireRed = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsFolder}/MAT_CodeWarningRed.mat");
            Material matConcrete = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsFolder}/MAT_Concrete_Mid.mat");
            Material matTruck = GetOrCreateMaterial("MAT_BoxTruck", "#333D39", 0.22f);
            Mesh bakedCube = AssetDatabase.LoadAssetAtPath<Mesh>($"{BakedFolder}/Cube_WireBaked.asset");

            // Clean previous M5_SystemLocks container if re-running
            GameObject oldRoot = GameObject.Find("M5_SystemLocks");
            if (oldRoot != null) Undo.DestroyObjectImmediate(oldRoot);
            GameObject root = new GameObject("M5_SystemLocks");
            Undo.RegisterCreatedObjectUndo(root, "Create M5_SystemLocks");

            // --- LOCK LAYER A: TRAFFIC BIAS + SE ALCOVE TERMINAL ---
            GameObject seTerminal = CreateCube("SE_TrafficBias_Terminal", root.transform, new Vector3(44f, 1.0f, -40f), new Vector3(2f, 2f, 2f), matRed, bakedCube, true);
            SystemLockNode seNode = seTerminal.AddComponent<SystemLockNode>();
            seNode.Configure("COMMUTE_LOOP", "TRAFFIC_BIAS", "TrafficBiasController.Node", matGreen);
            HackableTarget seHack = seTerminal.AddComponent<HackableTarget>();
            seHack.Configure("TrafficBiasController.Node", false, false, false, false, false, true);

            GameObject truck = CreateCube("BoxTruck_TrafficBias", root.transform, new Vector3(-22f, 1.5f, 22f), new Vector3(9.5f, 3.0f, 3.0f), matTruck, bakedCube, true);
            Rigidbody truckRb = truck.AddComponent<Rigidbody>();
            truckRb.mass = 4500f;
            truckRb.isKinematic = false;
            truckRb.constraints = RigidbodyConstraints.FreezeRotation;
            HackableTarget truckHack = truck.AddComponent<HackableTarget>();
            truckHack.Configure("BoxTruck_TrafficBias", mass: true, gravity: true, friction: true, colliderToggle: false, copyPrefab: false, antiPlayerNode: true);

            LineRenderer trafficSpline = CreateRedSpline("Spline_TrafficBias", root.transform, new[]
            {
                new Vector3(0f, 6.1f, 10f),
                new Vector3(20f, 6.1f, 10f),
                new Vector3(20f, 3.5f, -40f),
                new Vector3(44f, 1.5f, -40f)
            });

            TrafficBiasController tb = root.AddComponent<TrafficBiasController>();
            SerializedObject tbSo = new SerializedObject(tb);
            tbSo.FindProperty("blockingTruck").objectReferenceValue = truck.transform;
            GameObject signalObj = GameObject.Find("TrafficSignal_N");
            if (signalObj != null) tbSo.FindProperty("trafficSignalRenderer").objectReferenceValue = signalObj.GetComponent<Renderer>();
            tbSo.FindProperty("redSignalMat").objectReferenceValue = matRed;
            tbSo.FindProperty("greenSignalMat").objectReferenceValue = matGreen;
            tbSo.FindProperty("inspectorSpline").objectReferenceValue = trafficSpline;
            tbSo.ApplyModifiedPropertiesWithoutUndo();

            // --- LOCK LAYER B: PLAYER DAMPENING ZONE + NW ROOFTOP TERMINAL ---
            GameObject dampObj = new GameObject("PlayerDampeningZone_Volume");
            dampObj.transform.SetParent(root.transform, false);
            dampObj.transform.position = new Vector3(0f, 5.5f, 68f);
            BoxCollider dampCol = dampObj.AddComponent<BoxCollider>();
            dampCol.isTrigger = true;
            dampCol.size = new Vector3(16f, 10f, 12f);

            GameObject dampVis = CreateCube("DampeningVisual", dampObj.transform, new Vector3(0f, 5.5f, 68f), new Vector3(16f, 8f, 10f), matWireRed ?? matRed, bakedCube, false);
            Renderer dampRend = dampVis.GetComponent<Renderer>();
            dampRend.enabled = false;

            LineRenderer dampSpline = CreateRedSpline("Spline_DampeningZone", root.transform, new[]
            {
                new Vector3(0f, 8.5f, 68f),
                new Vector3(-18f, 12f, 68f),
                new Vector3(-36f, 14.5f, 48f)
            });

            PlayerDampeningZone dampZone = dampObj.AddComponent<PlayerDampeningZone>();
            SerializedObject dzSo = new SerializedObject(dampZone);
            dzSo.FindProperty("zoneVisualRenderer").objectReferenceValue = dampRend;
            dzSo.FindProperty("inspectorSpline").objectReferenceValue = dampSpline;
            dzSo.ApplyModifiedPropertiesWithoutUndo();

            GameObject nwTerm = GameObject.Find("NW_Dampener_Terminal");
            if (nwTerm != null)
            {
                SystemLockNode nwNode = nwTerm.GetComponent<SystemLockNode>() ?? Undo.AddComponent<SystemLockNode>(nwTerm);
                nwNode.Configure("COMMUTE_LOOP", "DAMPENING_ZONE", "PlayerDampeningZone.Node", matGreen);
            }

            // --- DEV ROOM: TRIGGER, PROTOTYPE CUBES & LIVE RENDERTEXTURE RECURSIVE MIRROR ---
            SetupDevRoomAndMirror(root.transform, matConcrete, matGreen, bakedCube);

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[M5SceneSetup] Milestone M5 wired! (COMMUTE_LOOP Lock 01, Red Inspector Splines, Dev Room Trigger & Live Recursive Mirror Monitor). Press Ctrl+S to save!");
        }

        private static void SetupDevRoomAndMirror(Transform parent, Material matConcrete, Material matGreen, Mesh bakedCube)
        {
            // Trigger box over DevRoom_Floor
            GameObject triggerObj = new GameObject("DevRoom_Trigger");
            triggerObj.transform.SetParent(parent, false);
            triggerObj.transform.position = new Vector3(0f, 6.5f, 100f);
            BoxCollider col = triggerObj.AddComponent<BoxCollider>();
            col.isTrigger = true;
            col.size = new Vector3(18f, 6f, 16f);
            triggerObj.AddComponent<DevRoomTrigger>();

            // Floating untextured prototype test cubes (Abandoned Build aesthetic)
            CreateCube("ProtoCube_01", parent, new Vector3(-6f, 6.2f, 104f), new Vector3(1.5f, 1.5f, 1.5f), matConcrete, bakedCube, true);
            CreateCube("ProtoCube_02", parent, new Vector3(6.5f, 7.0f, 105f), new Vector3(2.0f, 2.0f, 2.0f), matConcrete, bakedCube, true);

            // Create 512x512 RenderTexture for live Recursive Mirror monitor
            if (!Directory.Exists(TexturesFolder)) Directory.CreateDirectory(TexturesFolder);
            string rtPath = $"{TexturesFolder}/RT_RecursiveMirror.renderTexture";
            RenderTexture rt = AssetDatabase.LoadAssetAtPath<RenderTexture>(rtPath);
            if (rt == null)
            {
                rt = new RenderTexture(512, 512, 16, RenderTextureFormat.ARGB32);
                AssetDatabase.CreateAsset(rt, rtPath);
            }

            // Orthographic top-down camera watching Sector_04 live
            GameObject camObj = new GameObject("DevRoom_MirrorCam");
            camObj.transform.SetParent(parent, false);
            camObj.transform.position = new Vector3(0f, 120f, 12f);
            camObj.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            Camera mirrorCam = camObj.AddComponent<Camera>();
            mirrorCam.orthographic = true;
            mirrorCam.orthographicSize = 95f;
            mirrorCam.clearFlags = CameraClearFlags.SolidColor;
            mirrorCam.backgroundColor = Color.black;
            mirrorCam.targetTexture = rt;
            mirrorCam.depth = -10;

            // Material applying the live RenderTexture onto DevRoom_MonitorScreen
            string matPath = $"{MaterialsFolder}/MAT_RecursiveMirrorScreen.mat";
            Material screenMat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (screenMat == null)
            {
                Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
                screenMat = new Material(unlit);
                AssetDatabase.CreateAsset(screenMat, matPath);
            }
            screenMat.SetTexture("_BaseMap", rt);
            screenMat.SetColor("_BaseColor", new Color(0.55f, 1f, 0.72f, 1f));
            EditorUtility.SetDirty(screenMat);

            GameObject screenObj = GameObject.Find("DevRoom_MonitorScreen");
            if (screenObj != null)
            {
                Renderer r = screenObj.GetComponent<Renderer>();
                if (r != null) r.sharedMaterial = screenMat;
            }

            // Overhead phosphor dot attached to PlayerRig so you literally see yourself on the monitor
            GameObject player = GameObject.FindGameObjectWithTag("Player");
            if (player != null && player.transform.Find("MirrorTrackerDot") == null)
            {
                GameObject dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                dot.name = "MirrorTrackerDot";
                dot.transform.SetParent(player.transform, false);
                dot.transform.localPosition = new Vector3(0f, 22f, 0f);
                dot.transform.localScale = new Vector3(3.5f, 0.4f, 3.5f);
                Object.DestroyImmediate(dot.GetComponent<Collider>());
                dot.GetComponent<Renderer>().sharedMaterial = matGreen;
            }
        }

        private static LineRenderer CreateRedSpline(string name, Transform parent, Vector3[] points)
        {
            GameObject obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            LineRenderer lr = obj.AddComponent<LineRenderer>();

            string matPath = $"{MaterialsFolder}/MAT_RedSpline.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
                if (shader == null) shader = Shader.Find("Sprites/Default");
                mat = new Material(shader);
                mat.SetColor("_BaseColor", new Color(1f, 0.165f, 0.235f, 1f));
                mat.color = new Color(1f, 0.165f, 0.235f, 1f);
                AssetDatabase.CreateAsset(mat, matPath);
            }

            lr.sharedMaterial = mat;
            lr.positionCount = points.Length;
            lr.SetPositions(points);
            lr.useWorldSpace = true;
            lr.startWidth = 0.22f;
            lr.endWidth = 0.22f;
            lr.startColor = new Color(1f, 0.165f, 0.235f, 1f);
            lr.endColor = new Color(1f, 0.165f, 0.235f, 1f);
            lr.enabled = false;
            return lr;
        }

        private static GameObject CreateCube(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat, Mesh bakedMesh, bool withCollider)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, true);
            go.transform.position = pos;
            go.transform.localScale = scale;
            if (!withCollider) Object.DestroyImmediate(go.GetComponent<Collider>());
            if (bakedMesh != null) go.GetComponent<MeshFilter>().sharedMesh = bakedMesh;
            if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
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
            ColorUtility.TryParseHtmlString(hex, out Color c);
            mat.SetColor("_BaseColor", c);
            mat.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(mat);
            return mat;
        }
    }
}
