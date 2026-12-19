using TheAnomaly.Core;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace TheAnomaly.UI
{
    /// <summary>
    /// Renders the lightweight WebGL 2.0-safe CRT scanline + triggered glitch tear overlay
    /// and toggles the URP Neo-Noir Global Volume off instantly when Inspector Vision activates.
    /// </summary>
    [NoAutoStaticsCleanup]
    public class GlitchOverlay : MonoBehaviour
    {
        private static readonly int GlitchIntensityId = Shader.PropertyToID("_GlitchIntensity");
        private static readonly int GlitchTimeId = Shader.PropertyToID("_GlitchTime");
        private const string MatrixTintPrefKey = "TheAnomaly_MatrixTint";
        private const string MatrixTintStrengthPrefKey = "TheAnomaly_MatrixTintStrength_v2";
        private const string FisheyeStrengthPrefKey = "TheAnomaly_FisheyeStrength";

        [SerializeField] private Material crtOverlayMaterial;
        [SerializeField] private Volume neoNoirVolume;

        [Header("Camera Lens & Matrix Grade")]
        [SerializeField] private float fisheyeIntensity = -0.20f;
        [SerializeField] private float fisheyeScale = 1.07f;

        private GameObject _canvasRoot;
        private RawImage _overlayImage;
        private Material _runtimeMat;
        private VolumeProfile _runtimeProfile;
        private LensDistortion _lensDistortion;
        private ColorAdjustments _colorAdjustments;
        private SplitToning _splitToning;
        private bool _matrixTintEnabled = true;
        private float _matrixTintStrength = 0.40f;
        private float _fisheyeStrength = 0.40f;
        private float _glitchTimer;
        private float _glitchDuration;
        private float _glitchPeak;
        private bool _glitchWasActive;

        private void Awake()
        {
            if (crtOverlayMaterial != null)
            {
                _runtimeMat = new Material(crtOverlayMaterial);
            }
            SetupRuntimePostProcessing();
            BuildCanvas();
        }

        private void OnEnable()
        {
            GameEvents.OnGlitchBurstRequested += HandleGlitchBurst;
            GameEvents.OnInspectorVisionChanged += HandleInspectorChanged;
            GameEvents.OnMatrixTintChanged += HandleMatrixTintChanged;
            GameEvents.OnMatrixTintStrengthChanged += HandleMatrixTintStrengthChanged;
            GameEvents.OnFisheyeStrengthChanged += HandleFisheyeStrengthChanged;
        }

        private void OnDisable()
        {
            GameEvents.OnGlitchBurstRequested -= HandleGlitchBurst;
            GameEvents.OnInspectorVisionChanged -= HandleInspectorChanged;
            GameEvents.OnMatrixTintChanged -= HandleMatrixTintChanged;
            GameEvents.OnMatrixTintStrengthChanged -= HandleMatrixTintStrengthChanged;
            GameEvents.OnFisheyeStrengthChanged -= HandleFisheyeStrengthChanged;
        }

        private void OnDestroy()
        {
            if (_runtimeMat != null) Destroy(_runtimeMat);
            if (_runtimeProfile != null) Destroy(_runtimeProfile);
        }

        private void SetupRuntimePostProcessing()
        {
            Camera mainCam = Camera.main;
            if (mainCam != null && mainCam.TryGetComponent<UniversalAdditionalCameraData>(out var urpCam))
            {
                urpCam.renderPostProcessing = true;
            }

            if (neoNoirVolume == null) neoNoirVolume = FindAnyObjectByType<Volume>();
            if (neoNoirVolume == null)
            {
                GameObject volObj = new GameObject("Runtime_PostFX_Volume");
                volObj.transform.SetParent(transform, false);
                neoNoirVolume = volObj.AddComponent<Volume>();
                neoNoirVolume.isGlobal = true;
                neoNoirVolume.priority = 10f;
            }

            // Build a clean runtime VolumeProfile (avoids missing sub-assets in WebGL builds)
            _runtimeProfile = ScriptableObject.CreateInstance<VolumeProfile>();

            // Subtle wide-angle fisheye lens distortion warping the screen corners
            _lensDistortion = _runtimeProfile.Add<LensDistortion>(true);
            _lensDistortion.intensity.overrideState = true;
            _lensDistortion.intensity.value = fisheyeIntensity;
            _lensDistortion.scale.overrideState = true;
            _lensDistortion.scale.value = fisheyeScale;

            // Iconic 1999 Matrix emerald-green cinematic grade (toggled via Settings -> Matrix Green Tint)
            _colorAdjustments = _runtimeProfile.Add<ColorAdjustments>(true);
            _colorAdjustments.saturation.overrideState = true;
            _colorAdjustments.saturation.value = -24f;
            _colorAdjustments.contrast.overrideState = true;
            _colorAdjustments.contrast.value = 18f;
            _colorAdjustments.colorFilter.overrideState = true;
            _colorAdjustments.colorFilter.value = new Color(0.74f, 0.98f, 0.80f, 1f);

            _splitToning = _runtimeProfile.Add<SplitToning>(true);
            _splitToning.shadows.overrideState = true;
            _splitToning.shadows.value = new Color(0.05f, 0.22f, 0.14f, 1f);
            _splitToning.highlights.overrideState = true;
            _splitToning.highlights.value = new Color(0.68f, 0.92f, 0.74f, 1f);
            _splitToning.balance.overrideState = true;
            _splitToning.balance.value = -10f;

            neoNoirVolume.profile = _runtimeProfile;
            neoNoirVolume.enabled = true;

            _matrixTintEnabled = PlayerPrefs.GetInt(MatrixTintPrefKey, 1) == 1;
            _matrixTintStrength = Mathf.Clamp01(PlayerPrefs.GetFloat(MatrixTintStrengthPrefKey, 0.40f));
            _fisheyeStrength = Mathf.Clamp01(PlayerPrefs.GetFloat(FisheyeStrengthPrefKey, 0.40f));
            ApplyMatrixTint();
            ApplyFisheye();
        }

        private void HandleMatrixTintChanged(bool enabled)
        {
            _matrixTintEnabled = enabled;
            ApplyMatrixTint();
        }

        private void HandleMatrixTintStrengthChanged(float strength01)
        {
            _matrixTintStrength = Mathf.Clamp01(strength01);
            ApplyMatrixTint();
        }

        private void HandleFisheyeStrengthChanged(float strength01)
        {
            _fisheyeStrength = Mathf.Clamp01(strength01);
            ApplyFisheye();
        }

        private void ApplyFisheye()
        {
            if (_lensDistortion == null) return;
            bool active = _fisheyeStrength > 0.005f;
            _lensDistortion.active = active;
            _lensDistortion.intensity.value = Mathf.Lerp(0f, -0.45f, _fisheyeStrength);
            _lensDistortion.scale.value = Mathf.Lerp(1.0f, 1.18f, _fisheyeStrength);
        }

        private void ApplyMatrixTint()
        {
            bool active = _matrixTintEnabled && _matrixTintStrength > 0.005f;
            float s = _matrixTintStrength;

            if (_colorAdjustments != null)
            {
                _colorAdjustments.active = active;
                _colorAdjustments.saturation.value = Mathf.Lerp(0f, -34f, s);
                _colorAdjustments.contrast.value = Mathf.Lerp(0f, 24f, s);
                _colorAdjustments.colorFilter.value = Color.Lerp(Color.white, new Color(0.64f, 0.98f, 0.72f, 1f), s);
            }

            if (_splitToning != null)
            {
                _splitToning.active = active;
                _splitToning.shadows.value = Color.Lerp(new Color(0.5f, 0.5f, 0.5f, 1f), new Color(0.03f, 0.24f, 0.14f, 1f), s);
                _splitToning.highlights.value = Color.Lerp(new Color(0.5f, 0.5f, 0.5f, 1f), new Color(0.60f, 0.94f, 0.68f, 1f), s);
                _splitToning.balance.value = Mathf.Lerp(0f, -14f, s);
            }
        }

        private void Update()
        {
            if (_runtimeMat == null) return;

            if (_glitchTimer > 0f)
            {
                _glitchTimer -= Time.unscaledDeltaTime;
                float norm = Mathf.Clamp01(_glitchTimer / Mathf.Max(0.01f, _glitchDuration));
                _runtimeMat.SetFloat(GlitchIntensityId, _glitchPeak * norm);
                _runtimeMat.SetFloat(GlitchTimeId, Time.unscaledTime);
                _glitchWasActive = true;
            }
            else if (_glitchWasActive)
            {
                _glitchWasActive = false;
                _runtimeMat.SetFloat(GlitchIntensityId, 0f);
            }
        }

        private void HandleGlitchBurst(float intensity, float duration)
        {
            _glitchPeak = Mathf.Clamp01(Mathf.Max(_glitchPeak, intensity));
            _glitchDuration = Mathf.Max(duration, 0.05f);
            _glitchTimer = Mathf.Max(_glitchTimer, _glitchDuration);
        }

        private void HandleInspectorChanged(bool active)
        {
            // Instant 1-frame snap: kill CRT scanlines & URP film grain/grading in Code Layer
            if (_overlayImage != null) _overlayImage.enabled = !active;
            if (neoNoirVolume != null) neoNoirVolume.enabled = !active;
        }

        private void BuildCanvas()
        {
            _canvasRoot = new GameObject("CRTOverlayCanvas");
            _canvasRoot.transform.SetParent(transform, false);

            Canvas canvas = _canvasRoot.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50; // Below DiegeticHUD (100) and BootGate (1000)

            GameObject imgObj = new GameObject("CRTQuad");
            imgObj.transform.SetParent(_canvasRoot.transform, false);
            _overlayImage = imgObj.AddComponent<RawImage>();
            _overlayImage.raycastTarget = false;
            if (_runtimeMat != null) _overlayImage.material = _runtimeMat;
            else _overlayImage.color = new Color(0f, 0f, 0f, 0f);

            RectTransform rect = _overlayImage.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}
