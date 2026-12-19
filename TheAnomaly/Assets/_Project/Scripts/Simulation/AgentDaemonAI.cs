using TheAnomaly.Core;
using TheAnomaly.Hacking;
using TheAnomaly.Player;
using TheAnomaly.Vehicles;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.AI;

namespace TheAnomaly.Simulation
{
    /// <summary>
    /// System Daemon (Agent) AI attached to a possessed NPC.
    /// Pursues the player, engages in close-quarters Matrix martial arts (guard stance,
    /// Jab/Cross/Hook combos, occasional snap kicks, tactical strafing), reacts to staggers,
    /// and at trace >= 65 actively Live-Hotfixes nearby player exploits via a red beam.
    /// </summary>
    [NoAutoStaticsCleanup]
    [RequireComponent(typeof(NavMeshAgent))]
    [RequireComponent(typeof(NPCStateMachine))]
    public class AgentDaemonAI : MonoBehaviour, IStaggerable
    {
        private static AudioClip _whooshClip;
        private static AudioClip _impactClip;

        [Header("Pursuit")]
        [SerializeField] private float sprintSpeed = 6.8f;
        [SerializeField] private float guardRadius = 3.8f;
        [SerializeField] private float attackRange = 2.0f;
        [SerializeField] private float preferredFightDist = 1.35f;
        [SerializeField] private float maxVerticalDiff = 2.2f;

        [Header("Melee Combat")]
        [SerializeField] private float comboStepDelay = 0.34f;
        [SerializeField] private float flurryCooldownMin = 0.68f;
        [SerializeField] private float flurryCooldownMax = 1.10f;
        [SerializeField] private float strafeSpeed = 1.9f;
        [SerializeField] private float turnSpeed = 14f;
        [SerializeField] private float lightKnockback = 6.2f;
        [SerializeField] private float heavyKnockback = 9.8f;

        [Header("Live Hotfix")]
        [SerializeField] private float hotfixSearchRadius = 12f;
        [SerializeField] private float hotfixChannelDuration = 0.8f;
        [SerializeField] private float hotfixCooldown = 2.5f;

        private NavMeshAgent _agent;
        private NPCStateMachine _npc;
        private HumanoidRagdollController _ragdoll;
        private MixamoBipedDriver _biped;
        private AudioSource _audioSource;

        private Transform _player;
        private PlayerMotor _playerMotor;
        private MixamoBipedDriver _playerBiped;
        private VehicleInteraction _playerVehicle;
        private NeoFlightController _playerFlight;
        private HumanoidRagdollController _playerRagdoll;
        private LineRenderer _hotfixBeam;

        private bool _isActive;
        private float _staggerTimer;
        private float _hotfixTimer;
        private float _hotfixCooldownTimer;
        private ExploitRecord _activeHotfixTarget;
        private int _staggerHits;

        // Melee combat state
        private float _attackCooldownTimer;
        private int _comboStep;
        private int _flurryRemaining;
        private float _strafeDir = 1f;
        private float _strafeSwitchTimer;
        private bool _hasPendingHit;
        private float _pendingHitTimer;
        private bool _pendingHitHeavy;
        private bool _pendingHitKick;

        public bool IsActive => _isActive;

        private void Awake()
        {
            _agent = GetComponent<NavMeshAgent>();
            _npc = GetComponent<NPCStateMachine>();
            _ragdoll = GetComponent<HumanoidRagdollController>();
            _biped = GetComponent<MixamoBipedDriver>();

            _audioSource = GetComponent<AudioSource>();
            if (_audioSource == null)
            {
                _audioSource = gameObject.AddComponent<AudioSource>();
                _audioSource.playOnAwake = false;
                _audioSource.spatialBlend = 0.75f;
                _audioSource.minDistance = 2f;
                _audioSource.maxDistance = 22f;
            }

            _strafeDir = (Mathf.Abs(name.GetHashCode()) & 1) == 0 ? 1f : -1f;
            EnsureCombatAudio();
            SetupHotfixBeam();
        }

