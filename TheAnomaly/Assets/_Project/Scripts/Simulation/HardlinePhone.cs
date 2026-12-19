using TheAnomaly.Core;
using TheAnomaly.Player;
using TheAnomaly.SystemLocks;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TheAnomaly.Simulation
{
    /// <summary>
    /// Ringing phosphor-green Hardline Payphone booth.
    /// Holding [F] for 1.5s while inside range flushes Exception Trace to 0,
    /// releases active Agents, and refills Focus.
    /// </summary>
    [AutoStaticsCleanup]
    public partial class HardlinePhone : MonoBehaviour
    {
        public static HardlinePhone ActiveNearbyPhone { get; private set; }

        [Header("Interaction")]
        [SerializeField] private float interactRadius = 2.8f;
        [SerializeField] private float holdDuration = 1.5f;
        [SerializeField] private string phoneLabel = "HARDLINE_01";

        [Header("Audio")]
        [SerializeField] private float ringInterval = 4.2f;

        private Transform _player;
        private AudioSource _audioSource;
        private AudioClip _ringClip;
        private AudioClip _flushClip;
        private float _ringTimer;
        private float _holdTimer;

        public string PhoneLabel => phoneLabel;
        public float HoldProgress => Mathf.Clamp01(_holdTimer / Mathf.Max(0.1f, holdDuration));

        private void Awake()
        {
            SetupAudio();
        }

        private void Update()
        {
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
            bool inRange = distSq <= interactRadius * interactRadius;

            // Ring ONLY when at least one Agent is currently active (just like The Matrix!)
            bool shouldRing = AgentPossession.Instance != null && AgentPossession.Instance.ActiveAgentCount > 0;
            if (shouldRing)
            {
                _ringTimer -= Time.deltaTime;
                if (_ringTimer <= 0f)
                {
                    _ringTimer = ringInterval;
                    if (_audioSource != null && _ringClip != null) _audioSource.PlayOneShot(_ringClip);
                }
            }
            else
            {
                _ringTimer = 0f;
                if (_audioSource != null && _audioSource.isPlaying && _audioSource.clip == _ringClip)
                {
                    _audioSource.Stop();
                }
            }

            if (!inRange)
            {
                _holdTimer = 0f;
                if (ActiveNearbyPhone == this) ActiveNearbyPhone = null;
                return;
            }

            ActiveNearbyPhone = this;
            bool fHeld = Keyboard.current != null && Keyboard.current.fKey.isPressed;
            if (fHeld)
            {
                _holdTimer += Time.unscaledDeltaTime;
                if (_holdTimer >= holdDuration)
                {
                    _holdTimer = 0f;
                    ExecuteHardlineFlush();
                }
            }
            else
            {
                _holdTimer = Mathf.MoveTowards(_holdTimer, 0f, Time.unscaledDeltaTime * 2f);
            }
        }

        public void SetLabel(string label) => phoneLabel = label;

        private void ExecuteHardlineFlush()
        {
            if (phoneLabel == "HARDLINE_01" && GameState.Instance != null && GameState.Instance.CurrentPermission < PermissionLevel.Dev)
            {
                GameState.Instance.SetPermission(PermissionLevel.Dev);
                SystemLockManager.Instance?.ShowToast("PERMISSION ESCALATED: DEV  //  USE [TAB/E] INSPECTOR TO EXPOSE LOCK 01", isWarning: false, duration: 4.5f);
            }

            AnomalySystem.Instance?.FlushTrace();
            AgentPossession.Instance?.ReleaseAllAgents();

            BulletTimeController bt = FindAnyObjectByType<BulletTimeController>();
            bt?.RefillFocus();

            if (_audioSource != null && _flushClip != null)
            {
                _audioSource.PlayOneShot(_flushClip);
            }

            GameEvents.RaiseGlitchBurstRequested(0.3f, 0.16f);
            Debug.Log($"[HardlinePhone] {phoneLabel}: Exception Trace flushed to 0%. Agents released.");
        }

        private void SetupAudio()
        {
            _audioSource = gameObject.AddComponent<AudioSource>();
            _audioSource.playOnAwake = false;
            _audioSource.spatialBlend = 0.85f;
            _audioSource.maxDistance = 42f;
            _audioSource.rolloffMode = AudioRolloffMode.Linear;
            _audioSource.volume = 0.35f;

            // Classic dual-tone phone ring (440 Hz + 480 Hz pulsed)
            const int sr = 22050;
            const float dur = 0.75f;
            int count = Mathf.CeilToInt(sr * dur);
            float[] data = new float[count];
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / sr;
                float warble = Mathf.Sin(2f * Mathf.PI * 20f * t) > 0f ? 1f : 0.2f;
                float tone = (Mathf.Sin(2f * Mathf.PI * 440f * t) + Mathf.Sin(2f * Mathf.PI * 480f * t)) * 0.5f;
                float env = t < 0.05f ? t / 0.05f : (t > dur - 0.08f ? (dur - t) / 0.08f : 1f);
                data[i] = tone * warble * env * 0.45f;
            }
            _ringClip = AudioClip.Create("PayphoneRing", count, 1, sr, false);
            _ringClip.SetData(data, 0);

            // Clean ascending flush chime
            int fCount = Mathf.CeilToInt(sr * 0.25f);
            float[] fData = new float[fCount];
            for (int i = 0; i < fCount; i++)
            {
                float t = (float)i / sr;
                float norm = t / 0.25f;
                fData[i] = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(520f, 1320f, norm) * t) * (1f - norm) * 0.5f;
            }
            _flushClip = AudioClip.Create("HardlineFlush", fCount, 1, sr, false);
            _flushClip.SetData(fData, 0);
        }
    }
}
