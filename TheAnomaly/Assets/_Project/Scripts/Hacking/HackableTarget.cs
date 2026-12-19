using System.Collections.Generic;
using TheAnomaly.Vehicles;
using UnityEngine;

namespace TheAnomaly.Hacking
{
    /// <summary>
    /// Marks a GameObject as inspectable and modifiable in Inspector Vision.
    /// Exposes curated real Unity runtime properties (mass, gravity, friction, collider.enabled, copy)
    /// and automatically registers revertible ExploitRecords in RuntimeExploitRegistry.
    /// </summary>
    public class HackableTarget : MonoBehaviour, IHackable
    {
        [Header("Identity")]
        [SerializeField] private string displayName = "Object";
        [SerializeField] private bool isAntiPlayerNode;

        [Header("Allowed Runtime Hacks")]
        [SerializeField] private bool allowMass;
        [SerializeField] private bool allowGravity;
        [SerializeField] private bool allowFriction;
        [SerializeField] private bool allowColliderToggle;
        [SerializeField] private bool allowCopyPrefab;

        [Header("Optional References")]
        [SerializeField] private Material colliderGhostMaterial;

        private ArcadeCarController _car;
        private Rigidbody _rb;
        private Collider[] _colliders;
        private Renderer[] _renderers;

        private bool _massHacked;
        private bool _gravityHacked;
        private bool _frictionHacked;
        private bool _colliderDisabled;

        private float _origMass = 100f;
        private float _origGravityScale = 1f;
        private bool _origUseGravity = true;
        private float _origFriction = 1f;
        private float _currentMass = 100f;
        private float _currentGravity = 1f;
        private float _currentFriction = 1f;
        private PhysicsMaterial _hackedPhysicsMat;
        private PhysicsMaterial[] _origPhysicsMats;

        private ExploitRecord _massRecord;
        private ExploitRecord _gravityRecord;
        private ExploitRecord _frictionRecord;
        private ExploitRecord _colliderRecord;

        public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? gameObject.name : displayName;
        public bool IsAntiPlayerNode => isAntiPlayerNode;
        public bool CanCopyPrefab => allowCopyPrefab;
        public bool IsColliderDisabled => _colliderDisabled;
        public GameObject GameObject => gameObject;

        private void Awake()
        {
            _car = GetComponent<ArcadeCarController>();
            _rb = GetComponent<Rigidbody>();
            _colliders = GetComponentsInChildren<Collider>(true);
            _renderers = GetComponentsInChildren<Renderer>(true);

            if (_car != null)
            {
                _origMass = _car.Mass;
                _origGravityScale = _car.GravityScale;
                _origFriction = _car.SurfaceFriction;
            }
            else if (_rb != null)
            {
                _origMass = _rb.mass;
                _origUseGravity = _rb.useGravity;
            }

            _currentMass = _origMass;
            _currentGravity = _origGravityScale;
            _currentFriction = _origFriction;

            _origPhysicsMats = new PhysicsMaterial[_colliders.Length];
            for (int i = 0; i < _colliders.Length; i++)
            {
                _origPhysicsMats[i] = _colliders[i] != null ? _colliders[i].sharedMaterial : null;
            }
        }

        private void FixedUpdate()
        {
            // Apply scaled gravity for generic Rigidbodies (cars handle gravityScale internally).
            if (_gravityHacked && _car == null && _rb != null && !_rb.isKinematic)
            {
                _rb.AddForce(Physics.gravity * _currentGravity, ForceMode.Acceleration);
            }
        }

        public void Configure(string label, bool mass, bool gravity, bool friction, bool colliderToggle, bool copyPrefab, bool antiPlayerNode)
        {
            displayName = label;
            allowMass = mass;
            allowGravity = gravity;
            allowFriction = friction;
            allowColliderToggle = colliderToggle;
            allowCopyPrefab = copyPrefab;
            isAntiPlayerNode = antiPlayerNode;
        }

        public string GetStatusSummary()
        {
            List<string> lines = new List<string>();
            if (allowMass) lines.Add($"mass = {_currentMass:0.##}{(_massHacked ? "  [MOD]" : string.Empty)}");
            if (allowGravity) lines.Add($"gravity = {_currentGravity:0.##}{(_gravityHacked ? "  [MOD]" : string.Empty)}");
            if (allowFriction) lines.Add($"friction = {_currentFriction:0.##}{(_frictionHacked ? "  [MOD]" : string.Empty)}");
            if (allowColliderToggle) lines.Add($"collider.enabled = {(_colliderDisabled ? "false [MOD]" : "true")}");
            if (isAntiPlayerNode) lines.Add("tag = SYSTEM_LOCK_NODE");
            return string.Join("\n", lines);
        }

        public bool SupportsPowerDial(HackActionType actionType)
        {
            return actionType == HackActionType.SetMass ||
                   actionType == HackActionType.SetGravity ||
                   actionType == HackActionType.SetFriction;
        }

        public void GetAvailableOptions(List<HackOption> results)
        {
            results.Clear();
            if (allowMass)
                results.Add(new HackOption(HackActionType.SetMass, "MASS  (0=norm, 1=0.01)", 15f));
            if (allowGravity)
                results.Add(new HackOption(HackActionType.SetGravity, "GRAVITY  (0=+1, 0.5=0, 1=-1)", 20f));
            if (allowFriction)
                results.Add(new HackOption(HackActionType.SetFriction, "FRICTION  (0=grip, 1=ice)", 15f));
            if (allowColliderToggle)
                results.Add(new HackOption(HackActionType.ToggleCollider, _colliderDisabled ? "COLLIDER.enabled -> true" : "COLLIDER.enabled -> false", 20f));
        }

