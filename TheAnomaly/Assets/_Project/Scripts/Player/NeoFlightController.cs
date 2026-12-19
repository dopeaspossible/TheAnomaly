using TheAnomaly.Core;
using TheAnomaly.Simulation;
using TheAnomaly.Vehicles;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace TheAnomaly.Player
{
    public enum FlightState
    {
        Grounded,
        Crouching,
        Launching,
        Flying
    }

    /// <summary>
    /// Iconic Matrix Reloaded Neo takeoff & 3D flight controller toggled with [V]:
    /// 1. Crouching (0.65s): Drops into coiled one-knee-down takeoff stance with inward gravity
    ///    ripple ring, rising dust, subtle shake, and rising sub-bass charge.
    /// 2. Launching (0.52s): Explosive upward force jump with expanding sonic-boom shockwave ring
    ///    (nudges nearby rigidbodies/NPCs/destructible props outward).
    /// 3. Flying: Smooth 3D camera-directed flight with [WASD], [Shift] supersonic boost,
    ///    [Space] ascend, [Ctrl]/[C] descend (auto-lands on touch), and [V] cancel/land.
    /// </summary>
    [NoAutoStaticsCleanup]
    [RequireComponent(typeof(CharacterController))]
    [RequireComponent(typeof(PlayerMotor))]
    public class NeoFlightController : MonoBehaviour
    {
        private static AudioClip _chargeClip;
        private static AudioClip _boomClip;
        private static AudioClip _slamClip;
        private static AudioClip _windLoopClip;
        private static Texture2D _hollowRingTex;
        private static Texture2D _softPuffTex;
        private static Texture2D _craterDecalTex;
        private static Texture2D _streakTex;

        [Header("Takeoff Timing & Impulse")]
        [SerializeField] private float crouchDuration = 0.65f;
        [SerializeField] private float launchDuration = 0.52f;
        [SerializeField] private float launchInitialSpeed = 30f;
        [SerializeField] private float shockwaveRadius = 11f;
        [SerializeField] private float shockwaveImpulse = 9.5f;

        [Header("Flight Handling")]
        [SerializeField] private float cruiseSpeed = 19f;
        [SerializeField] private float boostSpeed = 58f;
        [SerializeField] private float verticalSpeed = 14f;
        [SerializeField] private float acceleration = 7.8f;
        [SerializeField] private float maxPitchDeg = 70f;
        [SerializeField] private float maxBankDeg = 28f;
        [SerializeField] private float turnSpeed = 10f;
        [SerializeField] private float maxAltitude = 185f;

        private CharacterController _controller;
        private PlayerMotor _motor;
        private MixamoBipedDriver _biped;
        private VehicleInteraction _vehicle;
        private HumanoidRagdollController _ragdoll;
        private Camera _mainCam;

        private FlightState _state = FlightState.Grounded;
        private float _stateTimer;
        private Vector3 _flightVelocity;
        private float _crouchWeight;
        private float _flightWeight;
        private float _currentPitch;
        private float _currentRoll;
        private float _hoverBobTime;
        private AudioSource _audioSource;
        private AudioSource _windAudioSource;
        private float _boostVisual01;
        private bool _wasBoosting;
        private float _machBurstCooldown;
        private float _trailRingTimer;

        // Supersonic speed FX
        private ParticleSystem _speedStreaksPS;
        private ParticleSystem _tunnelStreaksPS;
        private ParticleSystem _wakeMistPS;
        private GameObject _machConeObj;
        private Material _machConeMat;
        private Material _streakMat;
        private TrailRenderer _slipTrailL;
        private TrailRenderer _slipTrailR;

        // Fall / Superhero-landing impact tracking
        private bool _wasGrounded = true;
        private float _peakAirY;
        private float _landingCrouchTimer;
        private float _landingCrouchDuration = 0.36f;

        private GameObject _chargeRing;
        private GameObject _chargeRingInner;
        private Material _ringMat;
        private Material _puffMat;
        private Material _craterMat;
        private readonly Collider[] _overlapBuf = new Collider[24];

        public FlightState State => _state;
        public bool IsFlightActive => _state != FlightState.Grounded;
        public float BoostIntensity01 => _boostVisual01;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _motor = GetComponent<PlayerMotor>();
            _biped = GetComponent<MixamoBipedDriver>();
            _vehicle = GetComponent<VehicleInteraction>();
            _ragdoll = GetComponent<HumanoidRagdollController>();

            _audioSource = gameObject.AddComponent<AudioSource>();
            _audioSource.playOnAwake = false;
            _audioSource.spatialBlend = 0f;
            EnsureAudioClips();
            EnsureFxResources();

            _windAudioSource = gameObject.AddComponent<AudioSource>();
            _windAudioSource.playOnAwake = false;
            _windAudioSource.loop = true;
            _windAudioSource.spatialBlend = 0f;
            _windAudioSource.clip = _windLoopClip;
            _windAudioSource.volume = 0f;

            SetupSpeedEffects();
            _peakAirY = transform.position.y;
        }

        private void OnDisable()
        {
            if (_state != FlightState.Grounded)
            {
                ExitFlightImmediate();
            }
        }

        private void Update()
        {
            if (_mainCam == null) _mainCam = Camera.main;
            if (_biped == null) _biped = GetComponent<MixamoBipedDriver>();

            bool paused = WebGLPointerLock.Instance != null && (WebGLPointerLock.Instance.IsPaused || !WebGLPointerLock.Instance.IsGameplayActive);
            bool inVehicle = _vehicle != null && _vehicle.IsInVehicle;
            bool ragdolled = _ragdoll != null && _ragdoll.IsRagdolled;
            bool inInspector = GameState.Instance != null && GameState.Instance.IsInspectorActive;

            if (inVehicle || ragdolled)
            {
                if (_state != FlightState.Grounded) ExitFlightImmediate();
                return;
            }

            if (paused) return;

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0.00001f) return;

            Keyboard kb = Keyboard.current;
            bool togglePressed = !inInspector && kb != null && kb.vKey.wasPressedThisFrame;

            if (togglePressed)
            {
                if (_state == FlightState.Grounded)
                {
                    if (_controller.isGrounded)
                    {
                        BeginCrouchTakeoff();
                    }
                    else
                    {
                        // Already mid-air -> catch directly into flight hover!
                        EnterFlightDirectly();
                    }
                }
                else
                {
                    ExitFlightWithMomentum();
                    return;
                }
            }

            switch (_state)
            {
                case FlightState.Grounded:
                    TrackFallAndLandingImpact(dt);
                    float landCrouch = 0f;
                    if (_landingCrouchTimer > 0f)
                    {
                        _landingCrouchTimer = Mathf.Max(0f, _landingCrouchTimer - dt);
                        float ln = _landingCrouchTimer / Mathf.Max(0.05f, _landingCrouchDuration);
                        landCrouch = Mathf.Clamp01(ln * 1.4f);
                    }
                    BlendPoseWeights(landCrouch, 0f, 0f, 0f, 0f, false, dt * (landCrouch > 0f ? 2.4f : 1.0f));
                    break;
                case FlightState.Crouching:
                    _wasGrounded = true;
                    _peakAirY = transform.position.y;
                    UpdateCrouching(dt);
                    break;
                case FlightState.Launching:
                    _wasGrounded = false;
                    _peakAirY = Mathf.Max(_peakAirY, transform.position.y);
                    UpdateLaunching(dt);
                    break;
                case FlightState.Flying:
                    _wasGrounded = false;
                    _peakAirY = Mathf.Max(_peakAirY, transform.position.y);
                    UpdateFlying(dt, kb, inInspector);
                    break;
            }
        }

        private void BeginCrouchTakeoff()
        {
            _state = FlightState.Crouching;
            _stateTimer = 0f;
            _flightVelocity = Vector3.zero;
            _motor.SetControlEnabled(false);

            // Face the camera's horizontal direction for a dramatic coiled takeoff
            if (_mainCam != null)
            {
                Vector3 fwd = _mainCam.transform.forward;
                fwd.y = 0f;
                if (fwd.sqrMagnitude > 0.01f)
                {
                    transform.rotation = Quaternion.LookRotation(fwd.normalized, Vector3.up);
                }
            }

            SpawnChargeRing();
            SpawnGroundDust(transform.position, 22, upward: true);

            if (_audioSource != null && _chargeClip != null)
            {
                _audioSource.volume = 0.45f;
                _audioSource.pitch = 1f;
                _audioSource.PlayOneShot(_chargeClip);
            }
        }

        private void EnterFlightDirectly()
        {
            _state = FlightState.Flying;
            _stateTimer = 0f;
            _hoverBobTime = 0f;
            _flightVelocity = _motor.Velocity;
            _flightVelocity.y = Mathf.Max(_flightVelocity.y, 2f);
            _motor.SetControlEnabled(false);
        }

        private void UpdateCrouching(float dt)
        {
            _stateTimer += dt;
            float t = Mathf.Clamp01(_stateTimer / crouchDuration);

            // Fast snap down into the Matrix Reloaded coiled crouch, then tense hold
            float targetCrouch = Mathf.Clamp01(t / 0.36f);
            BlendPoseWeights(targetCrouch, 0f, 0f, 0f, 0f, false, dt * 1.8f);

            // Keep feet firmly on asphalt during crouch
            if (_controller != null && _controller.enabled)
            {
                _controller.Move(Vector3.down * (2f * dt));
            }

            // Shrink & tighten hollow gravity ripple rings inward toward Neo's boots
            if (_chargeRing != null)
            {
                float r1 = Mathf.Lerp(9.0f, 1.4f, t * t);
                _chargeRing.transform.position = transform.position + Vector3.up * 0.06f;
                _chargeRing.transform.localScale = new Vector3(r1, r1, 1f);
            }
            if (_chargeRingInner != null)
            {
                float t2 = Mathf.Repeat(t * 2.2f, 1f);
                float r2 = Mathf.Lerp(6.0f, 0.9f, t2);
                _chargeRingInner.transform.position = transform.position + Vector3.up * 0.07f;
                _chargeRingInner.transform.localScale = new Vector3(r2, r2, 1f);
            }

            if (_stateTimer >= crouchDuration)
            {
                TriggerSonicLaunch();
            }
        }

        private void TriggerSonicLaunch()
        {
            DestroyChargeRing();

            _state = FlightState.Launching;
            _stateTimer = 0f;
            _flightVelocity = Vector3.up * launchInitialSpeed;

            if (_audioSource != null && _boomClip != null)
            {
                _audioSource.Stop();
                _audioSource.volume = 0.65f;
                _audioSource.pitch = 1f;
                _audioSource.PlayOneShot(_boomClip);
            }

            // Realistic dual hollow shockwave rings + air-dome flash + radial dust wave + rubble pebbles
            SpawnRealisticShockwave(transform.position, intensity01: 1.0f, spawnCrater: true);
            ApplyLaunchShockwaveImpulse(transform.position, intensity01: 1.0f);
        }

        private void UpdateLaunching(float dt)
        {
            _stateTimer += dt;
            float t = Mathf.Clamp01(_stateTimer / launchDuration);

            // Explosive upward launch decaying smoothly into mid-air hover
            float vy = Mathf.Lerp(launchInitialSpeed, 4.5f, t * t);
            _flightVelocity = new Vector3(0f, vy, 0f);
            if (_controller != null && _controller.enabled)
            {
                _controller.Move(_flightVelocity * dt);
            }

            BlendPoseWeights(0f, 1f, 0.15f, -6f, 0f, true, dt * 2.2f);

            if (_stateTimer >= launchDuration)
            {
                _state = FlightState.Flying;
                _stateTimer = 0f;
                _hoverBobTime = 0f;
            }
        }

        private void UpdateFlying(float dt, Keyboard kb, bool inInspector)
        {
            Vector2 move = Vector2.zero;
            float vert = 0f;
            bool boost = false;
            bool mouseBoost = false;

            if (!inInspector)
            {
                Mouse mouse = Mouse.current;
                mouseBoost = mouse != null && mouse.leftButton.isPressed;

                if (kb != null)
                {
                    if (kb.wKey.isPressed || kb.upArrowKey.isPressed) move.y += 1f;
                    if (kb.sKey.isPressed || kb.downArrowKey.isPressed) move.y -= 1f;
                    if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) move.x += 1f;
                    if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) move.x -= 1f;

                    if (kb.spaceKey.isPressed) vert += 1f;
                    if (kb.leftCtrlKey.isPressed || kb.cKey.isPressed) vert -= 1f;
                    boost = mouseBoost || kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
                }
                else
                {
                    boost = mouseBoost;
                }

                // Holding LMB while flying automatically thrusts forward along the camera aim direction
                if (mouseBoost && move.sqrMagnitude < 0.01f)
                {
                    move.y = 1f;
                }

                if (move.sqrMagnitude > 1f) move.Normalize();
            }

            Transform camT = _mainCam != null ? _mainCam.transform : transform;
            Vector3 camFwd = camT.forward;
            Vector3 camRight = camT.right;
            camRight.y = 0f;
            if (camRight.sqrMagnitude > 0.001f) camRight.Normalize();

            float targetMaxSpeed = boost ? boostSpeed : cruiseSpeed;
            Vector3 desiredVel = (camFwd * move.y + camRight * move.x) * targetMaxSpeed + Vector3.up * (vert * verticalSpeed);

            // Subtle weightless hover bob when floating idle (50% faster cadence)
            bool isIdleHover = desiredVel.sqrMagnitude < 0.25f;
            if (isIdleHover)
            {
                _hoverBobTime += dt;
                desiredVel.y += Mathf.Sin(_hoverBobTime * 3.3f) * 0.55f;
            }

            // Clamp altitude ceiling smoothly
            if (transform.position.y >= maxAltitude && desiredVel.y > 0f)
            {
                desiredVel.y = 0f;
            }

            float accelRate = isIdleHover ? acceleration * 0.75f : (boost ? acceleration * 1.35f : acceleration);
            _flightVelocity = Vector3.Lerp(_flightVelocity, desiredVel, 1f - Mathf.Exp(-accelRate * dt));

            if (_controller != null && _controller.enabled)
            {
                _controller.Move(_flightVelocity * dt);
            }

            // Auto-land cleanly when descending onto the ground (with superhero slam if descending fast or from height!)
            if (vert < -0.1f && _controller != null && _controller.isGrounded)
            {
                float dropHeight = Mathf.Max(0f, _peakAirY - transform.position.y);
                ExitFlightImmediate();
                if (dropHeight >= 3.5f)
                {
                    TriggerHeavyLandingImpact(dropHeight);
                }
                return;
            }

            // Rotate yaw smoothly toward travel direction (or camera forward while moving/hovering)
            Vector3 horizVel = new Vector3(_flightVelocity.x, 0f, _flightVelocity.z);
            float horizSpeed = horizVel.magnitude;
            if (horizSpeed > 1.2f)
            {
                Quaternion targetYaw = Quaternion.LookRotation(horizVel.normalized, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetYaw, 1f - Mathf.Exp(-turnSpeed * dt));
            }
            else if (camFwd.sqrMagnitude > 0.01f && !inInspector)
            {
                Vector3 flatFwd = new Vector3(camFwd.x, 0f, camFwd.z).normalized;
                if (flatFwd.sqrMagnitude > 0.01f)
                {
                    Quaternion targetYaw = Quaternion.LookRotation(flatFwd, Vector3.up);
                    transform.rotation = Quaternion.Slerp(transform.rotation, targetYaw, 1f - Mathf.Exp(-4.5f * dt));
                }
            }

            // Iconic Neo Superman forward pitch + banking roll
            float speedNorm = Mathf.Clamp01(horizSpeed / boostSpeed);
            float targetPitch = Mathf.Lerp(0f, maxPitchDeg, Mathf.Clamp01(horizSpeed / (cruiseSpeed * 1.15f)));
            if (horizSpeed > 3f)
            {
                // Tilt nose slightly up when climbing, steeper down when diving
                targetPitch -= Mathf.Clamp(_flightVelocity.y / boostSpeed, -0.45f, 0.55f) * 32f;
            }
            float targetRoll = Mathf.Clamp(move.x, -1f, 1f) * maxBankDeg * Mathf.Clamp01(0.35f + speedNorm);

            BlendPoseWeights(0f, 1f, speedNorm, targetPitch, targetRoll, false, dt);
            UpdateSpeedEffects(dt, boost);
        }

        private void ExitFlightWithMomentum()
        {
            Vector3 carry = _flightVelocity;
            carry.y = Mathf.Clamp(carry.y, -12f, 5f);
            float savedPeak = Mathf.Max(_peakAirY, transform.position.y);
            ExitFlightImmediate();
            _wasGrounded = false;
            _peakAirY = savedPeak;
            if (_motor != null) _motor.AddExternalImpulse(carry * 0.45f);
        }

        private void TrackFallAndLandingImpact(float dt)
        {
            if (_controller == null || !_controller.enabled) return;
            bool grounded = _controller.isGrounded;
            if (!grounded)
            {
                if (_wasGrounded)
                {
                    _peakAirY = transform.position.y;
                }
                else
                {
                    _peakAirY = Mathf.Max(_peakAirY, transform.position.y);
                }
            }
            else if (!_wasGrounded)
            {
                float fallHeight = _peakAirY - transform.position.y;
                if (fallHeight >= 3.8f)
                {
                    TriggerHeavyLandingImpact(fallHeight);
                }
                _peakAirY = transform.position.y;
            }
            _wasGrounded = grounded;
        }

        private void TriggerHeavyLandingImpact(float fallHeight)
        {
            float intensity = Mathf.Clamp01((fallHeight - 3.0f) / 26f);
            intensity = Mathf.Lerp(0.42f, 1.0f, intensity);

            // Snappy superhero 3-point landing crouch recovery
            _landingCrouchDuration = Mathf.Lerp(0.28f, 0.48f, intensity);
            _landingCrouchTimer = _landingCrouchDuration;

            if (_audioSource != null && _slamClip != null)
            {
                _audioSource.volume = Mathf.Lerp(0.45f, 0.78f, intensity);
                _audioSource.pitch = Mathf.Lerp(1.08f, 0.86f, intensity);
                _audioSource.PlayOneShot(_slamClip);
            }

            SpawnRealisticShockwave(transform.position, intensity, spawnCrater: true);
            ApplyLaunchShockwaveImpulse(transform.position, intensity);
        }

        private void ExitFlightImmediate()
        {
            DestroyChargeRing();
            _state = FlightState.Grounded;
            _flightVelocity = Vector3.zero;
            _crouchWeight = 0f;
            _flightWeight = 0f;
            _currentPitch = 0f;
            _currentRoll = 0f;
            _boostVisual01 = 0f;
            _wasBoosting = false;
            StopSpeedEffects();
            if (_biped != null) _biped.SetFlightPose(0f, 0f, 0f, 0f, 0f, false);
            if (_motor != null && (_vehicle == null || !_vehicle.IsInVehicle))
            {
                _motor.SetControlEnabled(true);
            }
        }

        private void BlendPoseWeights(float targetCrouch, float targetFlight, float speedNorm, float targetPitch, float targetRoll, bool launching, float dt)
        {
            float t = 1f - Mathf.Exp(-12f * dt);
            _crouchWeight = Mathf.Lerp(_crouchWeight, targetCrouch, t);
            _flightWeight = Mathf.Lerp(_flightWeight, targetFlight, t);
            _currentPitch = Mathf.Lerp(_currentPitch, targetPitch, t);
            _currentRoll = Mathf.Lerp(_currentRoll, targetRoll, t);

            if (_crouchWeight < 0.002f) _crouchWeight = 0f;
            if (_flightWeight < 0.002f) _flightWeight = 0f;

            if (_biped != null)
            {
                _biped.SetFlightPose(_crouchWeight, _flightWeight, speedNorm, _currentPitch, _currentRoll, launching);
            }
        }

        private void ApplyLaunchShockwaveImpulse(Vector3 origin, float intensity01 = 1f)
        {
            float radius = shockwaveRadius * Mathf.Lerp(0.65f, 1.25f, intensity01);
            float impulse = shockwaveImpulse * Mathf.Lerp(0.55f, 1.35f, intensity01);
            int hits = Physics.OverlapSphereNonAlloc(origin, radius, _overlapBuf, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < hits; i++)
            {
                Collider col = _overlapBuf[i];
                if (col == null || col.transform.IsChildOf(transform)) continue;

                Vector3 diff = col.transform.position - origin;
                diff.y = 0f;
                float dist = diff.magnitude;
                if (dist < 0.05f || dist > radius) continue;

                float falloff = 1f - (dist / radius);
                Vector3 dir = diff / dist;

                DestructibleStreetProp prop = col.GetComponentInParent<DestructibleStreetProp>();
                if (prop != null && !prop.IsSmashed)
                {
                    prop.Smash(dir * (impulse * 1.4f * falloff) + Vector3.up * 3f, origin);
                    continue;
                }

                NPCStateMachine npc = col.GetComponentInParent<NPCStateMachine>();
                if (npc != null && !npc.IsDead)
                {
                    npc.ApplyForceKnockback(dir * (impulse * falloff) + Vector3.up * (3.2f * falloff), 2.2f, origin);
                    continue;
                }

                Rigidbody rb = col.attachedRigidbody;
                if (rb != null && !rb.isKinematic)
                {
                    rb.AddForce((dir + Vector3.up * 0.25f) * (impulse * falloff * 0.65f), ForceMode.VelocityChange);
                }
            }
        }

        private void SpawnChargeRing()
        {
            DestroyChargeRing();
            _chargeRing = CreateHollowRingQuad("FlightChargeRing_Outer", transform.position + Vector3.up * 0.06f, 9.0f, new Color(0.75f, 0.96f, 0.86f, 0.42f));
            _chargeRingInner = CreateHollowRingQuad("FlightChargeRing_Inner", transform.position + Vector3.up * 0.07f, 6.0f, new Color(0.85f, 1f, 0.92f, 0.55f));
        }

        private void DestroyChargeRing()
        {
            if (_chargeRing != null) { Destroy(_chargeRing); _chargeRing = null; }
            if (_chargeRingInner != null) { Destroy(_chargeRingInner); _chargeRingInner = null; }
        }

        private void SpawnRealisticShockwave(Vector3 groundPos, float intensity01, bool spawnCrater)
        {
            float maxDiam = Mathf.Lerp(14f, 32f, intensity01);

            // 1. Primary sharp high-speed air compression shockwave ring
            GameObject r1 = CreateHollowRingQuad("Shockwave_Primary", groundPos + Vector3.up * 0.08f, 1.4f, new Color(0.88f, 0.98f, 0.94f, 0.78f));
            r1.AddComponent<ExpandingRingFX>().Init(1.4f, maxDiam, 0.36f, 0.78f);

            // 2. Secondary wider trailing ground wave (slightly lower & warmer dust tint)
            GameObject r2 = CreateHollowRingQuad("Shockwave_Secondary", groundPos + Vector3.up * 0.05f, 0.9f, new Color(0.76f, 0.84f, 0.80f, 0.52f));
            r2.AddComponent<ExpandingRingFX>().Init(0.9f, maxDiam * 1.32f, 0.58f, 0.52f);

            // 3. Brief translucent atmospheric pressure dome flash
            GameObject dome = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            dome.name = "Shockwave_AirDome";
            dome.transform.position = groundPos + Vector3.up * 0.4f;
            dome.transform.localScale = Vector3.one * 1.2f;
            Destroy(dome.GetComponent<Collider>());
            Renderer dr = dome.GetComponent<Renderer>();
            Material domeMat = new Material(Shader.Find("Sprites/Default"));
            domeMat.color = new Color(0.82f, 0.95f, 0.90f, 0.22f * intensity01);
            dr.sharedMaterial = domeMat;
            dr.shadowCastingMode = ShadowCastingMode.Off;
            dome.AddComponent<ExpandingDomeFX>().Init(1.2f, maxDiam * 0.42f, 0.24f, domeMat, 0.22f * intensity01);

            // 4. 360-degree radial ground dust/smoke wave + flying dark asphalt rubble chunks
            SpawnGroundDust(groundPos, Mathf.RoundToInt(Mathf.Lerp(26, 55, intensity01)), upward: false);
            SpawnRubbleChunks(groundPos, Mathf.RoundToInt(Mathf.Lerp(10, 22, intensity01)), intensity01);

            // 5. Cracked asphalt impact crater decal right under boots (fades cleanly after 12s)
            if (spawnCrater && _craterMat != null)
            {
                GameObject crater = GameObject.CreatePrimitive(PrimitiveType.Quad);
                crater.name = "ImpactCrater_Decal";
                crater.transform.position = groundPos + Vector3.up * 0.035f;
                crater.transform.rotation = Quaternion.Euler(90f, Random.Range(0f, 360f), 0f);
                float size = Mathf.Lerp(2.4f, 5.2f, intensity01);
                crater.transform.localScale = new Vector3(size, size, 1f);
                Destroy(crater.GetComponent<Collider>());
                Renderer cr = crater.GetComponent<Renderer>();
                Material cm = new Material(_craterMat);
                cr.sharedMaterial = cm;
                cr.shadowCastingMode = ShadowCastingMode.Off;
                cr.receiveShadows = false;
                crater.AddComponent<FadingDecalFX>().Init(cm, 12f, Mathf.Lerp(0.55f, 0.85f, intensity01));
            }
        }

        private GameObject CreateHollowRingQuad(string objName, Vector3 pos, float diameter, Color tint)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = objName;
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            go.transform.localScale = new Vector3(diameter, diameter, 1f);
            Destroy(go.GetComponent<Collider>());
            Renderer r = go.GetComponent<Renderer>();
            Material m = new Material(_ringMat);
            m.color = tint;
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go;
        }

        private void SpawnGroundDust(Vector3 pos, int burstCount, bool upward)
        {
            GameObject go = new GameObject("FlightDustFX");
            go.transform.position = pos + Vector3.up * 0.14f;
            if (!upward) go.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.duration = 0.25f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 1.15f);
            main.startSpeed = upward ? new ParticleSystem.MinMaxCurve(1.8f, 4.8f) : new ParticleSystem.MinMaxCurve(7.5f, 16.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.45f, 1.05f);
            main.startColor = new Color(0.68f, 0.74f, 0.70f, 0.42f);
            main.gravityModifier = upward ? -0.35f : 0.12f;
            main.maxParticles = burstCount;
            main.stopAction = ParticleSystemStopAction.Destroy;

            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)burstCount) });

            var shape = ps.shape;
            shape.shapeType = upward ? ParticleSystemShapeType.Circle : ParticleSystemShapeType.Circle;
            shape.radius = upward ? 1.1f : 0.65f;
            shape.radiusThickness = 0.15f;

            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.65f, 1f, 2.8f));

            var colOverLife = ps.colorOverLifetime;
            colOverLife.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0.48f, 0f), new GradientAlphaKey(0f, 1f) });
            colOverLife.color = g;

            var rend = go.GetComponent<ParticleSystemRenderer>();
            if (_puffMat != null) rend.sharedMaterial = _puffMat;
            rend.shadowCastingMode = ShadowCastingMode.Off;
            ps.Play();
        }

        private static void SpawnRubbleChunks(Vector3 pos, int count, float intensity01)
        {
            GameObject go = new GameObject("ImpactRubbleFX");
            go.transform.position = pos + Vector3.up * 0.15f;
            go.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.duration = 0.15f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.1f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(4.5f * intensity01 + 2f, 11f * intensity01 + 4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.15f);
            main.startColor = new Color(0.16f, 0.18f, 0.17f, 0.95f);
            main.gravityModifier = 2.4f;
            main.maxParticles = count;
            main.stopAction = ParticleSystemStopAction.Destroy;

            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 52f;
            shape.radius = 0.55f;

            var rend = go.GetComponent<ParticleSystemRenderer>();
            Shader sh = Shader.Find("Sprites/Default");
            if (sh != null)
            {
                Material m = new Material(sh);
                m.color = new Color(0.18f, 0.20f, 0.19f, 1f);
                rend.sharedMaterial = m;
            }
            rend.shadowCastingMode = ShadowCastingMode.Off;
            ps.Play();
        }

        private void EnsureFxResources()
        {
            Shader sh = Shader.Find("Sprites/Default");

            // 1. Crisp hollow annulus shockwave ring texture (transparent center & outer edge, shimmering crest)
            if (_hollowRingTex == null)
            {
                const int s = 128;
                _hollowRingTex = new Texture2D(s, s, TextureFormat.RGBA32, false);
                _hollowRingTex.wrapMode = TextureWrapMode.Clamp;
                Color[] pix = new Color[s * s];
                for (int y = 0; y < s; y++)
                {
                    float vy = (y / (float)(s - 1)) * 2f - 1f;
                    for (int x = 0; x < s; x++)
                    {
                        float vx = (x / (float)(s - 1)) * 2f - 1f;
                        float r = Mathf.Sqrt(vx * vx + vy * vy);
                        float ang = Mathf.Atan2(vy, vx);
                        // Subtle angular air-turbulence shimmer around the shockwave crest
                        float turb = 0.85f + 0.15f * Mathf.Sin(ang * 14f) * Mathf.Cos(ang * 9f);
                        float outerFade = 1f - Mathf.SmoothStep(0.88f, 0.99f, r);
                        float innerTrail = Mathf.SmoothStep(0.56f, 0.87f, r);
                        float crest = Mathf.Exp(-Mathf.Pow((r - 0.86f) / 0.055f, 2f));
                        float a = Mathf.Clamp01((innerTrail * outerFade * 0.52f + crest * 0.85f) * turb);
                        if (r > 0.995f || r < 0.52f) a = 0f;
                        pix[y * s + x] = new Color(1f, 1f, 1f, a);
                    }
                }
                _hollowRingTex.SetPixels(pix);
                _hollowRingTex.Apply();
            }

            // 2. Soft radial dust puff texture
            if (_softPuffTex == null)
            {
                const int s = 64;
                _softPuffTex = new Texture2D(s, s, TextureFormat.RGBA32, false);
                _softPuffTex.wrapMode = TextureWrapMode.Clamp;
                Color[] pix = new Color[s * s];
                for (int y = 0; y < s; y++)
                {
                    float vy = (y / (float)(s - 1)) * 2f - 1f;
                    for (int x = 0; x < s; x++)
                    {
                        float vx = (x / (float)(s - 1)) * 2f - 1f;
                        float a = Mathf.Clamp01(1f - Mathf.Sqrt(vx * vx + vy * vy));
                        pix[y * s + x] = new Color(1f, 1f, 1f, a * a);
                    }
                }
                _softPuffTex.SetPixels(pix);
                _softPuffTex.Apply();
            }

            // 3. Cracked asphalt impact crater decal texture
            if (_craterDecalTex == null)
            {
                const int s = 128;
                _craterDecalTex = new Texture2D(s, s, TextureFormat.RGBA32, false);
                _craterDecalTex.wrapMode = TextureWrapMode.Clamp;
                Color[] pix = new Color[s * s];
                for (int y = 0; y < s; y++)
                {
                    float vy = (y / (float)(s - 1)) * 2f - 1f;
                    for (int x = 0; x < s; x++)
                    {
                        float vx = (x / (float)(s - 1)) * 2f - 1f;
                        float r = Mathf.Sqrt(vx * vx + vy * vy);
                        float ang = Mathf.Atan2(vy, vx);
                        // Radial star cracks + dark center impact scorch + broken outer ring
                        float spokes = Mathf.Pow(Mathf.Abs(Mathf.Sin(ang * 6.5f + r * 2.2f)), 18f);
                        float spokes2 = Mathf.Pow(Mathf.Abs(Mathf.Cos(ang * 4.5f - r * 3.1f)), 22f);
                        float ringCrack = Mathf.Exp(-Mathf.Pow((r - 0.52f) / 0.04f, 2f)) * 0.65f;
                        float centerDark = Mathf.Clamp01(1f - r / 0.42f) * 0.55f;
                        float outerFade = 1f - Mathf.SmoothStep(0.70f, 0.98f, r);
                        float a = Mathf.Clamp01((centerDark + (spokes + spokes2 * 0.8f + ringCrack) * outerFade));
                        if (r > 0.98f) a = 0f;
                        pix[y * s + x] = new Color(0.04f, 0.05f, 0.045f, a);
                    }
                }
                _craterDecalTex.SetPixels(pix);
                _craterDecalTex.Apply();
            }

            // 4. Crisp tapered atmospheric wind-streak texture (bright needle core + soft vapor tail)
            if (_streakTex == null)
            {
                const int w = 128;
                const int h = 16;
                _streakTex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                _streakTex.wrapMode = TextureWrapMode.Clamp;
                Color[] pix = new Color[w * h];
                for (int y = 0; y < h; y++)
                {
                    float vy = Mathf.Abs((y / (float)(h - 1)) * 2f - 1f);
                    float yProfile = Mathf.Pow(Mathf.Clamp01(1f - vy), 1.8f);
                    for (int x = 0; x < w; x++)
                    {
                        float vx = x / (float)(w - 1);
                        float xProfile = Mathf.SmoothStep(0f, 0.25f, vx) * (1f - Mathf.SmoothStep(0.65f, 1f, vx));
                        float a = Mathf.Clamp01(yProfile * xProfile);
                        pix[y * w + x] = new Color(1f, 1f, 1f, a);
                    }
                }
                _streakTex.SetPixels(pix);
                _streakTex.Apply();
            }

            if (_ringMat == null && sh != null) { _ringMat = new Material(sh); _ringMat.mainTexture = _hollowRingTex; }
            if (_puffMat == null && sh != null) { _puffMat = new Material(sh); _puffMat.mainTexture = _softPuffTex; }
            if (_craterMat == null && sh != null) { _craterMat = new Material(sh); _craterMat.mainTexture = _craterDecalTex; }
            if (_streakMat == null && sh != null) { _streakMat = new Material(sh); _streakMat.mainTexture = _streakTex; }
        }

        private static void EnsureAudioClips()
        {
            if (_chargeClip != null) return;
            const int sr = 22050;

            // Rising Matrix gravity-warp sub-bass hum (0.65s)
            int cLen = Mathf.CeilToInt(sr * 0.65f);
            float[] cData = new float[cLen];
            float phase = 0f;
            for (int i = 0; i < cLen; i++)
            {
                float n = i / (float)cLen;
                float freq = Mathf.Lerp(42f, 118f, n * n);
                phase += 2f * Mathf.PI * freq / sr;
                cData[i] = Mathf.Sin(phase) * (0.25f + 0.75f * n) * 0.55f;
            }
            _chargeClip = AudioClip.Create("NeoFlightCharge", cLen, 1, sr, false);
            _chargeClip.SetData(cData, 0);

            // Explosive sonic-boom thump + air whoosh (0.55s)
            int bLen = Mathf.CeilToInt(sr * 0.55f);
            float[] bData = new float[bLen];
            System.Random rng = new System.Random(1999);
            phase = 0f;
            for (int i = 0; i < bLen; i++)
            {
                float n = i / (float)bLen;
                float freq = Mathf.Lerp(135f, 28f, Mathf.Pow(n, 0.45f));
                phase += 2f * Mathf.PI * freq / sr;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                float thump = Mathf.Sin(phase) * Mathf.Pow(1f - n, 2.2f) * 0.85f;
                float whoosh = noise * Mathf.Sin(n * Mathf.PI) * Mathf.Pow(1f - n, 1.3f) * 0.45f;
                bData[i] = Mathf.Clamp(thump + whoosh, -1f, 1f);
            }
            _boomClip = AudioClip.Create("NeoFlightBoom", bLen, 1, sr, false);
            _boomClip.SetData(bData, 0);

            // Heavy concrete superhero landing slam + crunch (0.48s)
            int sLen = Mathf.CeilToInt(sr * 0.48f);
            float[] sData = new float[sLen];
            phase = 0f;
            for (int i = 0; i < sLen; i++)
            {
                float n = i / (float)sLen;
                float freq = Mathf.Lerp(110f, 24f, Mathf.Pow(n, 0.35f));
                phase += 2f * Mathf.PI * freq / sr;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                float bass = Mathf.Sin(phase) * Mathf.Pow(1f - n, 2.4f) * 0.95f;
                float crack = noise * Mathf.Pow(1f - n, 4.5f) * 0.72f;
                sData[i] = Mathf.Clamp(bass + crack, -1f, 1f);
            }
            _slamClip = AudioClip.Create("NeoLandingSlam", sLen, 1, sr, false);
            _slamClip.SetData(sData, 0);

            // Seamless looping high-altitude wind & supersonic slipstream rush
            int wLen = sr * 2;
            float[] wData = new float[wLen];
            float lp1 = 0f, lp2 = 0f;
            for (int i = 0; i < wLen; i++)
            {
                float n = i / (float)wLen;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp1 += (noise - lp1) * 0.045f;
                lp2 += (lp1 - lp2) * 0.08f;
                float airWhoosh = lp2 * 2.4f + (lp1 - lp2) * 0.85f;
                float swell = 0.85f + 0.15f * Mathf.Sin(n * Mathf.PI * 4f);
                wData[i] = Mathf.Clamp(airWhoosh * swell, -1f, 1f);
            }
            // Crossfade seam for glitch-free looping
            int seam = sr / 8;
            for (int i = 0; i < seam; i++)
            {
                float a = i / (float)seam;
                wData[i] = Mathf.Lerp(wData[wLen - seam + i], wData[i], a);
            }
            _windLoopClip = AudioClip.Create("NeoFlightWindLoop", wLen, 1, sr, false);
            _windLoopClip.SetData(wData, 0);
        }

        private void SetupSpeedEffects()
        {
            Material streakMat = _streakMat != null ? _streakMat : new Material(Shader.Find("Sprites/Default"));
            Material puffMat = _puffMat != null ? _puffMat : new Material(Shader.Find("Sprites/Default"));

            // 1. Primary close-range supersonic wind streaks slicing right past Neo
            _speedStreaksPS = CreateWindStreakSystem(
                "Flight_SpeedStreaks_Near",
                streakMat,
                radius: 3.6f,
                radiusThickness: 0.72f,
                sizeMin: 0.08f,
                sizeMax: 0.17f,
                lengthScale: 10.5f,
                lifeMin: 0.16f,
                lifeMax: 0.28f,
                maxParticles: 200,
                colA: new Color(0.88f, 0.98f, 0.95f, 0.48f),
                colB: new Color(1f, 1f, 1f, 0.82f));

            // 2. Wide peripheral wind-tunnel speed lines whipping past the screen edges
            _tunnelStreaksPS = CreateWindStreakSystem(
                "Flight_SpeedStreaks_Tunnel",
                streakMat,
                radius: 7.8f,
                radiusThickness: 0.28f,
                sizeMin: 0.12f,
                sizeMax: 0.24f,
                lengthScale: 14.0f,
                lifeMin: 0.18f,
                lifeMax: 0.32f,
                maxParticles: 160,
                colA: new Color(0.80f, 0.96f, 0.92f, 0.35f),
                colB: new Color(0.95f, 1f, 0.98f, 0.72f));

            // 3. Turbulent supersonic air-wake mist streaming off Neo's body & boots
            GameObject wakeObj = new GameObject("Flight_WakeMist");
            wakeObj.transform.SetParent(transform, false);
            _wakeMistPS = wakeObj.AddComponent<ParticleSystem>();
            var wMain = _wakeMistPS.main;
            wMain.loop = true;
            wMain.playOnAwake = false;
            wMain.simulationSpace = ParticleSystemSimulationSpace.World;
            wMain.startLifetime = new ParticleSystem.MinMaxCurve(0.24f, 0.48f);
            wMain.startSpeed = new ParticleSystem.MinMaxCurve(4f, 10f);
            wMain.startSize = new ParticleSystem.MinMaxCurve(0.55f, 1.35f);
            wMain.startColor = new Color(0.86f, 0.96f, 0.93f, 0.22f);
            wMain.maxParticles = 90;

            var wEm = _wakeMistPS.emission;
            wEm.rateOverTime = 0f;

            var wShape = _wakeMistPS.shape;
            wShape.shapeType = ParticleSystemShapeType.Sphere;
            wShape.radius = 0.45f;

            var wSize = _wakeMistPS.sizeOverLifetime;
            wSize.enabled = true;
            wSize.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.55f, 1f, 2.2f));

            var wCol = _wakeMistPS.colorOverLifetime;
            wCol.enabled = true;
            Gradient wGrad = new Gradient();
            wGrad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.84f, 0.94f, 0.90f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.65f, 0.15f), new GradientAlphaKey(0f, 1f) });
            wCol.color = wGrad;

            var wPsr = wakeObj.GetComponent<ParticleSystemRenderer>();
            wPsr.sharedMaterial = puffMat;
            wPsr.shadowCastingMode = ShadowCastingMode.Off;
            wPsr.receiveShadows = false;
            _wakeMistPS.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            // 4. Shimmering translucent Mach condensation vapor cone around Neo's shoulders
            CreateMachVaporCone();

            // 5. Dual wingtip / shoulder slipstream vapor trails
            _slipTrailL = CreateSlipstreamTrail("Flight_SlipTrail_L", new Vector3(-0.44f, 1.22f, -0.15f));
            _slipTrailR = CreateSlipstreamTrail("Flight_SlipTrail_R", new Vector3(0.44f, 1.22f, -0.15f));
        }

        private ParticleSystem CreateWindStreakSystem(
            string objName, Material mat, float radius, float radiusThickness,
            float sizeMin, float sizeMax, float lengthScale, float lifeMin, float lifeMax,
            int maxParticles, Color colA, Color colB)
        {
            GameObject go = new GameObject(objName);
            go.transform.SetParent(transform, false);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
            main.startSpeed = new ParticleSystem.MinMaxCurve(32f, 65f);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startColor = new ParticleSystem.MinMaxGradient(colA, colB);
            main.maxParticles = maxParticles;

            var em = ps.emission;
            em.rateOverTime = 0f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 0f;
            shape.radius = radius;
            shape.radiusThickness = radiusThickness;

            var colOverLife = ps.colorOverLifetime;
            colOverLife.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.84f, 0.98f, 0.94f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.16f), new GradientAlphaKey(0.85f, 0.70f), new GradientAlphaKey(0f, 1f) });
            colOverLife.color = grad;

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Stretch;
            psr.velocityScale = 0.065f;
            psr.lengthScale = lengthScale;
            psr.sharedMaterial = mat;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            return ps;
        }

        private void CreateMachVaporCone()
        {
            _machConeObj = new GameObject("Flight_MachVaporCone");
            _machConeObj.transform.SetParent(transform, false);
            MeshFilter mf = _machConeObj.AddComponent<MeshFilter>();
            MeshRenderer mr = _machConeObj.AddComponent<MeshRenderer>();

            const int segs = 28;
            Mesh mesh = new Mesh { name = "MachVaporConeMesh" };
            Vector3[] verts = new Vector3[(segs + 1) * 3];
            Color[] cols = new Color[(segs + 1) * 3];
            Vector2[] uvs = new Vector2[(segs + 1) * 3];
            int[] tris = new int[segs * 12];

            // Ring 0 = leading nose rim (transparent), Ring 1 = bright condensation shoulder, Ring 2 = wide faded wake
            float[] zRing = { 0.85f, 0.12f, -2.6f };
            float[] rRing = { 0.22f, 0.92f, 2.35f };
            float[] aRing = { 0.0f, 0.95f, 0.0f };

            for (int r = 0; r < 3; r++)
            {
                for (int i = 0; i <= segs; i++)
                {
                    float u = i / (float)segs;
                    float ang = u * Mathf.PI * 2f;
                    int idx = r * (segs + 1) + i;
                    verts[idx] = new Vector3(Mathf.Cos(ang) * rRing[r], Mathf.Sin(ang) * rRing[r], zRing[r]);
                    cols[idx] = new Color(0.90f, 0.99f, 0.96f, aRing[r]);
                    uvs[idx] = new Vector2(u, r * 0.5f);
                }
            }

            int ti = 0;
            for (int r = 0; r < 2; r++)
            {
                int rowA = r * (segs + 1);
                int rowB = (r + 1) * (segs + 1);
                for (int i = 0; i < segs; i++)
                {
                    tris[ti++] = rowA + i;
                    tris[ti++] = rowB + i;
                    tris[ti++] = rowB + i + 1;

                    tris[ti++] = rowA + i;
                    tris[ti++] = rowB + i + 1;
                    tris[ti++] = rowA + i + 1;
                }
            }

            mesh.vertices = verts;
            mesh.colors = cols;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mf.sharedMesh = mesh;

            _machConeMat = new Material(Shader.Find("Sprites/Default"));
            _machConeMat.color = new Color(0.88f, 0.98f, 0.95f, 0f);
            mr.sharedMaterial = _machConeMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            _machConeObj.SetActive(false);
        }

        private TrailRenderer CreateSlipstreamTrail(string objName, Vector3 localPos)
        {
            GameObject go = new GameObject(objName);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localPos;
            TrailRenderer tr = go.AddComponent<TrailRenderer>();
            tr.time = 0.28f;
            tr.minVertexDistance = 0.14f;
            tr.startWidth = 0.068f;
            tr.endWidth = 0.008f;
            tr.shadowCastingMode = ShadowCastingMode.Off;
            tr.receiveShadows = false;
            tr.emitting = false;

            Material m = new Material(Shader.Find("Sprites/Default"));
            m.color = new Color(0.90f, 0.99f, 0.96f, 0.40f);
            tr.sharedMaterial = m;

            Gradient g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(new Color(0.94f, 1f, 0.98f), 0f), new GradientColorKey(new Color(0.76f, 0.93f, 0.88f), 1f) },
                new[] { new GradientAlphaKey(0.42f, 0f), new GradientAlphaKey(0f, 1f) });
            tr.colorGradient = g;
            return tr;
        }

        private Vector3 GetFlightBodyCenter()
        {
            if (_biped != null && _biped.ChestBone != null)
            {
                return _biped.ChestBone.position;
            }
            return transform.position + Vector3.up * 0.55f;
        }

        private void UpdateSpeedEffects(float dt, bool boostPressed)
        {
            if (_machBurstCooldown > 0f) _machBurstCooldown -= dt;

            float speed = _flightVelocity.magnitude;
            float targetBoost01 = Mathf.Clamp01((speed - 17f) / Mathf.Max(1f, boostSpeed - 20f));
            if (boostPressed && speed > 14f)
            {
                targetBoost01 = Mathf.Clamp01(Mathf.Max(targetBoost01, 0.65f));
            }
            _boostVisual01 = Mathf.Lerp(_boostVisual01, targetBoost01, 1f - Mathf.Exp(-7.5f * dt));
            if (_boostVisual01 < 0.005f) _boostVisual01 = 0f;

            Vector3 travelDir = speed > 1f ? (_flightVelocity / speed) : transform.forward;
            Vector3 bodyCenter = GetFlightBodyCenter();

            // 1. Initial sharp Mach break condensation ring when engaging supersonic boost
            if (boostPressed && !_wasBoosting && _machBurstCooldown <= 0f && speed > 10f)
            {
                _machBurstCooldown = 0.75f;
                _trailRingTimer = 0.24f;
                SpawnMachBreakRing(bodyCenter + travelDir * 0.35f, travelDir, isPrimary: true);
            }
            _wasBoosting = boostPressed;

            // 2. Periodic sleek air-compression rings trailing behind Neo while sustaining supersonic boost
            if (boostPressed && _boostVisual01 > 0.45f && speed > 32f)
            {
                _trailRingTimer -= dt;
                if (_trailRingTimer <= 0f)
                {
                    _trailRingTimer = 0.26f;
                    SpawnMachBreakRing(bodyCenter - travelDir * 0.40f, travelDir, isPrimary: false);
                }
            }

            // 3. Close-range + peripheral wind-tunnel speed streaks rushing past Neo & camera
            UpdateWindStreakSystem(_speedStreaksPS, bodyCenter, travelDir, speed, aheadDist: 16f, minRate: 35f, maxRate: 185f, speedMinMult: 0.85f, speedMaxMult: 1.55f);
            UpdateWindStreakSystem(_tunnelStreaksPS, bodyCenter, travelDir, speed, aheadDist: 20f, minRate: 25f, maxRate: 130f, speedMinMult: 1.10f, speedMaxMult: 1.95f);

            // 4. Turbulent supersonic air-wake mist streaming behind Neo's actual body
            if (_wakeMistPS != null)
            {
                var wEm = _wakeMistPS.emission;
                if (_boostVisual01 > 0.22f && speed > 22f)
                {
                    _wakeMistPS.transform.position = bodyCenter - travelDir * 0.65f;
                    _wakeMistPS.transform.rotation = Quaternion.LookRotation(-travelDir, Vector3.up);
                    wEm.rateOverTime = Mathf.Lerp(12f, 65f, _boostVisual01);
                    if (!_wakeMistPS.isPlaying) _wakeMistPS.Play();
                }
                else
                {
                    wEm.rateOverTime = 0f;
                }
            }

            // 5. Shimmering Mach condensation vapor cone anchored directly to Neo's chest
            if (_machConeObj != null && _machConeMat != null)
            {
                if (_boostVisual01 > 0.30f && speed > 24f)
                {
                    if (!_machConeObj.activeSelf) _machConeObj.SetActive(true);
                    _machConeObj.transform.position = bodyCenter + travelDir * 0.20f;
                    _machConeObj.transform.rotation = Quaternion.LookRotation(travelDir, Vector3.up);

                    float pulse = 0.88f + 0.12f * Mathf.Sin(Time.time * 28f) * Mathf.Cos(Time.time * 17f);
                    float coneNorm = Mathf.Clamp01((_boostVisual01 - 0.30f) / 0.70f);
                    float radiusScale = Mathf.Lerp(0.75f, 1.05f, coneNorm) * (0.96f + 0.06f * Mathf.Sin(Time.time * 22f));
                    _machConeObj.transform.localScale = new Vector3(radiusScale, radiusScale, Mathf.Lerp(0.80f, 1.25f, coneNorm));
                    _machConeMat.color = new Color(0.88f, 0.99f, 0.96f, coneNorm * 0.24f * pulse);
                }
                else if (_machConeObj.activeSelf)
                {
                    _machConeObj.SetActive(false);
                }
            }

            // 6. Dual shoulder slipstream vapor trails anchored directly onto Neo's actual shoulders
            bool emitTrails = _boostVisual01 > 0.22f;
            Vector3 rightAxis = Vector3.Cross(Vector3.up, travelDir);
            if (rightAxis.sqrMagnitude < 0.001f) rightAxis = transform.right;
            rightAxis.Normalize();

            if (_slipTrailL != null)
            {
                _slipTrailL.transform.position = (_biped != null && _biped.LeftShoulderBone != null)
                    ? _biped.LeftShoulderBone.position
                    : (bodyCenter - rightAxis * 0.36f);
                _slipTrailL.emitting = emitTrails;
                _slipTrailL.widthMultiplier = Mathf.Lerp(0.55f, 1.15f, _boostVisual01);
            }
            if (_slipTrailR != null)
            {
                _slipTrailR.transform.position = (_biped != null && _biped.RightShoulderBone != null)
                    ? _biped.RightShoulderBone.position
                    : (bodyCenter + rightAxis * 0.36f);
                _slipTrailR.emitting = emitTrails;
                _slipTrailR.widthMultiplier = Mathf.Lerp(0.55f, 1.15f, _boostVisual01);
            }

            // 7. Continuous supersonic wind-rush audio
            if (_windAudioSource != null && _windLoopClip != null)
            {
                float windNorm = Mathf.Clamp01((speed - 6f) / (boostSpeed - 6f));
                if (windNorm > 0.02f)
                {
                    if (!_windAudioSource.isPlaying) _windAudioSource.Play();
                    _windAudioSource.volume = Mathf.Lerp(_windAudioSource.volume, windNorm * 0.42f, 1f - Mathf.Exp(-8f * dt));
                    _windAudioSource.pitch = Mathf.Lerp(0.72f, 1.56f, windNorm);
                }
                else if (_windAudioSource.isPlaying)
                {
                    _windAudioSource.volume = Mathf.Lerp(_windAudioSource.volume, 0f, 1f - Mathf.Exp(-10f * dt));
                    if (_windAudioSource.volume < 0.005f) _windAudioSource.Stop();
                }
            }
        }

        private void UpdateWindStreakSystem(
            ParticleSystem ps, Vector3 bodyCenter, Vector3 travelDir, float speed, float aheadDist,
            float minRate, float maxRate, float speedMinMult, float speedMaxMult)
        {
            if (ps == null) return;
            var em = ps.emission;
            if (_boostVisual01 > 0.08f && speed > 16f)
            {
                ps.transform.position = bodyCenter + travelDir * aheadDist;
                ps.transform.rotation = Quaternion.LookRotation(-travelDir, Vector3.up);
                var main = ps.main;
                main.startSpeed = new ParticleSystem.MinMaxCurve(speed * speedMinMult, speed * speedMaxMult);
                em.rateOverTime = Mathf.Lerp(minRate, maxRate, _boostVisual01);
                if (!ps.isPlaying) ps.Play();
            }
            else
            {
                em.rateOverTime = 0f;
            }
        }

        private void SpawnMachBreakRing(Vector3 pos, Vector3 travelDir, bool isPrimary)
        {
            float startD = isPrimary ? 0.9f : 1.1f;
            float endD = isPrimary ? 10.5f : 6.4f;
            float dur = isPrimary ? 0.30f : 0.22f;
            float alpha = isPrimary ? 0.76f : 0.36f;

            GameObject ring = CreateHollowRingQuad(isPrimary ? "Flight_MachBreakRing" : "Flight_MachTrailRing", pos, startD, new Color(0.88f, 0.98f, 0.95f, alpha));
            ring.transform.rotation = Quaternion.LookRotation(travelDir, Vector3.up);
            ring.AddComponent<ExpandingRingFX>().Init(startD, endD, dur, alpha);

            if (isPrimary && _audioSource != null && _boomClip != null)
            {
                _audioSource.pitch = 1.45f;
                _audioSource.PlayOneShot(_boomClip, 0.38f);
            }
        }

        private void StopSpeedEffects()
        {
            if (_speedStreaksPS != null)
            {
                var em = _speedStreaksPS.emission;
                em.rateOverTime = 0f;
                _speedStreaksPS.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
            if (_tunnelStreaksPS != null)
            {
                var em = _tunnelStreaksPS.emission;
                em.rateOverTime = 0f;
                _tunnelStreaksPS.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
            if (_wakeMistPS != null)
            {
                var em = _wakeMistPS.emission;
                em.rateOverTime = 0f;
                _wakeMistPS.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
            if (_machConeObj != null) _machConeObj.SetActive(false);
            if (_slipTrailL != null) _slipTrailL.emitting = false;
            if (_slipTrailR != null) _slipTrailR.emitting = false;
            if (_windAudioSource != null && _windAudioSource.isPlaying)
            {
                _windAudioSource.volume = 0f;
                _windAudioSource.Stop();
            }
        }

        private class ExpandingRingFX : MonoBehaviour
        {
            private float _startD, _endD, _dur, _startAlpha, _t;
            private Material _mat;
            private Color _baseCol;

            public void Init(float startDiam, float endDiam, float dur, float startAlpha)
            {
                _startD = startDiam;
                _endD = endDiam;
                _dur = dur;
                _startAlpha = startAlpha;
                Renderer r = GetComponent<Renderer>();
                if (r != null)
                {
                    _mat = r.sharedMaterial;
                    _baseCol = _mat != null ? _mat.color : Color.white;
                }
            }

            private void Update()
            {
                _t += Time.deltaTime;
                float n = Mathf.Clamp01(_t / Mathf.Max(0.01f, _dur));
                float d = Mathf.Lerp(_startD, _endD, 1f - Mathf.Pow(1f - n, 2.8f));
                transform.localScale = new Vector3(d, d, 1f);
                if (_mat != null)
                {
                    Color c = _baseCol;
                    c.a = Mathf.Pow(1f - n, 1.5f) * _startAlpha;
                    _mat.color = c;
                }
                if (n >= 1f)
                {
                    if (_mat != null) Destroy(_mat);
                    Destroy(gameObject);
                }
            }
        }

        private class ExpandingDomeFX : MonoBehaviour
        {
            private float _startD, _endD, _dur, _startAlpha, _t;
            private Material _mat;
            private Color _baseCol;

            public void Init(float startDiam, float endDiam, float dur, Material mat, float startAlpha)
            {
                _startD = startDiam;
                _endD = endDiam;
                _dur = dur;
                _mat = mat;
                _startAlpha = startAlpha;
                _baseCol = mat != null ? mat.color : Color.white;
            }

            private void Update()
            {
                _t += Time.deltaTime;
                float n = Mathf.Clamp01(_t / Mathf.Max(0.01f, _dur));
                float d = Mathf.Lerp(_startD, _endD, 1f - Mathf.Pow(1f - n, 2.4f));
                transform.localScale = Vector3.one * d;
                if (_mat != null)
                {
                    Color c = _baseCol;
                    c.a = (1f - n) * _startAlpha;
                    _mat.color = c;
                }
                if (n >= 1f)
                {
                    if (_mat != null) Destroy(_mat);
                    Destroy(gameObject);
                }
            }
        }

        private class FadingDecalFX : MonoBehaviour
        {
            private Material _mat;
            private float _life, _startAlpha, _t;

            public void Init(Material mat, float lifeSeconds, float startAlpha)
            {
                _mat = mat;
                _life = lifeSeconds;
                _startAlpha = startAlpha;
                if (_mat != null) _mat.color = new Color(1f, 1f, 1f, startAlpha);
            }

            private void Update()
            {
                _t += Time.deltaTime;
                if (_t > _life * 0.65f && _mat != null)
                {
                    float fade = 1f - Mathf.Clamp01((_t - _life * 0.65f) / (_life * 0.35f));
                    _mat.color = new Color(1f, 1f, 1f, _startAlpha * fade);
                }
                if (_t >= _life)
                {
                    if (_mat != null) Destroy(_mat);
                    Destroy(gameObject);
                }
            }
        }
    }
}
