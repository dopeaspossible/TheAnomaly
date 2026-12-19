using UnityEngine;

namespace TheAnomaly.Core
{
    /// <summary>
    /// Lightweight procedural walk/sprint/idle cycle for articulated low-poly 1999 humanoids
    /// (Player, Pedestrians, and Agents). Works automatically with CharacterController and
    /// NavMeshAgent by sampling planar movement speed. Zero Animator Controller setup needed.
    /// </summary>
    public class ProceduralBipedAnimator : MonoBehaviour
    {
        [Header("Articulated Pivots")]
        [SerializeField] private Transform hipsRoot;
        [SerializeField] private Transform torsoPivot;
        [SerializeField] private Transform headPivot;
        [SerializeField] private Transform leftLegPivot;
        [SerializeField] private Transform rightLegPivot;
        [SerializeField] private Transform leftArmPivot;
        [SerializeField] private Transform rightArmPivot;

        [Header("Cycle Tuning")]
        [SerializeField] private float strideFrequency = 1.95f;
        [SerializeField] private float maxLegSwingDeg = 38f;
        [SerializeField] private float maxArmSwingDeg = 32f;
        [SerializeField] private float maxBobHeight = 0.055f;
        [SerializeField] private float sprintLeanDeg = 11f;
        [SerializeField] private float maxReferenceSpeed = 7.5f;

        private Vector3 _lastPosition;
        private Vector3 _baseHipsLocalPos;
        private float _phase;
        private float _smoothedSpeed;

        private void Awake()
        {
            _lastPosition = transform.position;
            if (hipsRoot != null)
            {
                _baseHipsLocalPos = hipsRoot.localPosition;
            }
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0.00001f) return;

            Vector3 delta = transform.position - _lastPosition;
            _lastPosition = transform.position;
            delta.y = 0f;

            float rawSpeed = delta.magnitude / dt;
            _smoothedSpeed = Mathf.Lerp(_smoothedSpeed, rawSpeed, Mathf.Clamp01(dt * 12f));

            float speedNorm = Mathf.Clamp01(_smoothedSpeed / Mathf.Max(0.5f, maxReferenceSpeed));

            if (_smoothedSpeed > 0.15f)
            {
                _phase += dt * (_smoothedSpeed * strideFrequency);
            }
            else
            {
                // Gentle return toward neutral idle stance
                _phase += dt * 1.4f;
            }

            float swing = Mathf.Sin(_phase) * speedNorm;
            float idleBreath = Mathf.Sin(_phase) * (1f - speedNorm) * 0.012f;
            float bob = Mathf.Abs(Mathf.Cos(_phase)) * maxBobHeight * speedNorm;

            if (leftLegPivot != null)
                leftLegPivot.localRotation = Quaternion.Euler(swing * maxLegSwingDeg, 0f, 0f);
            if (rightLegPivot != null)
                rightLegPivot.localRotation = Quaternion.Euler(-swing * maxLegSwingDeg, 0f, 0f);

            if (leftArmPivot != null)
                leftArmPivot.localRotation = Quaternion.Euler(-swing * maxArmSwingDeg, 0f, 4f);
            if (rightArmPivot != null)
                rightArmPivot.localRotation = Quaternion.Euler(swing * maxArmSwingDeg, 0f, -4f);

            if (hipsRoot != null)
                hipsRoot.localPosition = _baseHipsLocalPos + Vector3.up * (bob + idleBreath);

            if (torsoPivot != null)
            {
                float lean = speedNorm * sprintLeanDeg;
                float twist = -swing * 5f;
                torsoPivot.localRotation = Quaternion.Euler(lean, twist, 0f);
            }

            if (headPivot != null)
            {
                headPivot.localRotation = Quaternion.Euler(-speedNorm * sprintLeanDeg * 0.45f, swing * 2.5f, 0f);
            }
        }

        public void AssignPivots(
            Transform hips,
            Transform torso,
            Transform head,
            Transform leftLeg,
            Transform rightLeg,
            Transform leftArm,
            Transform rightArm)
        {
            hipsRoot = hips;
            torsoPivot = torso;
            headPivot = head;
            leftLegPivot = leftLeg;
            rightLegPivot = rightLeg;
            leftArmPivot = leftArm;
            rightArmPivot = rightArm;
            if (hipsRoot != null) _baseHipsLocalPos = hipsRoot.localPosition;
        }
    }
}
