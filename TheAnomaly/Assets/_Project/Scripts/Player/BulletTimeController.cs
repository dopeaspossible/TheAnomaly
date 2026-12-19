using TheAnomaly.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TheAnomaly.Player
{
    /// <summary>
    /// Smoothly slows Time.timeScale (1.0 -> 0.25) and scales Time.fixedDeltaTime
    /// proportionally while holding [Q] or Right Mouse Button.
    /// Drains and regenerates a Focus meter in unscaled time and respects WebGLPointerLock pause.
    /// </summary>
    public class BulletTimeController : MonoBehaviour
    {
        [Header("Time Scaling")]
        [SerializeField] private float slowTimeScale = 0.25f;
        [SerializeField] private float transitionSpeed = 12f;
        [SerializeField] private float baseFixedDeltaTime = 0.016666668f;

        [Header("Focus Meter")]
        [SerializeField] private float maxFocus = 100f;
        [SerializeField] private float drainPerSecond = 26f;
        [SerializeField] private float regenPerSecond = 18f;
        [SerializeField] private float regenDelay = 0.85f;
        [SerializeField] private float minFocusToActivate = 10f;

        private float _focus;
        private float _regenCooldown;
        private float _currentTimeScale = 1f;
        private bool _isActive;
        private bool _lastActiveBroadcast;
        private float _lastFocusBroadcast = -1f;

        public bool IsActive => _isActive;
        public float Focus => _focus;
        public float NormalizedFocus => Mathf.Clamp01(_focus / Mathf.Max(1f, maxFocus));
        public float CurrentTimeScale => _currentTimeScale;

        private void Awake()
        {
            _focus = maxFocus;
            baseFixedDeltaTime = Time.fixedDeltaTime > 0f ? Time.fixedDeltaTime : 0.016666668f;
        }

        private void Start()
        {
            BroadcastFocus(force: true);
            GameEvents.RaiseBulletTimeChanged(false, 1f);
        }

        private void OnDisable()
        {
            if (WebGLPointerLock.Instance == null || !WebGLPointerLock.Instance.IsPaused)
            {
                Time.timeScale = 1f;
                Time.fixedDeltaTime = baseFixedDeltaTime;
            }
        }

        private void Update()
        {
            if (WebGLPointerLock.Instance != null && (WebGLPointerLock.Instance.IsPaused || !WebGLPointerLock.Instance.IsGameplayActive))
            {
                return;
            }

            float udt = Time.unscaledDeltaTime;
            bool inputHeld = IsBulletTimeInputHeld();

            if (inputHeld)
            {
                if (!_isActive && _focus >= minFocusToActivate)
                {
                    _isActive = true;
                }
            }
            else
            {
                _isActive = false;
            }

            if (_isActive)
            {
                _focus -= drainPerSecond * udt;
                _regenCooldown = regenDelay;
                if (_focus <= 0f)
                {
                    _focus = 0f;
                    _isActive = false;
                }
            }
            else
            {
                if (_regenCooldown > 0f)
                {
                    _regenCooldown -= udt;
                }
                else if (_focus < maxFocus)
                {
                    _focus = Mathf.Min(maxFocus, _focus + regenPerSecond * udt);
                }
            }

            float targetScale = _isActive ? slowTimeScale : 1f;
            _currentTimeScale = Mathf.Lerp(_currentTimeScale, targetScale, udt * transitionSpeed);
            if (Mathf.Abs(_currentTimeScale - targetScale) < 0.002f)
            {
                _currentTimeScale = targetScale;
            }

            if (!Mathf.Approximately(Time.timeScale, _currentTimeScale))
            {
                Time.timeScale = _currentTimeScale;
                Time.fixedDeltaTime = baseFixedDeltaTime * _currentTimeScale;
                WebGLPointerLock.Instance?.UpdateSavedTimeScale(_currentTimeScale);
            }

            if (_isActive != _lastActiveBroadcast)
            {
                _lastActiveBroadcast = _isActive;
                GameEvents.RaiseBulletTimeChanged(_isActive, _currentTimeScale);
            }

            BroadcastFocus(force: false);
        }

        public bool ConsumeFocus(float amount)
        {
            if (_focus < amount)
            {
                return false;
            }

            _focus -= amount;
            _regenCooldown = regenDelay;
            BroadcastFocus(force: true);
            return true;
        }

        public void RefillFocus()
        {
            _focus = maxFocus;
            _regenCooldown = 0f;
            BroadcastFocus(force: true);
        }

        private static bool IsBulletTimeInputHeld()
        {
            bool keyHeld = Keyboard.current != null && Keyboard.current.qKey.isPressed;
            bool rmbHeld = Mouse.current != null && Mouse.current.rightButton.isPressed;
            return keyHeld || rmbHeld;
        }

        private void BroadcastFocus(bool force)
        {
            float norm = NormalizedFocus;
            if (force || Mathf.Abs(norm - _lastFocusBroadcast) > 0.005f)
            {
                _lastFocusBroadcast = norm;
                GameEvents.RaiseFocusChanged(norm);
            }
        }
    }
}
