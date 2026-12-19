using TheAnomaly.Core;
using TheAnomaly.Simulation;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TheAnomaly.SystemLocks
{
    /// <summary>
    /// Interactable terminal node for a System Lock (e.g. SE_TrafficBias_Terminal or NW_Dampener_Terminal).
    /// Holding [F] for 1.2s disables the linked anti-player script, flips beacon red -> green,
    /// and spikes Exception Trace to trigger an Agent chase.
    /// </summary>
    [AutoStaticsCleanup]
    public partial class SystemLockNode : MonoBehaviour
    {
        public static SystemLockNode ActiveNearbyNode { get; private set; }

        [Header("Lock Identity")]
        [SerializeField] private string lockId = "COMMUTE_LOOP";
        [SerializeField] private string nodeId = "TRAFFIC_BIAS";
        [SerializeField] private string displayName = "TrafficBiasController.Node";
        [SerializeField] private float interactRadius = 3.2f;
        [SerializeField] private float holdDuration = 1.2f;
        [SerializeField] private float traceSpikeOnDisable = 28f;

        [Header("Visuals")]
        [SerializeField] private Renderer beaconRenderer;
        [SerializeField] private Material disabledGreenMaterial;

        private Transform _player;
        private float _holdTimer;
        private bool _isDisabled;

        public string DisplayName => displayName;
        public bool IsDisabled => _isDisabled;
        public float HoldProgress => Mathf.Clamp01(_holdTimer / Mathf.Max(0.1f, holdDuration));

        private void Awake()
        {
            if (beaconRenderer == null)
            {
                beaconRenderer = GetComponentInChildren<Renderer>();
            }
        }

        private void Update()
        {
            if (_isDisabled)
            {
                if (ActiveNearbyNode == this) ActiveNearbyNode = null;
                return;
            }

            if (_player == null)
            {
                GameObject p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) _player = p.transform;
                if (_player == null) return;
            }

            if (WebGLPointerLock.Instance != null && (WebGLPointerLock.Instance.IsPaused || !WebGLPointerLock.Instance.IsGameplayActive))
            {
                _holdTimer = 0f;
                return;
            }

            float distSq = (_player.position - transform.position).sqrMagnitude;
            if (distSq > interactRadius * interactRadius)
            {
                _holdTimer = 0f;
                if (ActiveNearbyNode == this) ActiveNearbyNode = null;
                return;
            }

            ActiveNearbyNode = this;
            bool fHeld = Keyboard.current != null && Keyboard.current.fKey.isPressed;
            if (fHeld)
            {
                _holdTimer += Time.unscaledDeltaTime;
                if (_holdTimer >= holdDuration)
                {
                    DisableNode();
                }
            }
            else
            {
                _holdTimer = Mathf.MoveTowards(_holdTimer, 0f, Time.unscaledDeltaTime * 2f);
            }
        }

        public void Configure(string lockKey, string nodeKey, string label, Material greenMat)
        {
            lockId = lockKey;
            nodeId = nodeKey;
            displayName = label;
            disabledGreenMaterial = greenMat;
        }

        public void DisableNode()
        {
            if (_isDisabled) return;
            _isDisabled = true;
            _holdTimer = 0f;
            if (ActiveNearbyNode == this) ActiveNearbyNode = null;

            if (beaconRenderer != null && disabledGreenMaterial != null)
            {
                beaconRenderer.sharedMaterial = disabledGreenMaterial;
            }

            AnomalySystem.Instance?.AddTrace(traceSpikeOnDisable, transform.position);
            GameEvents.RaiseGlitchBurstRequested(0.45f, 0.22f);
            GameEvents.RaiseSystemLockNodeDisabled(lockId, nodeId);
        }
    }
}