        public bool ExecuteOption(HackActionType actionType, float power01 = 1f)
        {
            float p = Mathf.Clamp01(power01);
            switch (actionType)
            {
                case HackActionType.SetMass:
                    return ApplyMass(p);
                case HackActionType.SetGravity:
                    return ApplyGravity(p);
                case HackActionType.SetFriction:
                    return ApplyFriction(p);
                case HackActionType.ToggleCollider:
                    return ToggleCollider();
                default:
                    return false;
            }
        }

        private bool ApplyMass(float power01)
        {
            if (_car == null && _rb == null)
            {
                _rb = gameObject.AddComponent<Rigidbody>();
                _rb.mass = _origMass;
            }

            if (power01 <= 0.001f)
            {
                if (_massHacked) RuntimeExploitRegistry.Revert(_massRecord);
                return true;
            }

            float targetMass = Mathf.Lerp(_origMass, 0.01f, power01);
            _massHacked = true;
            _currentMass = targetMass;
            if (_car != null) _car.Mass = targetMass;
            else _rb.mass = targetMass;

            if (_massRecord == null || _massRecord.IsReverted)
            {
                _massRecord = RuntimeExploitRegistry.Register($"{DisplayName}.mass = {targetMass:0.##}", gameObject, transform.position, 15f, () =>
                {
                    _massHacked = false;
                    _currentMass = _origMass;
                    if (_car != null) _car.Mass = _origMass;
                    else if (_rb != null) _rb.mass = _origMass;
                });
            }
            else
            {
                _massRecord.Description = $"{DisplayName}.mass = {targetMass:0.##}";
            }
            return true;
        }

        private bool ApplyGravity(float power01)
        {
            if (_car == null && _rb == null)
            {
                _rb = gameObject.AddComponent<Rigidbody>();
                _rb.mass = _origMass;
                _origUseGravity = true;
            }

            if (power01 <= 0.001f)
            {
                if (_gravityHacked) RuntimeExploitRegistry.Revert(_gravityRecord);
                return true;
            }

            float targetGrav = Mathf.Lerp(1f, -1f, power01);
            _gravityHacked = true;
            _currentGravity = targetGrav;
            if (_car != null)
            {
                _car.GravityScale = targetGrav;
            }
            else
            {
                _rb.useGravity = false;
                _rb.WakeUp();
            }

            if (_gravityRecord == null || _gravityRecord.IsReverted)
            {
                _gravityRecord = RuntimeExploitRegistry.Register($"{DisplayName}.gravity = {targetGrav:0.##}", gameObject, transform.position, 20f, () =>
                {
                    _gravityHacked = false;
                    _currentGravity = _origGravityScale;
                    if (_car != null) _car.GravityScale = _origGravityScale;
                    else if (_rb != null) _rb.useGravity = _origUseGravity;
                });
            }
            else
            {
                _gravityRecord.Description = $"{DisplayName}.gravity = {targetGrav:0.##}";
            }
            return true;
        }

        private bool ApplyFriction(float power01)
        {
            if (power01 <= 0.001f)
            {
                if (_frictionHacked) RuntimeExploitRegistry.Revert(_frictionRecord);
                return true;
            }

            float targetFriction = Mathf.Lerp(_origFriction, 0f, power01);
            _frictionHacked = true;
            _currentFriction = targetFriction;

            if (_car != null)
            {
                _car.SurfaceFriction = targetFriction;
            }
            else
            {
                if (_hackedPhysicsMat == null)
                {
                    _hackedPhysicsMat = new PhysicsMaterial("HackedFriction")
                    {
                        frictionCombine = PhysicsMaterialCombine.Minimum
                    };
                }

                _hackedPhysicsMat.dynamicFriction = targetFriction;
                _hackedPhysicsMat.staticFriction = targetFriction;

                for (int i = 0; i < _colliders.Length; i++)
                {
                    if (_colliders[i] != null) _colliders[i].sharedMaterial = _hackedPhysicsMat;
                }
            }

            if (_frictionRecord == null || _frictionRecord.IsReverted)
            {
                _frictionRecord = RuntimeExploitRegistry.Register($"{DisplayName}.friction = {targetFriction:0.##}", gameObject, transform.position, 15f, () =>
                {
                    _frictionHacked = false;
                    _currentFriction = _origFriction;
                    if (_car != null)
                    {
                        _car.SurfaceFriction = _origFriction;
                    }
                    else
                    {
                        for (int i = 0; i < _colliders.Length; i++)
                        {
                            if (_colliders[i] != null && i < _origPhysicsMats.Length)
                            {
                                _colliders[i].sharedMaterial = _origPhysicsMats[i];
                            }
                        }
                    }
                });
            }
            else
            {
                _frictionRecord.Description = $"{DisplayName}.friction = {targetFriction:0.##}";
            }
            return true;
        }

        private bool ToggleCollider()
        {
            if (_colliders == null || _colliders.Length == 0)
            {
                return false;
            }

            if (_colliderDisabled)
            {
                RuntimeExploitRegistry.Revert(_colliderRecord);
                return true;
            }

            _colliderDisabled = true;
            for (int i = 0; i < _colliders.Length; i++)
            {
                if (_colliders[i] != null) _colliders[i].enabled = false;
            }

            if (colliderGhostMaterial != null)
            {
                foreach (Renderer r in _renderers)
                {
                    if (r != null) r.sharedMaterial = colliderGhostMaterial;
                }
            }

            _colliderRecord = RuntimeExploitRegistry.Register($"{DisplayName}.collider = false", gameObject, transform.position, 20f, () =>
            {
                _colliderDisabled = false;
                for (int i = 0; i < _colliders.Length; i++)
                {
                    if (_colliders[i] != null) _colliders[i].enabled = true;
                }
            });
            return true;
        }
    }
}
