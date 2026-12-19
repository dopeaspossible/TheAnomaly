using System.Collections;
using System.Collections.Generic;
using TheAnomaly.Core;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace TheAnomaly.Simulation
{
    /// <summary>
    /// Monitors AnomalySystem trace and hijacks nearby pedestrians into matte-black Agents
    /// with a brief 0.35s glitch flash & static burst. Releases all Agents when trace is flushed.
    /// </summary>
    [AutoStaticsCleanup]
    public partial class AgentPossession : MonoBehaviour
    {
        public static AgentPossession Instance { get; private set; }

        [Header("Possession Settings")]
        [SerializeField] private float searchRadius = 42f;
        [SerializeField] private float possessionDelay = 0.35f;
        [SerializeField] private float spawnCheckInterval = 1.5f;
        [SerializeField] private Material agentBodyMaterial;
        [SerializeField] private Material agentVisorMaterial;
        [SerializeField] private Material glitchFlashMaterial;

        private readonly List<AgentDaemonAI> _activeAgents = new List<AgentDaemonAI>();
        private readonly HashSet<NPCStateMachine> _pendingPossessions = new HashSet<NPCStateMachine>();
        private AudioSource _audioSource;
        private AudioClip _staticBurst;
        private float _checkTimer;

        public int ActiveAgentCount => _activeAgents.Count;
        public Material GlitchFlashMaterial => glitchFlashMaterial;
        public float MorphFlashDuration => possessionDelay;

        public void PlayMorphStaticBurst(float glitchIntensity = 0.42f)
        {
            if (_audioSource != null && _staticBurst != null)
            {
                _audioSource.PlayOneShot(_staticBurst);
            }
            GameEvents.RaiseGlitchBurstRequested(glitchIntensity, possessionDelay);
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            SetupAudio();
        }

        private void OnEnable()
        {
            GameEvents.OnAnomalyTraceChanged += HandleTraceChanged;
        }

        private void OnDisable()
        {
            GameEvents.OnAnomalyTraceChanged -= HandleTraceChanged;
        }

        private void Update()
        {
            if (WebGLPointerLock.Instance != null && (WebGLPointerLock.Instance.IsPaused || !WebGLPointerLock.Instance.IsGameplayActive))
            {
                return;
            }

            if (AnomalySystem.Instance == null) return;

            _checkTimer -= Time.deltaTime;
            if (_checkTimer > 0f) return;
            _checkTimer = spawnCheckInterval;

            int desiredAgents = 0;
            if (AnomalySystem.Instance.IsHotfixEscalated) desiredAgents = 2;
            else if (AnomalySystem.Instance.IsDaemonAlert) desiredAgents = 1;

            PruneInactive();
            if (_activeAgents.Count + _pendingPossessions.Count < desiredAgents)
            {
                TryPossessNearestNPC();
            }
        }

        public void HandleAgentDisrupted(AgentDaemonAI agent)
        {
            if (agent == null) return;
            agent.Deactivate();
            _activeAgents.Remove(agent);

            // Immediately queue transfer to another nearby pedestrian while trace remains elevated.
            if (AnomalySystem.Instance != null && AnomalySystem.Instance.IsDaemonAlert)
            {
                _checkTimer = 0.8f;
            }
        }

        public void ReleaseAllAgents()
        {
            StopAllCoroutines();
            _pendingPossessions.Clear();

            for (int i = _activeAgents.Count - 1; i >= 0; i--)
            {
                if (_activeAgents[i] != null)
                {
                    _activeAgents[i].Deactivate();
                }
            }
            _activeAgents.Clear();
        }

        private void HandleTraceChanged(float trace)
        {
            if (trace <= 0.1f && _activeAgents.Count > 0)
            {
                ReleaseAllAgents();
            }
        }

        private void TryPossessNearestNPC()
        {
            GameObject player = GameObject.FindGameObjectWithTag("Player");
            if (player == null) return;

            NPCStateMachine[] npcs = FindObjectsByType<NPCStateMachine>(FindObjectsSortMode.None);
            NPCStateMachine best = null;
            float bestDistSq = searchRadius * searchRadius;

            foreach (NPCStateMachine npc in npcs)
            {
                if (npc == null || npc.IsDead || npc.IsPossessed || _pendingPossessions.Contains(npc)) continue;
                HumanoidRagdollController rag = npc.GetComponent<HumanoidRagdollController>();
                if (rag != null && rag.IsRagdolled) continue;
                float dSq = (npc.transform.position - player.transform.position).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    best = npc;
                }
            }

            if (best != null)
            {
                StartCoroutine(PossessRoutine(best));
            }
        }

        private IEnumerator PossessRoutine(NPCStateMachine npc)
        {
            _pendingPossessions.Add(npc);
            npc.SpawnMatrixMorphShards(isFallen: false);
            PlayMorphStaticBurst(0.42f);
            yield return new WaitForSeconds(possessionDelay);

            _pendingPossessions.Remove(npc);
            if (npc == null || npc.IsDead || (AnomalySystem.Instance != null && !AnomalySystem.Instance.IsDaemonAlert))
            {
                if (npc != null && !npc.IsDead) npc.ApplyPedestrianAppearance();
                yield break;
            }

            // If the host got knocked into ragdoll during the 0.35s possession flash, abort cleanly instead of desyncing its rig
            HumanoidRagdollController hostRag = npc.GetComponent<HumanoidRagdollController>();
            if (hostRag != null && hostRag.IsRagdolled)
            {
                npc.ApplyPedestrianAppearance();
                yield break;
            }

            AgentDaemonAI ai = npc.GetComponent<AgentDaemonAI>();
            if (ai == null) ai = npc.gameObject.AddComponent<AgentDaemonAI>();

            ai.Activate(agentBodyMaterial, agentVisorMaterial);
            _activeAgents.Add(ai);
            GameEvents.RaiseAgentPossessed(npc.transform.position);
        }

        private void PruneInactive()
        {
            for (int i = _activeAgents.Count - 1; i >= 0; i--)
            {
                if (_activeAgents[i] == null || !_activeAgents[i].IsActive)
                {
                    _activeAgents.RemoveAt(i);
                }
            }
        }

        private void SetupAudio()
        {
            _audioSource = gameObject.AddComponent<AudioSource>();
            _audioSource.playOnAwake = false;
            _audioSource.spatialBlend = 0f;
            _audioSource.volume = 0.25f;

            // Crisp 0.28s white-noise static glitch burst
            const int sr = 22050;
            int count = Mathf.CeilToInt(sr * 0.28f);
            float[] data = new float[count];
            System.Random rng = new System.Random(404);
            for (int i = 0; i < count; i++)
            {
                float norm = (float)i / count;
                float env = Mathf.Sin(norm * Mathf.PI);
                data[i] = (float)(rng.NextDouble() * 2.0 - 1.0) * env * 0.55f;
            }

            _staticBurst = AudioClip.Create("AgentPossessionStatic", count, 1, sr, false);
            _staticBurst.SetData(data, 0);
        }
    }
}
