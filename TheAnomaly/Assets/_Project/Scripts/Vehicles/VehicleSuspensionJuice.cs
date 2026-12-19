using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using VehicleBehaviour;

namespace TheAnomaly.Vehicles
{
    /// <summary>
    /// Enhances Saarg WheelVehicle with tangible GTA IV suspension weight transfer
    /// (brake nose-dive, acceleration squat, corner body roll) and working brake lights.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    [RequireComponent(typeof(WheelVehicle))]
    public class VehicleSuspensionJuice : MonoBehaviour
    {
        [Header("GTA IV Weight Transfer")]
        [SerializeField] private float accelSquatTorque = 2400f;
        [SerializeField] private float brakeDiveTorque = 3800f;
        [SerializeField] private float cornerRollTorque = 2100f;
        [SerializeField] private float speedSteerReduction = 0.38f; // Keeps front tires near peak grip (~22 deg at highway speed)
        [SerializeField] private float maxSteerAngleLow = 36f;

        private Rigidbody _rb;
        private WheelVehicle _wv;
        private readonly List<Renderer> _tailLightRenderers = new List<Renderer>();
        private Material _brakeLitMat;
        private readonly Dictionary<Renderer, Material[]> _origTailMats = new Dictionary<Renderer, Material[]>();
        private bool _brakesWereLit;

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _wv = GetComponent<WheelVehicle>();
        }

        private void Start()
        {
            CacheTailLights();
        }

        private void FixedUpdate()
        {
            if (_wv == null || _rb == null || !_wv.IsPlayer) return;

            float speedKmh = _wv.Speed;
            float absSpeed = Mathf.Abs(speedKmh);
            float speedNorm = Mathf.Clamp01(absSpeed / 120f);

            // Speed-sensitive steering angle for weighty GTA IV stability at speed
            _wv.SteerAngle = Mathf.Lerp(maxSteerAngleLow, maxSteerAngleLow * (1f - speedSteerReduction), speedNorm);

            Keyboard kb = Keyboard.current;
            float throttle = 0f;
            float steer = 0f;
            bool handbrake = false;
            if (kb != null)
            {
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) throttle += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) throttle -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) steer += 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) steer -= 1f;
                handbrake = kb.spaceKey.isPressed;
            }

            bool isBraking = (throttle < -0.1f && speedKmh > 2f) || (throttle > 0.1f && speedKmh < -2f) || (handbrake && absSpeed > 3f);

            if (_wv.IsGrounded)
            {
                // Nose dive on braking, rear squat on acceleration
                if (isBraking)
                {
                    _rb.AddRelativeTorque(Vector3.right * (brakeDiveTorque * Mathf.Sign(speedKmh)), ForceMode.Force);
                }
                else if (Mathf.Abs(throttle) > 0.1f)
                {
                    _rb.AddRelativeTorque(Vector3.right * (-throttle * accelSquatTorque), ForceMode.Force);
                }

                // Soft outward body roll + strong responsive high-speed turn-in while actively holding A/D
                if (Mathf.Abs(steer) > 0.1f && absSpeed > 8f)
                {
                    float rollFactor = Mathf.Clamp01(absSpeed / 55f);
                    _rb.AddRelativeTorque(Vector3.forward * (steer * cornerRollTorque * rollFactor), ForceMode.Force);

                    // Yaw turn-in torque + subtle inward cornering bite so the car actually carves corners at speed
                    float speedT = Mathf.Clamp01((absSpeed - 10f) / 75f);
                    float dirSign = Mathf.Sign(speedKmh);
                    float yawAssist = Mathf.Lerp(1200f, 6800f, speedT);
                    _rb.AddRelativeTorque(Vector3.up * (steer * dirSign * yawAssist), ForceMode.Force);

                    if (!_wv.Drift && absSpeed > 22f)
                    {
                        float speedMs = absSpeed / 3.6f;
                        // Gentle centripetal acceleration inward (eliminates heavy WheelCollider understeer)
                        float inwardAccel = steer * dirSign * Mathf.Clamp(speedMs * 0.26f, 0f, 7.5f);
                        _rb.AddForce(transform.right * inwardAccel, ForceMode.Acceleration);
                    }
                }
            }

            UpdateBrakeLights(isBraking);
        }

        private void CacheTailLights()
        {
            Transform vis = transform.Find("Sedan_Visual");
            if (vis == null) return;

            foreach (Renderer r in vis.GetComponentsInChildren<Renderer>(true))
            {
                foreach (Material m in r.sharedMaterials)
                {
                    if (m == null) continue;
                    string n = m.name.ToLowerInvariant();
                    if (n.Contains("tail") || n.Contains("brake") || n.Contains("rearlight") || n.Contains("stop"))
                    {
                        _tailLightRenderers.Add(r);
                        _origTailMats[r] = r.sharedMaterials;
                        break;
                    }
                }
            }

            if (_tailLightRenderers.Count > 0)
            {
                _brakeLitMat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                Color red = new Color(1f, 0.1f, 0.12f, 1f);
                _brakeLitMat.SetColor("_BaseColor", red);
                _brakeLitMat.EnableKeyword("_EMISSION");
                _brakeLitMat.SetColor("_EmissionColor", red * 3.5f);
            }
        }

        private void UpdateBrakeLights(bool lit)
        {
            if (lit == _brakesWereLit || _tailLightRenderers.Count == 0) return;
            _brakesWereLit = lit;

            foreach (Renderer r in _tailLightRenderers)
            {
                if (r == null || !_origTailMats.TryGetValue(r, out Material[] orig)) continue;
                if (!lit)
                {
                    r.sharedMaterials = orig;
                }
                else
                {
                    Material[] copy = new Material[orig.Length];
                    for (int i = 0; i < orig.Length; i++)
                    {
                        string n = orig[i] != null ? orig[i].name.ToLowerInvariant() : string.Empty;
                        copy[i] = (n.Contains("tail") || n.Contains("brake") || n.Contains("rearlight") || n.Contains("stop"))
                            ? _brakeLitMat
                            : orig[i];
                    }
                    r.sharedMaterials = copy;
                }
            }
        }
    }
}