        private void Update()
        {
            if (_ragdoll == null) _ragdoll = GetComponent<HumanoidRagdollController>();

            bool incapacitated = (_ragdoll != null && (_ragdoll.IsRagdolled || _ragdoll.IsDead))
                || (_npc != null && (_npc.IsDead || _npc.IsKnockedBack));

            if (!_isActive || _agent == null || incapacitated)
            {
                _hasPendingHit = false;
                if (incapacitated)
                {
                    _attackCooldownTimer = Mathf.Max(_attackCooldownTimer, 0.55f);
                    CancelHotfix();
                }
                return;
            }

            // Self-heal if an upright Agent ever lands slightly off-NavMesh
            if (!_agent.enabled || !_agent.isOnNavMesh)
            {
                if (NavMesh.SamplePosition(transform.position, out NavMeshHit navHit, 8f, NavMesh.AllAreas))
                {
                    if (!_agent.enabled) _agent.enabled = true;
                    _agent.Warp(navHit.position);
                    _agent.isStopped = false;
                }
                else
                {
                    return;
                }
            }

            if (_player == null)
            {
                CachePlayer();
            }

            float dt = Time.deltaTime;

            if (_staggerTimer > 0f)
            {
                _staggerTimer -= dt;
                _agent.isStopped = true;
                _hasPendingHit = false;
                CancelHotfix();
                return;
            }

            if (_hotfixCooldownTimer > 0f)
            {
                _hotfixCooldownTimer -= dt;
            }

            if (_attackCooldownTimer > 0f)
            {
                _attackCooldownTimer -= dt;
            }

            // Resolve pending punch/kick impact at peak extension
            if (_hasPendingHit)
            {
                _pendingHitTimer -= dt;
                if (_pendingHitTimer <= 0f)
                {
                    _hasPendingHit = false;
                    ResolvePendingMeleeHit();
                }
            }

            bool playerMeleeValid = IsPlayerValidMeleeTarget(out Vector3 toPlayerFlat, out float flatDist);

            // Live Hotfix behavior when Exception Trace >= 65 (unless already locked in close-quarters fight)
            bool inCloseQuarters = playerMeleeValid && flatDist <= guardRadius;
            bool hotfixAllowed = !inCloseQuarters && AnomalySystem.Instance != null && AnomalySystem.Instance.IsHotfixEscalated;
            if (hotfixAllowed)
            {
                if (_activeHotfixTarget != null)
                {
                    UpdateHotfixChannel(dt);
                    return;
                }

                if (_hotfixCooldownTimer <= 0f)
                {
                    ExploitRecord candidate = RuntimeExploitRegistry.GetNearestActive(transform.position, hotfixSearchRadius);
                    if (candidate != null)
                    {
                        StartHotfix(candidate);
                        return;
                    }
                }
            }
            else if (_activeHotfixTarget != null)
            {
                CancelHotfix();
            }

            if (_player == null)
            {
                return;
            }

            if (inCloseQuarters)
            {
                if (_biped == null) _biped = GetComponent<MixamoBipedDriver>();
                _biped?.HoldCombatGuard(0.35f);
            }

            if (playerMeleeValid && flatDist <= attackRange)
            {
                UpdateMeleeCombat(toPlayerFlat, flatDist, dt);
            }
            else
            {
                // Standard pursuit
                _agent.updateRotation = true;
                _agent.isStopped = false;
                _agent.speed = sprintSpeed;
                _agent.SetDestination(_player.position);
            }
        }

