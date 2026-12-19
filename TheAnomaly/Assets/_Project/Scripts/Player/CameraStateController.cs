using TheAnomaly.Core;
using TheAnomaly.Vehicles;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;
using VehicleBehaviour.Utils;

namespace TheAnomaly.Player
{
    /// <summary>
    /// Coordinates Cinemachine 3/6 camera priorities across On-Foot, Driving, and
    /// Inspector Aim (M3) modes, dynamically adjusts driving FOV, and disables look input
    /// whenever the browser pause/boot overlay is open.
    /// </summary>
    public class CameraStateController : MonoBehaviour
    {
        [Header("Cinemachine Cameras")]
        [SerializeField] private CinemachineCamera onFootCamera;
        [SerializeField] private CinemachineCamera drivingCamera;
        [SerializeField] private CinemachineCamera inspectorAimCamera;

        [Header("Targets")]
        [SerializeField] private Transform playerTarget;
        [SerializeField] private VehicleInteraction vehicleInteraction;

        [Header("Driving Speed FOV & GTA Auto-Follow")]
        [SerializeField] private float baseDrivingFov = 60f;
        [SerializeField] private float maxDrivingFov = 72f;
        [SerializeField] private float fovLerpSpeed = 5f;
        [SerializeField] private float drivingYawSmoothTimeSlow = 0.62f;
        [SerializeField] private float drivingYawSmoothTimeFast = 0.36f;
        [SerializeField] private float drivingRecenterDelayAfterLook = 1.25f;

        private CinemachineInputAxisController[] _axisControllers;
        private CinemachineOrbitalFollow _onFootOrbital;
        private CinemachineRotationComposer _onFootComposer;
        private CinemachineOrbitalFollow _drivingOrbital;
        private CameraFollow _saargCameraFollow;
        private NeoFlightController _neoFlight;
        private float _baseOnFootRadius = 5.2f;
        private Vector3 _baseOnFootTargetOffset = new Vector3(0f, 1.45f, 0f);
        private const float OnFootShoulderScreenX = -0.07f;
        private float _lookIdleTimer;
        private float _yawVelocity;
        private float _pitchVelocity;
        private float _smoothedCarYaw;
        private bool _isDriving;
        private bool _isInspector;

        private void Awake()
        {
            _axisControllers = FindObjectsByType<CinemachineInputAxisController>(FindObjectsSortMode.None);
        }

        private void OnEnable()
        {
            GameEvents.OnVehicleStateChanged += HandleVehicleStateChanged;
            GameEvents.OnInspectorVisionChanged += HandleInspectorChanged;
            GameEvents.OnPauseChanged += HandlePauseChanged;
            GameEvents.OnBootConnected += HandleBootConnected;
            GameEvents.OnBaseFovChanged += HandleBaseFovChanged;
        }

        private void OnDisable()
        {
            GameEvents.OnVehicleStateChanged -= HandleVehicleStateChanged;
            GameEvents.OnInspectorVisionChanged -= HandleInspectorChanged;
            GameEvents.OnPauseChanged -= HandlePauseChanged;
            GameEvents.OnBootConnected -= HandleBootConnected;
            GameEvents.OnBaseFovChanged -= HandleBaseFovChanged;
        }

        private void Start()
        {
            // Force CinemachineBrain to LateUpdate so it never phase-jitters against interpolated Rigidbodies,
            // and shorten the default 2.0s blend to a snappy 0.28s GTA-style transition (enter/exit car, inspector).
            CinemachineBrain brain = FindAnyObjectByType<CinemachineBrain>();
            if (brain != null)
            {
                brain.UpdateMethod = CinemachineBrain.UpdateMethods.LateUpdate;
                brain.BlendUpdateMethod = CinemachineBrain.BrainUpdateMethods.LateUpdate;
                brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, 0.28f);
            }

