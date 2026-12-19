using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace TheAnomaly.Core
{
    /// <summary>
    /// Persistent lightweight runtime state tracker synchronized with <see cref="GameEvents"/>.
    /// </summary>
    [AutoStaticsCleanup]
    public partial class GameState : MonoBehaviour
    {
        public static GameState Instance { get; private set; }

        public bool IsBooted { get; private set; }
        public bool IsPaused { get; private set; }
        public bool IsInVehicle { get; private set; }
        public bool IsInspectorActive { get; private set; }
        public bool IsBulletTimeActive { get; private set; }
        public PermissionLevel CurrentPermission { get; private set; } = PermissionLevel.Guest;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);

            // Eliminate screen tearing (VSync on) and prevent spiral-of-death physics stutter spikes
            QualitySettings.vSyncCount = 1;
            Application.targetFrameRate = -1;
            Time.maximumDeltaTime = 0.05f;

            if (GetComponent<TheAnomaly.UI.SettingsMenu>() == null)
            {
                gameObject.AddComponent<TheAnomaly.UI.SettingsMenu>();
            }
        }

        private void OnEnable()
        {
            GameEvents.OnBootConnected += HandleBootConnected;
            GameEvents.OnPauseChanged += HandlePauseChanged;
            GameEvents.OnVehicleStateChanged += HandleVehicleStateChanged;
            GameEvents.OnInspectorVisionChanged += HandleInspectorVisionChanged;
            GameEvents.OnBulletTimeChanged += HandleBulletTimeChanged;
            GameEvents.OnPermissionChanged += HandlePermissionChanged;
        }

        private void OnDisable()
        {
            GameEvents.OnBootConnected -= HandleBootConnected;
            GameEvents.OnPauseChanged -= HandlePauseChanged;
            GameEvents.OnVehicleStateChanged -= HandleVehicleStateChanged;
            GameEvents.OnInspectorVisionChanged -= HandleInspectorVisionChanged;
            GameEvents.OnBulletTimeChanged -= HandleBulletTimeChanged;
            GameEvents.OnPermissionChanged -= HandlePermissionChanged;
        }

        public bool HasPermission(PermissionLevel required) => CurrentPermission >= required;

        public void SetPermission(PermissionLevel newLevel)
        {
            if (newLevel == CurrentPermission)
            {
                return;
            }

            CurrentPermission = newLevel;
            GameEvents.RaisePermissionChanged(newLevel);
        }

        private void HandleBootConnected() => IsBooted = true;
        private void HandlePauseChanged(bool paused) => IsPaused = paused;
        private void HandleVehicleStateChanged(bool inVehicle) => IsInVehicle = inVehicle;
        private void HandleInspectorVisionChanged(bool active) => IsInspectorActive = active;
        private void HandleBulletTimeChanged(bool active, float _) => IsBulletTimeActive = active;
        private void HandlePermissionChanged(PermissionLevel level) => CurrentPermission = level;
    }
}