        private void UpdateMeleeCombat(Vector3 toPlayerFlat, float flatDist, float dt)
        {
            _agent.isStopped = true;
            _agent.updateRotation = false;

            Vector3 faceDir = flatDist > 0.001f ? (toPlayerFlat / flatDist) : transform.forward;
            Quaternion targetRot = Quaternion.LookRotation(faceDir, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, 1f - Mathf.Exp(-turnSpeed * dt));

            // Keep realistic boxing distance & subtly circle between strikes
            if (!_hasPendingHit)
            {
                _strafeSwitchTimer -= dt;
                if (_strafeSwitchTimer <= 0f)
                {
                    _strafeSwitchTimer = Random.Range(1.1f, 2.2f);
                    if (Random.value < 0.55f) _strafeDir = -_strafeDir;
                }

                Vector3 right = Vector3.Cross(Vector3.up, faceDir);
                Vector3 move = right * (_strafeDir * strafeSpeed * 0.65f);

                float distError = flatDist - preferredFightDist;
                if (Mathf.Abs(distError) > 0.18f)
                {
                    move += faceDir * Mathf.Clamp(distError * 2.2f, -2.0f, 2.6f);
                }

                _agent.Move(move * dt);
            }

            // Launch next strike when cooldown is ready and facing the player
            if (_attackCooldownTimer <= 0f && !_hasPendingHit && Vector3.Dot(transform.forward, faceDir) > 0.65f)
            {
                StartMeleeStrike(faceDir);
            }
        }

        private void StartMeleeStrike(Vector3 faceDir)
        {
            if (_flurryRemaining <= 0)
            {
                _flurryRemaining = Random.Range(2, 4); // 2 or 3 hit combo flurry
                _comboStep = 0;
            }

            bool isKick = _comboStep == 2 && Random.value < 0.32f;
            int punchStyle = _comboStep % 3; // 0 = Left Jab, 1 = Right Cross, 2 = Left Hook
            bool isHeavy = isKick || punchStyle == 2;

            // Step aggressively into the strike
            _agent.Move(faceDir * (isHeavy ? 0.30f : 0.20f));

            if (_biped == null) _biped = GetComponent<MixamoBipedDriver>();
            if (isKick)
            {
                _biped?.TriggerKick(true);
                _pendingHitTimer = 0.19f;
            }
            else
            {
                bool rightHand = punchStyle == 1;
                _biped?.TriggerPunch(rightHand, punchStyle);
                _pendingHitTimer = punchStyle == 2 ? 0.16f : 0.13f;
            }

            _hasPendingHit = true;
            _pendingHitHeavy = isHeavy;
            _pendingHitKick = isKick;

            if (_audioSource != null && _whooshClip != null)
            {
                _audioSource.pitch = isKick ? Random.Range(0.76f, 0.88f) : Random.Range(0.95f, 1.15f);
                _audioSource.PlayOneShot(_whooshClip, isHeavy ? 0.60f : 0.45f);
            }

            _comboStep = (_comboStep + 1) % 3;
            _flurryRemaining--;
            _attackCooldownTimer = _flurryRemaining > 0
                ? comboStepDelay
                : Random.Range(flurryCooldownMin, flurryCooldownMax);
        }

        private void ResolvePendingMeleeHit()
        {
            if (!IsPlayerValidMeleeTarget(out Vector3 toPlayerFlat, out float flatDist))
            {
                return;
            }

            float reach = attackRange + (_pendingHitKick ? 0.70f : 0.45f);
            if (flatDist > reach)
            {
                return;
            }

            Vector3 hitDir = flatDist > 0.001f ? (toPlayerFlat / flatDist) : transform.forward;
            if (Vector3.Dot(transform.forward, hitDir) < 0.35f)
            {
                return;
            }

            // Apply knockback, flinch, hit sound, and crisp screen disruption pulse
            float kb = _pendingHitHeavy ? heavyKnockback : lightKnockback;
            if (_pendingHitKick) kb *= 1.18f;
            float up = _pendingHitHeavy ? 1.8f : 0.65f;

            _playerMotor?.AddExternalImpulse(hitDir * kb + Vector3.up * up);
            _playerBiped?.TriggerHitFlinch(hitDir, _pendingHitHeavy ? 1.3f : 0.9f);
            GameEvents.RaiseGlitchBurstRequested(_pendingHitHeavy ? 0.45f : 0.24f, _pendingHitHeavy ? 0.22f : 0.12f);

            if (_audioSource != null && _impactClip != null)
            {
                _audioSource.pitch = _pendingHitHeavy ? Random.Range(0.74f, 0.88f) : Random.Range(0.94f, 1.12f);
                _audioSource.PlayOneShot(_impactClip, _pendingHitHeavy ? 0.92f : 0.74f);
            }
        }

