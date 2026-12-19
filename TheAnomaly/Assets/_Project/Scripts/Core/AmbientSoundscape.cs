using UnityEngine;

namespace TheAnomaly.Core
{
    /// <summary>
    /// Procedural overcast 1999 city ambient soundscape (soft rain/wind hiss + low 60Hz hum).
    /// Ducks into sterile silence when Inspector Vision activates; pauses cleanly with WebGLPointerLock.
    /// </summary>
    public class AmbientSoundscape : MonoBehaviour
    {
        [SerializeField] private float normalVolume = 0.14f;
        [SerializeField] private float inspectorVolume = 0.02f;
        [SerializeField] private float fadeSpeed = 8f;

        private AudioSource _source;
        private float _targetVolume;

        private void Awake()
        {
            _targetVolume = 0f; // Starts after Boot Gate click unlocks Web Audio
            BuildAmbientLoop();
        }

        private void OnEnable()
        {
            GameEvents.OnBootConnected += HandleBootConnected;
            GameEvents.OnPauseChanged += HandlePauseChanged;
            GameEvents.OnInspectorVisionChanged += HandleInspectorChanged;
        }

        private void OnDisable()
        {
            GameEvents.OnBootConnected -= HandleBootConnected;
            GameEvents.OnPauseChanged -= HandlePauseChanged;
            GameEvents.OnInspectorVisionChanged -= HandleInspectorChanged;
        }

        private void Update()
        {
            if (_source != null)
            {
                _source.volume = Mathf.Lerp(_source.volume, _targetVolume, Time.unscaledDeltaTime * fadeSpeed);
            }
        }

        private void HandleBootConnected()
        {
            _targetVolume = normalVolume;
            if (_source != null && !_source.isPlaying) _source.Play();
        }

        private void HandlePauseChanged(bool paused)
        {
            if (_source == null) return;
            if (paused) _source.Pause();
            else _source.UnPause();
        }

        private void HandleInspectorChanged(bool active)
        {
            if (GameState.Instance != null && !GameState.Instance.IsBooted) return;
            _targetVolume = active ? inspectorVolume : normalVolume;
        }

        private void BuildAmbientLoop()
        {
            _source = gameObject.AddComponent<AudioSource>();
            _source.loop = true;
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
            _source.volume = 0f;

            // 3-second seamless filtered pink-ish rain noise + 60Hz fluorescent city hum
            const int sr = 22050;
            const int count = sr * 3;
            float[] data = new float[count];
            System.Random rng = new System.Random(199904);
            float lp = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / sr;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = lp * 0.88f + white * 0.12f; // Low-pass rain/wind bed
                float hum = Mathf.Sin(2f * Mathf.PI * 60f * t) * 0.08f + Mathf.Sin(2f * Mathf.PI * 120f * t) * 0.03f;
                data[i] = Mathf.Clamp((lp * 0.85f + hum) * 0.7f, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create("AmbientCity1999", count, 1, sr, false);
            clip.SetData(data, 0);
            _source.clip = clip;
        }
    }
}
