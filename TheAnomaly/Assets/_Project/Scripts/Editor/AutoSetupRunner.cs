using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TheAnomaly.Editor
{
    /// <summary>
    /// Automatically applies pending scene/asset setup steps after Unity finishes recompiling
    /// and saves the scene, so the user never has to hunt through setup menus manually.
    /// Bump <see cref="PendingRevision"/> whenever a new setup pass needs to auto-run once.
    /// </summary>
    [InitializeOnLoad]
    [NoAutoStaticsCleanup]
    public static class AutoSetupRunner
    {
        private const int PendingRevision = 12;
        private const string PendingTaskName = "ApplyNeoWithFists";
        private static string PrefKey => $"TheAnomaly_AutoSetupRev_{Application.dataPath.GetHashCode()}";

        static AutoSetupRunner()
        {
            if (EditorPrefs.GetInt(PrefKey, 0) < PendingRevision)
            {
                EditorApplication.delayCall += TryRunPending;
            }
        }

        [MenuItem("The Anomaly/Apply Latest Changes Now", priority = 1)]
        public static void RunLatestManually()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[AutoSetupRunner] Stop Play Mode first, then click Apply Latest Changes Now.");
                return;
            }

            ExecuteTask(PendingTaskName);
            EditorPrefs.SetInt(PrefKey, PendingRevision);
        }

        private static void TryRunPending()
        {
            if (EditorPrefs.GetInt(PrefKey, 0) >= PendingRevision) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating || BuildPipeline.isBuildingPlayer)
            {
                return;
            }

            Scene active = SceneManager.GetActiveScene();
            if (!active.IsValid() || active.name != "Sector04_VerticalSlice")
            {
                return;
            }

            // Record revision before execution to guarantee zero retry loops on any unexpected error
            EditorPrefs.SetInt(PrefKey, PendingRevision);
            ExecuteTask(PendingTaskName);
        }

        private static void ExecuteTask(string taskName)
        {
            switch (taskName)
            {
                case "BuildRealisticMatrixCity":
                    MatrixCitySetup.BuildRealisticMatrixCity();
                    break;
                case "BuildMatrixAgents":
                    MatrixAgentSetup.BuildMatrixAgents();
                    break;
                case "ApplyAgentGlassesAndNeo":
                    MatrixAgentSetup.BuildMatrixAgents();
                    NeoCharacterSetup.ApplyNeoToPlayer();
                    break;
                case "ApplyRealAgentSmithAndNeoFix":
                    NeoCharacterSetup.ApplyNeoToPlayer();
                    RealAgentSmithSetup.ApplyRealAgentSmith();
                    break;
                case "WireAgentMorphOnPedestrians":
                    RealAgentSmithSetup.WireAgentMorphOnPedestrians();
                    break;
                case "WireDestructibleProps":
                    MatrixCitySetup.WireDestructiblePropsInScene();
                    break;
                case "ApplyNeoWithFists":
                    NeoCharacterSetup.ApplyNeoToPlayer();
                    break;
                case "ApplyVariedPedestrians":
                    RealAgentSmithSetup.ApplyPedestrianPackToNPCs();
                    break;
            }

            EditorSceneManager.SaveOpenScenes();
            AssetDatabase.SaveAssets();
            Debug.Log($"[AutoSetupRunner] Auto-applied '{taskName}' (rev {PendingRevision}) and saved the scene automatically.");
        }
    }
}