            SetupSaargDrivingCamera();
            if (onFootCamera != null)
            {
                _onFootOrbital = onFootCamera.GetComponent<CinemachineOrbitalFollow>();
                if (_onFootOrbital != null)
                {
                    _baseOnFootRadius = _onFootOrbital.Radius;
                    _baseOnFootTargetOffset = _onFootOrbital.TargetOffset;
                }
                _onFootComposer = onFootCamera.GetComponent<CinemachineRotationComposer>();
                if (_onFootComposer != null)
                {
                    var comp = _onFootComposer.Composition;
                    comp.ScreenPosition = new Vector2(OnFootShoulderScreenX, comp.ScreenPosition.y);
                    _onFootComposer.Composition = comp;
                }
            }
            HandleBaseFovChanged(PlayerPrefs.GetFloat("TheAnomaly_BaseFOV", 60f));
            RefreshPriorities();
            SetAxisInputEnabled(false);
        }

        private void SetupSaargDrivingCamera()
        {
            if (drivingCamera == null) return;

            CinemachineOrbitalFollow orb = drivingCamera.GetComponent<CinemachineOrbitalFollow>();
            if (orb != null) orb.enabled = false;
            CinemachineRotationComposer comp = drivingCamera.GetComponent<CinemachineRotationComposer>();
            if (comp != null) comp.enabled = false;
            CinemachineInputAxisController axis = drivingCamera.GetComponent<CinemachineInputAxisController>();
            if (axis != null) axis.enabled = false;

            _saargCameraFollow = drivingCamera.GetComponent<CameraFollow>();
            if (_saargCameraFollow == null) _saargCameraFollow = drivingCamera.gameObject.AddComponent<CameraFollow>();
            _saargCameraFollow.Follow = false;
        }

