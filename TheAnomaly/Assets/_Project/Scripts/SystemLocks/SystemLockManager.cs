using TheAnomaly.Core;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace TheAnomaly.SystemLocks
{
    /// <summary>
    /// Tracks Milestone M5's System Lock #1 (COMMUTE_LOOP), transient anti-player HUD tells,
    /// Permission tier escalations (GUEST -> DEV -> ADMIN), and the active objective string.
    /// </summary>
    [AutoStaticsCleanup]
    public partial class SystemLockManager : MonoBehaviour
    {
        public static SystemLockManager Instance { get; private set; }

        public bool TrafficBiasDisabled { get; private set; }
        public bool DampeningZoneDisabled { get; private set; }
        public bool DevRoomReached { get; private set; }
        public bool CommuteLoopCleared => TrafficBiasDisabled && DampeningZoneDisabled;

        public string CurrentToast { get; private set; } = string.Empty;
        public bool CurrentToastIsWarning { get; private set; }
        private float _toastTimer;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void OnEnable()
        {
            GameEvents.OnSystemLockNodeDisabled += HandleNodeDisabled;
        }

        private void OnDisable()
        {
            GameEvents.OnSystemLockNodeDisabled -= HandleNodeDisabled;
        }

        private void Update()
        {
            if (_toastTimer > 0f)
            {
                _toastTimer -= Time.unscaledDeltaTime;
                if (_toastTimer <= 0f)
                {
                    CurrentToast = string.Empty;
                }
            }
        }

        public string GetCurrentObjective()
        {
            if (DevRoomReached)
            {
                return "SECTOR_04 BREACHED — FREE-ROAM SANDBOX ACTIVE";
            }

            PermissionLevel perm = GameState.Instance != null ? GameState.Instance.CurrentPermission : PermissionLevel.Guest;
            if (perm < PermissionLevel.Dev)
            {
                return "DRIVE NORTH TO EXIT OVERPASS  (OR ANSWER RINGING HARDLINE_01)";
            }

            if (!CommuteLoopCleared)
            {
                int done = (TrafficBiasDisabled ? 1 : 0) + (DampeningZoneDisabled ? 1 : 0);
                return $"DISMANTLE LOCK 01: COMMUTE_LOOP [{done}/2] — USE [TAB/E] INSPECTOR TO TRACE RED SPLINES";
            }

            return "COMMUTE_LOOP DISABLED — LAUNCH ACROSS NORTH OVERPASS INTO DEV ROOM";
        }

        public void ShowToast(string message, bool isWarning, float duration = 2.8f)
        {
            CurrentToast = message;
            CurrentToastIsWarning = isWarning;
            _toastTimer = duration;
        }

        public void MarkDevRoomReached()
        {
            if (DevRoomReached) return;
            DevRoomReached = true;
            GameState.Instance?.SetPermission(PermissionLevel.Admin);
            ShowToast("PERMISSION ESCALATED: ADMIN  //  SECTOR_04 BREACHED", isWarning: false, duration: 5f);
        }

        private void HandleNodeDisabled(string lockId, string nodeId)
        {
            if (lockId != "COMMUTE_LOOP") return;

            if (nodeId == "TRAFFIC_BIAS")
            {
                TrafficBiasDisabled = true;
                ShowToast("[OK] TrafficBiasController DISABLED — NORTH INTERSECTION CLEAR", isWarning: false, duration: 3.5f);
            }
            else if (nodeId == "DAMPENING_ZONE")
            {
                DampeningZoneDisabled = true;
                ShowToast("[OK] PlayerDampeningZone DISABLED — OVERPASS DRAG REMOVED", isWarning: false, duration: 3.5f);
            }

            if (CommuteLoopCleared)
            {
                ShowToast("LOCK 01 CLEARED — JUMP THE NORTH OVERPASS TO BREACH THE SEAM", isWarning: false, duration: 5f);
            }
        }
    }
}