        private bool IsPlayerValidMeleeTarget(out Vector3 toPlayerFlat, out float flatDist)
        {
            toPlayerFlat = Vector3.zero;
            flatDist = float.MaxValue;
            if (_player == null) return false;
            if (_playerVehicle != null && _playerVehicle.IsInVehicle) return false;
            if (_playerFlight != null && _playerFlight.State == FlightState.Flying) return false;
            if (_playerRagdoll != null && _playerRagdoll.IsRagdolled) return false;

            Vector3 delta = _player.position - transform.position;
            if (Mathf.Abs(delta.y) > maxVerticalDiff) return false;

            delta.y = 0f;
            flatDist = delta.magnitude;
            toPlayerFlat = delta;
            return true;
        }

        private void CachePlayer()
        {
            GameObject p = GameObject.FindGameObjectWithTag("Player");
            if (p == null) return;
            _player = p.transform;
            _playerMotor = p.GetComponent<PlayerMotor>();
            _playerBiped = p.GetComponent<MixamoBipedDriver>();
            _playerVehicle = p.GetComponent<VehicleInteraction>();
            _playerFlight = p.GetComponent<NeoFlightController>();
            _playerRagdoll = p.GetComponent<HumanoidRagdollController>();
        }

        public void Activate(Material agentBodyMat, Material agentVisorMat)
        {
            if (_ragdoll == null) _ragdoll = GetComponent<HumanoidRagdollController>();
            if (_biped == null) _biped = GetComponent<MixamoBipedDriver>();
            _isActive = true;
            _staggerTimer = 0f;
            _staggerHits = 0;
            _hasPendingHit = false;
            _attackCooldownTimer = 0.25f;
            _flurryRemaining = 0;
            _comboStep = 0;
            _npc.SetPossessed(true);
            _npc.ApplyAgentAppearance(agentBodyMat, agentVisorMat);
            if (_agent != null && _agent.isOnNavMesh)
            {
                _agent.updateRotation = true;
                _agent.speed = sprintSpeed;
                _agent.isStopped = false;
            }
        }

        public void Deactivate()
        {
            _isActive = false;
            _hasPendingHit = false;
            CancelHotfix();
            if (_agent != null && _agent.isOnNavMesh)
            {
                _agent.updateRotation = true;
            }
            _npc.SetPossessed(false);
        }

        public void ApplyStagger(Vector3 impulse, float duration)
        {
            if (!_isActive) return;

            _staggerTimer = Mathf.Max(_staggerTimer, duration);
            _staggerHits++;
            _hasPendingHit = false;
            _flurryRemaining = 0;
            CancelHotfix();

            if (_biped == null) _biped = GetComponent<MixamoBipedDriver>();
            _biped?.TriggerHitFlinch(impulse, 1.15f);

            if (_agent != null && _agent.isOnNavMesh)
            {
                Vector3 push = new Vector3(impulse.x, 0f, impulse.z).normalized * 1.4f;
                _agent.Move(push);
            }

            // After 3 stagger hits, kill this host shell permanently and transfer to another living NPC.
            if (_staggerHits >= 3)
            {
                _isActive = false;
                CancelHotfix();
                _npc.Kill(impulse.normalized * 8f + Vector3.up * 1.5f, transform.position + Vector3.up * 1.1f);
                AgentPossession.Instance?.HandleAgentDisrupted(this);
            }
        }

        private void StartHotfix(ExploitRecord target)
        {
            _activeHotfixTarget = target;
            _hotfixTimer = hotfixChannelDuration;
            _hasPendingHit = false;
            if (_agent != null) _agent.isStopped = true;
            if (_hotfixBeam != null) _hotfixBeam.enabled = true;
        }

