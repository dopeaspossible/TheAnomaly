/*
 * This code is part of Arcade Car Physics for Unity by Saarg (2018)
 * 
 * This is distributed under the MIT Licence (see LICENSE.md for details)
 */

using TheAnomaly.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace VehicleBehaviour {
    [RequireComponent(typeof(Rigidbody))]
    public class WheelVehicle : MonoBehaviour {
        
        [Header("Inputs")]
    #if MULTIOSCONTROLS
        [SerializeField] PlayerNumber playerId;
    #endif
        // If isPlayer is false inputs are ignored
        [SerializeField] bool isPlayer = true;
        public bool IsPlayer { get => isPlayer;
            set => isPlayer = value;
        } 

        // Input names to read using GetAxis
        [SerializeField] internal VehicleInputs m_Inputs;
        string throttleInput => m_Inputs.ThrottleInput;
        string brakeInput => m_Inputs.BrakeInput;
        string turnInput => m_Inputs.TurnInput;
        string jumpInput => m_Inputs.JumpInput;
        string driftInput => m_Inputs.DriftInput;
	    string boostInput => m_Inputs.BoostInput;
        
        /* 
         *  Turn input curve: x real input, y value used
         *  My advice (-1, -1) tangent x, (0, 0) tangent 0 and (1, 1) tangent x
         */
        [SerializeField] AnimationCurve turnInputCurve = AnimationCurve.Linear(-1.0f, -1.0f, 1.0f, 1.0f);

        [Header("Wheels")]
        [SerializeField] WheelCollider[] driveWheel = new WheelCollider[0];
        public WheelCollider[] DriveWheel => driveWheel;
        [SerializeField] WheelCollider[] turnWheel = new WheelCollider[0];

        public WheelCollider[] TurnWheel => turnWheel;

        // This code checks if the car is grounded only when needed and the data is old enough
        bool isGrounded = false;
        int lastGroundCheck = 0;
        public bool IsGrounded { get {
            if (lastGroundCheck == Time.frameCount)
                return isGrounded;

            lastGroundCheck = Time.frameCount;
            isGrounded = true;
            foreach (WheelCollider wheel in wheels)
            {
                if (!wheel.gameObject.activeSelf || !wheel.isGrounded)
                    isGrounded = false;
            }
            return isGrounded;
        }}

        [Header("Behaviour")]
        /*
         *  Motor torque represent the torque sent to the wheels by the motor with x: speed in km/h and y: torque
         *  The curve should start at x=0 and y>0 and should end with x>topspeed and y<0
         *  The higher the torque the faster it accelerate
         *  the longer the curve the faster it gets
         */
        [SerializeField] AnimationCurve motorTorque = new AnimationCurve(new Keyframe(0, 200), new Keyframe(50, 300), new Keyframe(200, 0));

        // Differential gearing ratio
        [Range(2, 16)]
        [SerializeField] float diffGearing = 4.0f;
        public float DiffGearing { get => diffGearing;
            set => diffGearing = value;
        }

        // Basicaly how hard it brakes
        [SerializeField] float brakeForce = 1500.0f;
        public float BrakeForce { get => brakeForce;
            set => brakeForce = value;
        }

        // Max steering hangle, usualy higher for drift car
        [Range(0f, 50.0f)]
        [SerializeField] float steerAngle = 30.0f;
        public float SteerAngle { get => steerAngle;
            set => steerAngle = Mathf.Clamp(value, 0.0f, 50.0f);
        }

        // The value used in the steering Lerp, 1 is instant (Strong power steering), and 0 is not turning at all
        [Range(0.001f, 1.0f)]
        [SerializeField] float steerSpeed = 0.2f;
        public float SteerSpeed { get => steerSpeed;
            set => steerSpeed = Mathf.Clamp(value, 0.001f, 1.0f);
        }

        // How hight do you want to jump?
        [Range(1f, 1.5f)]
        [SerializeField] float jumpVel = 1.3f;
        public float JumpVel { get => jumpVel;
            set => jumpVel = Mathf.Clamp(value, 1.0f, 1.5f);
        }

        // How hard do you want to drift?
        [Range(0.0f, 2f)]
        [SerializeField] float driftIntensity = 1f;
        public float DriftIntensity { get => driftIntensity;
            set => driftIntensity = Mathf.Clamp(value, 0.0f, 2.0f);
        }

        // Reset Values
        Vector3 spawnPosition;
        Quaternion spawnRotation;

        /*
         *  The center of mass is set at the start and changes the car behavior A LOT
         *  I recomment having it between the center of the wheels and the bottom of the car's body
         *  Move it a bit to the from or bottom according to where the engine is
         */
        [SerializeField] Transform centerOfMass = null;

        // Force aplied downwards on the car, proportional to the car speed
        [Range(0.5f, 10f)]
        [SerializeField] float downforce = 1.0f;

        public float Downforce
        {
            get => downforce;
            set => downforce = Mathf.Clamp(value, 0, 5);
        }     

        // When IsPlayer is false you can use this to control the steering
        float steering;
        public float Steering { get => steering;
            set => steering = Mathf.Clamp(value, -1f, 1f);
        } 

        // When IsPlayer is false you can use this to control the throttle
        float throttle;
        public float Throttle { get => throttle;
            set => throttle = Mathf.Clamp(value, -1f, 1f);
        } 

        // Like your own car handbrake, if it's true the car will not move
        [SerializeField] bool handbrake;
        public bool Handbrake { get => handbrake;
            set => handbrake = value;
        } 
        
        // Use this to disable drifting
        [HideInInspector] public bool allowDrift = true;
        bool drift;
        public bool Drift { get => drift;
            set => drift = value;
        }         

        // Use this to read the current car speed (you'll need this to make a speedometer)
        [SerializeField] float speed = 0.0f;
        public float Speed => speed;

        [Header("Particles")]
        // Exhaust fumes
        [SerializeField] ParticleSystem[] gasParticles = new ParticleSystem[0];

        [Header("Boost")]
        // Disable boost
        [HideInInspector] public bool allowBoost = true;

        // Maximum boost available
        [SerializeField] float maxBoost = 10f;
        public float MaxBoost { get => maxBoost;
            set => maxBoost = value;
        }

        // Current boost available
        [SerializeField] float boost = 10f;
        public float Boost { get => boost;
            set => boost = Mathf.Clamp(value, 0f, maxBoost);
        }

        // Regen boostRegen per second until it's back to maxBoost
        [Range(0f, 1f)]
        [SerializeField] float boostRegen = 0.2f;
        public float BoostRegen { get => boostRegen;
            set => boostRegen = Mathf.Clamp01(value);
        }

        /*
         *  The force applied to the car when boosting
         *  NOTE: the boost does not care if the car is grounded or not
         */
        [SerializeField] float boostForce = 5000;
        public float BoostForce { get => boostForce;
            set => boostForce = value;
        }

        // Use this to boost when IsPlayer is set to false
        public bool boosting = false;
        // Use this to jump when IsPlayer is set to false
        public bool jumping = false;

        // Boost particles and sound
        [SerializeField] ParticleSystem[] boostParticles = new ParticleSystem[0];
        [SerializeField] AudioClip boostClip = default;
        [SerializeField] AudioSource boostSource = default;
        
        // Private variables set at the start
        Rigidbody rb = default;
        internal WheelCollider[] wheels = new WheelCollider[0];

        // Init rigidbody, center of mass, wheels and more
        void Start() {
#if MULTIOSCONTROLS
            Debug.Log("[ACP] Using MultiOSControls");
#endif
            if (boostClip != null) {
                boostSource.clip = boostClip;
            }

		    boost = maxBoost;

            rb = GetComponent<Rigidbody>();
            spawnPosition = transform.position;
            spawnRotation = transform.rotation;

            if (rb != null && centerOfMass != null)
            {
                rb.centerOfMass = centerOfMass.localPosition;
            }

            wheels = GetComponentsInChildren<WheelCollider>();

            // Set the motor torque to a non null value because 0 means the wheels won't turn no matter what
            rb.angularDamping = 0.95f;
            foreach (WheelCollider wheel in wheels)
            {
                wheel.motorTorque = 0.0001f;
                // Raise forward friction asymptote & stiffness so RWD tires hook up instead of spinning uselessly
                WheelFrictionCurve fwd = wheel.forwardFriction;
                fwd.extremumValue = 1.35f;
                fwd.asymptoteValue = 0.95f;
                fwd.stiffness = 2.6f;
                wheel.forwardFriction = fwd;

                // High-bite balanced sideways grip (stronger front bite prevents highway understeer,
                // high rear grip keeps it planted unless holding [Space] to drift)
                bool isFront = System.Array.IndexOf(turnWheel, wheel) >= 0;
                WheelFrictionCurve side = wheel.sidewaysFriction;
                side.extremumSlip = isFront ? 0.36f : 0.30f;
                side.extremumValue = isFront ? 1.25f : 1.15f;
                side.asymptoteSlip = isFront ? 0.72f : 0.62f;
                side.asymptoteValue = isFront ? 1.02f : 0.94f;
                side.stiffness = isFront ? 2.05f : 1.82f;
                wheel.sidewaysFriction = side;
            }
        }

        // Visual feedbacks and boost regen
        void Update()
        {
            foreach (ParticleSystem gasParticle in gasParticles)
            {
                gasParticle.Play();
                ParticleSystem.EmissionModule em = gasParticle.emission;
                em.rateOverTime = handbrake ? 0 : Mathf.Lerp(em.rateOverTime.constant, Mathf.Clamp(150.0f * throttle, 30.0f, 100.0f), 0.1f);
            }

            if (isPlayer && allowBoost) {
                boost += Time.deltaTime * boostRegen;
                if (boost > maxBoost) { boost = maxBoost; }
            }
        }
        
        // Update everything
        void FixedUpdate () {
            // Mesure current speed
            speed = transform.InverseTransformDirection(rb.linearVelocity).z * 3.6f;

            // Get all the inputs!
            bool paused = WebGLPointerLock.Instance != null && (WebGLPointerLock.Instance.IsPaused || !WebGLPointerLock.Instance.IsGameplayActive);
            if (isPlayer && !paused) {
                Keyboard kb = Keyboard.current;
                float accel = (kb != null && (kb.wKey.isPressed || kb.upArrowKey.isPressed)) ? 1f : 0f;
                float brake = (kb != null && (kb.sKey.isPressed || kb.downArrowKey.isPressed)) ? 1f : 0f;
                float steer = 0f;
                if (kb != null && (kb.dKey.isPressed || kb.rightArrowKey.isPressed)) steer += 1f;
                if (kb != null && (kb.aKey.isPressed || kb.leftArrowKey.isPressed)) steer -= 1f;

                throttle = accel - brake;
                boosting = allowBoost && kb != null && kb.leftShiftKey.isPressed;
                steering = turnInputCurve.Evaluate(steer) * steerAngle;
                bool spaceHeld = kb != null && kb.spaceKey.isPressed;
                drift = spaceHeld && rb.linearVelocity.sqrMagnitude > 25f;
                handbrake = spaceHeld && rb.linearVelocity.sqrMagnitude <= 25f;
                jumping = false;
            } else {
                throttle = 0f;
                steering = 0f;
                drift = false;
                boosting = false;
                jumping = false;
            }

            // Direction (crisp turn-in, snappy self-centering when letting go of A/D — timestep independent)
            float steerRatePerSec = Mathf.Abs(steering) < 0.5f ? 18.0f : 12.5f;
            float steerT = 1f - Mathf.Exp(-steerRatePerSec * Time.fixedDeltaTime);
            foreach (WheelCollider wheel in turnWheel)
            {
                wheel.steerAngle = Mathf.Lerp(wheel.steerAngle, steering, steerT);
            }

            // Dynamic rear grip: brief lively launch slip at full throttle from a standstill,
            // planted & stable during normal driving, loose when holding [Space] to drift.
            bool hardLaunch = isPlayer && !paused && throttle > 0.85f && speed > -2f && speed < 24f && IsGrounded;
            foreach (WheelCollider wheel in driveWheel)
            {
                if (System.Array.IndexOf(turnWheel, wheel) >= 0) continue;
                WheelFrictionCurve side = wheel.sidewaysFriction;
                float targetSideStiff = (drift || handbrake) ? 0.82f : (hardLaunch ? 1.24f : 1.82f);
                if (Mathf.Abs(side.stiffness - targetSideStiff) > 0.005f)
                {
                    side.stiffness = Mathf.Lerp(side.stiffness, targetSideStiff, Time.fixedDeltaTime * 12f);
                    wheel.sidewaysFriction = side;
                }

                WheelFrictionCurve fwd = wheel.forwardFriction;
                float targetFwdStiff = hardLaunch ? 1.75f : 2.60f;
                if (Mathf.Abs(fwd.stiffness - targetFwdStiff) > 0.005f)
                {
                    fwd.stiffness = Mathf.Lerp(fwd.stiffness, targetFwdStiff, Time.fixedDeltaTime * 10f);
                    wheel.forwardFriction = fwd;
                }
            }

            // Electronic Stability Control (ESC): stops unwanted 180-degree spinouts when letting off keys
            if (IsGrounded && !drift && Mathf.Abs(steering) < 0.5f)
            {
                Vector3 av = rb.angularVelocity;
                av.y = Mathf.MoveTowards(av.y, 0f, 9.0f * Time.fixedDeltaTime);
                rb.angularVelocity = av;
            }

            foreach (WheelCollider wheel in wheels)
            {
                wheel.motorTorque = 0.0001f;
                wheel.brakeTorque = 0;
            }

            // Handbrake
            if (handbrake)
            {
                foreach (WheelCollider wheel in wheels)
                {
                    wheel.motorTorque = 0f;
                    wheel.brakeTorque = brakeForce;
                    wheel.wheelDampingRate = 10f;
                }
            }
            else if (throttle != 0 && (Mathf.Abs(speed) < 4 || Mathf.Sign(speed) == Mathf.Sign(throttle)))
            {
                bool anyDriveGrounded = false;
                foreach (WheelCollider wheel in wheels) wheel.wheelDampingRate = 1.2f;
                float launchTorque = hardLaunch ? 1050f : 650f;
                foreach (WheelCollider wheel in driveWheel)
                {
                    wheel.motorTorque = throttle * launchTorque; // Crisp launch chirp without runaway 3000 RPM spin
                    if (wheel.isGrounded) anyDriveGrounded = true;
                }

                // Direct punchy RWD acceleration assist ONLY while W/S is actively held and rear tires are grounded
                if (anyDriveGrounded)
                {
                    float absSpd = Mathf.Abs(speed);
                    float topKmh = throttle > 0f ? 175f : 48f;
                    if (absSpd < topKmh)
                    {
                        float speedFactor = 1f - Mathf.Clamp01(absSpd / topKmh) * 0.65f;
                        float accel = (throttle > 0f ? 14.5f : 8.5f) * speedFactor;
                        rb.AddForce(transform.forward * (throttle * accel), ForceMode.Acceleration);
                    }
                }
            }
            else if (throttle != 0)
            {
                foreach (WheelCollider wheel in wheels)
                {
                    wheel.motorTorque = 0f;
                    wheel.brakeTorque = Mathf.Abs(throttle) * brakeForce;
                    wheel.wheelDampingRate = 12f;
                }
            }
            else
            {
                // Natural coasting: cut gas & flywheel spin cleanly, then slow only via real rolling resistance,
                // aerodynamic drag (scaled by mass & v^2), and light in-gear engine braking (no sudden braking jerk).
                float absSpdKmh = Mathf.Abs(speed);
                float tinyCreepHold = absSpdKmh < 1.2f ? 120f : 0f;
                foreach (WheelCollider wheel in wheels)
                {
                    wheel.motorTorque = 0f;
                    wheel.brakeTorque = tinyCreepHold;
                    wheel.wheelDampingRate = 2.5f; // Prevents excess RPM creep without braking the coast
                }

                if (IsGrounded && absSpdKmh >= 1.2f)
                {
                    Vector3 v = rb.linearVelocity;
                    Vector3 horiz = new Vector3(v.x, 0f, v.z);
                    float speedMs = horiz.magnitude;
                    float mass = Mathf.Max(100f, rb.mass);

                    // Rolling resistance (Crr = 0.018) + aero drag (0.5 * rho * Cd * A * v^2) + gentle engine braking
                    float rollingForce = 0.018f * mass * 9.81f;
                    float aeroForce = 0.46f * speedMs * speedMs;
                    float engineBrakeForce = 0.42f * mass;
                    float totalDecel = (rollingForce + aeroForce + engineBrakeForce) / mass;

                    horiz = Vector3.MoveTowards(horiz, Vector3.zero, totalDecel * Time.fixedDeltaTime);
                    rb.linearVelocity = new Vector3(horiz.x, v.y, horiz.z);
                }
            }

            // Jump
            if (jumping && isPlayer) {
                if (!IsGrounded)
                    return;
                
                rb.linearVelocity += transform.up * jumpVel;
            }

            // Boost
            if (boosting && allowBoost && boost > 0.1f) {
                rb.AddForce(transform.forward * boostForce);

                boost -= Time.fixedDeltaTime;
                if (boost < 0f) { boost = 0f; }

                if (boostParticles.Length > 0 && !boostParticles[0].isPlaying) {
                    foreach (ParticleSystem boostParticle in boostParticles) {
                        boostParticle.Play();
                    }
                }

                if (boostSource != null && !boostSource.isPlaying) {
                    boostSource.Play();
                }
            } else {
                if (boostParticles.Length > 0 && boostParticles[0].isPlaying) {
                    foreach (ParticleSystem boostParticle in boostParticles) {
                        boostParticle.Stop();
                    }
                }

                if (boostSource != null && boostSource.isPlaying) {
                    boostSource.Stop();
                }
            }

            // Drift
            if (drift && allowDrift) {
                Vector3 driftForce = -transform.right;
                driftForce.y = 0.0f;
                driftForce.Normalize();

                if (steering != 0)
                    driftForce *= rb.mass * speed/7f * throttle * steering/steerAngle;
                Vector3 driftTorque = transform.up * 0.042f * steering / Mathf.Max(1f, steerAngle);


                rb.AddForce(driftForce * driftIntensity, ForceMode.Force);
                rb.AddTorque(driftTorque * driftIntensity, ForceMode.VelocityChange);
            }
            
            // Downforce
            rb.AddForce(-transform.up * speed * downforce);
        }

        // Reposition the car to the start position
        public void ResetPos() {
            transform.position = spawnPosition;
            transform.rotation = spawnRotation;

            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }

        public void ToogleHandbrake(bool h)
        {
            handbrake = h;
        }

        // MULTIOSCONTROLS is another package I'm working on ignore it I don't know if it will get a release.
#if MULTIOSCONTROLS
        private static MultiOSControls _controls;
#endif

        // Use this method if you want to use your own input manager
        private float GetInput(string input) {
#if MULTIOSCONTROLS
        return MultiOSControls.GetValue(input, playerId);
#else
        return 0f;
#endif
        }
    }
}
