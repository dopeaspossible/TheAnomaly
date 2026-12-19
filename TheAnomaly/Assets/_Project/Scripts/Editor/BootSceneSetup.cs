using TheAnomaly.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;

namespace TheAnomaly.Editor
{
    /// <summary>
    /// One-click menu utility to wire Milestone M0's Boot scene with zero manual inspector setup.
    /// </summary>
    public static class BootSceneSetup
    {
        [MenuItem("The Anomaly/Archive (Legacy)/Setup/Configure M0 Boot Scene")]
        public static void ConfigureBootScene()
        {
            // 1. Ensure GameBootstrap exists with GameState, WebGLPointerLock, and WebGLBootGate.
            GameObject bootstrap = GameObject.Find("GameBootstrap");
            if (bootstrap == null)
            {
                bootstrap = new GameObject("GameBootstrap");
                Undo.RegisterCreatedObjectUndo(bootstrap, "Create GameBootstrap");
            }

            if (bootstrap.GetComponent<GameState>() == null)
            {
                Undo.AddComponent<GameState>(bootstrap);
            }

            if (bootstrap.GetComponent<WebGLPointerLock>() == null)
            {
                Undo.AddComponent<WebGLPointerLock>(bootstrap);
            }

            if (bootstrap.GetComponent<WebGLBootGate>() == null)
            {
                Undo.AddComponent<WebGLBootGate>(bootstrap);
            }

            // 2. Ensure EventSystem uses InputSystemUIInputModule (New Input System only).
            EventSystem eventSystem = Object.FindAnyObjectByType<EventSystem>();
            if (eventSystem == null)
            {
                GameObject esObj = new GameObject("EventSystem");
                Undo.RegisterCreatedObjectUndo(esObj, "Create EventSystem");
                eventSystem = esObj.AddComponent<EventSystem>();
            }

            if (eventSystem.GetComponent<InputSystemUIInputModule>() == null)
            {
                Undo.AddComponent<InputSystemUIInputModule>(eventSystem.gameObject);
            }

            // Remove legacy StandaloneInputModule if present to prevent InputSystem exceptions.
            StandaloneInputModule legacyModule = eventSystem.GetComponent<StandaloneInputModule>();
            if (legacyModule != null)
            {
                Undo.DestroyObjectImmediate(legacyModule);
            }

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Selection.activeGameObject = bootstrap;
            Debug.Log("[BootSceneSetup] M0 Boot scene configured. Press Ctrl+S to save, then hit Play or Build And Run.");
        }
    }
}