        private void UpdateHotfixChannel(float dt)
        {
            if (_activeHotfixTarget == null || _activeHotfixTarget.IsReverted)
            {
                CancelHotfix();
                return;
            }

            Vector3 origin = transform.position + Vector3.up * 1.45f;
            Vector3 dest = _activeHotfixTarget.Target != null ? _activeHotfixTarget.Target.transform.position : _activeHotfixTarget.Position;

            if (_hotfixBeam != null)
            {
                _hotfixBeam.SetPosition(0, origin);
                _hotfixBeam.SetPosition(1, dest);
            }

            _hotfixTimer -= dt;
            if (_hotfixTimer <= 0f)
            {
                RuntimeExploitRegistry.Revert(_activeHotfixTarget);
                GameEvents.RaiseGlitchBurstRequested(0.35f, 0.15f);
                CancelHotfix();
                _hotfixCooldownTimer = hotfixCooldown;
            }
        }

        private void CancelHotfix()
        {
            _activeHotfixTarget = null;
            if (_hotfixBeam != null) _hotfixBeam.enabled = false;
        }

        private void SetupHotfixBeam()
        {
            GameObject beamObj = new GameObject("HotfixBeam");
            beamObj.transform.SetParent(transform, false);
            _hotfixBeam = beamObj.AddComponent<LineRenderer>();

            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            Material mat = new Material(shader);
            mat.color = new Color(1f, 0.165f, 0.235f, 1f); // #FF2A3C

            _hotfixBeam.material = mat;
            _hotfixBeam.positionCount = 2;
            _hotfixBeam.useWorldSpace = true;
            _hotfixBeam.startWidth = 0.09f;
            _hotfixBeam.endWidth = 0.04f;
            _hotfixBeam.startColor = new Color(1f, 0.165f, 0.235f, 1f);
            _hotfixBeam.endColor = new Color(1f, 0.165f, 0.235f, 0.35f);
            _hotfixBeam.enabled = false;
        }

        private static void EnsureCombatAudio()
        {
            const int sr = 22050;
            if (_whooshClip == null)
            {
                int len = (int)(sr * 0.16f);
                float[] data = new float[len];
                uint seed = 0x51A7F3u;
                float lp = 0f;
                for (int i = 0; i < len; i++)
                {
                    float t = i / (float)len;
                    seed = seed * 1664525u + 1013904223u;
                    float noise = ((seed >> 9) / 4194304f) - 1f;
                    float cutoff = Mathf.Lerp(0.06f, 0.32f, Mathf.Sin(t * Mathf.PI));
                    lp += (noise - lp) * cutoff;
                    float env = Mathf.Sin(t * Mathf.PI);
                    data[i] = lp * env * 0.65f;
                }
                _whooshClip = AudioClip.Create("Agent_Whoosh", len, 1, sr, false);
                _whooshClip.SetData(data, 0);
            }

            if (_impactClip == null)
            {
                int len = (int)(sr * 0.18f);
                float[] data = new float[len];
                uint seed = 0x9E3779B9u;
                float phase = 0f;
                for (int i = 0; i < len; i++)
                {
                    float t = i / (float)sr;
                    float freq = Mathf.Lerp(155f, 44f, Mathf.Clamp01(t * 14f));
                    phase += 2f * Mathf.PI * freq / sr;
                    float thud = Mathf.Sin(phase) * Mathf.Exp(-t * 22f);

                    seed = seed * 1664525u + 1013904223u;
                    float noise = ((seed >> 9) / 4194304f) - 1f;
                    float slap = noise * Mathf.Exp(-t * 58f) * 0.45f;

                    data[i] = Mathf.Clamp(thud * 0.85f + slap, -1f, 1f);
                }
                _impactClip = AudioClip.Create("Agent_PunchImpact", len, 1, sr, false);
                _impactClip.SetData(data, 0);
            }
        }
    }
}
