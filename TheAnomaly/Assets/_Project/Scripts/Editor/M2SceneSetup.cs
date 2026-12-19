using TheAnomaly.Core;
using TheAnomaly.Player;
using TheAnomaly.UI;
using TheAnomaly.Vehicles;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TheAnomaly.Editor
{
    /// <summary>
    /// One-click menu utility to wire Milestone M2 (Bullet Time, Audio Pitch,
    /// Parkour Super-Jump, DisruptorWeapon, and DiegeticHUD) into the open scene.
    /// </summary>
    public static class M2SceneSetup
    {
        [MenuItem("The Anomaly/Archive (Legacy)/Setup/Wire M2 Systems into Open Scene")]
        public static void WireM2Systems()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[M2SceneSetup] Stop Play Mode first, then run Wire M2 Systems into Open Scene.");
                return;
            }

            // 1. Bootstrap managers
            GameObject bootstrap = GameObject.Find("GameBootstrap");
            if (bootstrap == null)
            {
                Debug.LogError("[M2SceneSetup] GameBootstrap not found. Open Sector04_VerticalSlice.unity first.");
                return;
            }

            if (bootstrap.GetComponent<AudioPitchManager>() == null)
            {
                Undo.AddComponent<AudioPitchManager>(bootstrap);
            }

            // Replace M1 InteractionPromptHUD with upgraded DiegeticHUD
            InteractionPromptHUD oldHud = bootstrap.GetComponent<InteractionPromptHUD>();
            if (oldHud != null)
            {
                Undo.DestroyObjectImmediate(oldHud);
            }

            DiegeticHUD hud = bootstrap.GetComponent<DiegeticHUD>();
            if (hud == null)
            {
                hud = Undo.AddComponent<DiegeticHUD>(bootstrap);
            }

            // 2. PlayerRig M2 components
            PlayerMotor motor = Object.FindAnyObjectByType<PlayerMotor>();
            if (motor == null)
            {
                Debug.LogError("[M2SceneSetup] PlayerMotor not found in open scene.");
                return;
            }

            GameObject player = motor.gameObject;
            BulletTimeController bt = player.GetComponent<BulletTimeController>() ?? Undo.AddComponent<BulletTimeController>(player);
            ParkourBoost boost = player.GetComponent<ParkourBoost>() ?? Undo.AddComponent<ParkourBoost>(player);
            DisruptorWeapon weapon = player.GetComponent<DisruptorWeapon>() ?? Undo.AddComponent<DisruptorWeapon>(player);
            VehicleInteraction interaction = player.GetComponent<VehicleInteraction>();

            // 3. Wire serialized references cleanly
            SerializedObject boostSo = new SerializedObject(boost);
            boostSo.FindProperty("bulletTime").objectReferenceValue = bt;
            boostSo.FindProperty("vehicleInteraction").objectReferenceValue = interaction;
            boostSo.ApplyModifiedPropertiesWithoutUndo();

            SerializedObject weaponSo = new SerializedObject(weapon);
            weaponSo.FindProperty("vehicleInteraction").objectReferenceValue = interaction;
            weaponSo.ApplyModifiedPropertiesWithoutUndo();

            SerializedObject hudSo = new SerializedObject(hud);
            hudSo.FindProperty("vehicleInteraction").objectReferenceValue = interaction;
            hudSo.FindProperty("weapon").objectReferenceValue = weapon;
            hudSo.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Selection.activeGameObject = player;
            Debug.Log("[M2SceneSetup] Milestone M2 wired (BulletTimeController, AudioPitchManager, ParkourBoost, DisruptorWeapon, DiegeticHUD). Press Ctrl+S to save!");
        }
    }
}
