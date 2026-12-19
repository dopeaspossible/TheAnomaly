using System.Collections.Generic;
using System.IO;
using TheAnomaly.Hacking;
using TheAnomaly.Player;
using TheAnomaly.UI;
using TheAnomaly.Vehicles;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TheAnomaly.Editor
{
    /// <summary>
    /// One-click menu utility to wire Milestone M3:
    /// - Creates WebGL 2.0-safe wireframe materials from TheAnomaly/BarycentricWireframe
    /// - Auto-bakes barycentric coordinates into UV2 (TEXCOORD2) for all scene MeshFilters
    /// - Adds Cam_InspectorAim (tight over-the-shoulder Cinemachine zoom)
    /// - Wires InspectorVisionController, InspectorTagUI, and tags Sector_04 HackableTargets
    /// </summary>
    public static class M3SceneSetup
    {
        private const string MaterialsFolder = "Assets/_Project/Art/Materials";
        private const string BakedFolder = "Assets/_Project/Art/Meshes/Baked";
        private const string WireShaderName = "TheAnomaly/BarycentricWireframe";

        [MenuItem("The Anomaly/Archive (Legacy)/Setup/Wire M3 Inspector & Hacks into Open Scene")]
        public static void WireM3Systems()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[M3SceneSetup] Stop Play Mode first, then run Wire M3 Inspector & Hacks into Open Scene.");
                return;
            }

            Shader wireShader = Shader.Find(WireShaderName);
            if (wireShader == null)
            {
                Debug.LogError($"[M3SceneSetup] Shader '{WireShaderName}' not found. Ensure HLSL_BarycentricWireframe.shader compiled without errors.");
                return;
            }

            EnsureFolder(MaterialsFolder);
            EnsureFolder(BakedFolder);

            Material matGreen = CreateOrUpdateWireMaterial("MAT_CodeWireframe", wireShader, "#39FF7A", "#000000", 1.35f, 1.0f);
            Material matRed = CreateOrUpdateWireMaterial("MAT_CodeWarningRed", wireShader, "#FF2A3C", "#000000", 1.55f, 1.0f);
            Material matGhost = CreateOrUpdateWireMaterial("MAT_ColliderGhost", wireShader, "#39FF7A", "#000000", 1.6f, 0.35f);

            int bakedCount = BakeSceneMeshes();

            GameObject bootstrap = GameObject.Find("GameBootstrap");
            PlayerMotor motor = Object.FindAnyObjectByType<PlayerMotor>();
            if (bootstrap == null || motor == null)
            {
                Debug.LogError("[M3SceneSetup] GameBootstrap or PlayerRig not found. Open Sector04_VerticalSlice.unity first.");
                return;
            }

            // 1. Add InspectorVisionController & InspectorTagUI
            InspectorVisionController inspector = bootstrap.GetComponent<InspectorVisionController>() ?? Undo.AddComponent<InspectorVisionController>(bootstrap);
            SerializedObject inspSo = new SerializedObject(inspector);
            inspSo.FindProperty("wireframeGreenMaterial").objectReferenceValue = matGreen;
            inspSo.FindProperty("wireframeRedMaterial").objectReferenceValue = matRed;
            inspSo.ApplyModifiedPropertiesWithoutUndo();

            InspectorTagUI tagUi = bootstrap.GetComponent<InspectorTagUI>() ?? Undo.AddComponent<InspectorTagUI>(bootstrap);
            SerializedObject uiSo = new SerializedObject(tagUi);
            uiSo.FindProperty("inspector").objectReferenceValue = inspector;
            uiSo.ApplyModifiedPropertiesWithoutUndo();

            // 2. Create or reuse Cam_InspectorAim (tight OTS zoom)
            CinemachineCamera camInspector = FindOrCreateInspectorCamera(motor.transform);

            CameraStateController camState = bootstrap.GetComponent<CameraStateController>();
            if (camState != null)
            {
                CinemachineCamera camOnFoot = GameObject.Find("Cam_OnFoot")?.GetComponent<CinemachineCamera>();
                CinemachineCamera camDriving = GameObject.Find("Cam_Driving")?.GetComponent<CinemachineCamera>();
                camState.ConfigureReferences(camOnFoot, camDriving, camInspector, motor.transform, motor.GetComponent<VehicleInteraction>());
            }

            // 3. Tag key Sector_04 landmarks as HackableTargets
            TagHackable("Sedan_1999", "Sedan_1999", mass: true, gravity: true, friction: true, colliderToggle: false, copyPrefab: true, antiPlayerNode: false, matGhost);
            TagHackable("SE_LockedGate_ColliderTarget", "SE_LockedGate.BoxCollider", mass: false, gravity: false, friction: false, colliderToggle: true, copyPrefab: false, antiPlayerNode: true, matGhost);
            TagHackable("NE_StuntRamp_CopyTarget", "NE_StuntRamp", mass: true, gravity: true, friction: false, colliderToggle: false, copyPrefab: true, antiPlayerNode: false, matGhost);
            TagHackable("NW_Dampener_Terminal", "PlayerDampeningZone.Node", mass: false, gravity: false, friction: false, colliderToggle: true, copyPrefab: false, antiPlayerNode: true, matGhost);
            TagHackable("Ground_Asphalt_160x160", "Sector04.AsphaltSurface", mass: false, gravity: false, friction: true, colliderToggle: false, copyPrefab: false, antiPlayerNode: false, matGhost);

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[M3SceneSetup] Milestone M3 wired! Baked {bakedCount} unique mesh(es) for WebGL 2.0 wireframes. Press Ctrl+S to save, then press [Tab] or [E] in Play Mode!");
        }

        private static int BakeSceneMeshes()
        {
            MeshFilter[] filters = Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None);
            Dictionary<Mesh, Mesh> cache = new Dictionary<Mesh, Mesh>();
            int newBakes = 0;

            foreach (MeshFilter mf in filters)
            {
                if (mf == null || mf.sharedMesh == null) continue;
                Mesh src = mf.sharedMesh;
                if (src.name.EndsWith("_WireBaked")) continue;

                if (!cache.TryGetValue(src, out Mesh baked))
                {
                    string safeName = string.Join("_", src.name.Split(Path.GetInvalidFileNameChars()));
                    string assetPath = $"{BakedFolder}/{safeName}_WireBaked.asset";
                    baked = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
                    if (baked == null)
                    {
                        baked = BarycentricMeshBaker.Bake(src);
                        if (baked != null)
                        {
                            AssetDatabase.CreateAsset(baked, assetPath);
                            newBakes++;
                        }
                    }
                    cache[src] = baked;
                }

                if (baked != null)
                {
                    Undo.RecordObject(mf, "Assign Barycentric Baked Mesh");
                    mf.sharedMesh = baked;
                }
            }

            return newBakes;
        }

        private static CinemachineCamera FindOrCreateInspectorCamera(Transform player)
        {
            GameObject existing = GameObject.Find("Cam_InspectorAim");
            GameObject obj = existing != null ? existing : new GameObject("Cam_InspectorAim");
            if (existing == null) Undo.RegisterCreatedObjectUndo(obj, "Create Cam_InspectorAim");

            CinemachineCamera cmCam = obj.GetComponent<CinemachineCamera>() ?? obj.AddComponent<CinemachineCamera>();
            cmCam.Priority = 0;
            cmCam.Lens.FieldOfView = 46f;
            cmCam.Target.TrackingTarget = player;
            cmCam.Target.LookAtTarget = player;

            CinemachineOrbitalFollow orbital = obj.GetComponent<CinemachineOrbitalFollow>() ?? obj.AddComponent<CinemachineOrbitalFollow>();
            orbital.OrbitStyle = CinemachineOrbitalFollow.OrbitStyles.Sphere;
            orbital.Radius = 2.65f;
            orbital.TargetOffset = new Vector3(0.65f, 1.55f, 0f);
            orbital.VerticalAxis.Range = new Vector2(-45f, 65f);

            CinemachineRotationComposer composer = obj.GetComponent<CinemachineRotationComposer>() ?? obj.AddComponent<CinemachineRotationComposer>();
            composer.TargetOffset = new Vector3(0.65f, 1.55f, 0f);
            composer.Damping = new Vector2(0.08f, 0.08f);

            if (obj.GetComponent<CinemachineInputAxisController>() == null)
            {
                obj.AddComponent<CinemachineInputAxisController>();
            }

            return cmCam;
        }

        private static void TagHackable(
            string objectName,
            string label,
            bool mass,
            bool gravity,
            bool friction,
            bool colliderToggle,
            bool copyPrefab,
            bool antiPlayerNode,
            Material ghostMat)
        {
            GameObject go = GameObject.Find(objectName);
            if (go == null) return;

            HackableTarget target = go.GetComponent<HackableTarget>() ?? Undo.AddComponent<HackableTarget>(go);
            target.Configure(label, mass, gravity, friction, colliderToggle, copyPrefab, antiPlayerNode);

            SerializedObject so = new SerializedObject(target);
            so.FindProperty("colliderGhostMaterial").objectReferenceValue = ghostMat;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static Material CreateOrUpdateWireMaterial(string name, Shader shader, string wireHex, string fillHex, float thickness, float alpha)
        {
            string path = $"{MaterialsFolder}/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.shader = shader;
            }

            ColorUtility.TryParseHtmlString(wireHex, out Color wireCol);
            ColorUtility.TryParseHtmlString(fillHex, out Color fillCol);
            fillCol.a = alpha < 0.99f ? 0.12f : 1f;

            mat.SetColor("_WireColor", wireCol);
            mat.SetColor("_FillColor", fillCol);
            mat.SetFloat("_WireThickness", thickness);
            mat.SetFloat("_Alpha", alpha);
            EditorUtility.SetDirty(mat);
            return mat;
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
