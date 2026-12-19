/*
 * Based on Arcade Car Physics CameraFollow for Unity by Saarg (2018), MIT Licence.
 * Upgraded for Unity 6: framerate-independent exponential LateUpdate smoothing against
 * interpolated Rigidbody transforms (eliminates 60/120/144Hz FixedUpdate jitter),
 * velocity-blended drift framing, optional mouse free-look with smooth recenter,
 * and zero-null-ref safety.
 */
using TheAnomaly.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace VehicleBehaviour.Utils
{
    [DefaultExecutionOrder(-100)] // Strictly runs BEFORE CinemachineBrain.LateUpdate (zero 1-frame camera stutter)
    public class CameraFollow : MonoBehaviour
    {
        [SerializeField] private bool follow;
        [SerializeField] private Transform target;
        [SerializeField] private Vector3 offset = new Vector3(0f, 2.35f, -6.4f);
        [SerializeField] private Vector3 lookAtOffset = new Vector3(0f, 1.05f, 1.8f);

        [Header("Smoothing (Matched to Rigidbody Interpolation)")]
        [SerializeField] private float rotationDamping = 6.5f;
        [SerializeField] private float headingBlendWithVelocity = 0.45f; // GTA IV drift apex framing
        [SerializeField] private float mouseLookSensitivity = 0.14f;
        [SerializeField] private float recenterDelay = 1.25f;

        private Rigidbody _targetRb;
        private float _freeLookYaw;
        private float _freeLookPitch;
        private float _lookIdleTimer;
        private float _smoothedHeadingYaw;
        private Vector3 _smoothedPivotPos;
        private Vector3 _smoothedHorizVel;
        private bool _hasPivot;

        public bool Follow
        {
            get => follow;
            set => follow = value;
        }

        public void SetTarget(Transform newTarget, bool snapImmediately = false)
        {
            target = newTarget;
            _targetRb = newTarget != null ? newTarget.GetComponent<Rigidbody>() : null;
            _freeLookYaw = 0f;
            _freeLookPitch = 0f;
            _lookIdleTimer = recenterDelay;

            if (target != null)
            {
                _smoothedHeadingYaw = target.eulerAngles.y;
                _smoothedPivotPos = target.position;
                _smoothedHorizVel = Vector3.zero;
                _hasPivot = true;
                if (snapImmediately)
                {
                    Quaternion yawRot = Quaternion.Euler(0f, _smoothedHeadingYaw, 0f);
                    transform.position = _smoothedPivotPos + yawRot * offset;
                    transform.rotation = Quaternion.LookRotation((_smoothedPivotPos + yawRot * lookAtOffset) - transform.position, Vector3.up);
                }
            }
            else
            {
                _hasPivot = false;
            }
        }

        private void LateUpdate()
        {
            if (!follow || target == null) return;
            if (WebGLPointerLock.Instance != null && (WebGLPointerLock.Instance.IsPaused || !WebGLPointerLock.Instance.IsGameplayActive))
            {
                return;
            }

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0.00001f) return;

            if (!_hasPivot)
            {
                _smoothedPivotPos = target.position;
                _smoothedHeadingYaw = target.eulerAngles.y;
                _hasPivot = true;
            }

            // Optional smooth mouse free-look while driving
            Vector2 mouseDelta = Mouse.current != null ? Mouse.current.delta.ReadValue() : Vector2.zero;
            if (mouseDelta.sqrMagnitude > 2.5f)
            {
                _freeLookYaw += mouseDelta.x * mouseLookSensitivity;
                _freeLookPitch = Mathf.Clamp(_freeLookPitch - mouseDelta.y * mouseLookSensitivity * 0.65f, -15f, 35f);
                _lookIdleTimer = 0f;
            }
            else
            {
                _lookIdleTimer += dt;
                if (_lookIdleTimer >= recenterDelay)
                {
                    float recenterT = 1f - Mathf.Exp(-3.8f * dt);
                    _freeLookYaw = Mathf.LerpAngle(_freeLookYaw, 0f, recenterT);
                    _freeLookPitch = Mathf.Lerp(_freeLookPitch, 0f, recenterT);
                }
            }

            // Filter Rigidbody.linearVelocity (which updates only on FixedUpdate) so heading never steps
            Vector3 rawHorizVel = _targetRb != null ? _targetRb.linearVelocity : Vector3.zero;
            rawHorizVel.y = 0f;
            _smoothedHorizVel = Vector3.Lerp(_smoothedHorizVel, rawHorizVel, 1f - Mathf.Exp(-14f * dt));

            // Blend car forward heading with travel velocity during fast drifts (silky GTA IV feel)
            float desiredYaw = target.eulerAngles.y;
            float speed = _smoothedHorizVel.magnitude;
            if (speed > 4.5f && Vector3.Dot(_smoothedHorizVel, target.forward) > 0f)
            {
                float velYaw = Quaternion.LookRotation(_smoothedHorizVel, Vector3.up).eulerAngles.y;
                float blend = Mathf.Clamp01((speed - 4.5f) / 14f) * headingBlendWithVelocity;
                desiredYaw = Mathf.LerpAngle(desiredYaw, velYaw, blend);
            }

            // Framerate-independent exponential yaw damping
            float yawT = 1f - Mathf.Exp(-rotationDamping * dt);
            _smoothedHeadingYaw = Mathf.LerpAngle(_smoothedHeadingYaw, desiredYaw, yawT);

            // Velocity-compensated XZ pivot tracking (zero front/back lag wobble AND filters raw physics jitter)
            // + gentler Y damping to isolate the horizon from micro WheelCollider suspension bounce.
            Vector3 targetPos = target.position;
            Vector3 predictedXZ = new Vector3(
                _smoothedPivotPos.x + _smoothedHorizVel.x * dt,
                0f,
                _smoothedPivotPos.z + _smoothedHorizVel.z * dt);
            float xzT = 1f - Mathf.Exp(-18f * dt);
            float nextX = Mathf.Lerp(predictedXZ.x, targetPos.x, xzT);
            float nextZ = Mathf.Lerp(predictedXZ.z, targetPos.z, xzT);
            float yT = 1f - Mathf.Exp(-10f * dt);
            float nextY = Mathf.Lerp(_smoothedPivotPos.y, targetPos.y, yT);

            // Safety snap if the car teleports / resets
            if ((new Vector3(nextX, nextY, nextZ) - targetPos).sqrMagnitude > 25f)
            {
                _smoothedPivotPos = targetPos;
            }
            else
            {
                _smoothedPivotPos = new Vector3(nextX, nextY, nextZ);
            }

            Quaternion orbitRot = Quaternion.Euler(_freeLookPitch, _smoothedHeadingYaw + _freeLookYaw, 0f);
            Vector3 desiredPos = _smoothedPivotPos + orbitRot * offset;
            if (desiredPos.y < _smoothedPivotPos.y + 0.65f) desiredPos.y = _smoothedPivotPos.y + 0.65f;
            if (desiredPos.y < 0.65f) desiredPos.y = 0.65f;

            transform.position = desiredPos;

            Vector3 lookTarget = _smoothedPivotPos + Quaternion.Euler(0f, _smoothedHeadingYaw, 0f) * lookAtOffset;
            transform.rotation = Quaternion.LookRotation(lookTarget - transform.position, Vector3.up);
        }
    }
}
