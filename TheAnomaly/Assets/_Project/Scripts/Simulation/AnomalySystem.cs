using TheAnomaly.Core;
using TheAnomaly.Hacking;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace TheAnomaly.Simulation
{
    /// <summary>
    /// Tracks the player's 0-100 Exception Trace (Wanted Level).
    /// Breaking engine rules via Inspector Vision spikes trace—especially when
    /// an NPC pedestrian has direct line of sight.
    /// </summary>
    [AutoStaticsCleanup]
    public partial class AnomalySystem : MonoBehaviour
    {
        public static AnomalySystem Instance { get; private set; }

        [Header("Trace Thresholds")]
        [SerializeField] private float daemonAlertThreshold = 30f;
        [SerializeField] private float hotfixEscalationThreshold = 65f;
        [SerializeField] private float decayPerSecond = 1.2f;
        [SerializeField] private float decayDelayAfterSpike = 6f;

        [Header("Witness Detection")]
        [SerializeField] private float witnessRadius = 38f;
        [SerializeField] private float witnessMultiplier = 1.65f;
        [SerializeField] private float baseExploitSpike = 18f;

        private float _trace;
        private float _decayCooldown;
        private float _lastBroadcast = -1f;

        public float Trace => _trace;
        public bool IsDaemonAlert => _trace >= daemonAlertThreshold;
        public bool IsHotfixEscalated => _trace >= hotfixEscalationThreshold;
        public float DaemonAlertThreshold => daemonAlertThreshold;
        public float HotfixEscalationThreshold => hotfixEscalationThreshold;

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
            GameEvents.OnExploitRegistered += HandleExploitRegistered;
        }

        private void OnDisable()
        {
            GameEvents.OnExploitRegistered -= HandleExploitRegistered;
        }

        private void Start()
        {
            Broadcast(force: true);
        }

        private void Update()
        {
            if (WebGLPointerLock.Instance != null && (WebGLPointerLock.Instance.IsPaused || !WebGLPointerLock.Instance.IsGameplayActive))
            {
                return;
            }

            if (_trace <= 0f) return;

            if (_decayCooldown > 0f)
            {
                _decayCooldown -= Time.deltaTime;
                return;
            }

            // Trace decays very slowly only if no active Agent is actively pursuing nearby.
            if (AgentPossession.Instance == null || AgentPossession.Instance.ActiveAgentCount == 0)
            {
                _trace = Mathf.Max(0f, _trace - decayPerSecond * Time.deltaTime);
                Broadcast(force: false);
            }
        }

        public void AddTrace(float amount, Vector3 eventWorldPos)
        {
            if (amount <= 0f) return;

            bool witnessed = HasWitnessLineOfSight(eventWorldPos);
            float finalAmount = witnessed ? amount * witnessMultiplier : amount;

            _trace = Mathf.Clamp(_trace + finalAmount, 0f, 100f);
            _decayCooldown = decayDelayAfterSpike;
            Broadcast(force: true);

            if (witnessed)
            {
                GameEvents.RaiseGlitchBurstRequested(0.28f, 0.14f);
            }
        }

        public void FlushTrace()
        {
            _trace = 0f;
            _decayCooldown = 0f;
            Broadcast(force: true);
        }

        private void HandleExploitRegistered(string _, Vector3 worldPos)
        {
            AddTrace(baseExploitSpike, worldPos);
        }

        private bool HasWitnessLineOfSight(Vector3 pos)
        {
            NPCStateMachine[] npcs = FindObjectsByType<NPCStateMachine>(FindObjectsSortMode.None);
            float rSq = witnessRadius * witnessRadius;
            Vector3 eyeTarget = pos + Vector3.up * 1.2f;

            foreach (NPCStateMachine npc in npcs)
            {
                if (npc == null || npc.IsPossessed) continue;
                Vector3 npcEye = npc.transform.position + Vector3.up * 1.55f;
                if ((npcEye - eyeTarget).sqrMagnitude > rSq) continue;

                if (!Physics.Linecast(npcEye, eyeTarget, out RaycastHit hit) ||
                    hit.collider.CompareTag("Player") ||
                    hit.collider.GetComponentInParent<HackableTarget>() != null)
                {
                    return true;
                }
            }

            return false;
        }

        private void Broadcast(bool force)
        {
            if (force || Mathf.Abs(_trace - _lastBroadcast) >= 0.5f)
            {
                _lastBroadcast = _trace;
                GameEvents.RaiseAnomalyTraceChanged(_trace);
            }
        }
    }
}
