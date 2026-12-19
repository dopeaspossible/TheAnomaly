using TheAnomaly.Core;
using TheAnomaly.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TheAnomaly.Vehicles
{
    /// <summary>
    /// Handles entering and exiting nearby ArcadeCarController vehicles via [F].
    /// </summary>
    [RequireComponent(typeof(PlayerMotor))]
    [RequireComponent(typeof(CharacterController))]
    public class VehicleInteraction : MonoBehaviour
    {
        [SerializeField] private float searchRadius = 3.5f;
        [SerializeField] private Transform visualRoot;

        private PlayerMotor _motor;
        private CharacterController _characterController;
        private ArcadeCarController _currentVehicle;
        private ArcadeCarController _nearestVehicle;
        private readonly Collider[] _overlapBuffer = new Collider[16];

        public ArcadeCarController CurrentVehicle => _currentVehicle;
        public ArcadeCarController NearestVehicle => _nearestVehicle;
        public bool IsInVehicle => _currentVehicle != null;

        private void Awake()
        {
            _motor = GetComponent<PlayerMotor>();
            _characterController = GetComponent<CharacterController>();
            if (visualRoot == null && transform.childCount > 0)
            {
                visualRoot = transform.GetChild(0);
            }
        }

        private void Update()
        {
            if (WebGLPointerLock.Instance != null && (WebGLPointerLock.Instance.IsPaused || !WebGLPointerLock.Instance.IsGameplayActive))
            {
                return;
            }

            if (_currentVehicle != null)
            {
                transform.position = _currentVehicle.transform.position;
                if (Keyboard.current != null && Keyboard.current.fKey.wasPressedThisFrame)
                {
                    ExitVehicle();
                }
                return;
            }

            _nearestVehicle = FindNearestVehicle();
            if (_nearestVehicle != null && Keyboard.current != null && Keyboard.current.fKey.wasPressedThisFrame)
            {
                EnterVehicle(_nearestVehicle);
            }
        }

        public void EnterVehicle(ArcadeCarController vehicle)
        {
            if (vehicle == null || _currentVehicle != null)
            {
                return;
            }

            _currentVehicle = vehicle;
            _motor.SetControlEnabled(false);
            _characterController.enabled = false;
            if (visualRoot != null)
            {
                visualRoot.gameObject.SetActive(false);
            }

            _currentVehicle.SetDriverActive(true);
            GameEvents.RaiseVehicleStateChanged(true);
        }

        public void ExitVehicle()
        {
            if (_currentVehicle == null)
            {
                return;
            }

            Vector3 exitPos = _currentVehicle.ExitPosition;
            Vector3 carVelocity = Vector3.zero;
            if (_currentVehicle.TryGetComponent<Rigidbody>(out Rigidbody rb))
            {
                carVelocity = rb.linearVelocity;
            }

            _currentVehicle.SetDriverActive(false);
            _currentVehicle = null;

            transform.position = exitPos;
            _characterController.enabled = true;
            _motor.SetControlEnabled(true);
            if (carVelocity.sqrMagnitude > 4f)
            {
                _motor.AddExternalImpulse(new Vector3(carVelocity.x * 0.5f, 2f, carVelocity.z * 0.5f));
            }

            if (visualRoot != null)
            {
                visualRoot.gameObject.SetActive(true);
            }

            GameEvents.RaiseVehicleStateChanged(false);
        }

        private ArcadeCarController FindNearestVehicle()
        {
            int hits = Physics.OverlapSphereNonAlloc(transform.position, searchRadius, _overlapBuffer, ~0, QueryTriggerInteraction.Ignore);
            ArcadeCarController best = null;
            float bestDistSq = float.MaxValue;

            for (int i = 0; i < hits; i++)
            {
                ArcadeCarController car = _overlapBuffer[i].GetComponentInParent<ArcadeCarController>();
                if (car == null) continue;

                float dSq = (car.transform.position - transform.position).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    best = car;
                }
            }

            return best;
        }
    }
}
