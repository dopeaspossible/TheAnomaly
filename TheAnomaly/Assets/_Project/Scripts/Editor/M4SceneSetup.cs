using System.IO;
using TheAnomaly.Simulation;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace TheAnomaly.Editor
{
    /// <summary>
    /// One-click menu utility to wire Milestone M4:
    /// - Bakes NavMeshSurface onto Sector04_World
    /// - Spawns 8 looping Pedestrian_Loop NPCs across Sector_04
    /// - Adds AnomalySystem and AgentPossession to GameBootstrap
    /// - Wires HardlinePhone onto Hardline_Payphone_01 and Hardline_Payphone_02
    /// </summary>
    public static class M4SceneSetup
    {
        private const string MaterialsFolder = "Assets/_Project/Art/Materials";
        private const string BakedFolder = "Assets/_Project/Art/Meshes/Baked";

        [MenuItem("The Anomaly/Archive (Legacy)/Setup/Wire M4 Agents & Payphones into Open Scene")]
        public static void WireM4Systems()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[M4SceneSetup] Stop Play Mode first, then run Wire M4 Agents & Payphones into Open Scene.");
                return;
            }

            GameObject bootstrap = GameObject.Find("GameBootstrap");
            GameObject worldRoot = GameObject.Find("Sector04_World");
            if (bootstrap == null || worldRoot == null)
            {
                Debug.LogError("[M4SceneSetup] GameBootstrap or Sector04_World not found. Open Sector04_VerticalSlice.unity first.");
                return;
            }

            // 1. Add & bake NavMeshSurface on Sector04_World
            NavMeshSurface navSurface = worldRoot.GetComponent<NavMeshSurface>() ?? Undo.AddComponent<NavMeshSurface>(worldRoot);
            navSurface.collectObjects = CollectObjects.Children;
            navSurface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            navSurface.BuildNavMesh();

            // 2. Materials
            Material matPedBody = GetOrCreateMaterial("MAT_Pedestrian", "#3A4440", 0.08f);
            Material matPedVisor = GetOrCreateMaterial("MAT_PedestrianVisor", "#7EA88E", 0.1f);
            Material matAgentBody = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsFolder}/MAT_MatteBlack.mat") ?? GetOrCreateMaterial("MAT_MatteBlack", "#050706", 0.05f);
            Material matAgentVisor = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsFolder}/MAT_WarningRed.mat");
            Material matGlitchFlash = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsFolder}/MAT_PhosphorGreen.mat");

            // 3. Add AnomalySystem & AgentPossession to GameBootstrap
            if (bootstrap.GetComponent<AnomalySystem>() == null)
            {
                Undo.AddComponent<AnomalySystem>(bootstrap);
            }

            AgentPossession possession = bootstrap.GetComponent<AgentPossession>() ?? Undo.AddComponent<AgentPossession>(bootstrap);
            SerializedObject posSo = new SerializedObject(possession);
            posSo.FindProperty("agentBodyMaterial").objectReferenceValue = matAgentBody;
            posSo.FindProperty("agentVisorMaterial").objectReferenceValue = matAgentVisor;
            posSo.FindProperty("glitchFlashMaterial").objectReferenceValue = matGlitchFlash;
            posSo.ApplyModifiedPropertiesWithoutUndo();

            // 4. Wire Hardline Payphones
            WirePayphone("Hardline_Payphone_01", "HARDLINE_01");
            WirePayphone("Hardline_Payphone_02", "HARDLINE_02");

            // 5. Spawn 8 looping NPC pedestrians (clear previous NPC_Population if re-running)
            GameObject oldPop = GameObject.Find("NPC_Population");
            if (oldPop != null) Undo.DestroyObjectImmediate(oldPop);

            GameObject popRoot = new GameObject("NPC_Population");
            Undo.RegisterCreatedObjectUndo(popRoot, "Create NPC_Population");

            Mesh bakedCapsule = GetOrBakePrimitive(PrimitiveType.Capsule);
            Mesh bakedCube = GetOrBakePrimitive(PrimitiveType.Cube);

            Vector3[][] loops =
            {
                // SW sidewalk loops (near spawn for immediate M4 testing)
                new[] { new Vector3(-26f, 0f, -46f), new Vector3(-14f, 0f, -46f), new Vector3(-14f, 0f, -20f), new Vector3(-26f, 0f, -20f) },
                new[] { new Vector3(-12f, 0f, -34f), new Vector3(-34f, 0f, -34f), new Vector3(-34f, 0f, -12f), new Vector3(-12f, 0f, -12f) },
                // SE loops (near locked maintenance gate)
                new[] { new Vector3(14f, 0f, -48f), new Vector3(22f, 0f, -48f), new Vector3(22f, 0f, -32f), new Vector3(14f, 0f, -32f) },
                new[] { new Vector3(12f, 0f, -14f), new Vector3(58f, 0f, -14f), new Vector3(58f, 0f, -8f), new Vector3(12f, 0f, -8f) },
                // N / NW loops
                new[] { new Vector3(-14f, 0f, 12f), new Vector3(-14f, 0f, 52f), new Vector3(-18f, 0f, 52f), new Vector3(-18f, 0f, 12f) },
                new[] { new Vector3(-58f, 0f, 12f), new Vector3(-26f, 0f, 12f), new Vector3(-26f, 0f, 8f), new Vector3(-58f, 0f, 8f) },
                // NE plaza loops
                new[] { new Vector3(14f, 0f, 18f), new Vector3(24f, 0f, 18f), new Vector3(24f, 0f, 52f), new Vector3(14f, 0f, 52f) },
                new[] { new Vector3(10f, 0f, -10f), new Vector3(-10f, 0f, -10f), new Vector3(-10f, 0f, 10f), new Vector3(10f, 0f, 10f) }
            };

            for (int i = 0; i < loops.Length; i++)
            {
                SpawnNPC($"Pedestrian_Loop_{i + 1:00}", popRoot.transform, loops[i], matPedBody, matPedVisor, bakedCapsule, bakedCube);
            }

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            Debug.Log("[M4SceneSetup] Milestone M4 wired! Baked NavMesh, spawned 8 looping NPCs, wired AnomalySystem, AgentPossession, and Hardline Payphones. Press Ctrl+S to save!");
        }

        private static void SpawnNPC(
            string name,
            Transform parent,
            Vector3[] waypoints,
            Material bodyMat,
            Material visorMat,
            Mesh capsuleMesh,
            Mesh cubeMesh)
        {
            GameObject npc = new GameObject(name);
            npc.transform.SetParent(parent, false);
            npc.transform.position = waypoints[0];

            NavMeshAgent agent = npc.AddComponent<NavMeshAgent>();
            agent.radius = 0.35f;
            agent.height = 1.8f;
            agent.speed = 2.1f;
            agent.acceleration = 14f;
            agent.angularSpeed = 360f;

            CapsuleCollider col = npc.AddComponent<CapsuleCollider>();
            col.radius = 0.35f;
            col.height = 1.8f;
            col.center = new Vector3(0f, 0.9f, 0f);

            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Body";
            body.transform.SetParent(npc.transform, false);
            body.transform.localPosition = new Vector3(0f, 0.9f, 0f);
            body.transform.localScale = new Vector3(0.62f, 0.9f, 0.62f);
            Object.DestroyImmediate(body.GetComponent<Collider>());
            if (capsuleMesh != null) body.GetComponent<MeshFilter>().sharedMesh = capsuleMesh;
            Renderer bodyRend = body.GetComponent<Renderer>();
            bodyRend.sharedMaterial = bodyMat;

            GameObject visor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            visor.name = "Visor";
            visor.transform.SetParent(npc.transform, false);
            visor.transform.localPosition = new Vector3(0f, 1.48f, 0.25f);
            visor.transform.localScale = new Vector3(0.4f, 0.11f, 0.16f);
            Object.DestroyImmediate(visor.GetComponent<Collider>());
            if (cubeMesh != null) visor.GetComponent<MeshFilter>().sharedMesh = cubeMesh;
            Renderer visorRend = visor.GetComponent<Renderer>();
            visorRend.sharedMaterial = visorMat;

            NPCStateMachine sm = npc.AddComponent<NPCStateMachine>();
            npc.AddComponent<AgentDaemonAI>();

            SerializedObject so = new SerializedObject(sm);
            so.FindProperty("bodyRenderer").objectReferenceValue = bodyRend;
            so.FindProperty("visorRenderer").objectReferenceValue = visorRend;
            so.FindProperty("pedestrianBodyMat").objectReferenceValue = bodyMat;
            so.FindProperty("pedestrianVisorMat").objectReferenceValue = visorMat;

            SerializedProperty wpProp = so.FindProperty("waypoints");
            wpProp.arraySize = waypoints.Length;
            for (int i = 0; i < waypoints.Length; i++)
            {
                wpProp.GetArrayElementAtIndex(i).vector3Value = waypoints[i];
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void WirePayphone(string objectName, string label)
        {
            GameObject go = GameObject.Find(objectName);
            if (go == null) return;
            HardlinePhone phone = go.GetComponent<HardlinePhone>() ?? Undo.AddComponent<HardlinePhone>(go);
            phone.SetLabel(label);
        }

        private static Mesh GetOrBakePrimitive(PrimitiveType type)
        {
            string assetPath = $"{BakedFolder}/{type}_WireBaked.asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (existing != null) return existing;

            GameObject temp = GameObject.CreatePrimitive(type);
            Mesh src = temp.GetComponent<MeshFilter>().sharedMesh;
            Mesh baked = BarycentricMeshBaker.Bake(src);
            Object.DestroyImmediate(temp);

            if (baked != null)
            {
                if (!Directory.Exists(BakedFolder)) Directory.CreateDirectory(BakedFolder);
                AssetDatabase.CreateAsset(baked, assetPath);
            }
            return baked;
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
