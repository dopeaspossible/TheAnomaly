using TheAnomaly.Core;
using TheAnomaly.Vehicles;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TheAnomaly.Player
{
    /// <summary>
    /// Matrix-style Super-Jump / Parkour Boost activated by pressing/holding [Space]
    /// while Bullet Time is active. Launches the player upward + forward along camera aim,
    /// ideal for leaping off moving stolen cars onto brutalist rooftops.
    /// </summary>
    [RequireComponent(typeof(PlayerMotor))]
    public class ParkourBoost : MonoBehaviour
    {
        [Header("Boost Impulse")]
        [SerializeField] private float upwardVelocity = 15.5f;
        [SerializeField] private float forwardBoost = 13.5f;
        [SerializeField] private float focusCost = 14f;
        [SerializeField] private float cooldownSeconds = 0.65f;

        [Header("References")]
        [SerializeField] private BulletTimeController bulletTime;
        [SerializeField] private VehicleInteraction vehicleInteraction;

        private PlayerMotor _motor;
        private AudioSource _audioSource;
        private AudioClip _boostWhoosh;
        private float _cooldownTimer;

        private void Awake()
        {
            _motor = GetComponent<PlayerMotor>();
            if (bulletTime == null) bulletTime = GetComponent<BulletTimeController>();
            if (vehicleInteraction == null) vehicleInteraction = GetComponent<VehicleInteraction>();
            SetupAudio();
        }

        private void Update()
        {
            if (_cooldownTimer > 0f)
            {
                _cooldownTimer -= Time.unscaledDeltaTime;
            }

            if (WebGLPointerLock.Instance != null && (WebGLPointerLock.Instance.IsPaused || !WebGLPointerLock.Instance.IsGameplayActive))
            {
                return;
            }

            if (vehicleInteraction != null && vehicleInteraction.IsInVehicle)
            {
                return;
            }

            if (bulletTime == null || !bulletTime.IsActive || _cooldownTimer > 0f)
            {
                return;
            }

            Keyboard kb = Keyboard.current;
            if (kb != null && kb.spaceKey.wasPressedThisFrame && (_motor.IsGrounded || _motor.Velocity.y > -1.5f))
            {
                TriggerSuperJump();
            }
        }

        private void TriggerSuperJump()
        {
            if (!bulletTime.ConsumeFocus(focusCost))
            {
                return;
            }

            Vector3 forward = Camera.main != null ? Camera.main.transform.forward : transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.01f) forward = transform.forward;
            forward.Normalize();

            transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
            _motor.AddExternalImpulse(forward * forwardBoost + Vector3.up * upwardVelocity);

            _cooldownTimer = cooldownSeconds;
            if (_audioSource != null && _boostWhoosh != null)
            {
                _audioSource.PlayOneShot(_boostWhoosh);
            }

            GameEvents.RaiseGlitchBurstRequested(0.22f, 0.1f);
        }

        private void SetupAudio()
        {
            _audioSource = gameObject.AddComponent<AudioSource>();
            _audioSource.playOnAwake = false;
            _audioSource.spatialBlend = 0f;
            _audioSource.volume = 0.28f;

            const int sampleRate = 22050;
            const float duration = 0.22f;
            int count = Mathf.CeilToInt(sampleRate * duration);
            float[] data = new float[count];
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / sampleRate;
                float norm = t / duration;
                float freq = Mathf.Lerp(140f, 420f, norm);
                float env = Mathf.Sin(norm * Mathf.PI);
                data[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * env * 0.5f;
            }

            _boostWhoosh = AudioClip.Create("ParkourBoostWhoosh", count, 1, sampleRate, false);
            _boostWhoosh.SetData(data, 0);
        }
    }
}
