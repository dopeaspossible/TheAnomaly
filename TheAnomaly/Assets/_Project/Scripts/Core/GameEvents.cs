using System;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace TheAnomaly.Core
{
    /// <summary>
    /// Escalating runtime permission tiers representing progression in THE ANOMALY.
    /// </summary>
    public enum PermissionLevel
    {
        Guest = 0,
        Dev = 1,
        Admin = 2,
        Root = 3
    }

    /// <summary>
    /// Decoupled C# event bus shared across Core, Player, Hacking, Simulation, and UI systems.
    /// </summary>
    [AutoStaticsCleanup]
    public static partial class GameEvents
    {
        // Lifecycle & browser UX
        public static event Action OnBootConnected;
        public static event Action<bool> OnPauseChanged;
        public static event Action<bool> OnPointerLockChanged;

        // Progression & states
        public static event Action<PermissionLevel> OnPermissionChanged;
        public static event Action<bool> OnVehicleStateChanged;

        // Bullet time & focus
        public static event Action<bool, float> OnBulletTimeChanged;
        public static event Action<float> OnFocusChanged;

        // Inspector Vision & hacking
        public static event Action<bool> OnInspectorVisionChanged;
        public static event Action<string, Vector3> OnExploitRegistered;
        public static event Action<string, Vector3> OnExploitReverted;

        // Simulation, trace & agents
        public static event Action<float> OnAnomalyTraceChanged;
        public static event Action<Vector3> OnAgentPossessed;
        public static event Action<string, string> OnSystemLockNodeDisabled;

        // Visual FX
        public static event Action<float, float> OnGlitchBurstRequested;
        public static event Action<float> OnBaseFovChanged;
        public static event Action<bool> OnMatrixTintChanged;
        public static event Action<float> OnMatrixTintStrengthChanged;
        public static event Action<float> OnFisheyeStrengthChanged;

        public static void RaiseBootConnected() => OnBootConnected?.Invoke();
        public static void RaisePauseChanged(bool isPaused) => OnPauseChanged?.Invoke(isPaused);
        public static void RaisePointerLockChanged(bool isLocked) => OnPointerLockChanged?.Invoke(isLocked);

        public static void RaisePermissionChanged(PermissionLevel level) => OnPermissionChanged?.Invoke(level);
        public static void RaiseVehicleStateChanged(bool isInVehicle) => OnVehicleStateChanged?.Invoke(isInVehicle);

        public static void RaiseBulletTimeChanged(bool active, float timeScale) => OnBulletTimeChanged?.Invoke(active, timeScale);
        public static void RaiseFocusChanged(float normalizedFocus) => OnFocusChanged?.Invoke(normalizedFocus);

        public static void RaiseInspectorVisionChanged(bool active) => OnInspectorVisionChanged?.Invoke(active);
        public static void RaiseExploitRegistered(string exploitId, Vector3 worldPos) => OnExploitRegistered?.Invoke(exploitId, worldPos);
        public static void RaiseExploitReverted(string exploitId, Vector3 worldPos) => OnExploitReverted?.Invoke(exploitId, worldPos);

        public static void RaiseAnomalyTraceChanged(float trace0To100) => OnAnomalyTraceChanged?.Invoke(trace0To100);
        public static void RaiseAgentPossessed(Vector3 worldPos) => OnAgentPossessed?.Invoke(worldPos);
        public static void RaiseSystemLockNodeDisabled(string lockId, string nodeId) => OnSystemLockNodeDisabled?.Invoke(lockId, nodeId);

        public static void RaiseGlitchBurstRequested(float intensity, float duration) => OnGlitchBurstRequested?.Invoke(intensity, duration);
        public static void RaiseBaseFovChanged(float fov) => OnBaseFovChanged?.Invoke(fov);
        public static void RaiseMatrixTintChanged(bool enabled) => OnMatrixTintChanged?.Invoke(enabled);
        public static void RaiseMatrixTintStrengthChanged(float strength01) => OnMatrixTintStrengthChanged?.Invoke(strength01);
        public static void RaiseFisheyeStrengthChanged(float strength01) => OnFisheyeStrengthChanged?.Invoke(strength01);

        /// <summary>
        /// Clears static listeners on domain subsystem registration so Enter Play Mode Options
        /// with Domain Reload disabled never leak stale delegates.
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void ClearAll()
        {
            OnBootConnected = null;
            OnPauseChanged = null;
            OnPointerLockChanged = null;
            OnPermissionChanged = null;
            OnVehicleStateChanged = null;
            OnBulletTimeChanged = null;
            OnFocusChanged = null;
            OnInspectorVisionChanged = null;
            OnExploitRegistered = null;
            OnExploitReverted = null;
            OnAnomalyTraceChanged = null;
            OnAgentPossessed = null;
            OnSystemLockNodeDisabled = null;
            OnGlitchBurstRequested = null;
            OnBaseFovChanged = null;
            OnMatrixTintChanged = null;
            OnMatrixTintStrengthChanged = null;
            OnFisheyeStrengthChanged = null;
        }
    }
}
