using System;
using System.Collections.Generic;
using TheAnomaly.Core;
using TheAnomaly.Simulation;
using TheAnomaly.Vehicles;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TheAnomaly.Player
{
    /// <summary>
    /// 1999 Neo-Noir sidearm / disruptor pistol with toggleable draw/holster ([G]),
    /// 3D pistol prop attached to the character's right hand bone, muzzle flash,
    /// fast-moving visible bullet projectiles, and lingering slow-mo #39FF7A bullet trails.
    /// </summary>
    public class DisruptorWeapon : MonoBehaviour
    {
        [Header("Firing")]
        [SerializeField] private bool startDrawn = false;
        [SerializeField] private float fireCooldown = 0.20f;
        [SerializeField] private float range = 115f;
        [SerializeField] private float bulletSpeed = 85f;
        [SerializeField] private float knockbackImpulse = 10.5f;
        [SerializeField] private Vector3 fallbackMuzzleOffset = new Vector3(0.32f, 1.42f, 0.55f);
        [SerializeField] private LayerMask hitMask = ~0;

        [Header("Visuals & Pool (Zero-GC WebGL)")]
        [SerializeField] private int trailPoolSize = 14;
        [SerializeField] private float trailLifetime = 0.30f;
        [SerializeField] private float trailWidth = 0.042f;
        [SerializeField] private Color trailColor = new Color(0.224f, 1f, 0.478f, 1f); // #39FF7A
        [SerializeField] private Color bulletColor = new Color(0.85f, 1f, 0.90f, 1f);
        [SerializeField] private GameObject pistolModelRoot;
        [SerializeField] private Transform muzzleTransform;

        [Header("Telekinetic Force Push ([H])")]
        [SerializeField] private float forcePushRange = 24f;
        [SerializeField] private float forcePushRadius = 5.5f;
        [SerializeField] private float forcePushImpulse = 16500f;
        [SerializeField] private float forcePushUpwardLift = 0.28f;
        [SerializeField] private float forcePushCooldown = 0.65f;

        [Header("References")]
        [SerializeField] private VehicleInteraction vehicleInteraction;
        [SerializeField] private MixamoBipedDriver bipedDriver;

        public event Action OnFired;
        public event Action<bool> OnDrawnChanged;

        public bool IsDrawn => _isDrawn;
        public bool IsForcePalmActive => _isForcePalmActive;

        private sealed class ActiveTrail
        {
            public LineRenderer Line;
            public float Age;
            public bool InUse;
        }

        private sealed class ActiveBullet
        {
            public Transform MeshTransform;
            public Renderer Renderer;
            public Vector3 Start;
            public Vector3 End;
            public float Distance;
            public float Traveled;
            public bool InUse;
        }

        private readonly List<ActiveTrail> _trailPool = new List<ActiveTrail>();
        private readonly List<ActiveBullet> _bulletPool = new List<ActiveBullet>();
        private Material _trailMaterial;
        private Material _bulletMaterial;
        private GameObject _muzzleFlashObj;
        private float _muzzleFlashTimer;
        private AudioSource _audioSource;
        private AudioClip _shotClip;
        private AudioClip _drawClip;
        private AudioClip _forceWhooshClip;
        private AudioClip _punchWhooshClip;
        private AudioClip _punchHitClip;
        private float _cooldownTimer;
        private float _forceCooldownTimer;
        private float _punchCooldownTimer;
        private bool _nextPunchRight;
        private bool _nextKickRight = true;
        private int _meleeComboStep;
        private float _meleeComboResetTimer;
        private float _rmbHoldTimer;
        private bool _rmbWasDown;
        private CharacterController _charController;
        private NeoFlightController _flightController;
        private bool _isDrawn;
        private bool _isForcePalmActive;
        private LineRenderer _shockwaveRing;
        private float _shockwaveAge = 99f;
        private Vector3 _shockwaveOrigin;
        private Vector3 _shockwaveDir;
        private readonly Collider[] _forceHits = new Collider[48];

        private void Awake()
        {
            if (vehicleInteraction == null) vehicleInteraction = GetComponent<VehicleInteraction>();
            if (bipedDriver == null) bipedDriver = GetComponent<MixamoBipedDriver>();
            SetupAudio();
            BuildPools();
            SetDrawn(startDrawn, silent: true);
        }

        private void Update()
        {
            UpdateActiveTrails(Time.deltaTime);
            UpdateActiveBullets(Time.deltaTime);
            UpdateShockwaveRing(Time.deltaTime);

            if (_muzzleFlashTimer > 0f)
            {
                _muzzleFlashTimer -= Time.unscaledDeltaTime;
                if (_muzzleFlashTimer <= 0f && _muzzleFlashObj != null)
                {
                    _muzzleFlashObj.SetActive(false);
                }
            }

            if (_cooldownTimer > 0f)
            {
                _cooldownTimer -= Time.unscaledDeltaTime;
            }
            if (_forceCooldownTimer > 0f)
            {
                _forceCooldownTimer -= Time.unscaledDeltaTime;
            }
            if (_punchCooldownTimer > 0f)
            {
                _punchCooldownTimer -= Time.unscaledDeltaTime;
            }
            if (_meleeComboResetTimer > 0f)
            {
                _meleeComboResetTimer -= Time.unscaledDeltaTime;
                if (_meleeComboResetTimer <= 0f) _meleeComboStep = 0;
            }

            if (WebGLPointerLock.Instance != null && (WebGLPointerLock.Instance.IsPaused || !WebGLPointerLock.Instance.IsGameplayActive))
            {
                return;
            }

            if (vehicleInteraction != null && vehicleInteraction.IsInVehicle)
            {
                return;
            }

            if (_flightController == null) _flightController = GetComponent<NeoFlightController>();
            if (_flightController != null && _flightController.IsFlightActive)
            {
                // Holding LMB while flying boosts flight speed instead of punching/shooting
                _rmbWasDown = false;
                return;
            }

            // [G] toggles draw / holster pistol; [H] toggles open-palm telekinetic Force Push
            bool inInspector = GameState.Instance != null && GameState.Instance.IsInspectorActive;
            if (!inInspector && Keyboard.current != null)
            {
                if (Keyboard.current.gKey.wasPressedThisFrame)
                {
                    SetDrawn(!_isDrawn, silent: false);
                }
                else if (Keyboard.current.hKey.wasPressedThisFrame)
                {
                    SetForcePalmActive(!_isForcePalmActive, silent: false);
                }
            }

            if (inInspector)
            {
                return;
            }

            // Rotate player smoothly toward camera aim while weapon or Force palm is active
            if ((_isDrawn || _isForcePalmActive) && Camera.main != null)
            {
                Vector3 fwd = Camera.main.transform.forward;
                fwd.y = 0f;
                if (fwd.sqrMagnitude > 0.01f)
                {
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(fwd.normalized), Time.unscaledDeltaTime * 16f);
                }
            }

            Mouse mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame)
            {
                if (_isForcePalmActive && _forceCooldownTimer <= 0f)
                {
                    CastForcePush();
                }
                else if (_isDrawn && _cooldownTimer <= 0f)
                {
                    Fire();
                }
                else if (!_isDrawn && !_isForcePalmActive && _punchCooldownTimer <= 0f)
                {
                    // LMB combo: Left Jab -> Right Cross -> Left Hook
                    ThrowPunch();
                }
            }

            // Unarmed Kick: Middle Mouse Click OR quick Right-Click tap (< 0.22s; holding RMB still activates Bullet Time!)
            if (mouse != null && !_isDrawn && !_isForcePalmActive)
            {
                if (mouse.middleButton.wasPressedThisFrame && _punchCooldownTimer <= 0f)
                {
                    ThrowKick();
                }

                if (mouse.rightButton.wasPressedThisFrame)
                {
                    _rmbWasDown = true;
                    _rmbHoldTimer = 0f;
                }
                else if (mouse.rightButton.isPressed && _rmbWasDown)
                {
                    _rmbHoldTimer += Time.unscaledDeltaTime;
                }
                else if (mouse.rightButton.wasReleasedThisFrame && _rmbWasDown)
                {
                    _rmbWasDown = false;
                    if (_rmbHoldTimer < 0.22f && _punchCooldownTimer <= 0f)
                    {
                        ThrowKick();
                    }
                }
            }
            else
            {
                _rmbWasDown = false;
            }
        }

        public void SetDrawn(bool drawn, bool silent = false)
        {
            _isDrawn = drawn;
            if (_isDrawn) _isForcePalmActive = false;
            if (pistolModelRoot != null)
            {
                pistolModelRoot.SetActive(_isDrawn);
            }

            if (bipedDriver == null) bipedDriver = GetComponent<MixamoBipedDriver>();
            if (bipedDriver != null)
            {
                bipedDriver.SetWeaponDrawn(_isDrawn);
            }

            if (!silent && _audioSource != null && _drawClip != null)
            {
                _audioSource.pitch = _isDrawn ? 1.05f : 0.82f;
                _audioSource.PlayOneShot(_drawClip);
            }

            OnDrawnChanged?.Invoke(_isDrawn);
        }

        public void SetForcePalmActive(bool active, bool silent = false)
        {
            _isForcePalmActive = active;
            if (_isForcePalmActive)
            {
                _isDrawn = false;
                if (pistolModelRoot != null) pistolModelRoot.SetActive(false);
            }

            if (bipedDriver == null) bipedDriver = GetComponent<MixamoBipedDriver>();
            if (bipedDriver != null)
            {
                bipedDriver.SetForcePalmActive(_isForcePalmActive);
            }

            if (!silent && _audioSource != null && _drawClip != null)
            {
                _audioSource.pitch = _isForcePalmActive ? 0.62f : 0.48f;
                _audioSource.PlayOneShot(_drawClip);
            }
        }

        public void AssignPistolRig(GameObject pistolRoot, Transform muzzle)
        {
            pistolModelRoot = pistolRoot;
            muzzleTransform = muzzle;
            if (pistolModelRoot != null) pistolModelRoot.SetActive(_isDrawn);
        }

        private void ThrowPunch()
        {
            int style = _meleeComboStep; // 0 = Jab (left), 1 = Cross (right), 2 = Hook (left)
            bool rightHand = style == 1;
            _nextPunchRight = !rightHand;
            _meleeComboStep = (_meleeComboStep + 1) % 3;
            _meleeComboResetTimer = 0.85f;
            _punchCooldownTimer = style == 2 ? 0.42f : 0.32f;

            Vector3 dir = Camera.main != null ? Camera.main.transform.forward : transform.forward;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.001f) dir = transform.forward;
            dir.Normalize();
            transform.rotation = Quaternion.LookRotation(dir);

            // Subtle forward fighter step into the punch
            if (_charController == null) _charController = GetComponent<CharacterController>();
            if (_charController != null && _charController.enabled)
            {
                _charController.Move(dir * (style == 2 ? 0.42f : 0.28f));
            }

            bipedDriver?.TriggerPunch(rightHand, style);
            ExecuteMeleeStrike(dir, range: 2.35f, radius: 0.68f, npcKnockback: style == 2 ? 12.0f : 9.2f, npcUp: 2.3f, carMult: 16f, isKick: false);
        }

        private void ThrowKick()
        {
            bool rightLeg = _nextKickRight;
            _nextKickRight = !_nextKickRight;
            _meleeComboStep = 0;
            _meleeComboResetTimer = 0f;
            _punchCooldownTimer = 0.46f;

            Vector3 dir = Camera.main != null ? Camera.main.transform.forward : transform.forward;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.001f) dir = transform.forward;
            dir.Normalize();
            transform.rotation = Quaternion.LookRotation(dir);

            // Driving Matrix lunge step into the snap kick
            if (_charController == null) _charController = GetComponent<CharacterController>();
            if (_charController != null && _charController.enabled)
            {
                _charController.Move(dir * 0.48f);
            }

            bipedDriver?.TriggerKick(rightLeg);
            ExecuteMeleeStrike(dir, range: 2.75f, radius: 0.78f, npcKnockback: 14.8f, npcUp: 3.4f, carMult: 24f, isKick: true);
        }

        private void ExecuteMeleeStrike(Vector3 dir, float range, float radius, float npcKnockback, float npcUp, float carMult, bool isKick)
        {
            Vector3 origin = transform.position + Vector3.up * (isKick ? 1.05f : 1.28f);
            bool hitSomething = false;
            RaycastHit[] hits = Physics.SphereCastAll(origin, radius, dir, range, hitMask, QueryTriggerInteraction.Collide);
            foreach (RaycastHit hit in hits)
            {
                if (hit.collider == null || hit.collider.transform.IsChildOf(transform) || hit.collider.CompareTag("Player")) continue;

                DestructibleStreetProp prop = hit.collider.GetComponentInParent<DestructibleStreetProp>();
                if (prop != null && !prop.IsSmashed)
                {
                    prop.Smash(dir * (isKick ? 13f : 8.5f) + Vector3.up * 2.5f, hit.point);
                    hitSomething = true;
                    break;
                }

                NPCStateMachine npc = hit.collider.GetComponentInParent<NPCStateMachine>();
                if (npc != null)
                {
                    Vector3 kb = dir * npcKnockback + Vector3.up * npcUp;
                    if (!npc.IsDead)
                    {
                        npc.ApplyForceKnockback(kb, isKick ? 2.6f : 2.1f, hit.point);
                        AnomalySystem.Instance?.AddTrace(isKick ? 6f : 5f, hit.point);
                    }
                    else if (hit.rigidbody != null)
                    {
                        hit.rigidbody.AddForceAtPosition(kb * 55f, hit.point, ForceMode.Impulse);
                    }
                    hitSomething = true;
                    break;
                }

                if (hit.rigidbody != null && !hit.rigidbody.isKinematic)
                {
                    float impulse = Mathf.Min(isKick ? 6200f : 4200f, hit.rigidbody.mass * carMult);
                    hit.rigidbody.AddForceAtPosition((dir + Vector3.up * 0.22f).normalized * impulse, hit.point, ForceMode.Impulse);
                    hitSomething = true;
                    break;
                }
            }

            if (_audioSource != null)
            {
                if (_punchWhooshClip != null)
                {
                    _audioSource.pitch = isKick ? UnityEngine.Random.Range(0.76f, 0.88f) : UnityEngine.Random.Range(0.95f, 1.15f);
                    _audioSource.PlayOneShot(_punchWhooshClip, isKick ? 0.68f : 0.52f);
                }

                if (hitSomething && _punchHitClip != null)
                {
                    _audioSource.pitch = isKick ? UnityEngine.Random.Range(0.74f, 0.88f) : UnityEngine.Random.Range(0.94f, 1.12f);
                    _audioSource.PlayOneShot(_punchHitClip, isKick ? 0.96f : 0.82f);
                }
            }
        }

        private void CastForcePush()
        {
            Camera cam = Camera.main;
            if (cam == null) return;

            _forceCooldownTimer = forcePushCooldown;

            Vector3 dir = cam.transform.forward.normalized;
            Vector3 palmOrigin = (bipedDriver != null && bipedDriver.RightHandBone != null)
                ? bipedDriver.RightHandBone.position
                : transform.position + Vector3.up * 1.4f + dir * 0.6f;

            // Invisible cone/capsule shockwave pushing all dynamic Rigidbodies & Agents forward
            Vector3 p0 = palmOrigin + dir * 1.0f;
            Vector3 p1 = palmOrigin + dir * forcePushRange;
            int hitCount = Physics.OverlapCapsuleNonAlloc(p0, p1, forcePushRadius, _forceHits, hitMask, QueryTriggerInteraction.Ignore);

            HashSet<Rigidbody> pushedBodies = new HashSet<Rigidbody>();
            HashSet<NPCStateMachine> pushedNpcs = new HashSet<NPCStateMachine>();
            HashSet<IStaggerable> pushedAgents = new HashSet<IStaggerable>();

            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _forceHits[i];
                if (col == null || col.CompareTag("Player")) continue;

                Vector3 toTarget = col.bounds.center - palmOrigin;
                float dist = toTarget.magnitude;
                if (dist > forcePushRange) continue;
                float falloff = 1f - Mathf.Clamp01(dist / forcePushRange) * 0.55f;
                Vector3 pushDir = (dir + Vector3.up * forcePushUpwardLift).normalized;

                NPCStateMachine npc = col.GetComponentInParent<NPCStateMachine>();
                if (npc != null && pushedNpcs.Add(npc))
                {
                    npc.ApplyForceKnockback(pushDir * (16f * falloff) + Vector3.up * (4.2f * falloff), 2.6f, col.bounds.center);
                    AnomalySystem.Instance?.AddTrace(8f, npc.transform.position);
                }

                IStaggerable stagger = col.GetComponentInParent<IStaggerable>();
                if (stagger != null && pushedAgents.Add(stagger))
                {
                    stagger.ApplyStagger(pushDir * 24f * falloff, 2.2f);
                }

                Rigidbody rb = col.attachedRigidbody;
                if (rb != null && !rb.isKinematic && pushedBodies.Add(rb))
                {
                    // Cap velocity change for ultra-light mass=0.01 hacked cars so they soar cleanly instead of NaN-ing
                    float impulse = Mathf.Min(forcePushImpulse * falloff, rb.mass * 28f);
                    rb.AddForce(pushDir * impulse, ForceMode.Impulse);
                    rb.AddTorque(Vector3.Cross(Vector3.up, dir) * (rb.mass * 2.2f * falloff), ForceMode.Impulse);
                }
            }

            // Trigger faint expanding invisible air-wave ring, palm thrust, glitch pulse & bass boom
            _shockwaveOrigin = palmOrigin + dir * 0.5f;
            _shockwaveDir = dir;
            _shockwaveAge = 0f;
            if (_shockwaveRing != null) _shockwaveRing.enabled = true;

            bipedDriver?.TriggerForceThrust();
            GameEvents.RaiseGlitchBurstRequested(0.32f, 0.16f);

            if (_audioSource != null && _forceWhooshClip != null)
            {
                _audioSource.pitch = Time.timeScale < 0.9f ? 0.65f : 1f;
                _audioSource.PlayOneShot(_forceWhooshClip, 0.95f);
            }

            OnFired?.Invoke();
        }

        private void UpdateShockwaveRing(float dt)
        {
            if (_shockwaveRing == null || !_shockwaveRing.enabled) return;
            const float duration = 0.28f;
            _shockwaveAge += dt;
            float t = Mathf.Clamp01(_shockwaveAge / duration);

            float radius = Mathf.Lerp(0.35f, 4.8f, t);
            Vector3 center = _shockwaveOrigin + _shockwaveDir * Mathf.Lerp(0f, 18f, t);
            Quaternion rot = Quaternion.LookRotation(_shockwaveDir, Vector3.up);

            int segs = _shockwaveRing.positionCount;
            for (int i = 0; i < segs; i++)
            {
                float angle = (float)i / (segs - 1) * Mathf.PI * 2f;
                Vector3 localPt = new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, 0f);
                _shockwaveRing.SetPosition(i, center + rot * localPt);
            }

            float alpha = (1f - t) * 0.45f;
            Color c = new Color(0.75f, 1f, 0.85f, alpha);
            _shockwaveRing.startColor = c;
            _shockwaveRing.endColor = c;
            _shockwaveRing.startWidth = 0.14f * (1f - t * 0.6f);
            _shockwaveRing.endWidth = _shockwaveRing.startWidth;

            if (t >= 1f)
            {
                _shockwaveRing.enabled = false;
            }
        }

        private void Fire()
        {
            Camera cam = Camera.main;
            if (cam == null) return;

            _cooldownTimer = fireCooldown;

            Vector3 muzzlePos = muzzleTransform != null ? muzzleTransform.position : transform.TransformPoint(fallbackMuzzleOffset);
            Ray aimRay = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            Vector3 endPoint = aimRay.origin + aimRay.direction * range;

            // Use RaycastAll + forgiving SphereCastAll fallback and skip ALL Player colliders
            // (so the 3rd-person camera ray never gets silently eaten by the Player's own capsule!)
            RaycastHit bestHit = default;
            bool foundHit = FindBestBulletHit(aimRay, out bestHit);

            if (foundHit)
            {
                endPoint = bestHit.point;
                DestructibleStreetProp prop = bestHit.collider.GetComponentInParent<DestructibleStreetProp>();
                if (prop != null && !prop.IsSmashed)
                {
                    prop.Smash(aimRay.direction * 11.5f + Vector3.up * 2.2f, bestHit.point);
                    AnomalySystem.Instance?.AddTrace(3f, bestHit.point);
                }
                else
                {
                    NPCStateMachine npc = bestHit.collider.GetComponentInParent<NPCStateMachine>();
                    if (npc != null && !npc.IsDead && !npc.IsPossessed)
                    {
                        npc.Kill(aimRay.direction * 7.5f + Vector3.up * 1.4f, bestHit.point);
                        AnomalySystem.Instance?.AddTrace(12f, bestHit.point);
                    }
                    else
                    {
                        IStaggerable staggerable = bestHit.collider.GetComponentInParent<IStaggerable>();
                        if (staggerable != null)
                        {
                            staggerable.ApplyStagger(aimRay.direction * knockbackImpulse, 1.2f);
                        }
                    }
                    if (bestHit.rigidbody != null)
                    {
                        bestHit.rigidbody.AddForceAtPosition(aimRay.direction * knockbackImpulse, bestHit.point, ForceMode.Impulse);
                    }
                }
            }

            SpawnTrail(muzzlePos, endPoint);
            SpawnBullet(muzzlePos, endPoint);
            ShowMuzzleFlash(muzzlePos, (endPoint - muzzlePos).normalized);

            if (bipedDriver != null)
            {
                bipedDriver.TriggerRecoil(1f);
            }

            if (_audioSource != null && _shotClip != null)
            {
                _audioSource.pitch = Time.timeScale < 0.9f ? 0.65f : UnityEngine.Random.Range(0.95f, 1.05f);
                _audioSource.PlayOneShot(_shotClip);
            }

            OnFired?.Invoke();
        }

        private bool FindBestBulletHit(Ray ray, out RaycastHit bestHit)
        {
            bestHit = default;
            float bestDist = float.MaxValue;
            bool found = false;

            // 1. Exact raycast first (skipping Player colliders and non-destructible volume triggers)
            RaycastHit[] exactHits = Physics.RaycastAll(ray, range, hitMask, QueryTriggerInteraction.Collide);
            for (int i = 0; i < exactHits.Length; i++)
            {
                RaycastHit h = exactHits[i];
                if (h.collider == null || h.collider.transform.IsChildOf(transform) || h.collider.CompareTag("Player")) continue;
                if (h.collider.isTrigger && h.collider.GetComponentInParent<DestructibleStreetProp>() == null) continue;
                if (h.distance < bestDist)
                {
                    bestDist = h.distance;
                    bestHit = h;
                    found = true;
                }
            }

            // If we already hit a living NPC directly, return it immediately
            if (found && bestHit.collider.GetComponentInParent<NPCStateMachine>() != null)
            {
                return true;
            }

            // 2. Subtle aim-assist spherecast (0.20m) so crisp near-misses on moving NPCs/Agents still register
            //    as long as the NPC is closer than whatever wall was behind them
            RaycastHit[] sphereHits = Physics.SphereCastAll(ray, 0.20f, found ? bestDist : range, hitMask, QueryTriggerInteraction.Ignore);
            float bestNpcDist = float.MaxValue;
            RaycastHit bestNpcHit = default;
            bool foundNpc = false;

            for (int i = 0; i < sphereHits.Length; i++)
            {
                RaycastHit h = sphereHits[i];
                if (h.collider == null || h.collider.transform.IsChildOf(transform) || h.collider.CompareTag("Player")) continue;
                NPCStateMachine npc = h.collider.GetComponentInParent<NPCStateMachine>();
                if (npc != null && !npc.IsDead && h.distance < bestNpcDist)
                {
                    bestNpcDist = h.distance;
                    bestNpcHit = h;
                    foundNpc = true;
                }
            }

            if (foundNpc)
            {
                bestHit = bestNpcHit;
                return true;
            }

            return found;
        }

        private void ShowMuzzleFlash(Vector3 pos, Vector3 dir)
        {
            if (_muzzleFlashObj == null) return;
            _muzzleFlashObj.transform.position = pos;
            if (dir.sqrMagnitude > 0.001f) _muzzleFlashObj.transform.rotation = Quaternion.LookRotation(dir);
            _muzzleFlashObj.SetActive(true);
            _muzzleFlashTimer = 0.045f;
        }

        private void SpawnBullet(Vector3 start, Vector3 end)
        {
            ActiveBullet slot = null;
            for (int i = 0; i < _bulletPool.Count; i++)
            {
                if (!_bulletPool[i].InUse) { slot = _bulletPool[i]; break; }
            }
            if (slot == null && _bulletPool.Count > 0) slot = _bulletPool[0];
            if (slot == null) return;

            Vector3 dir = end - start;
            float dist = dir.magnitude;
            if (dist < 0.1f) return;

            slot.InUse = true;
            slot.Start = start;
            slot.End = end;
            slot.Distance = dist;
            slot.Traveled = 0f;
            slot.MeshTransform.position = start;
            slot.MeshTransform.rotation = Quaternion.LookRotation(dir / dist);
            slot.Renderer.enabled = true;
        }

        private void UpdateActiveBullets(float dt)
        {
            for (int i = 0; i < _bulletPool.Count; i++)
            {
                ActiveBullet b = _bulletPool[i];
                if (!b.InUse) continue;

                b.Traveled += bulletSpeed * dt;
                float t = Mathf.Clamp01(b.Traveled / Mathf.Max(0.01f, b.Distance));
                b.MeshTransform.position = Vector3.Lerp(b.Start, b.End, t);
                if (t >= 1f)
                {
                    b.InUse = false;
                    b.Renderer.enabled = false;
                }
            }
        }

        private void SpawnTrail(Vector3 start, Vector3 end)
        {
            ActiveTrail slot = null;
            for (int i = 0; i < _trailPool.Count; i++)
            {
                if (!_trailPool[i].InUse) { slot = _trailPool[i]; break; }
            }
            if (slot == null && _trailPool.Count > 0) slot = _trailPool[0];
            if (slot == null) return;

            slot.InUse = true;
            slot.Age = 0f;
            slot.Line.enabled = true;
            slot.Line.SetPosition(0, start);
            slot.Line.SetPosition(1, end);
            slot.Line.startColor = trailColor;
            slot.Line.endColor = new Color(trailColor.r, trailColor.g, trailColor.b, 0.15f);
        }

        private void UpdateActiveTrails(float dt)
        {
            for (int i = 0; i < _trailPool.Count; i++)
            {
                ActiveTrail slot = _trailPool[i];
                if (!slot.InUse) continue;

                slot.Age += dt;
                float t = Mathf.Clamp01(slot.Age / Mathf.Max(0.01f, trailLifetime));
                float alpha = 1f - t;

                slot.Line.startColor = new Color(trailColor.r, trailColor.g, trailColor.b, alpha);
                slot.Line.endColor = new Color(trailColor.r, trailColor.g, trailColor.b, alpha * 0.2f);
                slot.Line.startWidth = trailWidth * alpha;
                slot.Line.endWidth = trailWidth * 0.35f * alpha;

                if (t >= 1f)
                {
                    slot.InUse = false;
                    slot.Line.enabled = false;
                }
            }
        }

        private void BuildPools()
        {
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit == null) unlit = Shader.Find("Sprites/Default");
            _trailMaterial = new Material(unlit);
            _trailMaterial.color = trailColor;

            _bulletMaterial = new Material(unlit);
            _bulletMaterial.color = bulletColor;

            GameObject poolRoot = new GameObject("WeaponFXPool");

            // Muzzle flash sphere
            _muzzleFlashObj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            _muzzleFlashObj.name = "MuzzleFlash";
            _muzzleFlashObj.transform.SetParent(poolRoot.transform, false);
            _muzzleFlashObj.transform.localScale = new Vector3(0.18f, 0.18f, 0.26f);
            Destroy(_muzzleFlashObj.GetComponent<Collider>());
            _muzzleFlashObj.GetComponent<Renderer>().sharedMaterial = _bulletMaterial;
            _muzzleFlashObj.SetActive(false);

            // Subtle expanding shockwave ring for Force Push
            GameObject ringObj = new GameObject("ForceShockwaveRing");
            ringObj.transform.SetParent(poolRoot.transform, false);
            _shockwaveRing = ringObj.AddComponent<LineRenderer>();
            _shockwaveRing.material = _bulletMaterial;
            _shockwaveRing.positionCount = 25;
            _shockwaveRing.useWorldSpace = true;
            _shockwaveRing.loop = false;
            _shockwaveRing.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _shockwaveRing.receiveShadows = false;
            _shockwaveRing.enabled = false;

            for (int i = 0; i < trailPoolSize; i++)
            {
                // Trail
                GameObject tObj = new GameObject($"Trail_{i:00}");
                tObj.transform.SetParent(poolRoot.transform, false);
                LineRenderer lr = tObj.AddComponent<LineRenderer>();
                lr.material = _trailMaterial;
                lr.positionCount = 2;
                lr.useWorldSpace = true;
                lr.startWidth = trailWidth;
                lr.endWidth = trailWidth * 0.35f;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lr.enabled = false;
                _trailPool.Add(new ActiveTrail { Line = lr });

                // Visible bullet capsule
                GameObject bObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
                bObj.name = $"Bullet_{i:00}";
                bObj.transform.SetParent(poolRoot.transform, false);
                bObj.transform.localScale = new Vector3(0.035f, 0.035f, 0.38f);
                Destroy(bObj.GetComponent<Collider>());
                Renderer br = bObj.GetComponent<Renderer>();
                br.sharedMaterial = _bulletMaterial;
                br.enabled = false;
                _bulletPool.Add(new ActiveBullet { MeshTransform = bObj.transform, Renderer = br });
            }
        }

        private void SetupAudio()
        {
            _audioSource = gameObject.AddComponent<AudioSource>();
            _audioSource.playOnAwake = false;
            _audioSource.spatialBlend = 0f;
            _audioSource.volume = 0.28f;

            const int sr = 22050;
            // Punchy 9mm gunshot (noise transient + low punch)
            int sCount = Mathf.CeilToInt(sr * 0.14f);
            float[] sData = new float[sCount];
            System.Random rng = new System.Random(1999);
            for (int i = 0; i < sCount; i++)
            {
                float t = (float)i / sr;
                float norm = t / 0.14f;
                float env = Mathf.Pow(1f - norm, 2.4f);
                float punch = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(420f, 80f, norm) * t);
                float crack = (float)(rng.NextDouble() * 2.0 - 1.0);
                sData[i] = (punch * 0.45f + crack * 0.55f) * env * 0.7f;
            }
            _shotClip = AudioClip.Create("PistolShot", sCount, 1, sr, false);
            _shotClip.SetData(sData, 0);

            // Crisp metallic slide click for draw/holster
            int dCount = Mathf.CeilToInt(sr * 0.07f);
            float[] dData = new float[dCount];
            for (int i = 0; i < dCount; i++)
            {
                float t = (float)i / sr;
                float norm = t / 0.07f;
                float env = (1f - norm) * (norm < 0.4f || norm > 0.65f ? 1f : 0.2f);
                dData[i] = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(1200f, 650f, norm) * t) * env * 0.4f;
            }
            _drawClip = AudioClip.Create("PistolDrawClick", dCount, 1, sr, false);
            _drawClip.SetData(dData, 0);

            // Deep telekinetic bass push + air whoosh (180Hz -> 42Hz)
            int fCount = Mathf.CeilToInt(sr * 0.36f);
            float[] fData = new float[fCount];
            System.Random fRng = new System.Random(777);
            float lp = 0f;
            for (int i = 0; i < fCount; i++)
            {
                float t = (float)i / sr;
                float norm = t / 0.36f;
                float env = Mathf.Sin(Mathf.Pow(norm, 0.5f) * Mathf.PI);
                float sub = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(180f, 42f, norm) * t);
                float w = (float)(fRng.NextDouble() * 2.0 - 1.0);
                lp = lp * 0.78f + w * 0.22f;
                fData[i] = Mathf.Clamp((sub * 0.65f + lp * 0.55f) * env * 0.85f, -1f, 1f);
            }
            _forceWhooshClip = AudioClip.Create("ForcePushBoom", fCount, 1, sr, false);
            _forceWhooshClip.SetData(fData, 0);

            // Crisp martial-arts air whoosh (matches Agent punch whoosh)
            int wCount = Mathf.CeilToInt(sr * 0.16f);
            float[] wData = new float[wCount];
            uint wSeed = 0x51A7F3u;
            float wLp = 0f;
            for (int i = 0; i < wCount; i++)
            {
                float t = i / (float)wCount;
                wSeed = wSeed * 1664525u + 1013904223u;
                float noise = ((wSeed >> 9) / 4194304f) - 1f;
                float cutoff = Mathf.Lerp(0.06f, 0.32f, Mathf.Sin(t * Mathf.PI));
                wLp += (noise - wLp) * cutoff;
                float env = Mathf.Sin(t * Mathf.PI);
                wData[i] = wLp * env * 0.65f;
            }
            _punchWhooshClip = AudioClip.Create("PlayerPunchWhoosh", wCount, 1, sr, false);
            _punchWhooshClip.SetData(wData, 0);

            // Heavy Matrix punch/kick impact thud + slap (matches Agent punch impact)
            int pCount = Mathf.CeilToInt(sr * 0.18f);
            float[] pData = new float[pCount];
            uint pSeed = 0x9E3779B9u;
            float pPhase = 0f;
            for (int i = 0; i < pCount; i++)
            {
                float t = i / (float)sr;
                float freq = Mathf.Lerp(155f, 44f, Mathf.Clamp01(t * 14f));
                pPhase += 2f * Mathf.PI * freq / sr;
                float thud = Mathf.Sin(pPhase) * Mathf.Exp(-t * 22f);

                pSeed = pSeed * 1664525u + 1013904223u;
                float noise = ((pSeed >> 9) / 4194304f) - 1f;
                float slap = noise * Mathf.Exp(-t * 58f) * 0.45f;

                pData[i] = Mathf.Clamp(thud * 0.85f + slap, -1f, 1f);
            }
            _punchHitClip = AudioClip.Create("PunchImpact", pCount, 1, sr, false);
            _punchHitClip.SetData(pData, 0);
        }
    }
}
