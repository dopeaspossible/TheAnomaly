using TheAnomaly.Core;
using UnityEngine;

namespace TheAnomaly.SystemLocks
{
    /// <summary>
    /// System Lock #1 (Layer A): Subtle anti-player traffic manipulation at N Intersection.
    /// Whenever the player speeds north toward the overpass, snaps the signal red, plays a
    /// brief static hum + HUD tell, and slides a heavy brutalist box-truck across the lane.
    /// Shows a red wiring spline to SE_TrafficBias_Terminal when Inspector Vision is active.
    /// </summary>
    public class TrafficBiasController : MonoBehaviour
    {
        [Header("Intercept Trigger Zone")]
        [SerializeField] private Vector3 zoneCenter = new Vector3(0f, 1.5f, 10f);
        [SerializeField] private Vector3 zoneHalfExtents = new Vector3(14f, 6f, 20f);
        [SerializeField] private float interceptCooldown = 9f;

        [Header("Scene References")]
        [SerializeField] private Transform blockingTruck;
        [SerializeField] private Vector3 truckParkedPos = new Vector3(-22f, 1.5f, 22f);
        [SerializeField] private Vector3 truckBlockPos = new Vector3(0f, 1.5f, 22f);
        [SerializeField] private float truckSlideSpeed = 24f;
        [SerializeField] private Renderer trafficSignalRenderer;
        [SerializeField] private Material redSignalMat;
        [SerializeField] private Material greenSignalMat;
        [SerializeField] private LineRenderer inspectorSpline;

        private Transform _player;
        private AudioSource _audioSource;
        private AudioClip _humClip;
        private bool _isDisabled;
        private bool _truckBlocking;
        private float _cooldownTimer;
        private float _releaseTimer;

        private void Awake()
        {
            SetupAudio();
            if (inspectorSpline != null) inspectorSpline.enabled = false;
            if (blockingTruck != null) blockingTruck.position = truckParkedPos;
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

        private void Update()
        {
            if (WebGLPointerLock.Instance != null && (WebGLPointerLock.Instance.IsPaused || !WebGLPointerLock.Instance.IsGameplayActive))
            {
                return;
            }

            if (blockingTruck != null)
            {
                Vector3 targetPos = (_truckBlocking && !_isDisabled) ? truckBlockPos : truckParkedPos;
                blockingTruck.position = Vector3.MoveTowards(blockingTruck.position, targetPos, truckSlideSpeed * Time.deltaTime);
            }

            if (_isDisabled) return;

            if (_cooldownTimer > 0f) _cooldownTimer -= Time.deltaTime;
            if (_releaseTimer > 0f)
            {
                _releaseTimer -= Time.deltaTime;
                if (_releaseTimer <= 0f)
                {
                    _truckBlocking = false;
                }
            }

            if (_player == null)
            {
                GameObject p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) _player = p.transform;
                if (_player == null) return;
            }

            if (_cooldownTimer <= 0f && IsInsideZone(_player.position))
            {
                TriggerIntercept();
            }
        }

        private void TriggerIntercept()
        {
            _truckBlocking = true;
            _cooldownTimer = interceptCooldown;
            _releaseTimer = 5.5f;

            if (trafficSignalRenderer != null && redSignalMat != null)
            {
                trafficSignalRenderer.sharedMaterial = redSignalMat;
            }

            if (_audioSource != null && _humClip != null)
            {
                _audioSource.PlayOneShot(_humClip);
            }

            SystemLockManager.Instance?.ShowToast("[ERR: TrafficBias.Intercept] — SIGNAL FORCED RED", isWarning: true, duration: 2.2f);
            GameEvents.RaiseGlitchBurstRequested(0.32f, 0.14f);
        }

        private void HandleInspectorChanged(bool active)
        {
            if (inspectorSpline != null)
            {
                inspectorSpline.enabled = active && !_isDisabled;
            }
        }

        private void HandleNodeDisabled(string lockId, string nodeId)
        {
            if (lockId != "COMMUTE_LOOP" || nodeId != "TRAFFIC_BIAS") return;
            _isDisabled = true;
            _truckBlocking = false;

            if (trafficSignalRenderer != null && greenSignalMat != null)
            {
                trafficSignalRenderer.sharedMaterial = greenSignalMat;
            }

            if (inspectorSpline != null)
            {
                inspectorSpline.enabled = false;
            }
        }

        private bool IsInsideZone(Vector3 pos)
        {
            Vector3 d = pos - zoneCenter;
            return Mathf.Abs(d.x) <= zoneHalfExtents.x &&
                   Mathf.Abs(d.y) <= zoneHalfExtents.y &&
                   Mathf.Abs(d.z) <= zoneHalfExtents.z;
        }

        private void SetupAudio()
        {
            _audioSource = gameObject.AddComponent<AudioSource>();
            _audioSource.playOnAwake = false;
            _audioSource.spatialBlend = 0f;
            _audioSource.volume = 0.2f;

            const int sr = 22050;
            const float dur = 0.35f;
            int count = Mathf.CeilToInt(sr * dur);
            float[] data = new float[count];
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / sr;
                float env = Mathf.Sin((t / dur) * Mathf.PI);
                data[i] = Mathf.Sin(2f * Mathf.PI * 110f * t) * env * 0.55f;
            }
            _humClip = AudioClip.Create("TrafficBiasHum", count, 1, sr, false);
            _humClip.SetData(data, 0);
        }
    }
}
