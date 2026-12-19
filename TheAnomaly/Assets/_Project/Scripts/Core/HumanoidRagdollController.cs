using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace TheAnomaly.Core
{
    /// <summary>
    /// GTA IV-style procedural active ragdoll for any Unity Humanoid character (Player & NPCs).
    /// Automatically generates lightweight Rigidbody + Collider + CharacterJoint limbs from
    /// HumanBodyBones at runtime (kept kinematic while animated for zero WebGL overhead).
    /// Adds subtle airborne/tumbling curl torque and smoothly recovers back to standing.
    /// </summary>
    public class HumanoidRagdollController : MonoBehaviour
    {
        [Header("Ragdoll Tuning")]
        [SerializeField] private float totalBodyMass = 72f;
        [SerializeField] private float linearDamping = 0.25f;
        [SerializeField] private float angularDamping = 0.9f;
        [SerializeField] private float minRecoverTime = 1.6f;
        [SerializeField] private float activeFlailTorque = 14f;

        private Animator _animator;
        private MixamoBipedDriver _bipedDriver;
        private NavMeshAgent _navAgent;
        private CharacterController _charController;
        private Collider _rootCollider;

        private readonly List<Rigidbody> _boneBodies = new List<Rigidbody>();
        private readonly List<Collider> _boneColliders = new List<Collider>();
        private Rigidbody _hipsBody;
        private Rigidbody _chestBody;
        private Rigidbody _headBody;

        private bool _built;
        private bool _isRagdolled;
        private bool _isDead;
        private float _ragdollTimer;
        private float _targetRecoverTime;

        public bool IsRagdolled => _isRagdolled;
        public bool IsDead => _isDead;
        public Vector3 HipsWorldPosition => _hipsBody != null ? _hipsBody.position : (transform.position + Vector3.up * 0.9f);

        public void SetAnimator(Animator targetAnimator)
        {
            if (targetAnimator == null || (_animator == targetAnimator && _built)) return;
            if (_isRagdolled)
            {
                if (_isDead)
                {
                    SetRagdollEnabled(false);
                    _isRagdolled = false;
                }
                else
                {
                    RecoverToStanding();
                }
            }

            _animator = targetAnimator;
            _boneBodies.Clear();
            _boneColliders.Clear();
            _hipsBody = null;
            _chestBody = null;
            _headBody = null;
            _built = false;

            BuildRagdollBones();
            SetRagdollEnabled(false);
        }

        /// <summary>
        /// Swaps a dead ragdolled Agent into the dead pedestrian host ragdoll in place
        /// by copying the exact world-space ragdoll pose (hips + all limb orientations)
        /// so the pedestrian lies in the exact same slumped pose with zero stand-up or bounce.
        /// </summary>
        public void SwapDeadRagdollInPlace(Animator newAnimator)
        {
            if (newAnimator == null) return;

            // 1. Snapshot exact world-space bone positions & limb directions from the fallen Agent ragdoll
            Animator oldAnim = _animator;
            Vector3 fallenHipsPos = HipsWorldPosition;
            Vector3 oldHipsUp = Vector3.forward;
            Vector3 oldHipsRight = Vector3.right;
            bool hasOldHipsFrame = false;

            var limbDirs = new Dictionary<HumanBodyBones, Vector3>();
            if (oldAnim != null && oldAnim.isHuman)
            {
                Transform oHips = oldAnim.GetBoneTransform(HumanBodyBones.Hips);
                Transform oChest = oldAnim.GetBoneTransform(HumanBodyBones.Chest);
                if (oChest == null) oChest = oldAnim.GetBoneTransform(HumanBodyBones.Spine);
                Transform oHead = oldAnim.GetBoneTransform(HumanBodyBones.Head);
                Transform oLUpLeg = oldAnim.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
                Transform oLLeg = oldAnim.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
                Transform oLFoot = oldAnim.GetBoneTransform(HumanBodyBones.LeftFoot);
                Transform oRUpLeg = oldAnim.GetBoneTransform(HumanBodyBones.RightUpperLeg);
                Transform oRLeg = oldAnim.GetBoneTransform(HumanBodyBones.RightLowerLeg);
                Transform oRFoot = oldAnim.GetBoneTransform(HumanBodyBones.RightFoot);
                Transform oLUpArm = oldAnim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                Transform oLArm = oldAnim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
                Transform oLHand = oldAnim.GetBoneTransform(HumanBodyBones.LeftHand);
                Transform oRUpArm = oldAnim.GetBoneTransform(HumanBodyBones.RightUpperArm);
                Transform oRArm = oldAnim.GetBoneTransform(HumanBodyBones.RightLowerArm);
                Transform oRHand = oldAnim.GetBoneTransform(HumanBodyBones.RightHand);

                if (oHips != null) fallenHipsPos = oHips.position;
                if (oHips != null && oChest != null && oLUpLeg != null && oRUpLeg != null)
                {
                    oldHipsUp = (oChest.position - oHips.position).normalized;
                    oldHipsRight = (oRUpLeg.position - oLUpLeg.position).normalized;
                    hasOldHipsFrame = oldHipsUp.sqrMagnitude > 0.01f && oldHipsRight.sqrMagnitude > 0.01f;
                }

                void CaptureDir(HumanBodyBones bone, Transform a, Transform b)
                {
                    if (a != null && b != null)
                    {
                        Vector3 d = b.position - a.position;
                        if (d.sqrMagnitude > 0.0004f) limbDirs[bone] = d.normalized;
                    }
                }

                CaptureDir(HumanBodyBones.Chest, oChest, oHead);
                CaptureDir(HumanBodyBones.LeftUpperLeg, oLUpLeg, oLLeg);
                CaptureDir(HumanBodyBones.LeftLowerLeg, oLLeg, oLFoot);
                CaptureDir(HumanBodyBones.RightUpperLeg, oRUpLeg, oRLeg);
                CaptureDir(HumanBodyBones.RightLowerLeg, oRLeg, oRFoot);
                CaptureDir(HumanBodyBones.LeftUpperArm, oLUpArm, oLArm);
                CaptureDir(HumanBodyBones.LeftLowerArm, oLArm, oLHand);
                CaptureDir(HumanBodyBones.RightUpperArm, oRUpArm, oRArm);
                CaptureDir(HumanBodyBones.RightLowerArm, oRArm, oRHand);
            }

            SetRagdollEnabled(false);

            float groundY = 0f;
            if (Physics.Raycast(fallenHipsPos + Vector3.up * 2.0f, Vector3.down, out RaycastHit hit, 10f, ~0, QueryTriggerInteraction.Ignore))
            {
                groundY = hit.point.y;
            }
            fallenHipsPos.y = Mathf.Max(groundY + 0.14f, fallenHipsPos.y);

            _animator = newAnimator;
            _boneBodies.Clear();
            _boneColliders.Clear();
            _hipsBody = null;
            _chestBody = null;
            _headBody = null;
            _built = false;

            foreach (SkinnedMeshRenderer smr in newAnimator.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                smr.updateWhenOffscreen = true;
            }

            if (_animator != null) _animator.enabled = false;
            if (_bipedDriver != null) _bipedDriver.enabled = false;
            if (_charController != null) _charController.enabled = false;
            if (_rootCollider != null) _rootCollider.enabled = false;
            if (_navAgent != null && _navAgent.enabled)
            {
                _navAgent.isStopped = true;
                _navAgent.enabled = false;
            }

            // 2. Apply exact fallen torso & limb world directions onto the new pedestrian skeleton BEFORE physics
            if (_animator != null && _animator.isHuman)
            {
                Transform nHips = _animator.GetBoneTransform(HumanBodyBones.Hips);
                Transform nChest = _animator.GetBoneTransform(HumanBodyBones.Chest);
                if (nChest == null) nChest = _animator.GetBoneTransform(HumanBodyBones.Spine);
                Transform nHead = _animator.GetBoneTransform(HumanBodyBones.Head);
                Transform nLUpLeg = _animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
                Transform nLLeg = _animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
                Transform nLFoot = _animator.GetBoneTransform(HumanBodyBones.LeftFoot);
                Transform nRUpLeg = _animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
                Transform nRLeg = _animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
                Transform nRFoot = _animator.GetBoneTransform(HumanBodyBones.RightFoot);
                Transform nLUpArm = _animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                Transform nLArm = _animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
                Transform nLHand = _animator.GetBoneTransform(HumanBodyBones.LeftHand);
                Transform nRUpArm = _animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
                Transform nRArm = _animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
                Transform nRHand = _animator.GetBoneTransform(HumanBodyBones.RightHand);

                if (nHips != null && hasOldHipsFrame && nChest != null && nLUpLeg != null && nRUpLeg != null)
                {
                    Vector3 curUp = (nChest.position - nHips.position).normalized;
                    Vector3 curRight = (nRUpLeg.position - nLUpLeg.position).normalized;
                    Vector3 curFwd = Vector3.Cross(curRight, curUp).normalized;
                    Vector3 oldFwd = Vector3.Cross(oldHipsRight, oldHipsUp).normalized;
                    if (curFwd.sqrMagnitude > 0.01f && oldFwd.sqrMagnitude > 0.01f)
                    {
                        Quaternion curBasis = Quaternion.LookRotation(curFwd, curUp);
                        Quaternion oldBasis = Quaternion.LookRotation(oldFwd, oldHipsUp);
                        nHips.rotation = (oldBasis * Quaternion.Inverse(curBasis)) * nHips.rotation;
                    }
                    nHips.position = fallenHipsPos;
                }

                void ApplyDir(HumanBodyBones bone, Transform a, Transform b)
                {
                    if (a == null || b == null || !limbDirs.TryGetValue(bone, out Vector3 targetDir)) return;
                    Vector3 curDir = (b.position - a.position).normalized;
                    if (curDir.sqrMagnitude < 0.001f) return;
                    a.rotation = Quaternion.FromToRotation(curDir, targetDir) * a.rotation;
                }

                ApplyDir(HumanBodyBones.Chest, nChest, nHead);
                ApplyDir(HumanBodyBones.LeftUpperLeg, nLUpLeg, nLLeg);
                ApplyDir(HumanBodyBones.LeftLowerLeg, nLLeg, nLFoot);
                ApplyDir(HumanBodyBones.RightUpperLeg, nRUpLeg, nRLeg);
                ApplyDir(HumanBodyBones.RightLowerLeg, nRLeg, nRFoot);
                ApplyDir(HumanBodyBones.LeftUpperArm, nLUpArm, nLArm);
                ApplyDir(HumanBodyBones.LeftLowerArm, nLArm, nLHand);
                ApplyDir(HumanBodyBones.RightUpperArm, nRUpArm, nRArm);
                ApplyDir(HumanBodyBones.RightLowerArm, nRArm, nRHand);
            }

            // 3. Build ragdoll on the already-posed fallen pedestrian & settle immediately with zero bounce
            BuildRagdollBones();
            _isRagdolled = true;
            _isDead = true;
            _ragdollTimer = 3.5f;
            SetRagdollEnabled(true);

            for (int i = 0; i < _boneBodies.Count; i++)
            {
                if (_boneBodies[i] == null) continue;
                _boneBodies[i].linearVelocity = Vector3.zero;
                _boneBodies[i].angularVelocity = Vector3.zero;
            }
        }

        private void Awake()
        {
            CacheReferences();
            BuildRagdollBones();
            SetRagdollEnabled(false);
        }

        private void FixedUpdate()
        {
            if (!_isRagdolled || _hipsBody == null) return;

            _ragdollTimer += Time.fixedDeltaTime;

            // Subtle GTA IV Euphoria-style curl/flail while tumbling at speed
            float speed = _hipsBody.linearVelocity.magnitude;
            if (speed > 2.2f && _chestBody != null)
            {
                _chestBody.AddTorque(transform.right * activeFlailTorque, ForceMode.Force);
            }

            if (_isDead)
            {
                // Let dead ragdolls settle naturally and sleep limbs to save WebGL CPU
                if (_ragdollTimer > 4.0f && speed < 0.08f)
                {
                    for (int i = 0; i < _boneBodies.Count; i++)
                    {
                        if (_boneBodies[i] != null && !_boneBodies[i].IsSleeping())
                        {
                            _boneBodies[i].Sleep();
                        }
                    }
                }
                return;
            }

            if (_ragdollTimer >= _targetRecoverTime && speed < 0.55f)
            {
                RecoverToStanding();
            }
            else if (_ragdollTimer >= _targetRecoverTime + 3.5f)
            {
                // Safety fallback so a body stuck sliding on a curb always recovers
                RecoverToStanding();
            }
        }

        public bool ActivateRagdoll(Vector3 baseVelocity, Vector3 impactPoint, float recoverAfterSeconds = 2.6f, bool permanent = false)
        {
            if (!_built)
            {
                CacheReferences();
                BuildRagdollBones();
            }

            if (!_built || _hipsBody == null)
            {
                return false;
            }

            _isRagdolled = true;
            if (permanent) _isDead = true;
            _ragdollTimer = 0f;
            _targetRecoverTime = Mathf.Max(minRecoverTime, recoverAfterSeconds);

            if (_animator != null) _animator.enabled = false;
            if (_bipedDriver != null) _bipedDriver.enabled = false;
            if (_charController != null) _charController.enabled = false;
            if (_rootCollider != null) _rootCollider.enabled = false;
            if (_navAgent != null && _navAgent.enabled)
            {
                _navAgent.isStopped = true;
                _navAgent.enabled = false;
            }

            SetRagdollEnabled(true);

            // Apply base impact velocity across all limbs + localized extra kick near impactPoint
            // (e.g. sweeping legs/hips upward when hit by a car bumper)
            Rigidbody nearest = _hipsBody;
            float bestDistSq = float.MaxValue;

            for (int i = 0; i < _boneBodies.Count; i++)
            {
                Rigidbody rb = _boneBodies[i];
                if (rb == null) continue;
                rb.linearVelocity = baseVelocity;
                rb.angularVelocity = Vector3.zero;

                float dSq = (rb.worldCenterOfMass - impactPoint).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    nearest = rb;
                }
            }

            if (nearest != null)
            {
                nearest.AddForceAtPosition(baseVelocity * 0.65f, impactPoint, ForceMode.VelocityChange);
                nearest.AddTorque(Random.onUnitSphere * 6f, ForceMode.VelocityChange);
            }

            return true;
        }

        public void RecoverToStanding()
        {
            if (!_isRagdolled || _hipsBody == null) return;
            _isRagdolled = false;

            // Capture landed hips position before disabling ragdoll colliders
            Vector3 hipsPos = _hipsBody.position;
            float yaw = _hipsBody.rotation.eulerAngles.y;

            // Disable ragdoll bone colliders first so the ground raycast never hits our own limbs
            SetRagdollEnabled(false);

            float groundY = 0f;
            if (Physics.Raycast(hipsPos + Vector3.up * 1.6f, Vector3.down, out RaycastHit hit, 8f, ~0, QueryTriggerInteraction.Ignore))
            {
                groundY = hit.point.y;
            }

            Vector3 newRootPos = new Vector3(hipsPos.x, groundY, hipsPos.z);

            // Snap to nearest valid NavMesh point right where the character landed so NavMeshAgent never strands or teleports
            if (_navAgent != null && NavMesh.SamplePosition(newRootPos, out NavMeshHit navHit, 6f, NavMesh.AllAreas))
            {
                newRootPos = navHit.position;
            }

            transform.position = newRootPos;
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            if (_animator != null && _animator.transform != transform)
            {
                _animator.transform.localPosition = Vector3.zero;
            }

            if (_rootCollider != null) _rootCollider.enabled = true;
            if (_charController != null) _charController.enabled = true;
            if (_navAgent != null)
            {
                _navAgent.enabled = true;
                if (_navAgent.isOnNavMesh)
                {
                    _navAgent.Warp(newRootPos);
                    _navAgent.isStopped = false;
                }
            }

            if (_animator != null) _animator.enabled = true;
            if (_bipedDriver != null) _bipedDriver.enabled = true;
        }

        private void SetRagdollEnabled(bool enabled)
        {
            for (int i = 0; i < _boneBodies.Count; i++)
            {
                if (_boneBodies[i] == null) continue;
                _boneBodies[i].isKinematic = !enabled;
                _boneBodies[i].useGravity = enabled;
                if (!enabled)
                {
                    _boneBodies[i].interpolation = RigidbodyInterpolation.None;
                }
                else
                {
                    _boneBodies[i].interpolation = RigidbodyInterpolation.Interpolate;
                }
            }

            for (int i = 0; i < _boneColliders.Count; i++)
            {
                if (_boneColliders[i] != null)
                {
                    _boneColliders[i].enabled = enabled;
                }
            }
        }

        private void CacheReferences()
        {
            _animator = GetComponentInChildren<Animator>();
            _bipedDriver = GetComponent<MixamoBipedDriver>();
            _navAgent = GetComponent<NavMeshAgent>();
            _charController = GetComponent<CharacterController>();
            _rootCollider = GetComponent<Collider>();
        }

        private void BuildRagdollBones()
        {
            if (_built || _animator == null || !_animator.isHuman) return;

            Transform hips = _animator.GetBoneTransform(HumanBodyBones.Hips);
            Transform chest = _animator.GetBoneTransform(HumanBodyBones.Chest);
            if (chest == null) chest = _animator.GetBoneTransform(HumanBodyBones.Spine);
            Transform head = _animator.GetBoneTransform(HumanBodyBones.Head);
            Transform lUpLeg = _animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            Transform lLeg = _animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
            Transform lFoot = _animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            Transform rUpLeg = _animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            Transform rLeg = _animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
            Transform rFoot = _animator.GetBoneTransform(HumanBodyBones.RightFoot);
            Transform lUpArm = _animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            Transform lArm = _animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            Transform lHand = _animator.GetBoneTransform(HumanBodyBones.LeftHand);
            Transform rUpArm = _animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            Transform rArm = _animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            Transform rHand = _animator.GetBoneTransform(HumanBodyBones.RightHand);

            if (hips == null || chest == null || head == null) return;

            // Core torso
            _hipsBody = AddBoxBone(hips, totalBodyMass * 0.22f, new Vector3(0.32f, 0.20f, 0.22f), null, 0f, 0f, 0f);
            _chestBody = AddBoxBone(chest, totalBodyMass * 0.26f, new Vector3(0.34f, 0.34f, 0.22f), _hipsBody, -25f, 35f, 25f);
            _headBody = AddSphereBone(head, totalBodyMass * 0.08f, 0.12f, _chestBody, -35f, 35f, 30f);

            // Legs
            Rigidbody lThighRb = AddLimbBone(lUpLeg, lLeg, totalBodyMass * 0.10f, 0.09f, _hipsBody, -25f, 75f, 30f);
            AddLimbBone(lLeg, lFoot, totalBodyMass * 0.06f, 0.07f, lThighRb, -95f, 5f, 10f);

            Rigidbody rThighRb = AddLimbBone(rUpLeg, rLeg, totalBodyMass * 0.10f, 0.09f, _hipsBody, -25f, 75f, 30f);
            AddLimbBone(rLeg, rFoot, totalBodyMass * 0.06f, 0.07f, rThighRb, -95f, 5f, 10f);

            // Arms
            Rigidbody lArmRb = AddLimbBone(lUpArm, lArm, totalBodyMass * 0.04f, 0.06f, _chestBody, -75f, 85f, 65f);
            AddLimbBone(lArm, lHand, totalBodyMass * 0.02f, 0.05f, lArmRb, -5f, 105f, 15f);

            Rigidbody rArmRb = AddLimbBone(rUpArm, rArm, totalBodyMass * 0.04f, 0.06f, _chestBody, -75f, 85f, 65f);
            AddLimbBone(rArm, rHand, totalBodyMass * 0.02f, 0.05f, rArmRb, -5f, 105f, 15f);

            // Ignore self-collisions among all bone colliders
            for (int i = 0; i < _boneColliders.Count; i++)
            {
                for (int j = i + 1; j < _boneColliders.Count; j++)
                {
                    if (_boneColliders[i] != null && _boneColliders[j] != null)
                    {
                        Physics.IgnoreCollision(_boneColliders[i], _boneColliders[j], true);
                    }
                }
            }

            _built = true;
        }

        private Rigidbody AddBoxBone(Transform bone, float mass, Vector3 worldSize, Rigidbody parentRb, float lowTwist, float highTwist, float swing)
        {
            if (bone == null) return null;
            float invScale = GetInverseScale(bone);
            BoxCollider col = bone.gameObject.GetComponent<BoxCollider>();
            if (col == null) col = bone.gameObject.AddComponent<BoxCollider>();
            col.size = worldSize * invScale;
            col.center = Vector3.zero;
            return FinalizeBone(bone, col, mass, parentRb, lowTwist, highTwist, swing);
        }

        private Rigidbody AddSphereBone(Transform bone, float mass, float worldRadius, Rigidbody parentRb, float lowTwist, float highTwist, float swing)
        {
            if (bone == null) return null;
            float invScale = GetInverseScale(bone);
            SphereCollider col = bone.gameObject.GetComponent<SphereCollider>();
            if (col == null) col = bone.gameObject.AddComponent<SphereCollider>();
            col.radius = worldRadius * invScale;
            col.center = Vector3.up * (worldRadius * 0.6f * invScale);
            return FinalizeBone(bone, col, mass, parentRb, lowTwist, highTwist, swing);
        }

        private Rigidbody AddLimbBone(Transform bone, Transform child, float mass, float worldRadius, Rigidbody parentRb, float lowTwist, float highTwist, float swing)
        {
            if (bone == null) return null;
            float invScale = GetInverseScale(bone);
            CapsuleCollider col = bone.gameObject.GetComponent<CapsuleCollider>();
            if (col == null) col = bone.gameObject.AddComponent<CapsuleCollider>();

            Vector3 localDir = child != null ? bone.InverseTransformPoint(child.position) : Vector3.up * (0.35f * invScale);
            float len = Mathf.Max(localDir.magnitude, worldRadius * 2f * invScale);
            col.radius = worldRadius * invScale;
            col.height = len;
            col.center = localDir * 0.5f;

            Vector3 abs = new Vector3(Mathf.Abs(localDir.x), Mathf.Abs(localDir.y), Mathf.Abs(localDir.z));
            col.direction = (abs.x >= abs.y && abs.x >= abs.z) ? 0 : ((abs.y >= abs.z) ? 1 : 2);

            return FinalizeBone(bone, col, mass, parentRb, lowTwist, highTwist, swing);
        }

        private Rigidbody FinalizeBone(Transform bone, Collider col, float mass, Rigidbody parentRb, float lowTwist, float highTwist, float swing)
        {
            Rigidbody rb = bone.gameObject.GetComponent<Rigidbody>();
            if (rb == null) rb = bone.gameObject.AddComponent<Rigidbody>();
            rb.mass = mass;
            rb.linearDamping = linearDamping;
            rb.angularDamping = angularDamping;
            rb.isKinematic = true;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

            if (parentRb != null && bone.gameObject.GetComponent<CharacterJoint>() == null)
            {
                CharacterJoint joint = bone.gameObject.AddComponent<CharacterJoint>();
                joint.connectedBody = parentRb;
                joint.enableProjection = true;
                joint.projectionDistance = 0.08f;
                joint.lowTwistLimit = new SoftJointLimit { limit = lowTwist };
                joint.highTwistLimit = new SoftJointLimit { limit = highTwist };
                joint.swing1Limit = new SoftJointLimit { limit = swing };
                joint.swing2Limit = new SoftJointLimit { limit = swing };
            }

            _boneColliders.Add(col);
            _boneBodies.Add(rb);
            return rb;
        }

        private static float GetInverseScale(Transform t)
        {
            float s = (t.lossyScale.x + t.lossyScale.y + t.lossyScale.z) / 3f;
            return s > 0.0001f ? 1f / s : 1f;
        }
    }
}
