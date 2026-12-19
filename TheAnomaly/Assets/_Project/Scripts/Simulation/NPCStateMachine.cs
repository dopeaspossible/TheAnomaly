using System.Collections;
using TheAnomaly.Core;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace TheAnomaly.Simulation
{
    public interface IStaggerable
    {
        void ApplyStagger(Vector3 impulse, float duration);
    }

    /// <summary>
    /// Lightweight stiff PS2-era pedestrian walking rigid NavMesh waypoint loops
    /// and repeating 3 flat background barks. Can be hijacked in place by AgentPossession.
    /// </summary>
    [NoAutoStaticsCleanup]
    [RequireComponent(typeof(NavMeshAgent))]
    public class NPCStateMachine : MonoBehaviour
    {
        private static readonly string[] Barks =
        {
            "\"Another gray Tuesday in Sector 04.\"",
            "\"Traffic lights always catch me at the corner.\"",
            "\"Did the skyline flicker just now?\""
        };
        private static Texture2D _morphShardTex;
        private static Material _morphShardMat;

        [Header("Patrol")]
        [SerializeField] private Vector3[] waypoints;
        [SerializeField] private float walkSpeed = 2.1f;
        [SerializeField] private float waitAtWaypoint = 1.4f;

        [Header("Visuals")]
        [SerializeField] private Renderer bodyRenderer;
        [SerializeField] private Renderer[] coatRenderers;
        [SerializeField] private Renderer visorRenderer;
        [SerializeField] private Material pedestrianBodyMat;
        [SerializeField] private Material pedestrianVisorMat;
        [SerializeField] private GameObject agentAccessoriesRoot;
        [SerializeField] private bool alwaysAgent;
        [SerializeField] private GameObject pedestrianVisualRoot;
        [SerializeField] private GameObject agentVisualRoot;

        private NavMeshAgent _agent;
        private HumanoidRagdollController _ragdoll;
        private MixamoBipedDriver _bipedDriver;
        private Animator _pedAnimator;
        private Animator _agentAnimator;
        private int _waypointIndex;
        private float _waitTimer;
        private bool _isPossessed;
        private bool _isDead;
        private int _barkIndex;
        private Vector3 _knockbackVel;
        private float _knockbackTimer;
        private Quaternion _preKnockbackRot;
        private Coroutine _demorphRoutine;
        private Material _fallbackMatrixFlashMat;

        public bool IsPossessed => _isPossessed;
        public bool IsDead => _isDead;
        public bool IsKnockedBack => _knockbackTimer > 0f;
        public string CurrentBark { get; private set; } = string.Empty;

        private void Awake()
        {
            _agent = GetComponent<NavMeshAgent>();
            _ragdoll = GetComponent<HumanoidRagdollController>();
            if (_ragdoll == null) _ragdoll = gameObject.AddComponent<HumanoidRagdollController>();
            _bipedDriver = GetComponent<MixamoBipedDriver>();
            if (pedestrianVisualRoot != null) _pedAnimator = pedestrianVisualRoot.GetComponentInChildren<Animator>(true);
            if (agentVisualRoot != null)
            {
                _agentAnimator = agentVisualRoot.GetComponentInChildren<Animator>(true);
                agentVisualRoot.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                agentVisualRoot.SetActive(false);
            }
            _barkIndex = Mathf.Abs(name.GetHashCode()) % Barks.Length;
            Transform leftoverVisor = transform.Find("Visor");
            if (leftoverVisor != null) Destroy(leftoverVisor.gameObject);
        }

        private void Start()
        {
            ApplyPedestrianAppearance();
            if (!_isPossessed)
            {
                MoveToNextWaypoint();
            }
        }

        private void Update()
        {
            if (_isDead || (_ragdoll != null && _ragdoll.IsRagdolled))
            {
                return;
            }

            if (_knockbackTimer > 0f)
            {
                UpdateKnockback(Time.deltaTime);
                return;
            }

            if (_isPossessed || _agent == null || !_agent.isOnNavMesh || waypoints == null || waypoints.Length == 0)
            {
                return;
            }

            if (!_agent.pathPending && _agent.remainingDistance <= 0.65f)
            {
                _waitTimer -= Time.deltaTime;
                if (_waitTimer <= 0f)
                {
                    _barkIndex = (_barkIndex + 1) % Barks.Length;
                    CurrentBark = Barks[_barkIndex];
                    MoveToNextWaypoint();
                }
            }
        }

        public void Kill(Vector3 impulseVelocity, Vector3 hitPoint)
        {
            if (_isDead) return;
            bool wasAgent = _isPossessed;
            _isDead = true;
            _isPossessed = false;
            CurrentBark = string.Empty;

            AgentDaemonAI agentAi = GetComponent<AgentDaemonAI>();
            if (agentAi != null && agentAi.IsActive)
            {
                AgentPossession.Instance?.HandleAgentDisrupted(agentAi);
            }

            // If this was an active Agent, let Agent Smith fall to the ground FIRST, then morph back into the pedestrian!
            if (wasAgent)
            {
                if (_ragdoll != null && _ragdoll.ActivateRagdoll(impulseVelocity, hitPoint, 999f, permanent: true))
                {
                    StartCoroutine(DelayedDeathDemorphRoutine());
                    return;
                }

                // Fallback if no ragdoll
                if (_agent != null && _agent.enabled) _agent.enabled = false;
                transform.rotation = Quaternion.Euler(90f, transform.eulerAngles.y, 0f);
                transform.position = new Vector3(transform.position.x, 0.2f, transform.position.z);
                StartCoroutine(DelayedDeathDemorphRoutine());
                return;
            }

            SetAgentModelActive(false);
            ApplyCoatMaterial(pedestrianBodyMat);

            if (_ragdoll != null && _ragdoll.ActivateRagdoll(impulseVelocity, hitPoint, 999f, permanent: true))
            {
                return;
            }

            // Fallback if no Humanoid Animator is attached
            if (_agent != null && _agent.enabled) _agent.enabled = false;
            transform.rotation = Quaternion.Euler(90f, transform.eulerAngles.y, 0f);
            transform.position = new Vector3(transform.position.x, 0.2f, transform.position.z);
        }

        private IEnumerator DelayedDeathDemorphRoutine()
        {
            // 1. Wait for Agent Smith himself to tumble and hit the asphalt before demorphing
            float elapsed = 0f;
            while (elapsed < 0.90f)
            {
                elapsed += Time.deltaTime;
                if (elapsed >= 0.55f && _ragdoll != null && _ragdoll.HipsWorldPosition.y < 0.45f)
                {
                    break;
                }
                yield return null;
            }

            // 2. Erupt swirling Matrix green & white-hot digital shards right off the fallen body
            SpawnMatrixMorphShards(isFallen: true);
            if (AgentPossession.Instance != null)
            {
                AgentPossession.Instance.PlayMorphStaticBurst(0.42f);
            }
            else
            {
                GameEvents.RaiseGlitchBurstRequested(0.42f, 0.35f);
            }

            // Brief delay so the digital shard cloud envelops Agent Smith right before swapping meshes
            yield return new WaitForSeconds(0.20f);

            // 3. Swap Agent Smith -> regular pedestrian host ragdoll in place (no solid-green body paint)
            if (agentVisualRoot != null && pedestrianVisualRoot != null)
            {
                agentVisualRoot.SetActive(false);
                pedestrianVisualRoot.SetActive(true);
                if (_pedAnimator != null && _ragdoll != null)
                {
                    _ragdoll.SwapDeadRagdollInPlace(_pedAnimator);
                }
            }

            ApplyCoatMaterial(pedestrianBodyMat);
            if (visorRenderer != null && pedestrianVisorMat != null)
                visorRenderer.sharedMaterial = pedestrianVisorMat;
            if (agentAccessoriesRoot != null)
                agentAccessoriesRoot.SetActive(false);
        }

        public void ApplyForceKnockback(Vector3 impulseVelocity, float duration = 2.4f, Vector3? impactPoint = null)
        {
            Vector3 hitPt = impactPoint ?? (transform.position + Vector3.up * 0.95f);
            if (_ragdoll != null && _ragdoll.ActivateRagdoll(impulseVelocity, hitPt, duration))
            {
                return;
            }

            if (_knockbackTimer <= 0f)
            {
                _preKnockbackRot = transform.rotation;
            }

            _knockbackVel = impulseVelocity;
            _knockbackTimer = Mathf.Max(_knockbackTimer, duration);

            if (_agent != null && _agent.enabled)
            {
                _agent.updatePosition = false;
                _agent.isStopped = true;
            }
        }

        private void UpdateKnockback(float dt)
        {
            _knockbackTimer -= dt;
            _knockbackVel.y += Physics.gravity.y * dt;

            Vector3 nextPos = transform.position + _knockbackVel * dt;
            if (nextPos.y <= 0f)
            {
                nextPos.y = 0f;
                _knockbackVel.y = 0f;
                // Ground friction slide
                _knockbackVel.x = Mathf.MoveTowards(_knockbackVel.x, 0f, 16f * dt);
                _knockbackVel.z = Mathf.MoveTowards(_knockbackVel.z, 0f, 16f * dt);
            }

            transform.position = nextPos;

            // Tilt backward while flying/sliding, then stand back up near recovery
            Vector3 horiz = new Vector3(_knockbackVel.x, 0f, _knockbackVel.z);
            if (_knockbackTimer > 0.45f && horiz.sqrMagnitude > 0.5f)
            {
                Vector3 tiltAxis = Vector3.Cross(Vector3.up, horiz.normalized);
                Quaternion fallen = Quaternion.AngleAxis(68f, tiltAxis) * _preKnockbackRot;
                transform.rotation = Quaternion.Slerp(transform.rotation, fallen, dt * 10f);
            }
            else
            {
                Quaternion upright = Quaternion.Euler(0f, _preKnockbackRot.eulerAngles.y, 0f);
                transform.rotation = Quaternion.Slerp(transform.rotation, upright, dt * 8f);
            }

            if (_knockbackTimer <= 0f)
            {
                _knockbackVel = Vector3.zero;
                transform.rotation = Quaternion.Euler(0f, _preKnockbackRot.eulerAngles.y, 0f);
                if (_agent != null && _agent.enabled)
                {
                    _agent.nextPosition = transform.position;
                    _agent.Warp(transform.position);
                    _agent.updatePosition = true;
                    _agent.isStopped = false;
                    if (!_isPossessed) MoveToNextWaypoint();
                }
            }
        }

        public void SetWaypoints(Vector3[] loop)
        {
            waypoints = loop;
            _waypointIndex = 0;
        }

        public void SetPossessed(bool possessed)
        {
            if (_isDead) return;
            bool wasAgent = _isPossessed;
            _isPossessed = possessed;
            SetAgentModelActive(possessed);
            if (!possessed && !_isDead)
            {
                if (wasAgent)
                {
                    StartMatrixDemorphFlash(0.36f);
                }
                else
                {
                    ApplyPedestrianAppearance();
                }
                if (_agent != null && _agent.isOnNavMesh)
                {
                    _agent.speed = walkSpeed;
                    _agent.isStopped = false;
                    MoveToNextWaypoint();
                }
            }
            else if (possessed)
            {
                if (_demorphRoutine != null)
                {
                    StopCoroutine(_demorphRoutine);
                    _demorphRoutine = null;
                }
                CurrentBark = string.Empty;
            }
        }

        private void StartMatrixDemorphFlash(float glitchIntensity)
        {
            if (_demorphRoutine != null)
            {
                StopCoroutine(_demorphRoutine);
            }
            _demorphRoutine = StartCoroutine(MatrixDemorphFlashRoutine(glitchIntensity));
        }

        private Material GetMatrixFlashMaterial()
        {
            Material flashMat = AgentPossession.Instance != null ? AgentPossession.Instance.GlitchFlashMaterial : null;
            if (flashMat == null)
            {
                if (_fallbackMatrixFlashMat == null)
                {
                    Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
                    if (sh == null) sh = Shader.Find("Sprites/Default");
                    _fallbackMatrixFlashMat = new Material(sh);
                    _fallbackMatrixFlashMat.color = new Color(0.10f, 1.0f, 0.45f, 1f);
                }
                flashMat = _fallbackMatrixFlashMat;
            }
            return flashMat;
        }

        private IEnumerator MatrixDemorphFlashRoutine(float glitchIntensity)
        {
            float duration = AgentPossession.Instance != null ? AgentPossession.Instance.MorphFlashDuration : 0.35f;

            SpawnMatrixMorphShards(isFallen: false);
            if (AgentPossession.Instance != null)
            {
                AgentPossession.Instance.PlayMorphStaticBurst(glitchIntensity);
            }
            else
            {
                GameEvents.RaiseGlitchBurstRequested(glitchIntensity, duration);
            }

            ApplyCoatMaterial(pedestrianBodyMat);
            if (visorRenderer != null && pedestrianVisorMat != null)
                visorRenderer.sharedMaterial = pedestrianVisorMat;
            if (agentAccessoriesRoot != null)
                agentAccessoriesRoot.SetActive(alwaysAgent);

            yield return new WaitForSeconds(duration);
            _demorphRoutine = null;
        }

        /// <summary>
        /// Spawns the iconic Matrix digital-shard morph burst (swirling emerald-green, white-hot,
        /// and dark suit-fragment code pixels erupting off the body).
        /// </summary>
        public void SpawnMatrixMorphShards(bool isFallen)
        {
            EnsureMorphShardMaterial();
            Vector3 center = (isFallen && _ragdoll != null)
                ? (_ragdoll.HipsWorldPosition + Vector3.up * 0.12f)
                : (transform.position + Vector3.up * 0.95f);

            // 1. Primary swirling emerald-green & white-hot digital pixel shards
            GameObject go = new GameObject("MatrixMorph_DigitalShards");
            go.transform.position = center;

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.duration = 0.45f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.95f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 3.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.055f, 0.16f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.88f, 1.0f, 0.93f, 0.96f),  // white-hot digital core
                new Color(0.04f, 0.92f, 0.36f, 0.95f)); // electric Matrix emerald
            main.gravityModifier = -0.06f;
            main.maxParticles = 140;
            main.stopAction = ParticleSystemStopAction.Destroy;

            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[]
            {
                new ParticleSystem.Burst(0.0f, 75),
                new ParticleSystem.Burst(0.14f, 50)
            });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = isFallen ? new Vector3(1.35f, 0.35f, 1.35f) : new Vector3(0.55f, 1.55f, 0.45f);

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 1.65f;
            noise.frequency = 2.6f;
            noise.scrollSpeed = 1.8f;
            noise.damping = true;

            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-5.5f, 5.5f);

            var sizeLife = ps.sizeOverLifetime;
            sizeLife.enabled = true;
            AnimationCurve sc = new AnimationCurve(
                new Keyframe(0f, 0.4f),
                new Keyframe(0.18f, 1.15f),
                new Keyframe(0.75f, 0.85f),
                new Keyframe(1f, 0f));
            sizeLife.size = new ParticleSystem.MinMaxCurve(1f, sc);

            var colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.92f, 1f, 0.95f), 0f),
                    new GradientColorKey(new Color(0.05f, 0.88f, 0.35f), 0.45f),
                    new GradientColorKey(new Color(0.01f, 0.25f, 0.10f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0.95f, 0f),
                    new GradientAlphaKey(0.90f, 0.65f),
                    new GradientAlphaKey(0f, 1f)
                });
            colLife.color = g;

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = _morphShardMat;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;

            // 2. Outer dark suit/debris digital fragments tumbling outward
            GameObject darkGo = new GameObject("MatrixMorph_DarkShards");
            darkGo.transform.position = center;

            ParticleSystem dps = darkGo.AddComponent<ParticleSystem>();
            var dMain = dps.main;
            dMain.duration = 0.35f;
            dMain.loop = false;
            dMain.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
            dMain.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 4.2f);
            dMain.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.14f);
            dMain.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            dMain.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.04f, 0.14f, 0.08f, 0.92f),
                new Color(0.12f, 0.32f, 0.18f, 0.88f));
            dMain.gravityModifier = 0.22f;
            dMain.maxParticles = 45;
            dMain.stopAction = ParticleSystemStopAction.Destroy;

            var dEm = dps.emission;
            dEm.rateOverTime = 0f;
            dEm.SetBursts(new[] { new ParticleSystem.Burst(0.02f, 36) });

            var dShape = dps.shape;
            dShape.shapeType = ParticleSystemShapeType.Box;
            dShape.scale = isFallen ? new Vector3(1.25f, 0.35f, 1.25f) : new Vector3(0.50f, 1.45f, 0.40f);

            var dNoise = dps.noise;
            dNoise.enabled = true;
            dNoise.strength = 1.2f;
            dNoise.frequency = 2.2f;

            var dRot = dps.rotationOverLifetime;
            dRot.enabled = true;
            dRot.z = new ParticleSystem.MinMaxCurve(-8f, 8f);

            var dPsr = darkGo.GetComponent<ParticleSystemRenderer>();
            dPsr.sharedMaterial = _morphShardMat;
            dPsr.shadowCastingMode = ShadowCastingMode.Off;
            dPsr.receiveShadows = false;
        }

        private static void EnsureMorphShardMaterial()
        {
            if (_morphShardMat != null && _morphShardTex != null) return;

            const int s = 64;
            _morphShardTex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            _morphShardTex.wrapMode = TextureWrapMode.Clamp;
            _morphShardTex.filterMode = FilterMode.Point; // crisp digital pixel-shard edges!
            Color[] pix = new Color[s * s];
            for (int i = 0; i < pix.Length; i++) pix[i] = new Color(1f, 1f, 1f, 0f);

            // Clustered jagged digital glitch tile (mimics fractured Matrix pixel-leaves in the movie)
            void FillRect(int x0, int y0, int w, int h, float a)
            {
                for (int y = y0; y < y0 + h && y < s; y++)
                    for (int x = x0; x < x0 + w && x < s; x++)
                        if (x >= 0 && y >= 0) pix[y * s + x] = new Color(1f, 1f, 1f, a);
            }

            FillRect(14, 18, 34, 24, 0.96f);
            FillRect(22, 10, 22, 42, 0.92f);
            FillRect(8, 26, 12, 14, 0.78f);
            FillRect(44, 22, 12, 16, 0.75f);
            FillRect(18, 48, 10, 8, 0.65f);
            FillRect(36, 6, 10, 8, 0.65f);
            // Cut tiny inner digital notches for fractured code look
            FillRect(20, 24, 6, 6, 0f);
            FillRect(36, 32, 6, 6, 0f);

            _morphShardTex.SetPixels(pix);
            _morphShardTex.Apply();

            Shader sh = Shader.Find("Sprites/Default");
            _morphShardMat = new Material(sh);
            _morphShardMat.mainTexture = _morphShardTex;
        }

        private void SetAgentModelActive(bool active)
        {
            if (agentVisualRoot == null || pedestrianVisualRoot == null) return;
            agentVisualRoot.SetActive(active);
            pedestrianVisualRoot.SetActive(!active);

            if (_bipedDriver != null || _ragdoll != null)
            {
                Animator targetAnim = active ? _agentAnimator : _pedAnimator;
                if (targetAnim != null)
                {
                    if (_bipedDriver != null) _bipedDriver.SetAnimator(targetAnim);
                    if (_ragdoll != null) _ragdoll.SetAnimator(targetAnim);
                }
            }
        }

        public void ApplyPedestrianAppearance()
        {
            SetAgentModelActive(alwaysAgent);
            ApplyCoatMaterial(pedestrianBodyMat);
            if (visorRenderer != null && pedestrianVisorMat != null)
                visorRenderer.sharedMaterial = pedestrianVisorMat;
            if (agentAccessoriesRoot != null)
                agentAccessoriesRoot.SetActive(alwaysAgent);
        }

        public void ApplyAgentAppearance(Material agentBodyMat, Material agentVisorMat)
        {
            // During the pre-activation glitch flash (_isPossessed == false), flash the pedestrian mesh.
            // Once fully possessed (_isPossessed == true), keep the multi-material CC4 Agent Smith intact!
            if (_isPossessed && agentVisualRoot != null)
            {
                SetAgentModelActive(true);
                return;
            }

            ApplyCoatMaterial(agentBodyMat);
            if (visorRenderer != null && agentVisorMat != null)
                visorRenderer.sharedMaterial = agentVisorMat;
            if (agentAccessoriesRoot != null)
                agentAccessoriesRoot.SetActive(true);
        }

        private void ApplyCoatMaterial(Material mat)
        {
            if (mat == null) return;
            if (bodyRenderer != null) bodyRenderer.sharedMaterial = mat;
            if (coatRenderers != null)
            {
                for (int i = 0; i < coatRenderers.Length; i++)
                {
                    if (coatRenderers[i] != null) coatRenderers[i].sharedMaterial = mat;
                }
            }
        }

        private void MoveToNextWaypoint()
        {
            if (waypoints == null || waypoints.Length == 0 || _agent == null || !_agent.isOnNavMesh) return;
            _agent.speed = walkSpeed;
            _agent.SetDestination(waypoints[_waypointIndex]);
            _waypointIndex = (_waypointIndex + 1) % waypoints.Length;
            _waitTimer = waitAtWaypoint;
        }
    }
}
