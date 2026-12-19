using TheAnomaly.Core;
using TheAnomaly.Player;
using UnityEngine;

namespace TheAnomaly.SystemLocks
{
    /// <summary>
    /// System Lock #1 (Layer B): Invisible mid-air velocity drag volume spanning the
    /// Broken North Overpass gap so jumps fall two feet short until the NW Rooftop node is disabled.
    /// Shows a pulsing red wireframe volume + spline in Inspector Vision.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class PlayerDampeningZone : MonoBehaviour
    {
        [Header("Dampening")]
        [SerializeField] private float velocityDragFactor = 0.28f;
        [SerializeField] private float downwardPull = 14f;

        [Header("Inspector Visuals")]
        [SerializeField] private Renderer zoneVisualRenderer;
        [SerializeField] private LineRenderer inspectorSpline;

        private bool _isDisabled;
        private float _lastTellTime = -10f;

        private void Awake()
        {
            BoxCollider col = GetComponent<BoxCollider>();
            col.isTrigger = true;
            SetVisualsVisible(false);
        }

        private void OnEnable()
        {
            GameEvents.OnInspectorVisionChanged += HandleInspectorChanged;
            GameEvents.OnSystemLockNodeDisabled += HandleNodeDisabled;
        }

        private void OnDisable()
        {
            GameEvents.OnInspectorVisionChanged -= HandleInspectorChanged;
            GameEvents.OnSystemLockNodeDisabled -= HandleNodeDisabled;
        }

        private void OnTriggerStay(Collider other)
        {
            if (_isDisabled) return;

            bool hitPlayer = other.CompareTag("Player");
            Rigidbody rb = other.attachedRigidbody;
            if (!hitPlayer && rb == null) return;

            if (Time.unscaledTime - _lastTellTime > 2.2f)
            {
                _lastTellTime = Time.unscaledTime;
                SystemLockManager.Instance?.ShowToast("[WARN: PlayerDampeningZone.ClampVel] — MOMENTUM BLED", isWarning: true, duration: 2.0f);
                GameEvents.RaiseGlitchBurstRequested(0.25f, 0.12f);
            }

            if (rb != null)
            {
                Vector3 v = rb.linearVelocity;
                v.z *= Mathf.Clamp01(1f - velocityDragFactor);
                v.y -= downwardPull * Time.deltaTime;
                rb.linearVelocity = v;
            }
            else if (hitPlayer)
            {
                PlayerMotor motor = other.GetComponent<PlayerMotor>();
                if (motor != null && motor.Velocity.z > 2f)
                {
                    motor.AddExternalImpulse(new Vector3(0f, -4.5f, -motor.Velocity.z * 0.45f));
                }
            }
        }

        private void HandleInspectorChanged(bool active)
        {
            SetVisualsVisible(active && !_isDisabled);
        }

        private void HandleNodeDisabled(string lockId, string nodeId)
        {
            if (lockId != "COMMUTE_LOOP" || nodeId != "DAMPENING_ZONE") return;
            _isDisabled = true;
            SetVisualsVisible(false);
            GetComponent<BoxCollider>().enabled = false;
        }

        private void SetVisualsVisible(bool visible)
        {
            if (zoneVisualRenderer != null) zoneVisualRenderer.enabled = visible;
            if (inspectorSpline != null) inspectorSpline.enabled = visible;
        }
    }
}
