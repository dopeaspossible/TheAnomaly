using System.Collections.Generic;
using TheAnomaly.Core;
using TheAnomaly.Simulation;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TheAnomaly.Vehicles
{
    /// <summary>
    /// GTA IV-inspired Sim-Cade Vehicle Dynamics Controller.
    /// - 4-point raycast suspension with dynamic weight transfer (body roll, brake nose-dive, squat)
    /// - Pacejka-style simplified slip-angle tire curve (peak bite -> smooth progressive drift)
    /// - 5-speed automatic transmission + torque curve + brief shift dip
    /// - Speed-sensitive steering + subtle keyboard-friendly counter-steer drift assist
    /// - Visible persistent tire skid marks (TrailRenderer) + lightweight rear tire smoke (WebGL-safe)
    /// - Auto-binds Kenney FBX wheel transforms for real spin & front steering
    /// - Preserves Mass, GravityScale, and SurfaceFriction for M3 runtime hacking + NPC ragdoll impacts
    /// </summary>
    [NoAutoStaticsCleanup]
    [RequireComponent(typeof(Rigidbody))]
    public class ArcadeCarController : MonoBehaviour
    {
        [Header("GTA IV Weighted Suspension")]
        [SerializeField] private Transform[] wheelAnchors = new Transform[4]; // FL, FR, RL, RR
        [SerializeField] private Transform[] wheelVisuals = new Transform[4];
        [SerializeField] private float restLength = 0.56f;
        [SerializeField] private float springTravel = 0.34f;
        [SerializeField] private float springStiffness = 24000f;
        [SerializeField] private float damperStiffness = 3100f;
        [SerializeField] private float wheelRadius = 0.35f;
        [SerializeField] private float antiRollForce = 3200f;
        [SerializeField] private LayerMask groundMask = ~0;

        [Header("Drivetrain & 5-Speed Auto")]
        [SerializeField] private float maxSpeed = 38f;              // ~136 km/h
        [SerializeField] private float enginePeakForce = 19500f;
        [SerializeField] private float brakeForce = 30000f;
        [SerializeField] private float reverseForce = 11500f;
        [SerializeField] private Vector3 centerOfMassOffset = new Vector3(0f, -0.05f, 0.14f);

        [Header("Pacejka Tire & Drift Handling")]
        [SerializeField] private float lowSpeedSteerAngle = 36f;
        [SerializeField] private float highSpeedSteerAngle = 13f;
        [SerializeField] private float steerResponse = 6.2f;
        [SerializeField] private float throttleResponse = 6.0f;
        [SerializeField] private float frontTireGrip = 1.28f;       // Peak lateral mu (front bites sharply)
        [SerializeField] private float rearTireGrip = 1.08f;        // Peak lateral mu (rear steps out cleanly)
        [SerializeField] private float handbrakeRearGrip = 0.24f;
        [SerializeField] private float driftCounterSteerAssist = 0.42f;
        [SerializeField] private float downforce = 24f;

        [Header("Skid Marks & Tire Smoke")]
        [SerializeField] private float skidSlipThreshold = 0.30f;
        [SerializeField] private float skidLifetime = 10f;
        [SerializeField] private float skidWidth = 0.24f;

        [Header("Exposed Hackable Physics")]
        [SerializeField] private float defaultMass = 1680f;
        [SerializeField] private float gravityScale = 1f;
        [SerializeField] private float surfaceFriction = 1f;

        [Header("Real Recorded Audio Clips (Optional — RVP MIT)")]
        [SerializeField] private AudioClip engineIdleClip;
        [SerializeField] private AudioClip engineLoadClip;
        [SerializeField] private AudioClip skidLoopClip;
        [SerializeField] private AudioClip doorSlamOverride;
        [SerializeField] private AudioClip impactOverride;

        [Header("Interaction")]
        [SerializeField] private Transform exitPoint;

        private static readonly float[] GearRatios = { 3.1f, 2.05f, 1.42f, 1.05f, 0.80f };
        private static readonly float[] GearTopSpeeds = { 10.5f, 17.5f, 24.5f, 31.5f, 40f };

        private Rigidbody _rb;
        private VehicleBehaviour.WheelVehicle _saargVehicle;
        private readonly float[] _lastSpringLengths = new float[4];
        private readonly float[] _wheelCompressions = new float[4];
        private readonly float[] _wheelLoads = new float[4];
        private readonly TrailRenderer[] _skidTrails = new TrailRenderer[4];
        private readonly ParticleSystem[] _smokeSystems = new ParticleSystem[2]; // RL, RR
        private readonly Transform[] _kenneyWheels = new Transform[4];
        private readonly Vector3[] _kenneyWheelBaseLocalPos = new Vector3[4];
        private readonly Quaternion[] _kenneyWheelBaseLocalRot = new Quaternion[4];
        private bool _hasKenneyWheels;

        private bool _driverActive;
        private float _rawThrottle;
        private float _rawSteer;
        private float _throttleInput;
        private float _steerInput;
        private bool _handbrakeInput;
        private int _groundedWheels;
        private float _wheelSpinDeg;
        private float _maxLateralSlip;
        private int _currentGear = 1;
        private float _engineRpm = 0.15f; // 0..1 normalized
        private float _shiftDipTimer;

        private Vector3 _preFixedVelocity;
        private AudioSource _impactAudio;
        private AudioSource _engineAudio;
        private AudioSource _engineLoadAudio;
        private AudioSource _roadAudio;
        private AudioSource _skidAudio;
        private AudioClip _thudClip;
        private AudioClip _doorSlamClip;
        private WheelCollider[] _saargWheels;
        private readonly Dictionary<NPCStateMachine, float> _hitCooldowns = new Dictionary<NPCStateMachine, float>();

        public bool IsDriverActive => _driverActive;
        public float ForwardSpeed { get; private set; }
        public float SpeedKmh => Mathf.Abs(ForwardSpeed) * 3.6f;
        public string GearLabel => ForwardSpeed < -0.5f ? "R" : _currentGear.ToString();
        public float NormalizedSpeed => Mathf.Clamp01(Mathf.Abs(ForwardSpeed) / Mathf.Max(1f, maxSpeed));
        public Vector3 ExitPosition => exitPoint != null ? exitPoint.position : transform.position - transform.right * 2.15f + Vector3.up * 0.5f;

        public float Mass
        {
            get => _rb != null ? _rb.mass : defaultMass;
            set { if (_rb != null) _rb.mass = Mathf.Max(0.01f, value); }
        }

        public float GravityScale
        {
            get => gravityScale;
            set => gravityScale = value;
        }

        public float SurfaceFriction
        {
            get => surfaceFriction;
            set => surfaceFriction = Mathf.Max(0f, value);
        }

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _saargVehicle = GetComponent<VehicleBehaviour.WheelVehicle>();
            if (_saargVehicle != null)
            {
                _saargVehicle.IsPlayer = false;
                _saargVehicle.ToogleHandbrake(true);
                _saargVehicle.DiffGearing = 15.8f;
                _saargVehicle.BrakeForce = 3200f;
                _rb.mass = 1280f;
                _rb.useGravity = true;
                _rb.interpolation = RigidbodyInterpolation.Interpolate;
                _saargWheels = GetComponentsInChildren<WheelCollider>();
                SetupAudio();
                return;
            }

            _rb.mass = defaultMass;
            _rb.useGravity = false;
            _rb.centerOfMass = centerOfMassOffset;
            _rb.linearDamping = 0.06f;
            _rb.angularDamping = 0.72f;
            _rb.interpolation = RigidbodyInterpolation.Interpolate;

            for (int i = 0; i < 4; i++)
            {
                _lastSpringLengths[i] = restLength;
            }

            SetupAudio();
            BuildSkidMarksAndSmoke();
        }

        private void Start()
        {
            AutoBindKenneyWheels();
        }

        private void Update()
        {
            if (_saargVehicle != null)
            {
                ForwardSpeed = _saargVehicle.Speed / 3.6f;
                UpdateTransmission(Time.deltaTime);
                UpdateVehicleAudio(Time.unscaledDeltaTime);
                return;
            }

            ReadDriverInput();

            float dt = Time.deltaTime;
            _throttleInput = Mathf.MoveTowards(_throttleInput, _rawThrottle, throttleResponse * dt);

            // Slightly faster steer return to center for snappy keyboard drift catches
            float steerRate = Mathf.Abs(_rawSteer) < 0.05f ? steerResponse * 1.45f : steerResponse;
            _steerInput = Mathf.MoveTowards(_steerInput, _rawSteer, steerRate * dt);

            _wheelSpinDeg += (ForwardSpeed / Mathf.Max(0.1f, wheelRadius)) * Mathf.Rad2Deg * dt;
            UpdateTransmission(dt);
            UpdateVehicleAudio(Time.unscaledDeltaTime);
        }

        private void FixedUpdate()
        {
            _preFixedVelocity = _rb.linearVelocity;
            if (_saargVehicle != null)
            {
                // Preserve M3 gravityScale runtime hacking even with Saarg WheelVehicle
                if (!Mathf.Approximately(gravityScale, 1f))
                {
                    _rb.AddForce(Physics.gravity * (gravityScale - 1f), ForceMode.Acceleration);
                }
                return;
            }

            _rb.AddForce(Physics.gravity * gravityScale, ForceMode.Acceleration);

            ForwardSpeed = Vector3.Dot(_rb.linearVelocity, transform.forward);
            _groundedWheels = 0;
            _maxLateralSlip = 0f;

            float dt = Time.fixedDeltaTime;
            float currentMaxSteer = Mathf.Lerp(lowSpeedSteerAngle, highSpeedSteerAngle, NormalizedSpeed);

            // Subtle GTA IV counter-steer assist during sustained drifts
            float effectiveSteer = _steerInput * currentMaxSteer;
            if (_driverActive && ForwardSpeed > 5.5f)
            {
                float latVel = Vector3.Dot(_rb.linearVelocity, transform.right);
                float driftAngleDeg = Mathf.Atan2(latVel, ForwardSpeed) * Mathf.Rad2Deg;
                if (Mathf.Abs(driftAngleDeg) > 10f && Mathf.Abs(_rawSteer) < 0.25f)
                {
                    effectiveSteer += Mathf.Clamp(driftAngleDeg * driftCounterSteerAssist, -18f, 18f);
                }
            }

            for (int i = 0; i < wheelAnchors.Length; i++)
            {
                Transform anchor = wheelAnchors[i];
                if (anchor == null) continue;
                SimulateWheel(i, anchor, i < 2, effectiveSteer, dt);
            }

            if (_groundedWheels >= 2)
            {
                ApplyAntiRoll(0, 1);
                ApplyAntiRoll(2, 3);

                if (gravityScale > 0f)
                {
                    _rb.AddForce(-transform.up * (downforce * Mathf.Abs(ForwardSpeed)), ForceMode.Force);
                }

                // GTA IV pitch dive under braking / squat under hard acceleration
                if (_driverActive)
                {
                    bool braking = (_throttleInput > 0.1f && ForwardSpeed < -1f) || (_throttleInput < -0.1f && ForwardSpeed > 1f) || _handbrakeInput;
                    float pitchTorque = braking ? 3200f * Mathf.Sign(ForwardSpeed) : -_throttleInput * 1850f;
                    _rb.AddRelativeTorque(Vector3.right * (pitchTorque * (_rb.mass / defaultMass)), ForceMode.Force);
                }
            }
            else if (_driverActive && Vector3.Dot(transform.up, Vector3.up) < 0.25f && Mathf.Abs(_rawSteer) > 0.1f)
            {
                // Classic GTA IV upside-down self-right roll by holding A/D
                _rb.AddRelativeTorque(Vector3.forward * (-_rawSteer * 4800f), ForceMode.Force);
            }

            if (!_driverActive && _groundedWheels >= 2)
            {
                Vector3 vel = _rb.linearVelocity;
                vel.x = Mathf.MoveTowards(vel.x, 0f, 6.5f * dt);
                vel.z = Mathf.MoveTowards(vel.z, 0f, 6.5f * dt);
                _rb.linearVelocity = vel;
            }
        }

        public void SetDriverActive(bool active)
        {
            _driverActive = active;
            if (_saargVehicle != null)
            {
                _saargVehicle.IsPlayer = active;
                _saargVehicle.ToogleHandbrake(!active);
                if (_impactAudio != null && _doorSlamClip != null)
                {
                    _impactAudio.pitch = active ? 0.96f : 1.04f;
                    _impactAudio.volume = 0.55f;
                    _impactAudio.PlayOneShot(_doorSlamClip);
                }
                return;
            }

            if (!active)
            {
                _rawThrottle = 0f;
                _rawSteer = 0f;
                _handbrakeInput = false;
            }
        }

        public void ResetPhysicsOverrides()
        {
            Mass = defaultMass;
            GravityScale = 1f;
            SurfaceFriction = 1f;
        }

        private void ReadDriverInput()
        {
            if (!_driverActive || (WebGLPointerLock.Instance != null && (WebGLPointerLock.Instance.IsPaused || !WebGLPointerLock.Instance.IsGameplayActive)))
            {
                _rawThrottle = 0f;
                _rawSteer = 0f;
                _handbrakeInput = _driverActive;
                return;
            }

            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            float throttle = 0f;
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) throttle += 1f;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) throttle -= 1f;

            float steer = 0f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) steer += 1f;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) steer -= 1f;

            _rawThrottle = throttle;
            _rawSteer = steer;
            _handbrakeInput = kb.spaceKey.isPressed;
        }

        private void UpdateTransmission(float dt)
        {
            if (_shiftDipTimer > 0f) _shiftDipTimer -= dt;

            float absSpeed = Mathf.Abs(ForwardSpeed);
            int targetGear = 1;
            for (int g = 0; g < GearTopSpeeds.Length; g++)
            {
                if (absSpeed <= GearTopSpeeds[g]) { targetGear = g + 1; break; }
                targetGear = g + 1;
            }

            if (targetGear != _currentGear && _driverActive && ForwardSpeed > 1f)
            {
                if (targetGear > _currentGear) _shiftDipTimer = 0.11f;
                _currentGear = targetGear;
            }

            float prevTop = _currentGear > 1 ? GearTopSpeeds[_currentGear - 2] : 0f;
            float currTop = GearTopSpeeds[Mathf.Clamp(_currentGear - 1, 0, GearTopSpeeds.Length - 1)];
            float gearNorm = Mathf.Clamp01((absSpeed - prevTop) / Mathf.Max(2f, currTop - prevTop));
            float targetRpm = Mathf.Lerp(0.18f, 0.98f, Mathf.Max(gearNorm, Mathf.Abs(_throttleInput) * 0.28f));
            _engineRpm = Mathf.Lerp(_engineRpm, targetRpm, dt * 8f);
        }

        private void SimulateWheel(int index, Transform anchor, bool isFront, float steerDegAll, float dt)
        {
            float maxRay = restLength + springTravel + wheelRadius;
            Vector3 origin = anchor.position;
            Vector3 down = -transform.up;
            float steerDeg = isFront ? steerDegAll : 0f;

            if (Physics.Raycast(origin, down, out RaycastHit hit, maxRay, groundMask, QueryTriggerInteraction.Ignore))
            {
                _groundedWheels++;

                float currentLength = Mathf.Clamp(hit.distance - wheelRadius, 0f, restLength + springTravel);
                float compression = restLength - currentLength;
                _wheelCompressions[index] = Mathf.Clamp01((compression + springTravel) / (springTravel * 2f));
                float springVelocity = (_lastSpringLengths[index] - currentLength) / Mathf.Max(0.0001f, dt);
                _lastSpringLengths[index] = currentLength;

                float massScale = Mathf.Clamp(_rb.mass / defaultMass, 0.05f, 3f);
                float normalLoad = Mathf.Max(0f, (compression * springStiffness + springVelocity * damperStiffness) * massScale);
                _wheelLoads[index] = normalLoad;
                _rb.AddForceAtPosition(hit.normal * normalLoad, origin, ForceMode.Force);

                Vector3 wheelVelocity = _rb.GetPointVelocity(origin);
                Quaternion steerRot = Quaternion.AngleAxis(steerDeg, transform.up);
                Vector3 wheelForward = steerRot * transform.forward;
                Vector3 wheelRight = steerRot * transform.right;

                float vForward = Vector3.Dot(wheelVelocity, wheelForward);
                float vLateral = Vector3.Dot(wheelVelocity, wheelRight);
                _maxLateralSlip = Mathf.Max(_maxLateralSlip, Mathf.Abs(vLateral));

                // Pacejka-inspired simplified lateral tire curve: D * sin(C * atan(B * alpha))
                float slipAngle = Mathf.Atan2(vLateral, Mathf.Abs(vForward) + 1.8f);
                float peakMu = isFront ? frontTireGrip : (_handbrakeInput ? handbrakeRearGrip : rearTireGrip);
                // Slightly reduce rear grip when slamming full throttle in a turn (power-oversteer!)
                if (!isFront && _driverActive && _throttleInput > 0.75f && Mathf.Abs(_steerInput) > 0.4f && ForwardSpeed > 5f)
                {
                    peakMu *= 0.76f;
                }

                const float B = 5.2f; // Stiffness factor
                const float C = 1.45f; // Shape factor (controls drift falloff past peak)
                float pacejka = -Mathf.Sin(C * Mathf.Atan(B * slipAngle));
                float clampedLoad = Mathf.Clamp(normalLoad, 0f, _rb.mass * 9.81f * 0.65f);
                float lateralForce = pacejka * peakMu * clampedLoad * surfaceFriction;
                _rb.AddForceAtPosition(wheelRight * lateralForce, origin, ForceMode.Force);

                // Longitudinal drive / braking (RWD 90s sedan torque curve)
                bool hardBraking = false;
                if (_driverActive)
                {
                    if (_handbrakeInput && !isFront)
                    {
                        float lockForce = -Mathf.Sign(vForward) * clampedLoad * 0.95f * surfaceFriction;
                        if (Mathf.Abs(vForward) < 0.8f) lockForce *= Mathf.Abs(vForward) / 0.8f;
                        _rb.AddForceAtPosition(wheelForward * lockForce, origin, ForceMode.Force);
                        hardBraking = Mathf.Abs(vForward) > 2.5f;
                    }
                    else if (Mathf.Abs(_throttleInput) > 0.01f)
                    {
                        bool braking = (_throttleInput > 0f && ForwardSpeed < -0.8f) || (_throttleInput < 0f && ForwardSpeed > 0.8f);
                        if (braking)
                        {
                            float share = isFront ? 0.34f : 0.16f;
                            _rb.AddForceAtPosition(wheelForward * (_throttleInput * brakeForce * share * surfaceFriction * massScale), origin, ForceMode.Force);
                            hardBraking = Mathf.Abs(vForward) > 7.5f;
                        }
                        else if (Mathf.Abs(ForwardSpeed) < maxSpeed)
                        {
                            float gearMult = _throttleInput > 0f ? GearRatios[Mathf.Clamp(_currentGear - 1, 0, GearRatios.Length - 1)] * 0.46f : 0.58f;
                            float shiftCut = _shiftDipTimer > 0f ? 0.35f : 1f;
                            float driveShare = isFront ? 0.08f : 0.42f; // Classic RWD bias
                            float mag = _throttleInput > 0f ? enginePeakForce * gearMult * shiftCut : reverseForce;
                            _rb.AddForceAtPosition(wheelForward * (_throttleInput * mag * driveShare * surfaceFriction * massScale), origin, ForceMode.Force);
                        }
                    }
                }

                // Skid mark & tire smoke detection
                float slipRatio = Mathf.Clamp01(Mathf.Abs(slipAngle) / 0.48f);
                bool isSkidding = _driverActive && ((slipRatio > skidSlipThreshold && wheelVelocity.magnitude > 4.5f) || hardBraking);
                UpdateSkidAndSmoke(index, isFront, isSkidding, hit.point + hit.normal * 0.03f, hit.normal);
                UpdateWheelVisual(index, currentLength, steerDeg, compression);
            }
            else
            {
                _wheelCompressions[index] = 0f;
                _wheelLoads[index] = 0f;
                _lastSpringLengths[index] = restLength + springTravel;
                UpdateSkidAndSmoke(index, isFront, false, origin, Vector3.up);
                UpdateWheelVisual(index, restLength + springTravel, steerDeg, -springTravel);
            }
        }

        private void ApplyAntiRoll(int leftIdx, int rightIdx)
        {
            if (wheelAnchors[leftIdx] == null || wheelAnchors[rightIdx] == null) return;
            float diff = _wheelCompressions[leftIdx] - _wheelCompressions[rightIdx];
            float force = diff * antiRollForce * Mathf.Clamp(_rb.mass / defaultMass, 0.05f, 3f);
            _rb.AddForceAtPosition(-transform.up * force, wheelAnchors[leftIdx].position, ForceMode.Force);
            _rb.AddForceAtPosition(transform.up * force, wheelAnchors[rightIdx].position, ForceMode.Force);
        }

        private void UpdateWheelVisual(int index, float length, float steerDeg, float compression)
        {
            if (_hasKenneyWheels && _kenneyWheels[index] != null)
            {
                float invY = _kenneyWheels[index].parent != null && _kenneyWheels[index].parent.lossyScale.y > 0.001f
                    ? 1f / _kenneyWheels[index].parent.lossyScale.y
                    : 1f;
                float visualTravel = Mathf.Clamp(compression, -0.14f, 0.14f) * invY;
                _kenneyWheels[index].localPosition = _kenneyWheelBaseLocalPos[index] + Vector3.up * visualTravel;
                _kenneyWheels[index].localRotation = _kenneyWheelBaseLocalRot[index] * Quaternion.Euler(_wheelSpinDeg, steerDeg, 0f);
                return;
            }

            if (wheelVisuals == null || index >= wheelVisuals.Length || wheelVisuals[index] == null) return;
            Transform visual = wheelVisuals[index];
            Transform anchor = wheelAnchors[index];
            visual.position = anchor.position - transform.up * length;
            visual.localRotation = Quaternion.Euler(_wheelSpinDeg, steerDeg, 0f);
        }

        private void UpdateSkidAndSmoke(int index, bool isFront, bool skidding, Vector3 pos, Vector3 normal)
        {
            TrailRenderer tr = _skidTrails[index];
            if (tr != null)
            {
                if (skidding)
                {
                    tr.transform.position = pos;
                    tr.transform.rotation = Quaternion.LookRotation(normal);
                }
                tr.emitting = skidding;
            }

            if (!isFront)
            {
                int smokeIdx = index - 2;
                if (smokeIdx >= 0 && smokeIdx < _smokeSystems.Length && _smokeSystems[smokeIdx] != null)
                {
                    ParticleSystem ps = _smokeSystems[smokeIdx];
                    ps.transform.position = pos + Vector3.up * 0.08f;
                    var emission = ps.emission;
                    emission.rateOverTime = skidding ? 22f : 0f;
                }
            }
        }

        private void AutoBindKenneyWheels()
        {
            Transform vis = transform.Find("Sedan_Visual");
            if (vis == null) return;

            string[] names = { "wheel-front-left", "wheel-front-right", "wheel-back-left", "wheel-back-right" };
            int found = 0;
            Transform[] all = vis.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < 4; i++)
            {
                foreach (Transform t in all)
                {
                    if (t.name.ToLowerInvariant().Contains(names[i]))
                    {
                        _kenneyWheels[i] = t;
                        _kenneyWheelBaseLocalPos[i] = t.localPosition;
                        _kenneyWheelBaseLocalRot[i] = t.localRotation;
                        found++;
                        break;
                    }
                }
            }
            _hasKenneyWheels = found == 4;
        }

        private void BuildSkidMarksAndSmoke()
        {
            Shader unlit = Shader.Find("Sprites/Default");
            Material skidMat = new Material(unlit);
            skidMat.color = new Color(0.03f, 0.04f, 0.035f, 0.72f);

            GameObject fxRoot = new GameObject($"{name}_TireFX");
            for (int i = 0; i < 4; i++)
            {
                GameObject tObj = new GameObject($"SkidTrail_{i}");
                tObj.transform.SetParent(fxRoot.transform, false);
                TrailRenderer tr = tObj.AddComponent<TrailRenderer>();
                tr.material = skidMat;
                tr.time = skidLifetime;
                tr.minVertexDistance = 0.22f;
                tr.startWidth = skidWidth;
                tr.endWidth = skidWidth;
                tr.alignment = LineAlignment.TransformZ;
                tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                tr.receiveShadows = false;
                tr.emitting = false;

                Gradient g = new Gradient();
                g.SetKeys(
                    new[] { new GradientColorKey(new Color(0.03f, 0.04f, 0.035f), 0f), new GradientColorKey(new Color(0.03f, 0.04f, 0.035f), 1f) },
                    new[] { new GradientAlphaKey(0.75f, 0f), new GradientAlphaKey(0.65f, 0.6f), new GradientAlphaKey(0f, 1f) }
                );
                tr.colorGradient = g;
                _skidTrails[i] = tr;
            }

            // Lightweight rear tire smoke
            Material smokeMat = new Material(unlit);
            smokeMat.color = new Color(0.72f, 0.78f, 0.74f, 0.25f);
            for (int s = 0; s < 2; s++)
            {
                GameObject sObj = new GameObject($"TireSmoke_{s}");
                sObj.transform.SetParent(fxRoot.transform, false);
                ParticleSystem ps = sObj.AddComponent<ParticleSystem>();
                var main = ps.main;
                main.maxParticles = 36;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 0.9f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.6f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.35f, 0.65f);
                main.startColor = new Color(0.72f, 0.78f, 0.74f, 0.28f);
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.gravityModifier = -0.18f;

                var emission = ps.emission;
                emission.rateOverTime = 0f;

                var shape = ps.shape;
                shape.shapeType = ParticleSystemShapeType.Sphere;
                shape.radius = 0.16f;

                var sizeOverLife = ps.sizeOverLifetime;
                sizeOverLife.enabled = true;
                sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 2.6f));

                var colorOverLife = ps.colorOverLifetime;
                colorOverLife.enabled = true;
                Gradient sg = new Gradient();
                sg.SetKeys(
                    new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[] { new GradientAlphaKey(0.35f, 0f), new GradientAlphaKey(0f, 1f) }
                );
                colorOverLife.color = sg;

                var rend = ps.GetComponent<ParticleSystemRenderer>();
                rend.material = smokeMat;
                _smokeSystems[s] = ps;
            }
        }

        private void UpdateVehicleAudio(float udt)
        {
            bool paused = WebGLPointerLock.Instance != null && WebGLPointerLock.Instance.IsPaused;
            bool wHeld = _driverActive && !paused && Keyboard.current != null && (Keyboard.current.wKey.isPressed || Keyboard.current.upArrowKey.isPressed);
            bool sHeld = _driverActive && !paused && Keyboard.current != null && (Keyboard.current.sKey.isPressed || Keyboard.current.downArrowKey.isPressed);
            float throttleLoad = (wHeld || sHeld) ? 1f : 0f;
            float timePitch = Time.timeScale < 0.9f ? 0.65f : 1f;

            // Smooth engine RPM responsive to actual W/S load + gear curve
            float rpmPitch = Mathf.Lerp(0.68f, 1.95f, _engineRpm) * timePitch;

            if (_engineAudio != null)
            {
                float idleVol = (_driverActive && !paused) ? Mathf.Lerp(0.14f, 0.24f, _engineRpm) : 0f;
                _engineAudio.volume = Mathf.Lerp(_engineAudio.volume, idleVol, udt * 6f);
                _engineAudio.pitch = Mathf.Lerp(_engineAudio.pitch, rpmPitch, udt * 10f);
            }

            // Throaty exhaust/intake growl fades in ONLY under throttle (drops naturally when coasting!)
            if (_engineLoadAudio != null)
            {
                float loadVol = (_driverActive && !paused) ? throttleLoad * Mathf.Lerp(0.12f, 0.28f, _engineRpm) : 0f;
                _engineLoadAudio.volume = Mathf.Lerp(_engineLoadAudio.volume, loadVol, udt * (throttleLoad > 0.5f ? 9f : 5f));
                _engineLoadAudio.pitch = Mathf.Lerp(_engineLoadAudio.pitch, rpmPitch * 1.12f, udt * 10f);
            }

            // Keep road rolling bed subtle when using real recorded engine/skid loops
            if (_roadAudio != null)
            {
                _roadAudio.volume = 0f;
            }

            // Read actual WheelCollider slip when Saarg WheelVehicle is active
            float skidLevel = 0f;
            if (_driverActive && !paused)
            {
                if (_saargVehicle != null && _saargWheels != null)
                {
                    if (_saargVehicle.Drift && SpeedKmh > 12f) skidLevel = 0.72f;
                    foreach (WheelCollider wc in _saargWheels)
                    {
                        if (wc != null && wc.isGrounded && wc.GetGroundHit(out WheelHit hit))
                        {
                            float slip = Mathf.Max(Mathf.Abs(hit.sidewaysSlip) - 0.52f, Mathf.Abs(hit.forwardSlip) - 0.78f);
                            if (slip > 0f) skidLevel = Mathf.Max(skidLevel, Mathf.Clamp01(slip * 1.6f));
                        }
                    }
                }
                else if (_groundedWheels >= 2)
                {
                    skidLevel = Mathf.Clamp01((_maxLateralSlip - 3.6f) / 7.5f);
                }
            }

            if (_skidAudio != null)
            {
                _skidAudio.volume = Mathf.Lerp(_skidAudio.volume, skidLevel * 0.22f, udt * 14f);
                _skidAudio.pitch = Mathf.Lerp(0.92f, 1.22f, skidLevel) * timePitch;
            }
        }

        private void OnCollisionEnter(Collision collision)
        {
            float impactSpeed = _preFixedVelocity.magnitude;
            if (impactSpeed < 2.8f) return;

            NPCStateMachine npc = collision.collider.GetComponentInParent<NPCStateMachine>();
            if (npc == null) return;

            float now = Time.unscaledTime;
            if (_hitCooldowns.TryGetValue(npc, out float lastHit) && now - lastHit < 0.65f) return;
            _hitCooldowns[npc] = now;

            Vector3 hitPoint = collision.contactCount > 0 ? collision.GetContact(0).point : npc.transform.position + Vector3.up * 0.7f;
            Vector3 moveDir = _preFixedVelocity.normalized;
            Vector3 sideScatter = npc.transform.position - transform.position;
            sideScatter.y = 0f;
            if (sideScatter.sqrMagnitude > 0.01f) sideScatter.Normalize();

            float upwardPop = Mathf.Clamp(impactSpeed * 0.44f, 2.8f, 9.0f);
            Vector3 launchVel = moveDir * (impactSpeed * 1.18f) + sideScatter * 2.5f + Vector3.up * upwardPop;
            npc.ApplyForceKnockback(launchVel, 3.0f, hitPoint);

            _rb.linearVelocity = _preFixedVelocity * 0.93f;

            if (_impactAudio != null && _thudClip != null)
            {
                _impactAudio.volume = Mathf.Clamp01(impactSpeed / 18f) * 0.55f;
                _impactAudio.PlayOneShot(_thudClip);
            }

            AnomalySystem.Instance?.AddTrace(6f, hitPoint);
            GameEvents.RaiseGlitchBurstRequested(0.2f, 0.1f);
        }

        private void SetupAudio()
        {
            const int sr = 22050;

            _impactAudio = gameObject.AddComponent<AudioSource>();
            _impactAudio.playOnAwake = false;
            _impactAudio.spatialBlend = 0.65f;

            _thudClip = impactOverride != null ? impactOverride : CreateFallbackThud(sr);
            _doorSlamClip = doorSlamOverride != null ? doorSlamOverride : CreateFallbackDoor(sr);

            _engineAudio = CreateLoopSource(0.45f);
            if (engineIdleClip != null) { _engineAudio.clip = engineIdleClip; _engineAudio.Play(); }

            _engineLoadAudio = CreateLoopSource(0.4f);
            if (engineLoadClip != null) { _engineLoadAudio.clip = engineLoadClip; _engineLoadAudio.Play(); }
            else if (engineIdleClip != null) { _engineLoadAudio.clip = engineIdleClip; _engineLoadAudio.Play(); }

            _roadAudio = CreateLoopSource(0.5f);
            if (skidLoopClip != null)
            {
                _roadAudio.clip = skidLoopClip;
                _roadAudio.pitch = 0.35f;
                _roadAudio.Play();
            }

            _skidAudio = CreateLoopSource(0.55f);
            if (skidLoopClip != null) { _skidAudio.clip = skidLoopClip; _skidAudio.Play(); }
        }

        private static AudioClip CreateFallbackThud(int sr)
        {
            int tCount = Mathf.CeilToInt(sr * 0.14f);
            float[] tData = new float[tCount];
            for (int i = 0; i < tCount; i++)
            {
                float t = (float)i / sr;
                float norm = t / 0.14f;
                tData[i] = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(120f, 38f, norm) * t) * Mathf.Pow(1f - norm, 2.6f) * 0.7f;
            }
            AudioClip c = AudioClip.Create("CarImpactThud", tCount, 1, sr, false);
            c.SetData(tData, 0);
            return c;
        }

        private static AudioClip CreateFallbackDoor(int sr)
        {
            int dCount = Mathf.CeilToInt(sr * 0.15f);
            float[] dData = new float[dCount];
            for (int i = 0; i < dCount; i++)
            {
                float t = (float)i / sr;
                float norm = t / 0.15f;
                dData[i] = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(105f, 36f, norm) * t) * Mathf.Pow(1f - norm, 3.2f) * 0.75f;
            }
            AudioClip c = AudioClip.Create("CarDoorSlam", dCount, 1, sr, false);
            c.SetData(dData, 0);
            return c;
        }

        private AudioSource CreateLoopSource(float spatialBlend)
        {
            AudioSource src = gameObject.AddComponent<AudioSource>();
            src.loop = true;
            src.playOnAwake = true;
            src.spatialBlend = spatialBlend;
            src.volume = 0f;
            return src;
        }

        private static void AssignLoopClip(AudioSource src, string clipName, float[] data, int sampleRate)
        {
            AudioClip clip = AudioClip.Create(clipName, data.Length, 1, sampleRate, false);
            clip.SetData(data, 0);
            src.clip = clip;
            src.Play();
        }
    }
}