        private void LateUpdate()
        {
            if (_isDriving && drivingCamera != null && vehicleInteraction != null && vehicleInteraction.CurrentVehicle != null)
            {
                ArcadeCarController car = vehicleInteraction.CurrentVehicle;
                float udt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);

                float targetFov = Mathf.Lerp(baseDrivingFov, maxDrivingFov, car.NormalizedSpeed);
                float nextFov = Mathf.Lerp(drivingCamera.Lens.FieldOfView, targetFov, 1f - Mathf.Exp(-fovLerpSpeed * udt));
                if (Mathf.Abs(nextFov - drivingCamera.Lens.FieldOfView) > 0.01f)
                {
                    drivingCamera.Lens.FieldOfView = nextFov;
                }

                if (_saargCameraFollow == null)
                {
                    UpdateGTADrivingCameraFollow(car, udt);
                }
            }
            else if (!_isDriving && !_isInspector && onFootCamera != null)
            {
                if (_neoFlight == null && playerTarget != null)
                {
                    _neoFlight = playerTarget.GetComponent<NeoFlightController>();
                }

                float boost01 = _neoFlight != null ? _neoFlight.BoostIntensity01 : 0f;
                float targetFov = Mathf.Min(116f, baseDrivingFov + boost01 * 21f);
                float udt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                float nextFov = Mathf.Lerp(onFootCamera.Lens.FieldOfView, targetFov, 1f - Mathf.Exp(-6.5f * udt));
                if (Mathf.Abs(nextFov - onFootCamera.Lens.FieldOfView) > 0.01f)
                {
                    onFootCamera.Lens.FieldOfView = nextFov;
                }

                // Pull camera 35% closer during supersonic flight + subtle Mach aerodynamic micro-shake
                if (_onFootOrbital == null)
                {
                    _onFootOrbital = onFootCamera.GetComponent<CinemachineOrbitalFollow>();
                    if (_onFootOrbital != null)
                    {
                        _baseOnFootRadius = _onFootOrbital.Radius;
                        _baseOnFootTargetOffset = _onFootOrbital.TargetOffset;
                    }
                }
                if (_onFootOrbital != null)
                {
                    float targetRadius = Mathf.Lerp(_baseOnFootRadius, _baseOnFootRadius * 0.65f, boost01);
                    _onFootOrbital.Radius = Mathf.Lerp(_onFootOrbital.Radius, targetRadius, 1f - Mathf.Exp(-7.5f * udt));

                    if (boost01 > 0.08f)
                    {
                        float t = Time.unscaledTime * 26f;
                        float shake = boost01 * boost01 * 0.042f;
                        float jx = (Mathf.PerlinNoise(t, 1.3f) - 0.5f) * 2f * shake;
                        float jy = (Mathf.PerlinNoise(4.7f, t) - 0.5f) * 2f * shake;
                        _onFootOrbital.TargetOffset = _baseOnFootTargetOffset + new Vector3(jx, jy, 0f);
                    }
                    else if ((_onFootOrbital.TargetOffset - _baseOnFootTargetOffset).sqrMagnitude > 0.00001f)
                    {
                        _onFootOrbital.TargetOffset = Vector3.Lerp(_onFootOrbital.TargetOffset, _baseOnFootTargetOffset, 1f - Mathf.Exp(-12f * udt));
                    }
                }

                // Standard third-person right-shoulder framing on foot (reticle cleanly right of head);
                // smoothly centers when flying so supersonic wind/rings frame Neo symmetrically
                if (_onFootComposer == null) _onFootComposer = onFootCamera.GetComponent<CinemachineRotationComposer>();
                if (_onFootComposer != null)
                {
                    bool flying = _neoFlight != null && _neoFlight.IsFlightActive;
                    float targetScreenX = flying ? 0f : OnFootShoulderScreenX;
                    var comp = _onFootComposer.Composition;
                    if (Mathf.Abs(comp.ScreenPosition.x - targetScreenX) > 0.0005f)
                    {
                        comp.ScreenPosition = new Vector2(
                            Mathf.Lerp(comp.ScreenPosition.x, targetScreenX, 1f - Mathf.Exp(-8f * udt)),
                            comp.ScreenPosition.y);
                        _onFootComposer.Composition = comp;
                    }
                }
            }
        }

        private void UpdateGTADrivingCameraFollow(ArcadeCarController car, float udt)
        {
            if (_drivingOrbital == null)
            {
                _drivingOrbital = drivingCamera.GetComponent<CinemachineOrbitalFollow>();
                if (_drivingOrbital == null) return;
            }

            if (WebGLPointerLock.Instance != null && WebGLPointerLock.Instance.IsPaused) return;

            // Detect manual mouse look to temporarily let the player inspect surroundings
            bool mouseMoved = Mouse.current != null && Mouse.current.delta.ReadValue().sqrMagnitude > 3.0f;
            if (mouseMoved)
            {
                _lookIdleTimer = 0f;
                _yawVelocity = 0f;
                _pitchVelocity = 0f;
                return;
            }

            _lookIdleTimer += udt;
            if (_lookIdleTimer < drivingRecenterDelayAfterLook) return;

            // Filter out tiny suspension jitter on the car's heading first
            float rawCarYaw = car.transform.eulerAngles.y;
            _smoothedCarYaw = Mathf.LerpAngle(_smoothedCarYaw, rawCarYaw, udt * 6f);

            // Critically damped SmoothDampAngle behind the car (buttery smooth, zero whip/stutter)
            if (car.ForwardSpeed > 0.6f || (Keyboard.current != null && (Keyboard.current.aKey.isPressed || Keyboard.current.dKey.isPressed)))
            {
                float smoothTime = Mathf.Lerp(drivingYawSmoothTimeSlow, drivingYawSmoothTimeFast, car.NormalizedSpeed);
                _drivingOrbital.HorizontalAxis.Value = Mathf.SmoothDampAngle(
                    _drivingOrbital.HorizontalAxis.Value,
                    _smoothedCarYaw,
                    ref _yawVelocity,
                    smoothTime,
                    220f,
                    udt);

                _drivingOrbital.VerticalAxis.Value = Mathf.SmoothDamp(
                    _drivingOrbital.VerticalAxis.Value,
                    16f,
                    ref _pitchVelocity,
                    0.55f,
                    90f,
                    udt);
            }
        }

        public void ConfigureReferences(
            CinemachineCamera onFoot,
            CinemachineCamera driving,
            CinemachineCamera inspectorAim,
            Transform player,
            VehicleInteraction interaction)
        {
            onFootCamera = onFoot;
            drivingCamera = driving;
            inspectorAimCamera = inspectorAim;
            playerTarget = player;
            vehicleInteraction = interaction;
            _axisControllers = FindObjectsByType<CinemachineInputAxisController>(FindObjectsSortMode.None);
            RefreshPriorities();
        }

        private void HandleVehicleStateChanged(bool inVehicle)
        {
            _isDriving = inVehicle;
            if (inVehicle && drivingCamera != null && vehicleInteraction != null && vehicleInteraction.CurrentVehicle != null)
            {
                Transform carT = vehicleInteraction.CurrentVehicle.transform;
                drivingCamera.Target.TrackingTarget = carT;
                drivingCamera.Target.LookAtTarget = carT;

                if (_saargCameraFollow != null)
                {
                    _saargCameraFollow.SetTarget(carT, snapImmediately: true);
                    _saargCameraFollow.Follow = true;
                }
                else
                {
                    if (_drivingOrbital == null) _drivingOrbital = drivingCamera.GetComponent<CinemachineOrbitalFollow>();
                    if (_drivingOrbital != null)
                    {
                        _smoothedCarYaw = carT.eulerAngles.y;
                        _drivingOrbital.HorizontalAxis.Value = _smoothedCarYaw;
                        _drivingOrbital.VerticalAxis.Value = 16f;
                        _yawVelocity = 0f;
                        _pitchVelocity = 0f;
                    }
                    _lookIdleTimer = drivingRecenterDelayAfterLook;
                }
            }
            else
            {
                if (_saargCameraFollow != null) _saargCameraFollow.Follow = false;
                if (onFootCamera != null && playerTarget != null)
                {
                    onFootCamera.Target.TrackingTarget = playerTarget;
                    onFootCamera.Target.LookAtTarget = playerTarget;

                    // Match on-foot camera yaw to the driving camera yaw so exiting the car never whips backward
                    CinemachineOrbitalFollow footOrb = onFootCamera.GetComponent<CinemachineOrbitalFollow>();
                    if (footOrb != null && drivingCamera != null)
                    {
                        footOrb.HorizontalAxis.Value = drivingCamera.transform.eulerAngles.y;
                        footOrb.VerticalAxis.Value = 16f;
                    }
                }
            }

            RefreshPriorities();
        }

        private void HandleInspectorChanged(bool active)
        {
            _isInspector = active;
            DisableInspectorScrollZoom();
            RefreshPriorities();
        }

        private void DisableInspectorScrollZoom()
        {
            if (_axisControllers == null) return;
            foreach (CinemachineInputAxisController axis in _axisControllers)
            {
                if (axis == null || axis.Controllers == null) continue;
                for (int i = 0; i < axis.Controllers.Count; i++)
                {
                    var ctrl = axis.Controllers[i];
                    if (ctrl.Name != null && (ctrl.Name.Contains("Zoom") || ctrl.Name.Contains("Radial") || ctrl.Name.Contains("Scale") || ctrl.Name.Contains("Wheel")))
                    {
                        ctrl.Enabled = !_isInspector;
                        axis.Controllers[i] = ctrl;
                    }
                }
            }
        }

        private void HandleBaseFovChanged(float fov)
        {
            float clamped = Mathf.Clamp(fov, 45f, 105f);
            baseDrivingFov = clamped;
            maxDrivingFov = Mathf.Min(115f, clamped + 12f);
            if (onFootCamera != null) onFootCamera.Lens.FieldOfView = clamped;
            if (drivingCamera != null && !_isDriving) drivingCamera.Lens.FieldOfView = clamped;
        }

        private void HandleBootConnected()
        {
            SetAxisInputEnabled(true);
        }

        private void HandlePauseChanged(bool paused)
        {
            SetAxisInputEnabled(!paused);
        }

        private void RefreshPriorities()
        {
            if (onFootCamera != null) onFootCamera.Priority = 10;
            if (drivingCamera != null) drivingCamera.Priority = _isDriving ? 20 : 5;
            if (inspectorAimCamera != null) inspectorAimCamera.Priority = _isInspector ? 30 : 0;
        }

        private void SetAxisInputEnabled(bool enabled)
        {
            if (_axisControllers == null) return;
            foreach (CinemachineInputAxisController controller in _axisControllers)
            {
                if (controller != null)
                {
                    if (_saargCameraFollow != null && drivingCamera != null && controller.gameObject == drivingCamera.gameObject)
                    {
                        controller.enabled = false;
                        continue;
                    }
                    controller.enabled = enabled;
                }
            }
        }
    }
}
