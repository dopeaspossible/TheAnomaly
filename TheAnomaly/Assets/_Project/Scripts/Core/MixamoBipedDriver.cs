using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace TheAnomaly.Core
{
    /// <summary>
    /// Rig-axis-independent procedural Humanoid bone driver using world-space FromToRotation
    /// (works identically on Mixamo, Blender, and Unity rigs regardless of local bone roll).
    /// Produces relaxed arms at sides, breathing, walk/sprint with backward knee bend and
    /// forward elbow bend, airborne tuck, and accurate forward pistol aiming + recoil.
    /// </summary>
    [NoAutoStaticsCleanup]
    public class MixamoBipedDriver : MonoBehaviour
    {
        private static readonly int SpeedHash = Animator.StringToHash("Speed");
        private static readonly int GroundedHash = Animator.StringToHash("IsGrounded");

        [SerializeField] private Animator animator;
        [SerializeField] private CharacterController characterController;
        [SerializeField] private bool flipVisual180 = true;
        [SerializeField] private float speedDampTime = 12f;

        [Header("Posture & Grounding Fix")]
        [SerializeField] private float idleArmForwardBias = 0.28f;
        [SerializeField] private float idleArmCorrectionWeight = 0.55f;
        [SerializeField] private float ankleHeightAboveSole = 0.095f;
        [SerializeField] private float walkStrideFreq = 1.9f;
        [SerializeField] private float maxThighSwing = 0.58f;   // forward/back direction blend
        [SerializeField] private float maxKneeBend = 0.72f;     // backward shin bend
        [SerializeField] private float maxArmSwing = 0.48f;     // forward/back arm swing
        [SerializeField] private float maxBob = 0.045f;
        [SerializeField] private float maxRefSpeed = 8.5f;

        private Transform _hips, _spine, _chest, _head;
        private Transform _lUpperArm, _lForeArm, _lHand, _lMiddleProx, _lIndexProx, _lLittleProx;
        private Transform _rUpperArm, _rForeArm, _rHand, _rMiddleProx, _rIndexProx, _rLittleProx;
        private readonly Transform[] _lFingers = new Transform[15];
        private readonly Transform[] _rFingers = new Transform[15];
        private readonly Quaternion[] _rFingerBinds = new Quaternion[15];
        private Transform _lUpLeg, _lLeg, _lFoot;
        private Transform _rUpLeg, _rLeg, _rFoot;
        private Transform _pistolTransform;

        private bool _bonesCached;
        private Vector3 _hipsBaseLocalPos;
        private Quaternion _hipsBindLocal, _spineBindLocal, _chestBindLocal, _headBindLocal;
        private Quaternion _lUpperArmBind, _lForeArmBind, _rUpperArmBind, _rForeArmBind;
        private Quaternion _lUpLegBind, _lLegBind, _rUpLegBind, _rLegBind;

        private Vector3 _lastPosition;
        private float _smoothedSpeed;
        private float _phase;
        private float _idleTime;
        private float _aimWeight;
        private float _forceWeight;
        private float _recoilKick;
        private float _forceThrust;
        private float _punchTimer;
        private float _punchDuration = 0.36f;
        private bool _punchRightHand = true;
        private int _punchStyle; // 0 = Jab, 1 = Cross, 2 = Hook
        private float _kickTimer;
        private float _kickDuration = 0.44f;
        private bool _kickRightLeg = true;
        private float _combatGuardTimer;
        private float _guardWeight;
        private float _flinchTimer;
        private float _flinchDuration = 0.24f;
        private float _flinchStrength = 1f;
        private Vector3 _flinchDir;
        private float _flightCrouchWeight;
        private float _flightAirWeight;
        private float _flightSpeedNorm;
        private float _flightPitchDeg;
        private float _flightRollDeg;
        private bool _flightLaunching;
        private bool _wasInFlightPose;
        private float _visualYOffset;
        private bool _isWeaponDrawn;
        private bool _isForcePalmActive;
        private bool _hasSpeedParam;
        private bool _hasGroundedParam;
        private bool _isNpc;
        private int _raycastFrameOffset;
        private float _cachedGroundY;
        private bool _hasCachedGroundY;
        private Camera _cachedMainCam;
        private SkinnedMeshRenderer _fistBlendSmr;
        private int _fistBlendIndex = -1;

        public Transform RightHandBone => _rHand;
        public Transform ChestBone => _chest != null ? _chest : _hips;
        public Transform LeftShoulderBone => _lUpperArm;
        public Transform RightShoulderBone => _rUpperArm;
        public bool IsWeaponDrawn => _isWeaponDrawn;

        private void Awake()
        {
            _lastPosition = transform.position;
            if (characterController == null) characterController = GetComponent<CharacterController>();
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (animator != null && animator.transform != transform)
            {
                animator.transform.localRotation = Quaternion.Euler(0f, flipVisual180 ? 180f : 0f, 0f);
            }
            CacheAnimatorAndBones();
        }

        public void SetAnimator(Animator targetAnimator)
        {
            animator = targetAnimator;
            CacheAnimatorAndBones();
        }

        public void SetWeaponDrawn(bool drawn)
        {
            _isWeaponDrawn = drawn;
            if (drawn) _isForcePalmActive = false;
        }

        public void SetForcePalmActive(bool active)
        {
            _isForcePalmActive = active;
            if (active) _isWeaponDrawn = false;
        }

        public void TriggerRecoil(float strength = 1f)
        {
            _recoilKick = Mathf.Clamp(_recoilKick + strength * 0.28f, 0f, 0.42f);
        }

        public void TriggerForceThrust()
        {
            _forceThrust = 1f;
        }

        public void TriggerPunch(bool rightHand, int style = 0)
        {
            _punchRightHand = rightHand;
            _punchStyle = style;
            _punchDuration = style == 2 ? 0.40f : 0.35f;
            _punchTimer = _punchDuration;
            _kickTimer = 0f;
            _combatGuardTimer = 1.15f;
        }

        public void TriggerKick(bool rightLeg)
        {
            _kickRightLeg = rightLeg;
            _kickDuration = 0.44f;
            _kickTimer = _kickDuration;
            _punchTimer = 0f;
            _combatGuardTimer = 1.25f;
        }

        public void HoldCombatGuard(float duration = 0.45f)
        {
            _combatGuardTimer = Mathf.Max(_combatGuardTimer, duration);
        }

        public void TriggerHitFlinch(Vector3 hitWorldDir, float strength = 1f)
        {
            hitWorldDir.y = 0f;
            _flinchDir = hitWorldDir.sqrMagnitude > 0.001f ? hitWorldDir.normalized : -transform.forward;
            _flinchStrength = Mathf.Clamp(strength, 0.4f, 1.6f);
            _flinchDuration = 0.24f;
            _flinchTimer = _flinchDuration;
        }

        public void SetFlightPose(float crouchWeight, float airWeight, float speedNorm, float pitchDeg, float rollDeg, bool launching)
        {
            _flightCrouchWeight = crouchWeight;
            _flightAirWeight = airWeight;
            _flightSpeedNorm = speedNorm;
            _flightPitchDeg = pitchDeg;
            _flightRollDeg = rollDeg;
            _flightLaunching = launching;
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0.00001f || animator == null || !animator.gameObject.activeInHierarchy)
            {
                _lastPosition = transform.position;
                return;
            }

            if (!_bonesCached)
            {
                CacheAnimatorAndBones();
            }

            Vector3 delta = transform.position - _lastPosition;
            _lastPosition = transform.position;
            delta.y = 0f;

            float rawSpeed = delta.magnitude / dt;
            _smoothedSpeed = Mathf.Lerp(_smoothedSpeed, rawSpeed, Mathf.Clamp01(dt * speedDampTime));
            bool grounded = characterController == null || characterController.isGrounded;

            _aimWeight = Mathf.Lerp(_aimWeight, _isWeaponDrawn ? 1f : 0f, Mathf.Clamp01(Time.unscaledDeltaTime * 14f));
            _forceWeight = Mathf.Lerp(_forceWeight, _isForcePalmActive ? 1f : 0f, Mathf.Clamp01(Time.unscaledDeltaTime * 14f));
            _recoilKick = Mathf.Lerp(_recoilKick, 0f, Mathf.Clamp01(dt * 18f));
            _forceThrust = Mathf.Lerp(_forceThrust, 0f, Mathf.Clamp01(Time.unscaledDeltaTime * 10f));
            float combatDt = _isNpc ? dt : Time.unscaledDeltaTime;
            if (_punchTimer > 0f) _punchTimer = Mathf.Max(0f, _punchTimer - combatDt);
            if (_kickTimer > 0f) _kickTimer = Mathf.Max(0f, _kickTimer - combatDt);
            if (_combatGuardTimer > 0f) _combatGuardTimer = Mathf.Max(0f, _combatGuardTimer - combatDt);
            if (_flinchTimer > 0f) _flinchTimer = Mathf.Max(0f, _flinchTimer - combatDt);
            bool wantGuard = (_combatGuardTimer > 0f || _punchTimer > 0f || _kickTimer > 0f) && _aimWeight < 0.1f && _forceWeight < 0.1f;
            _guardWeight = Mathf.Lerp(_guardWeight, wantGuard ? 1f : 0f, 1f - Mathf.Exp(-14f * combatDt));
            if (_guardWeight < 0.005f) _guardWeight = 0f;
            _idleTime += dt;

            bool hasController = animator.runtimeAnimatorController != null;
            if (hasController)
            {
                if (_hasSpeedParam) animator.SetFloat(SpeedHash, _smoothedSpeed);
                if (_hasGroundedParam) animator.SetBool(GroundedHash, grounded);

                // Skip per-bone world-space posture writes & raycasts for distant NPCs (> 32m)
                bool nearCamera = IsNearCamera(32f);
                bool inFlightPose = _flightCrouchWeight > 0.01f || _flightAirWeight > 0.01f;
                bool inMelee = _guardWeight > 0.01f || _punchTimer > 0f || _kickTimer > 0f;

                if (inFlightPose && _bonesCached)
                {
                    if (_flightCrouchWeight > 0.01f) ApplyFlightCrouchPose();
                    if (_flightAirWeight > 0.01f) ApplyFlightAirPose();
                }
                else
                {
                    // Restore upright visual orientation & exact ground Y immediately on exiting flight/landing crouch
                    if (animator.transform != transform)
                    {
                        if (_wasInFlightPose)
                        {
                            Vector3 lp = animator.transform.localPosition;
                            lp.x = 0f;
                            lp.y = _visualYOffset;
                            animator.transform.localPosition = lp;
                        }
                        Quaternion baseRot = Quaternion.Euler(0f, flipVisual180 ? 180f : 0f, 0f);
                        if (Quaternion.Angle(animator.transform.localRotation, baseRot) > 0.1f)
                        {
                            animator.transform.localRotation = Quaternion.Slerp(animator.transform.localRotation, baseRot, 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime));
                        }
                    }

                    // Gently bring retargeted idle/walk arms slightly forward (skip during raised melee guard!)
                    if (_bonesCached && grounded && nearCamera && !inMelee)
                    {
                        ApplyRetargetedArmPostureFix();
                    }
                }
                _wasInFlightPose = inFlightPose;

                if (_bonesCached && _aimWeight > 0.01f && _flightCrouchWeight < 0.2f)
                {
                    ApplyWorldSpaceWeaponAim();
                }

                if (_bonesCached && _forceWeight > 0.01f && _flightCrouchWeight < 0.2f)
                {
                    ApplyForcePalmPose();
                }

                if (_bonesCached && _aimWeight < 0.1f && _forceWeight < 0.1f && !inFlightPose)
                {
                    if (_guardWeight > 0.01f) ApplyCombatGuardPose();
                    if (_punchTimer > 0f) ApplyPunchPose();
                    if (_kickTimer > 0f) ApplyKickPose();
                    float fistWeight = Mathf.Max(_guardWeight, (_punchTimer > 0f || _kickTimer > 0f) ? 1f : 0f);
                    if (fistWeight > 0.01f)
                    {
                        ApplyClenchedFist(_lHand, _lIndexProx, _lMiddleProx, _lLittleProx, _lFingers, isRight: false, fistWeight);
                        ApplyClenchedFist(_rHand, _rIndexProx, _rMiddleProx, _rLittleProx, _rFingers, isRight: true, fistWeight);
                    }
                    ApplyFistBlendShape(fistWeight);
                }
                else
                {
                    ApplyFistBlendShape(0f);
                }

                if (_bonesCached && _flinchTimer > 0f && !inFlightPose)
                {
                    ApplyHitFlinchPose();
                }

                // Keep shoes planted flush on the asphalt (skip during crouch, flight, or active kick)
                if (_bonesCached && grounded && !inFlightPose && _kickTimer <= 0f && animator.transform != transform && nearCamera)
                {
                    ApplyFootGrounding(Time.unscaledDeltaTime);
                }
                return;
            }

            if (_bonesCached)
            {
                RestoreBindPose();
                ApplyWorldSpaceLocomotion(dt, grounded);
            }

            if (_bonesCached && _aimWeight > 0.01f)
            {
                ApplyWorldSpaceWeaponAim();
            }

            if (_bonesCached && _forceWeight > 0.01f)
            {
                ApplyForcePalmPose();
            }

            if (_bonesCached && _aimWeight < 0.1f && _forceWeight < 0.1f)
            {
                if (_guardWeight > 0.01f) ApplyCombatGuardPose();
                if (_punchTimer > 0f) ApplyPunchPose();
                if (_kickTimer > 0f) ApplyKickPose();
                float fistWeight = Mathf.Max(_guardWeight, (_punchTimer > 0f || _kickTimer > 0f) ? 1f : 0f);
                if (fistWeight > 0.01f)
                {
                    ApplyClenchedFist(_lHand, _lIndexProx, _lMiddleProx, _lLittleProx, _lFingers, isRight: false, fistWeight);
                    ApplyClenchedFist(_rHand, _rIndexProx, _rMiddleProx, _rLittleProx, _rFingers, isRight: true, fistWeight);
                }
                ApplyFistBlendShape(fistWeight);
            }
            else
            {
                ApplyFistBlendShape(0f);
            }

            if (_bonesCached && _flinchTimer > 0f)
            {
                ApplyHitFlinchPose();
            }

            if (_bonesCached && grounded && animator.transform != transform && IsNearCamera(32f))
            {
                ApplyFootGrounding(Time.unscaledDeltaTime);
            }
        }

        private void ApplyWorldSpaceLocomotion(float dt, bool grounded)
        {
            float speedNorm = Mathf.Clamp01(_smoothedSpeed / Mathf.Max(0.5f, maxRefSpeed));
            if (_smoothedSpeed > 0.12f && grounded)
            {
                _phase += dt * Mathf.Max(2.2f, _smoothedSpeed * walkStrideFreq);
            }
            else
            {
                _phase = Mathf.Lerp(_phase, Mathf.Round(_phase / Mathf.PI) * Mathf.PI, dt * 6f);
            }

            float sinP = Mathf.Sin(_phase);
            float cosP = Mathf.Cos(_phase);
            float breath = Mathf.Sin(_idleTime * 2.1f);

            Vector3 fwd = transform.forward;
            Vector3 right = transform.right;
            Vector3 up = transform.up;
            Vector3 down = -up;

            // Subtle hip bob
            if (_hips != null)
            {
                float bob = grounded ? Mathf.Abs(cosP) * maxBob * speedNorm : 0f;
                float idleBreath = (1f - speedNorm) * breath * 0.008f;
                _hips.localPosition = _hipsBaseLocalPos + Vector3.up * (bob + idleBreath);
                // Mild pelvic yaw twist during stride
                _hips.rotation = Quaternion.AngleAxis(sinP * 5.5f * speedNorm, up) * _hips.rotation;
            }

            // Slight forward lean & counter-twist on spine/chest
            if (_spine != null)
            {
                float lean = speedNorm * 9f + breath * 0.8f;
                _spine.rotation = Quaternion.AngleAxis(lean, right) * Quaternion.AngleAxis(-sinP * 4.5f * speedNorm, up) * _spine.rotation;
            }
            if (_chest != null)
            {
                float lean = speedNorm * 4f + breath * 1.1f;
                _chest.rotation = Quaternion.AngleAxis(lean, right) * Quaternion.AngleAxis(-sinP * 4f * speedNorm, up) * _chest.rotation;
            }
            if (_head != null)
            {
                float counterLean = -speedNorm * 8f;
                _head.rotation = Quaternion.AngleAxis(counterLean, right) * _head.rotation;
            }

            // --- LEGS (World-Space Directions) ---
            if (grounded)
            {
                float lSwing = sinP * maxThighSwing * speedNorm;
                float rSwing = -sinP * maxThighSwing * speedNorm;
                float lKnee = Mathf.Clamp01(-cosP) * maxKneeBend * speedNorm + 0.04f;
                float rKnee = Mathf.Clamp01(cosP) * maxKneeBend * speedNorm + 0.04f;

                Vector3 lThighDir = (down + fwd * lSwing).normalized;
                Vector3 lShinDir = (down + fwd * (lSwing - lKnee)).normalized;
                AimBoneToward(_lUpLeg, _lLeg, lThighDir);
                AimBoneToward(_lLeg, _lFoot, lShinDir);

                Vector3 rThighDir = (down + fwd * rSwing).normalized;
                Vector3 rShinDir = (down + fwd * (rSwing - rKnee)).normalized;
                AimBoneToward(_rUpLeg, _rLeg, rThighDir);
                AimBoneToward(_rLeg, _rFoot, rShinDir);
            }
            else
            {
                // Airborne jump pose
                AimBoneToward(_lUpLeg, _lLeg, (down + fwd * 0.55f).normalized);
                AimBoneToward(_lLeg, _lFoot, (down - fwd * 0.45f).normalized);
                AimBoneToward(_rUpLeg, _rLeg, (down - fwd * 0.2f).normalized);
                AimBoneToward(_rLeg, _rFoot, (down - fwd * 0.5f).normalized);
            }

            // --- ARMS (Relaxed at sides + counter-swing + forward elbow bend) ---
            float lArmSwing = -sinP * maxArmSwing * speedNorm;
            float rArmSwing = sinP * maxArmSwing * speedNorm;
            float elbowBend = Mathf.Lerp(0.18f, 0.72f, speedNorm);

            Vector3 lUpperDir = (down - right * 0.16f + fwd * (0.04f + lArmSwing)).normalized;
            Vector3 lForeDir = (down - right * 0.10f + fwd * (lArmSwing + elbowBend)).normalized;
            AimBoneToward(_lUpperArm, _lForeArm, lUpperDir);
            AimBoneToward(_lForeArm, _lHand, lForeDir);

            Vector3 rUpperDir = (down + right * 0.16f + fwd * (0.04f + rArmSwing)).normalized;
            Vector3 rForeDir = (down + right * 0.10f + fwd * (rArmSwing + elbowBend)).normalized;
            AimBoneToward(_rUpperArm, _rForeArm, rUpperDir);
            AimBoneToward(_rForeArm, _rHand, rForeDir);
        }

        private void ApplyFlightCrouchPose()
        {
            // Iconic Matrix Reloaded takeoff crouch:
            // Left leg planted forward (bent ~90 deg), right leg kneeling/dropped back low,
            // right arm clenched down/back by hip, left arm raised sharply up near head, torso leaned forward!
            float w = _flightCrouchWeight;
            Vector3 fwd = transform.forward;
            Vector3 right = transform.right;
            Vector3 up = Vector3.up;

            // Drop visual hips smoothly in direct proportion to crouch weight (never leaves feet sunk in asphalt!)
            if (animator.transform != transform)
            {
                float tremor = Mathf.Sin(Time.unscaledTime * 55f) * 0.008f * w;
                Vector3 lp = animator.transform.localPosition;
                lp.y = _visualYOffset - 0.34f * w;
                lp.x = tremor;
                animator.transform.localPosition = lp;
            }

            // Lean spine/chest forward intensely, head slightly tucked
            if (_spine != null && _chest != null) AimBoneToward(_spine, _chest, (up + fwd * 0.42f).normalized, w * 0.85f);
            if (_chest != null && _head != null) AimBoneToward(_chest, _head, (up + fwd * 0.48f).normalized, w * 0.85f);

            // Left leg: planted forward, knee bent ~90 deg, shin vertical
            AimBoneToward(_lUpLeg, _lLeg, (fwd * 0.85f - right * 0.25f + up * 0.12f).normalized, w);
            AimBoneToward(_lLeg, _lFoot, (-up * 0.96f - fwd * 0.18f).normalized, w);

            // Right leg: dropped back low into deep kneeling lunge
            AimBoneToward(_rUpLeg, _rLeg, (-up * 0.82f + right * 0.22f + fwd * 0.10f).normalized, w);
            AimBoneToward(_rLeg, _rFoot, (-fwd * 0.92f - up * 0.28f).normalized, w);

            // Right arm: pulled tight back & down by right hip/ground
            AimBoneToward(_rUpperArm, _rForeArm, (-up * 0.78f - fwd * 0.45f + right * 0.30f).normalized, w);
            AimBoneToward(_rForeArm, _rHand, (-up * 0.88f + fwd * 0.12f + right * 0.15f).normalized, w);

            // Left arm: raised sharply forward & up (coiled guard hand near temple/head)
            AimBoneToward(_lUpperArm, _lForeArm, (fwd * 0.52f - right * 0.48f - up * 0.05f).normalized, w);
            AimBoneToward(_lForeArm, _lHand, (up * 0.92f + fwd * 0.24f + right * 0.18f).normalized, w);
        }

        private void ApplyFlightAirPose()
        {
            float w = _flightAirWeight;
            if (animator.transform != transform)
            {
                Vector3 lp = animator.transform.localPosition;
                lp.x = 0f;
                lp.y = Mathf.Lerp(lp.y, _visualYOffset, w * 0.5f);
                animator.transform.localPosition = lp;

                Quaternion baseRot = Quaternion.Euler(0f, flipVisual180 ? 180f : 0f, 0f);
                Quaternion tiltRot = Quaternion.Euler(_flightPitchDeg, 0f, -_flightRollDeg);
                animator.transform.localRotation = Quaternion.Slerp(animator.transform.localRotation, tiltRot * baseRot, w);
            }

            Vector3 bodyUp = animator.transform.up;
            Vector3 bodyFwd = transform.forward;
            Vector3 right = transform.right;
            float speed = _flightSpeedNorm;

            if (_flightLaunching || speed > 0.35f)
            {
                // Sleek Neo aerodynamic ascent / supersonic Superman posture
                float sweep = _flightLaunching ? 0.9f : Mathf.Clamp01((speed - 0.2f) / 0.6f);
                float mach01 = Mathf.Clamp01((speed - 0.50f) / 0.50f);
                float windFlutter = Mathf.Sin(Time.time * 32f) * 0.035f * mach01;
                float windFlutter2 = Mathf.Cos(Time.time * 27f + 1.1f) * 0.03f * mach01;

                // Left arm thrust forward on fast boost (classic Neo!) or swept back cleanly
                if (speed > 0.60f && !_flightLaunching)
                {
                    AimBoneToward(_lUpperArm, _lForeArm, (bodyUp * 0.94f + bodyFwd * (0.20f + windFlutter) - right * 0.08f).normalized, w * sweep);
                    AimBoneToward(_lForeArm, _lHand, (bodyUp * 0.97f + bodyFwd * (0.16f + windFlutter)).normalized, w * sweep);
                }
                else
                {
                    AimBoneToward(_lUpperArm, _lForeArm, (-bodyUp * 0.92f - right * (0.22f + windFlutter)).normalized, w * sweep);
                    AimBoneToward(_lForeArm, _lHand, (-bodyUp * 0.96f - right * (0.14f + windFlutter)).normalized, w * sweep);
                }
                AimBoneToward(_rUpperArm, _rForeArm, (-bodyUp * 0.93f + right * (0.20f - mach01 * 0.05f + windFlutter2)).normalized, w * sweep);
                AimBoneToward(_rForeArm, _rHand, (-bodyUp * 0.97f + right * (0.12f + windFlutter2)).normalized, w * sweep);

                // Streamlined legs with subtle high-speed wind buffet flutter
                AimBoneToward(_lUpLeg, _lLeg, (-bodyUp * 0.96f + bodyFwd * ((_flightLaunching ? 0.28f : 0.04f) + windFlutter)).normalized, w * sweep);
                AimBoneToward(_lLeg, _lFoot, (-bodyUp * 0.95f - bodyFwd * ((_flightLaunching ? 0.42f : 0.06f) - windFlutter2)).normalized, w * sweep);
                AimBoneToward(_rUpLeg, _rLeg, (-bodyUp * 0.98f - right * 0.02f - bodyFwd * windFlutter2).normalized, w * sweep);
                AimBoneToward(_rLeg, _rFoot, (-bodyUp * 0.98f + bodyFwd * windFlutter).normalized, w * sweep);
            }
            else
            {
                // Calm floating Matrix hover: arms relaxed slightly out at sides, legs poised
                AimBoneToward(_lUpperArm, _lForeArm, (-bodyUp * 0.88f - right * 0.34f + bodyFwd * 0.12f).normalized, w * 0.75f);
                AimBoneToward(_rUpperArm, _rForeArm, (-bodyUp * 0.88f + right * 0.34f + bodyFwd * 0.12f).normalized, w * 0.75f);
                AimBoneToward(_lUpLeg, _lLeg, (-bodyUp * 0.92f + bodyFwd * 0.22f - right * 0.08f).normalized, w * 0.7f);
                AimBoneToward(_lLeg, _lFoot, (-bodyUp * 0.90f - bodyFwd * 0.28f).normalized, w * 0.7f);
                AimBoneToward(_rUpLeg, _rLeg, (-bodyUp * 0.97f + right * 0.08f).normalized, w * 0.7f);
                AimBoneToward(_rLeg, _rFoot, (-bodyUp * 0.97f).normalized, w * 0.7f);
            }
        }

        private void ApplyCombatGuardPose()
        {
            // Crisp orthodox Matrix/boxing guard: both fists raised high to protect jaw & chest, elbows tucked
            float w = _guardWeight;
            Vector3 fwd = transform.forward;
            Vector3 right = transform.right;
            Vector3 up = Vector3.up;

            // Slight sideways torso angle + subtle athletic forward lean
            if (_chest != null)
            {
                _chest.rotation = Quaternion.AngleAxis(18f * w, up) * _chest.rotation;
            }
            if (_spine != null && _chest != null)
            {
                AimBoneToward(_spine, _chest, (up + fwd * 0.14f).normalized, w * 0.65f);
            }

            // Lead (left) arm: elbow forward-down, fist raised high in front of cheek
            AimBoneToward(_lUpperArm, _lForeArm, (fwd * 0.58f - right * 0.28f - up * 0.42f).normalized, w);
            AimBoneToward(_lForeArm, _lHand, (up * 0.72f + fwd * 0.56f + right * 0.22f).normalized, w);

            // Rear (right) arm: elbow tucked tight to ribs, fist glued right next to jaw/chin
            AimBoneToward(_rUpperArm, _rForeArm, (fwd * 0.34f + right * 0.24f - up * 0.62f).normalized, w);
            AimBoneToward(_rForeArm, _rHand, (up * 0.86f + fwd * 0.32f - right * 0.24f).normalized, w);
        }

        private void ApplyPunchPose()
        {
            // 3-phase realistic punch: fast chamber -> explosive full extension -> crisp recoil back to guard
            float norm = 1f - (_punchTimer / Mathf.Max(0.05f, _punchDuration));
            Vector3 fwd = transform.forward;
            Vector3 right = transform.right;
            Vector3 up = Vector3.up;
            float sgn = _punchRightHand ? 1f : -1f;

            // Always punch straight at chest/face height (never dragged into the floor by downward 3rd-person camera!)
            Vector3 targetDir = (fwd + up * 0.14f).normalized;

            Transform upper = _punchRightHand ? _rUpperArm : _lUpperArm;
            Transform fore = _punchRightHand ? _rForeArm : _lForeArm;
            Transform hand = _punchRightHand ? _rHand : _lHand;

            // Opposite guard hand stays clamped high to the chin throughout the punch
            Transform gUpper = _punchRightHand ? _lUpperArm : _rUpperArm;
            Transform gFore = _punchRightHand ? _lForeArm : _rForeArm;
            Transform gHand = _punchRightHand ? _lHand : _rHand;
            AimBoneToward(gUpper, gFore, (fwd * 0.32f - right * (sgn * 0.22f) - up * 0.58f).normalized, 0.95f);
            AimBoneToward(gFore, gHand, (up * 0.88f + fwd * 0.28f + right * (sgn * 0.26f)).normalized, 0.95f);

            float chamber = 0f;
            float extend = 0f;
            if (norm < 0.18f)
            {
                chamber = Mathf.SmoothStep(0f, 1f, norm / 0.18f);
            }
            else if (norm < 0.42f)
            {
                float t = Mathf.SmoothStep(0f, 1f, (norm - 0.18f) / 0.24f);
                chamber = 1f - t;
                extend = t;
            }
            else
            {
                extend = 1f - Mathf.SmoothStep(0f, 1f, (norm - 0.42f) / 0.58f);
            }

            if (_punchStyle == 2)
            {
                // Wide heavy Hook across the jaw (elbow raised high, forearm swings inward 90 deg)
                Vector3 wideUpper = (fwd * 0.45f + right * (sgn * 0.78f) + up * 0.20f).normalized;
                Vector3 snapUpper = (fwd * 0.78f + right * (sgn * 0.46f) + up * 0.18f).normalized;
                Vector3 hookFore = (fwd * 0.48f - right * (sgn * 0.82f) + up * 0.14f).normalized;
                Vector3 uDir = Vector3.Slerp(wideUpper, snapUpper, extend);
                AimBoneToward(upper, fore, uDir, Mathf.Max(chamber, extend));
                AimBoneToward(fore, hand, hookFore, Mathf.Max(chamber * 0.7f, extend));
            }
            else
            {
                // Crisp Jab (0) or heavy Cross (1) driving full-arm straight through target at shoulder/face level
                Vector3 chamberUpper = (-fwd * 0.35f + right * (sgn * 0.36f) - up * 0.42f).normalized;
                Vector3 chamberFore = (fwd * 0.58f + up * 0.68f - right * (sgn * 0.18f)).normalized;
                if (chamber > 0.01f)
                {
                    AimBoneToward(upper, fore, chamberUpper, chamber);
                    AimBoneToward(fore, hand, chamberFore, chamber);
                }
                if (extend > 0.01f)
                {
                    AimBoneToward(upper, fore, targetDir, extend);
                    AimBoneToward(fore, hand, targetDir, extend);
                }
            }

            // Sharp shoulder & torso torque driving power into the punch
            float powerTwist = _punchStyle == 0 ? 28f : (_punchStyle == 1 ? 44f : 56f);
            float twist = (sgn * 18f * chamber) - (sgn * powerTwist * extend);
            if (_spine != null) _spine.rotation = Quaternion.AngleAxis(twist * 0.45f, up) * _spine.rotation;
            if (_chest != null)
            {
                _chest.rotation = Quaternion.AngleAxis(twist * 0.55f, up) * _chest.rotation;
                if (extend > 0.01f)
                {
                    // Lean slightly into the strike
                    _chest.rotation = Quaternion.AngleAxis(12f * extend, right) * _chest.rotation;
                }
            }
        }

        private void ApplyKickPose()
        {
            // 3-phase Matrix snap front kick: high knee chamber -> full horizontal whip extension -> clean set-down
            float norm = 1f - (_kickTimer / Mathf.Max(0.05f, _kickDuration));
            Vector3 fwd = transform.forward;
            Vector3 right = transform.right;
            Vector3 up = Vector3.up;
            float sgn = _kickRightLeg ? 1f : -1f;

            float kneeLift;
            float shinExtend;
            if (norm < 0.24f)
            {
                kneeLift = Mathf.SmoothStep(0f, 1f, norm / 0.24f);
                shinExtend = 0f;
            }
            else if (norm < 0.48f)
            {
                kneeLift = 1f;
                shinExtend = Mathf.SmoothStep(0f, 1f, (norm - 0.24f) / 0.24f);
            }
            else if (norm < 0.72f)
            {
                kneeLift = 1f;
                shinExtend = 1f - Mathf.SmoothStep(0f, 1f, (norm - 0.48f) / 0.24f);
            }
            else
            {
                kneeLift = 1f - Mathf.SmoothStep(0f, 1f, (norm - 0.72f) / 0.28f);
                shinExtend = 0f;
            }

            Transform kUpLeg = _kickRightLeg ? _rUpLeg : _lUpLeg;
            Transform kLeg = _kickRightLeg ? _rLeg : _lLeg;
            Transform kFoot = _kickRightLeg ? _rFoot : _lFoot;

            Transform sUpLeg = _kickRightLeg ? _lUpLeg : _rUpLeg;
            Transform sLeg = _kickRightLeg ? _lLeg : _rLeg;
            Transform sFoot = _kickRightLeg ? _lFoot : _rFoot;

            // Standing leg stays planted strong and vertical
            AimBoneToward(sUpLeg, sLeg, (-up * 0.96f - right * (sgn * 0.08f)).normalized, kneeLift * 0.85f);
            AimBoneToward(sLeg, sFoot, (-up * 0.98f).normalized, kneeLift * 0.85f);

            // Kicking leg: chamber knee high, then whip foot straight forward at chest height
            Vector3 thighDir = Vector3.Slerp((fwd * 0.78f + up * 0.56f + right * (sgn * 0.08f)).normalized, (fwd * 0.92f + up * 0.34f).normalized, shinExtend);
            Vector3 shinDir = Vector3.Slerp((-up * 0.72f - fwd * 0.65f).normalized, (fwd * 0.96f + up * 0.28f).normalized, shinExtend);
            AimBoneToward(kUpLeg, kLeg, thighDir, kneeLift);
            AimBoneToward(kLeg, kFoot, shinDir, kneeLift);

            // Torso leans back for realistic counter-balance & hips open slightly
            if (_spine != null) _spine.rotation = Quaternion.AngleAxis(-16f * kneeLift, right) * _spine.rotation;
            if (_chest != null) _chest.rotation = Quaternion.AngleAxis(-sgn * 20f * shinExtend, up) * _chest.rotation;

            // Kicking-side arm sweeps slightly back for balance while opposite guard hand stays high by jaw
            Transform bUpper = _kickRightLeg ? _rUpperArm : _lUpperArm;
            Transform bFore = _kickRightLeg ? _rForeArm : _lForeArm;
            Transform bHand = _kickRightLeg ? _rHand : _lHand;
            AimBoneToward(bUpper, bFore, (-fwd * 0.45f + right * (sgn * 0.55f) - up * 0.48f).normalized, shinExtend * 0.85f);
            AimBoneToward(bFore, bHand, (-fwd * 0.25f + right * (sgn * 0.48f) - up * 0.65f).normalized, shinExtend * 0.85f);
        }

        private void ApplyHitFlinchPose()
        {
            float norm = 1f - (_flinchTimer / Mathf.Max(0.05f, _flinchDuration));
            // Fast snap away from the blow, smooth recovery back upright
            float snap = norm < 0.22f
                ? Mathf.SmoothStep(0f, 1f, norm / 0.22f)
                : 1f - Mathf.SmoothStep(0f, 1f, (norm - 0.22f) / 0.78f);

            float amt = snap * _flinchStrength;
            Vector3 pitchAxis = Vector3.Cross(Vector3.up, _flinchDir);
            if (pitchAxis.sqrMagnitude < 0.001f) pitchAxis = transform.right;
            pitchAxis.Normalize();

            if (_spine != null) _spine.rotation = Quaternion.AngleAxis(16f * amt, pitchAxis) * _spine.rotation;
            if (_chest != null) _chest.rotation = Quaternion.AngleAxis(22f * amt, pitchAxis) * _chest.rotation;
            if (_head != null) _head.rotation = Quaternion.AngleAxis(18f * amt, pitchAxis) * _head.rotation;
        }

        private static void ApplyClenchedFist(Transform hand, Transform indexProx, Transform middleProx, Transform littleProx, Transform[] fingers, bool isRight, float weight)
        {
            if (hand == null || indexProx == null || middleProx == null || littleProx == null || fingers == null) return;

            Vector3 fingerFwd = (middleProx.position - hand.position).normalized;
            Vector3 across = (littleProx.position - indexProx.position).normalized;
            if (fingerFwd.sqrMagnitude < 0.001f || across.sqrMagnitude < 0.001f) return;

            // Unity left-handed cross: out-of-palm normal on both right and left hands
            Vector3 palmNormal = isRight
                ? Vector3.Cross(across, fingerFwd).normalized
                : Vector3.Cross(fingerFwd, across).normalized;
            if (palmNormal.sqrMagnitude < 0.001f) return;

            // Curl index, middle, ring, pinky tightly into a boxer's fist
            Vector3 proxCurlDir = (palmNormal * 0.88f + fingerFwd * 0.47f).normalized;
            Vector3 interCurlDir = (-fingerFwd * 0.90f + palmNormal * 0.43f).normalized;
            for (int f = 1; f < 5; f++)
            {
                int b = f * 3;
                Transform prox = fingers[b];
                Transform inter = fingers[b + 1];
                Transform dist = fingers[b + 2];
                if (prox != null && inter != null) AimBoneToward(prox, inter, proxCurlDir, weight);
                if (inter != null && dist != null) AimBoneToward(inter, dist, interCurlDir, weight);
            }

            // Lock thumb snugly across the curled index/middle knuckles
            Transform tProx = fingers[0];
            Transform tInter = fingers[1];
            Transform tDist = fingers[2];
            Vector3 thumbProxDir = (palmNormal * 0.56f + fingerFwd * 0.52f + across * 0.64f).normalized;
            Vector3 thumbInterDir = (across * 0.86f + palmNormal * 0.28f - fingerFwd * 0.42f).normalized;
            if (tProx != null && tInter != null) AimBoneToward(tProx, tInter, thumbProxDir, weight);
            if (tInter != null && tDist != null) AimBoneToward(tInter, tDist, thumbInterDir, weight);
        }

        private void ApplyFistBlendShape(float weight01)
        {
            if (_fistBlendSmr != null && _fistBlendIndex >= 0)
            {
                _fistBlendSmr.SetBlendShapeWeight(_fistBlendIndex, Mathf.Clamp01(weight01) * 100f);
            }
        }

        private bool IsNearCamera(float maxDist)
        {
            if (!_isNpc) return true;
            if (_cachedMainCam == null) _cachedMainCam = Camera.main;
            if (_cachedMainCam == null) return true;
            return (_cachedMainCam.transform.position - transform.position).sqrMagnitude <= maxDist * maxDist;
        }

        private void ApplyFootGrounding(float udt)
        {
            if (_lFoot == null || _rFoot == null) return;
            float groundY = _hasCachedGroundY ? _cachedGroundY : transform.position.y;

            // Player raycasts every frame; NPCs stagger raycasts every 8 frames to cut CPU main-thread load
            bool shouldRaycast = !_isNpc || !_hasCachedGroundY || ((Time.frameCount + _raycastFrameOffset) & 7) == 0;
            if (shouldRaycast)
            {
                groundY = transform.position.y;
                if (Physics.Raycast(transform.position + Vector3.up * 0.7f, Vector3.down, out RaycastHit hit, 1.8f, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (!hit.collider.CompareTag("Player"))
                    {
                        groundY = hit.point.y;
                    }
                }
                _cachedGroundY = groundY;
                _hasCachedGroundY = true;
            }

            float lowestAnkleY = Mathf.Min(_lFoot.position.y, _rFoot.position.y);
            float currentSoleY = lowestAnkleY - ankleHeightAboveSole;
            float error = groundY - currentSoleY;
            float desiredOffset = Mathf.Clamp(_visualYOffset + error, -0.35f, 0.12f);
            _visualYOffset = Mathf.Lerp(_visualYOffset, desiredOffset, Mathf.Clamp01(udt * 14f));

            Vector3 lp = animator.transform.localPosition;
            lp.y = _visualYOffset;
            animator.transform.localPosition = lp;
        }

        private void ApplyRetargetedArmPostureFix()
        {
            float w = idleArmCorrectionWeight * (1f - Mathf.Clamp01(_smoothedSpeed / 5.5f));
            if (w <= 0.01f) return;

            Vector3 fwd = transform.forward;
            Vector3 right = transform.right;
            Vector3 down = -transform.up;

            // Left arm relaxed naturally beside/slightly ahead of thigh
            Vector3 lUpper = (down - right * 0.14f + fwd * idleArmForwardBias).normalized;
            Vector3 lFore = (down - right * 0.08f + fwd * (idleArmForwardBias + 0.18f)).normalized;
            AimBoneToward(_lUpperArm, _lForeArm, lUpper, w);
            AimBoneToward(_lForeArm, _lHand, lFore, w * 0.85f);

            // Right arm relaxed when not raising gun or Force palm
            float rightScale = 1f - Mathf.Max(_aimWeight, _forceWeight);
            if (rightScale > 0.01f)
            {
                Vector3 rUpper = (down + right * 0.14f + fwd * idleArmForwardBias).normalized;
                Vector3 rFore = (down + right * 0.08f + fwd * (idleArmForwardBias + 0.18f)).normalized;
                AimBoneToward(_rUpperArm, _rForeArm, rUpper, w * rightScale);
                AimBoneToward(_rForeArm, _rHand, rFore, w * 0.85f * rightScale);
            }
        }

        private void ApplyForcePalmPose()
        {
            Vector3 aimDir = Camera.main != null ? Camera.main.transform.forward : transform.forward;
            aimDir.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, aimDir).normalized;
            if (right.sqrMagnitude < 0.001f) right = transform.right;
            Vector3 up = Vector3.Cross(aimDir, right).normalized;

            // Iconic Neo "No." arm pose: arm extended forward with just a slight natural elbow bend, open palm facing forward
            float thrust = _forceThrust * 0.25f;
            Vector3 upperDir = (aimDir * (0.94f + thrust) + right * (0.10f - thrust * 0.06f) - up * 0.06f).normalized;
            Vector3 foreDir = (aimDir * (0.98f + thrust) - right * 0.04f + up * (0.12f + thrust * 0.05f)).normalized;

            AimBoneToward(_rUpperArm, _rForeArm, upperDir, _forceWeight);
            AimBoneToward(_rForeArm, _rHand, foreDir, _forceWeight);

            // Exact 2-axis palm orientation: flat open palm facing directly forward along aimDir,
            // fingers pointing up and tilted slightly outward like Neo's hand in The Matrix
            if (_rHand != null)
            {
                Vector3 desUp = (up + right * 0.16f).normalized;
                if (_rMiddleProx != null && _rIndexProx != null && _rLittleProx != null)
                {
                    Vector3 curUp = (_rMiddleProx.position - _rHand.position).normalized;
                    Vector3 curRight = (_rLittleProx.position - _rIndexProx.position).normalized;
                    Vector3 curFwd = Vector3.Cross(curRight, curUp).normalized;
                    if (curFwd.sqrMagnitude > 0.001f && curUp.sqrMagnitude > 0.001f)
                    {
                        Quaternion curBasis = Quaternion.LookRotation(curFwd, curUp);
                        Quaternion desBasis = Quaternion.LookRotation(aimDir, desUp);
                        Quaternion delta = desBasis * Quaternion.Inverse(curBasis);
                        _rHand.rotation = Quaternion.Slerp(_rHand.rotation, delta * _rHand.rotation, _forceWeight);
                    }

                    // Fan all 5 fingers wide apart & straight (indices: 0-2 thumb, 3-5 index, 6-8 middle, 9-11 ring, 12-14 pinky)
                    Vector3[] fingerDirs =
                    {
                        (-right * 0.88f + up * 0.40f + aimDir * 0.14f).normalized, // Thumb (wide inward)
                        (-right * 0.30f + up * 0.94f + aimDir * 0.06f).normalized, // Index
                        ( up * 0.99f + aimDir * 0.05f).normalized,                 // Middle
                        ( right * 0.30f + up * 0.94f + aimDir * 0.06f).normalized, // Ring
                        ( right * 0.65f + up * 0.74f + aimDir * 0.08f).normalized  // Pinky (wide outward)
                    };

                    for (int f = 0; f < 5; f++)
                    {
                        int b = f * 3;
                        Transform prox = _rFingers[b];
                        Transform inter = _rFingers[b + 1];
                        Transform dist = _rFingers[b + 2];
                        if (prox != null && inter != null) AimBoneToward(prox, inter, fingerDirs[f], _forceWeight);
                        if (inter != null && dist != null) AimBoneToward(inter, dist, fingerDirs[f], _forceWeight);
                    }
                }
                else
                {
                    // 21-bone rig (neo_rigged.fbx): orient RightHand directly from its exact local finger (+Y) and palm axes
                    Vector3 curFingers = _rHand.TransformDirection(Vector3.up).normalized;
                    Vector3 curPalm = _rHand.TransformDirection(new Vector3(-0.524f, 0f, -0.852f)).normalized;
                    if (curFingers.sqrMagnitude > 0.001f && curPalm.sqrMagnitude > 0.001f)
                    {
                        Quaternion curBasis = Quaternion.LookRotation(curPalm, curFingers);
                        Quaternion desBasis = Quaternion.LookRotation(aimDir, desUp);
                        Quaternion delta = desBasis * Quaternion.Inverse(curBasis);
                        _rHand.rotation = Quaternion.Slerp(_rHand.rotation, delta * _rHand.rotation, _forceWeight);
                    }
                }
            }

            // Calm, relaxed left arm counterbalance
            Vector3 lBalance = (-transform.up * 0.82f - transform.right * 0.28f - transform.forward * 0.16f).normalized;
            AimBoneToward(_lUpperArm, _lForeArm, lBalance, _forceWeight * 0.45f);
        }

        private void ApplyWorldSpaceWeaponAim()
        {
            Vector3 aimDir = transform.forward;
            if (Camera.main != null)
            {
                aimDir = Camera.main.transform.forward;
            }

            // Apply upward recoil kick cleanly in world space
            aimDir = (aimDir + Vector3.up * _recoilKick).normalized;

            // Right upper arm & forearm point straight along the aim ray
            Vector3 upperTarget = (aimDir + transform.right * 0.05f - Vector3.up * 0.04f).normalized;
            AimBoneToward(_rUpperArm, _rForeArm, upperTarget, _aimWeight);
            AimBoneToward(_rForeArm, _rHand, aimDir, _aimWeight);

            // Slight supportive left-arm bend toward chest/off-hand
            Vector3 supportDir = (transform.forward * 0.65f + transform.right * 0.35f - Vector3.up * 0.55f).normalized;
            AimBoneToward(_lUpperArm, _lForeArm, supportDir, _aimWeight * 0.55f);

            // Keep Pistol_9mm barrel aimed directly forward along aimDir regardless of hand bone roll
            if (_rHand != null)
            {
                if (_pistolTransform == null)
                {
                    _pistolTransform = _rHand.Find("Pistol_9mm");
                }
                if (_pistolTransform != null && _pistolTransform.gameObject.activeSelf)
                {
                    Quaternion desired = Quaternion.LookRotation(aimDir, Vector3.up);
                    _pistolTransform.rotation = Quaternion.Slerp(_pistolTransform.rotation, desired, _aimWeight);
                }
            }
        }

        private static void AimBoneToward(Transform bone, Transform child, Vector3 worldTargetDir, float weight = 1f)
        {
            if (bone == null || child == null || worldTargetDir.sqrMagnitude < 0.0001f) return;
            Vector3 currentDir = (child.position - bone.position).normalized;
            if (currentDir.sqrMagnitude < 0.0001f) return;

            Quaternion delta = Quaternion.FromToRotation(currentDir, worldTargetDir.normalized);
            Quaternion targetRot = delta * bone.rotation;
            bone.rotation = weight >= 0.999f ? targetRot : Quaternion.Slerp(bone.rotation, targetRot, weight);
        }

        private void RestoreBindPose()
        {
            if (_hips != null) _hips.localRotation = _hipsBindLocal;
            if (_spine != null) _spine.localRotation = _spineBindLocal;
            if (_chest != null) _chest.localRotation = _chestBindLocal;
            if (_head != null) _head.localRotation = _headBindLocal;
            if (_lUpperArm != null) _lUpperArm.localRotation = _lUpperArmBind;
            if (_lForeArm != null) _lForeArm.localRotation = _lForeArmBind;
            if (_rUpperArm != null) _rUpperArm.localRotation = _rUpperArmBind;
            if (_rForeArm != null) _rForeArm.localRotation = _rForeArmBind;
            if (_lUpLeg != null) _lUpLeg.localRotation = _lUpLegBind;
            if (_lLeg != null) _lLeg.localRotation = _lLegBind;
            if (_rUpLeg != null) _rUpLeg.localRotation = _rUpLegBind;
            if (_rLeg != null) _rLeg.localRotation = _rLegBind;
        }

        private void CacheAnimatorAndBones()
        {
            _hasSpeedParam = false;
            _hasGroundedParam = false;
            _bonesCached = false;
            _fistBlendSmr = null;
            _fistBlendIndex = -1;
            _isNpc = !CompareTag("Player");
            _raycastFrameOffset = Mathf.Abs(name.GetHashCode()) & 7;

            if (animator == null) return;

            foreach (SkinnedMeshRenderer smr in animator.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr.sharedMesh == null) continue;
                int idx = smr.sharedMesh.GetBlendShapeIndex("Fists");
                if (idx >= 0)
                {
                    _fistBlendSmr = smr;
                    _fistBlendIndex = idx;
                    break;
                }
            }

            if (animator.runtimeAnimatorController != null)
            {
                foreach (AnimatorControllerParameter p in animator.parameters)
                {
                    if (p.nameHash == SpeedHash) _hasSpeedParam = true;
                    if (p.nameHash == GroundedHash) _hasGroundedParam = true;
                }
            }

            if (!animator.isHuman) return;

            _hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            _spine = animator.GetBoneTransform(HumanBodyBones.Spine);
            _chest = animator.GetBoneTransform(HumanBodyBones.Chest);
            _head = animator.GetBoneTransform(HumanBodyBones.Head);

            _lUpperArm = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            _lForeArm = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            _lHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            _lIndexProx = animator.GetBoneTransform(HumanBodyBones.LeftIndexProximal);
            _lMiddleProx = animator.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
            _lLittleProx = animator.GetBoneTransform(HumanBodyBones.LeftLittleProximal);

            HumanBodyBones[] leftFingerIds =
            {
                HumanBodyBones.LeftThumbProximal, HumanBodyBones.LeftThumbIntermediate, HumanBodyBones.LeftThumbDistal,
                HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.LeftIndexDistal,
                HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftMiddleIntermediate, HumanBodyBones.LeftMiddleDistal,
                HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftRingIntermediate, HumanBodyBones.LeftRingDistal,
                HumanBodyBones.LeftLittleProximal, HumanBodyBones.LeftLittleIntermediate, HumanBodyBones.LeftLittleDistal
            };
            for (int i = 0; i < leftFingerIds.Length; i++)
            {
                _lFingers[i] = animator.GetBoneTransform(leftFingerIds[i]);
            }

            _rUpperArm = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            _rForeArm = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            _rHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            _rIndexProx = animator.GetBoneTransform(HumanBodyBones.RightIndexProximal);
            _rMiddleProx = animator.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
            _rLittleProx = animator.GetBoneTransform(HumanBodyBones.RightLittleProximal);

            HumanBodyBones[] fingerIds =
            {
                HumanBodyBones.RightThumbProximal, HumanBodyBones.RightThumbIntermediate, HumanBodyBones.RightThumbDistal,
                HumanBodyBones.RightIndexProximal, HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightIndexDistal,
                HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightMiddleIntermediate, HumanBodyBones.RightMiddleDistal,
                HumanBodyBones.RightRingProximal, HumanBodyBones.RightRingIntermediate, HumanBodyBones.RightRingDistal,
                HumanBodyBones.RightLittleProximal, HumanBodyBones.RightLittleIntermediate, HumanBodyBones.RightLittleDistal
            };
            for (int i = 0; i < fingerIds.Length; i++)
            {
                _rFingers[i] = animator.GetBoneTransform(fingerIds[i]);
                if (_rFingers[i] != null) _rFingerBinds[i] = _rFingers[i].localRotation;
            }

            _lUpLeg = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            _lLeg = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
            _lFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);

            _rUpLeg = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            _rLeg = animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
            _rFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);

            if (_hips == null) return;

            _hipsBaseLocalPos = _hips.localPosition;
            _hipsBindLocal = _hips.localRotation;
            if (_spine != null) _spineBindLocal = _spine.localRotation;
            if (_chest != null) _chestBindLocal = _chest.localRotation;
            if (_head != null) _headBindLocal = _head.localRotation;
            if (_lUpperArm != null) _lUpperArmBind = _lUpperArm.localRotation;
            if (_lForeArm != null) _lForeArmBind = _lForeArm.localRotation;
            if (_rUpperArm != null) _rUpperArmBind = _rUpperArm.localRotation;
            if (_rForeArm != null) _rForeArmBind = _rForeArm.localRotation;
            if (_lUpLeg != null) _lUpLegBind = _lUpLeg.localRotation;
            if (_lLeg != null) _lLegBind = _lLeg.localRotation;
            if (_rUpLeg != null) _rUpLegBind = _rUpLeg.localRotation;
            if (_rLeg != null) _rLegBind = _rLeg.localRotation;

            _bonesCached = true;
        }
    }
}
