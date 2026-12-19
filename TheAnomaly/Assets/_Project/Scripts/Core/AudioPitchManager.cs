using TheAnomaly.Core;
using UnityEngine;

namespace TheAnomaly.Core
{
    /// <summary>
    /// Smoothly modulates active AudioSource pitch and fades in a synthesized
    /// low-frequency sub-bass rumble whenever Bullet Time is active.
    /// WebGL-safe: uses procedural AudioClip.Create with zero external assets required.
    /// </summary>
    public class AudioPitchManager : MonoBehaviour
    {
        [Header("Pitch Scaling")]
        [SerializeField] private float normalPitch = 1f;
        [SerializeField] private float bulletTimePitch = 0.65f;
        [SerializeField] private float pitchLerpSpeed = 10f;

        [Header("Bullet Time Sub-Bass Rumble")]
        [SerializeField] private float maxRumbleVolume = 0.22f;
        [SerializeField] private float rumbleFadeSpeed = 6f;

        private AudioSource _rumbleSource;
        private float _currentPitch = 1f;
        private float _targetPitch = 1f;
        private float _targetRumbleVolume;

        private void Awake()
        {
            SetupRumbleSource();
        }

        private void OnEnable()
        {
            GameEvents.OnBulletTimeChanged += HandleBulletTimeChanged;
            GameEvents.OnPauseChanged += HandlePauseChanged;
        }

        private void OnDisable()
        {
            GameEvents.OnBulletTimeChanged -= HandleBulletTimeChanged;
            GameEvents.OnPauseChanged -= HandlePauseChanged;
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            _currentPitch = Mathf.Lerp(_currentPitch, _targetPitch, dt * pitchLerpSpeed);

            if (_rumbleSource != null)
            {
                _rumbleSource.volume = Mathf.Lerp(_rumbleSource.volume, _targetRumbleVolume, dt * rumbleFadeSpeed);
                _rumbleSource.pitch = _currentPitch;
            }
        }

        public float CurrentPitch => _currentPitch;

        private void HandleBulletTimeChanged(bool active, float _)
        {
            _targetPitch = active ? bulletTimePitch : normalPitch;
            _targetRumbleVolume = active ? maxRumbleVolume : 0f;
        }

        private void HandlePauseChanged(bool paused)
        {
            if (_rumbleSource != null)
            {
                if (paused) _rumbleSource.Pause();
                else _rumbleSource.UnPause();
            }
        }

        private void SetupRumbleSource()
        {
            _rumbleSource = gameObject.AddComponent<AudioSource>();
            _rumbleSource.loop = true;
            _rumbleSource.playOnAwake = true;
            _rumbleSource.spatialBlend = 0f;
            _rumbleSource.volume = 0f;

            // Seamless 1-second dual-sine sub-bass drone (55 Hz + 82 Hz)
            const int sampleRate = 22050;
            int count = sampleRate;
            float[] data = new float[count];
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / sampleRate;
                float s1 = Mathf.Sin(2f * Mathf.PI * 55f * t);
                float s2 = Mathf.Sin(2f * Mathf.PI * 82f * t) * 0.45f;
                data[i] = (s1 + s2) * 0.45f;
            }

            AudioClip clip = AudioClip.Create("BulletTimeRumble", count, 1, sampleRate, false);
            clip.SetData(data, 0);
            _rumbleSource.clip = clip;
            _rumbleSource.Play();
        }
    }
}
