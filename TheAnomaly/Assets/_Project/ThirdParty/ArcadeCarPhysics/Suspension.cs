/*
 * Based on Arcade Car Physics Suspension for Unity by Saarg (2018), MIT Licence.
 * Upgraded for Unity 6 RWD realism:
 * - Preserves Blender/FBX wheel bind-pose axis so wheels spin true around the car's axle (zero wobble)
 * - Driven (rear) wheels spin from engine/WheelCollider RPM + throttle wheelspin (and lock on handbrake)
 * - Free-rolling (front) wheels spin strictly from the car's actual ground rolling speed + steerAngle
 * - Smooth LateUpdate suspension bounce matching WheelCollider.GetWorldPose
 */
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;

namespace VehicleBehaviour
{
    [DefaultExecutionOrder(-50)]
    [RequireComponent(typeof(WheelCollider))]
    public class Suspension : MonoBehaviour
    {
        // On RWD setup, rear wheels have cancelSteerAngle = true (driven, non-steering)
        public bool cancelSteerAngle = false;
        [FormerlySerializedAs("_wheelModel")]
        public GameObject wheelModel;
        public Vector3 localRotOffset;

        private WheelCollider _wc;
        private WheelVehicle _vehicle;
        private Rigidbody _carRb;
        private Transform _carRoot;
        private Quaternion _bindRelativeRot = Quaternion.identity;
        private Vector3 _axleRestLocalPos;
        private float _smoothedLocalY;
        private float _spinAngleDeg;
        private bool _initialized;

        private void Start()
        {
            _wc = GetComponent<WheelCollider>();
            _vehicle = GetComponentInParent<WheelVehicle>();
            _carRb = GetComponentInParent<Rigidbody>();
            _carRoot = _vehicle != null ? _vehicle.transform : transform.root;

            if (wheelModel != null && _carRoot != null && _wc != null)
            {
                // Capture the exact initial mesh orientation and axle X/Z relative to the car chassis
                _bindRelativeRot = Quaternion.Inverse(_carRoot.rotation) * wheelModel.transform.rotation;
                _axleRestLocalPos = _carRoot.InverseTransformPoint(_wc.transform.TransformPoint(_wc.center));
                _smoothedLocalY = _carRoot.InverseTransformPoint(wheelModel.transform.position).y;
                _initialized = true;
            }
        }

        private void LateUpdate()
        {
            if (!_initialized || wheelModel == null || _wc == null || _carRoot == null)
            {
                return;
            }

            float dt = Time.deltaTime;
            if (dt > 0.00001f)
            {
                bool isRearDriven = cancelSteerAngle;
                float forwardSpeed = _carRb != null ? Vector3.Dot(_carRb.linearVelocity, _carRoot.forward) : 0f;
                float roadSpinDegPerSec = (forwardSpeed / Mathf.Max(0.1f, _wc.radius)) * Mathf.Rad2Deg;

                bool spaceHeld = _vehicle != null && _vehicle.IsPlayer && Keyboard.current != null && Keyboard.current.spaceKey.isPressed;
                bool wHeld = _vehicle != null && _vehicle.IsPlayer && Keyboard.current != null && (Keyboard.current.wKey.isPressed || Keyboard.current.upArrowKey.isPressed);
                bool sHeld = _vehicle != null && _vehicle.IsPlayer && Keyboard.current != null && (Keyboard.current.sKey.isPressed || Keyboard.current.downArrowKey.isPressed);

                if (isRearDriven)
                {
                    // Rear wheels: driven by engine (spin faster on hard launch/drift, lock on handbrake)
                    if (spaceHeld && !_vehicle.Drift)
                    {
                        // Locked handbrake
                    }
                    else if (_vehicle != null && _vehicle.Drift)
                    {
                        // Spinning rear tires during power drift
                        _spinAngleDeg += (wHeld ? roadSpinDegPerSec * 1.45f + 420f : 0f) * dt;
                    }
                    else
                    {
                        float wcSpinDegPerSec = _wc.rpm * 6f; // 1 RPM = 6 deg/sec
                        // Blend WheelCollider RPM with road speed + slight launch wheelspin when mashing W
                        float launchSlip = (wHeld && Mathf.Abs(forwardSpeed) < 12f) ? 280f : 0f;
                        float revSlip = (sHeld && forwardSpeed < 0.5f && Mathf.Abs(forwardSpeed) < 6f) ? -180f : 0f;
                        float drivenSpin = Mathf.Abs(wcSpinDegPerSec) > 5f ? Mathf.Lerp(roadSpinDegPerSec, wcSpinDegPerSec, 0.55f) : roadSpinDegPerSec;
                        _spinAngleDeg += (drivenSpin + launchSlip + revSlip) * dt;
                    }
                }
                else
                {
                    // Front wheels: free-rolling strictly from car's ground movement (or locked under heavy braking)
                    bool hardBrakeLock = sHeld && forwardSpeed > 4f && _wc.brakeTorque > 2000f;
                    if (!hardBrakeLock && _wc.isGrounded)
                    {
                        _spinAngleDeg += roadSpinDegPerSec * dt;
                    }
                    else if (!_wc.isGrounded)
                    {
                        // Freewheel slowly when airborne
                        _spinAngleDeg += roadSpinDegPerSec * 0.65f * dt;
                    }
                }

                _spinAngleDeg = Mathf.Repeat(_spinAngleDeg, 360f);
            }

            // Keep wheel X/Z strictly locked to the car's exact axle in local chassis space
            // so it can never drift forward/backward or shake off the hub, and apply only vertical suspension travel.
            _wc.GetWorldPose(out Vector3 worldPos, out _);
            float targetLocalY = _carRoot.InverseTransformPoint(worldPos).y;
            if (dt > 0.00001f)
            {
                _smoothedLocalY = Mathf.Lerp(_smoothedLocalY, targetLocalY, 1f - Mathf.Exp(-30f * dt));
            }
            else
            {
                _smoothedLocalY = targetLocalY;
            }
            wheelModel.transform.position = _carRoot.TransformPoint(new Vector3(_axleRestLocalPos.x, _smoothedLocalY, _axleRestLocalPos.z));

            // Compose exact world rotation: car chassis -> front steer -> axle spin -> original FBX bind orientation
            float steer = cancelSteerAngle ? 0f : _wc.steerAngle;
            Quaternion steerRot = Quaternion.AngleAxis(steer, _carRoot.up);
            Vector3 axleAxis = steerRot * _carRoot.right;
            Quaternion spinRot = Quaternion.AngleAxis(_spinAngleDeg, axleAxis);

            wheelModel.transform.rotation = spinRot * steerRot * _carRoot.rotation * _bindRelativeRot * Quaternion.Euler(localRotOffset);
        }
    }
}
