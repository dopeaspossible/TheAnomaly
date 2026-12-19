using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TheAnomaly.Core
{
    /// <summary>
    /// Browser-safe Pointer Lock and pause manager using the Unity Input System.
    /// Handles asynchronous browser pointer lock acquisition and Esc-triggered unlocks cleanly.
    /// </summary>
    [AutoStaticsCleanup]
    public partial class WebGLPointerLock : MonoBehaviour
    {
        public static WebGLPointerLock Instance { get; private set; }

        [Tooltip("Frames to wait after requesting pointer lock before treating an unlocked cursor as a pause.")]
        [SerializeField] private int lockGraceFrames = 10;

        public bool IsLocked => Cursor.lockState == CursorLockMode.Locked;
        public bool IsGameplayActive { get; private set; }
        public bool IsPaused { get; private set; }

        private int _graceFramesRemaining;
        private bool _lastLockedState;
        private float _savedTimeScale = 1f;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
        }

        private void Start()
        {
            ReleaseLock(pauseGame: false);
            _lastLockedState = IsLocked;
        }

        private void Update()
        {
            bool currentlyLocked = IsLocked;
            if (currentlyLocked != _lastLockedState)
            {
                _lastLockedState = currentlyLocked;
                GameEvents.RaisePointerLockChanged(currentlyLocked);
            }

            if (!IsGameplayActive)
            {
                return;
            }

            // Browser-safe explicit pause key (Esc is captured by browsers to exit Pointer Lock).
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && !IsPaused && keyboard.pKey.wasPressedThisFrame)
            {
                ReleaseLock(pauseGame: true);
                return;
            }

            if (IsPaused)
            {
                return;
            }

            if (_graceFramesRemaining > 0)
            {
                _graceFramesRemaining--;
                return;
            }

            // If the browser or user released pointer lock (e.g. via Esc or Alt+Tab), pause cleanly.
            if (!currentlyLocked)
            {
                SetPaused(true);
                Cursor.visible = true;
            }
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus && IsGameplayActive && !IsPaused)
            {
                ReleaseLock(pauseGame: true);
            }
        }

        /// <summary>
        /// Call from a real user click/pointer gesture (e.g. Boot Gate or Resume button)
        /// so browsers allow Pointer Lock acquisition.
        /// </summary>
        public void RequestLock()
        {
            IsGameplayActive = true;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            _graceFramesRemaining = lockGraceFrames;
            SetPaused(false);
        }

        public void ReleaseLock(bool pauseGame)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            _graceFramesRemaining = 0;

            if (pauseGame)
            {
                SetPaused(true);
            }
        }

        public void UpdateSavedTimeScale(float timeScale)
        {
            if (!IsPaused)
            {
                _savedTimeScale = Mathf.Clamp(timeScale, 0.05f, 1f);
            }
        }

        private void SetPaused(bool paused)
        {
            if (IsPaused == paused)
            {
                return;
            }

            IsPaused = paused;
            if (paused)
            {
                if (Time.timeScale > 0f)
                {
                    _savedTimeScale = Time.timeScale;
                }

                Time.timeScale = 0f;
            }
            else
            {
                Time.timeScale = _savedTimeScale > 0f ? _savedTimeScale : 1f;
            }

            GameEvents.RaisePauseChanged(IsPaused);
        }
    }
}
