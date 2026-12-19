using TheAnomaly.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TheAnomaly.UI
{
    /// <summary>
    /// Minimal 1999 Neo-Noir in-game Settings overlay toggled with [O].
    /// Exposes a single shared FOV slider (45-105 deg) controlling both character
    /// and car cameras simultaneously, persisted via PlayerPrefs.
    /// </summary>
    public class SettingsMenu : MonoBehaviour
    {
        private const string FovPrefKey = "TheAnomaly_BaseFOV";
        private const string MatrixTintPrefKey = "TheAnomaly_MatrixTint";
        private const string MatrixTintStrengthPrefKey = "TheAnomaly_MatrixTintStrength_v2";
        private const string FisheyeStrengthPrefKey = "TheAnomaly_FisheyeStrength";

        private GameObject _root;
        private Slider _fovSlider;
        private Text _fovValueText;
        private Text _tintButtonLabel;
        private Image _tintButtonImg;
        private Slider _tintStrengthSlider;
        private Text _tintStrengthValueText;
        private Slider _fisheyeSlider;
        private Text _fisheyeValueText;
        private bool _matrixTintOn = true;
        private bool _isOpen;

        private void Awake()
        {
            BuildCanvas();
            float saved = Mathf.Clamp(PlayerPrefs.GetFloat(FovPrefKey, 60f), 45f, 105f);
            _fovSlider.SetValueWithoutNotify(saved);
            _fovValueText.text = $"{saved:0}°";

            _matrixTintOn = PlayerPrefs.GetInt(MatrixTintPrefKey, 1) == 1;
            float savedStrength = Mathf.Clamp01(PlayerPrefs.GetFloat(MatrixTintStrengthPrefKey, 0.40f));
            _tintStrengthSlider.SetValueWithoutNotify(Mathf.Round(savedStrength * 100f));
            _tintStrengthValueText.text = $"{savedStrength * 100f:0}%";

            float savedFisheye = Mathf.Clamp01(PlayerPrefs.GetFloat(FisheyeStrengthPrefKey, 0.40f));
            _fisheyeSlider.SetValueWithoutNotify(Mathf.Round(savedFisheye * 100f));
            _fisheyeValueText.text = $"{savedFisheye * 100f:0}%";

            RefreshTintButtonVisual();
            _root.SetActive(false);
        }

        private void Update()
        {
            if (GameState.Instance != null && !GameState.Instance.IsBooted) return;
            Keyboard kb = Keyboard.current;
            if (kb != null && (kb.oKey.wasPressedThisFrame || kb.digit0Key.wasPressedThisFrame || kb.numpad0Key.wasPressedThisFrame))
            {
                SetOpen(!_isOpen);
            }
        }

        public void SetOpen(bool open)
        {
            if (_isOpen == open) return;
            _isOpen = open;
            if (_root != null) _root.SetActive(_isOpen);

            if (_isOpen)
            {
                WebGLPointerLock.Instance?.ReleaseLock(pauseGame: true);
            }
            else
            {
                PlayerPrefs.Save();
                WebGLPointerLock.Instance?.RequestLock();
            }
        }

        private void OnFovChanged(float value)
        {
            float rounded = Mathf.Round(value);
            _fovValueText.text = $"{rounded:0}°";
            PlayerPrefs.SetFloat(FovPrefKey, rounded);
            GameEvents.RaiseBaseFovChanged(rounded);
        }

        private void ToggleMatrixTint()
        {
            _matrixTintOn = !_matrixTintOn;
            PlayerPrefs.SetInt(MatrixTintPrefKey, _matrixTintOn ? 1 : 0);
            RefreshTintButtonVisual();
            GameEvents.RaiseMatrixTintChanged(_matrixTintOn);
        }

        private void OnMatrixTintStrengthChanged(float pct)
        {
            float roundedPct = Mathf.Round(pct);
            float norm = Mathf.Clamp01(roundedPct / 100f);
            _tintStrengthValueText.text = $"{roundedPct:0}%";
            PlayerPrefs.SetFloat(MatrixTintStrengthPrefKey, norm);
            GameEvents.RaiseMatrixTintStrengthChanged(norm);
        }

        private void OnFisheyeStrengthChanged(float pct)
        {
            float roundedPct = Mathf.Round(pct);
            float norm = Mathf.Clamp01(roundedPct / 100f);
            _fisheyeValueText.text = $"{roundedPct:0}%";
            PlayerPrefs.SetFloat(FisheyeStrengthPrefKey, norm);
            GameEvents.RaiseFisheyeStrengthChanged(norm);
        }

        private void RefreshTintButtonVisual()
        {
            if (_tintButtonLabel != null)
            {
                _tintButtonLabel.text = _matrixTintOn ? "MATRIX GREEN TINT:  ON" : "MATRIX GREEN TINT:  OFF";
                _tintButtonLabel.color = _matrixTintOn ? new Color(0.224f, 1f, 0.478f, 1f) : new Color(0.72f, 0.76f, 0.74f, 1f);
            }
            if (_tintButtonImg != null)
            {
                _tintButtonImg.color = _matrixTintOn ? new Color(0.09f, 0.24f, 0.15f, 0.95f) : new Color(0.16f, 0.18f, 0.18f, 0.95f);
            }
        }

        private void BuildCanvas()
        {
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Color phosphor = new Color(0.224f, 1f, 0.478f, 1f);
            Color muted = new Color(0.494f, 0.659f, 0.557f, 0.9f);
            Color bgCol = new Color(0.039f, 0.055f, 0.051f, 0.94f);
            Color btnCol = new Color(0.118f, 0.231f, 0.169f, 0.95f);

            _root = new GameObject("SettingsMenuCanvas");
            _root.transform.SetParent(transform, false);

            Canvas canvas = _root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1100; // Above BootGate pause overlay (1000)

            CanvasScaler scaler = _root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            _root.AddComponent<GraphicRaycaster>();

            GameObject backdrop = new GameObject("Backdrop");
            backdrop.transform.SetParent(_root.transform, false);
            Image bdImg = backdrop.AddComponent<Image>();
            bdImg.color = bgCol;
            Stretch(bdImg.rectTransform);

            GameObject panel = new GameObject("Panel");
            panel.transform.SetParent(backdrop.transform, false);
            RectTransform pRect = panel.AddComponent<RectTransform>();
            pRect.anchorMin = new Vector2(0.5f, 0.5f);
            pRect.anchorMax = new Vector2(0.5f, 0.5f);
            pRect.sizeDelta = new Vector2(540f, 510f);

            VerticalLayoutGroup vlg = panel.AddComponent<VerticalLayoutGroup>();
            vlg.childAlignment = TextAnchor.MiddleCenter;
            vlg.spacing = 24f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = false;
            vlg.childForceExpandHeight = false;

            CreateText("Title", panel.transform, font, 26, FontStyle.Bold, phosphor, "SETTINGS  //  SECTOR_04");

            // FOV Label row
            GameObject row = new GameObject("FovRow");
            row.transform.SetParent(panel.transform, false);
            HorizontalLayoutGroup hlg = row.AddComponent<HorizontalLayoutGroup>();
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.spacing = 16f;
            LayoutElement rowLe = row.AddComponent<LayoutElement>();
            rowLe.preferredWidth = 420f;
            rowLe.preferredHeight = 28f;

            CreateText("FovLabel", row.transform, font, 16, FontStyle.Bold, muted, "FIELD OF VIEW (ON-FOOT & CAR)");
            _fovValueText = CreateText("FovValue", row.transform, font, 18, FontStyle.Bold, phosphor, "60°");

            // Slider
            GameObject sliderObj = new GameObject("FovSlider");
            sliderObj.transform.SetParent(panel.transform, false);
            LayoutElement sLe = sliderObj.AddComponent<LayoutElement>();
            sLe.preferredWidth = 420f;
            sLe.preferredHeight = 26f;

            _fovSlider = sliderObj.AddComponent<Slider>();
            _fovSlider.minValue = 45f;
            _fovSlider.maxValue = 105f;
            _fovSlider.wholeNumbers = true;

            GameObject track = new GameObject("Background");
            track.transform.SetParent(sliderObj.transform, false);
            Image trackImg = track.AddComponent<Image>();
            trackImg.color = new Color(0.15f, 0.22f, 0.18f, 1f);
            RectTransform tRect = trackImg.rectTransform;
            tRect.anchorMin = new Vector2(0f, 0.35f);
            tRect.anchorMax = new Vector2(1f, 0.65f);
            tRect.offsetMin = Vector2.zero;
            tRect.offsetMax = Vector2.zero;

            GameObject fillArea = new GameObject("Fill Area");
            fillArea.transform.SetParent(sliderObj.transform, false);
            RectTransform faRect = fillArea.AddComponent<RectTransform>();
            Stretch(faRect);

            GameObject fill = new GameObject("Fill");
            fill.transform.SetParent(fillArea.transform, false);
            Image fillImg = fill.AddComponent<Image>();
            fillImg.color = phosphor;
            RectTransform fRect = fillImg.rectTransform;
            fRect.anchorMin = new Vector2(0f, 0.35f);
            fRect.anchorMax = new Vector2(1f, 0.65f);
            fRect.offsetMin = Vector2.zero;
            fRect.offsetMax = Vector2.zero;
            _fovSlider.fillRect = fRect;

            GameObject handleArea = new GameObject("Handle Slide Area");
            handleArea.transform.SetParent(sliderObj.transform, false);
            RectTransform haRect = handleArea.AddComponent<RectTransform>();
            Stretch(haRect);

            GameObject handle = new GameObject("Handle");
            handle.transform.SetParent(handleArea.transform, false);
            Image handleImg = handle.AddComponent<Image>();
            handleImg.color = Color.white;
            RectTransform hRect = handleImg.rectTransform;
            hRect.sizeDelta = new Vector2(18f, 26f);
            _fovSlider.targetGraphic = handleImg;
            _fovSlider.handleRect = hRect;
            _fovSlider.onValueChanged.AddListener(OnFovChanged);

            // Matrix Green Tint toggle button
            GameObject tintObj = new GameObject("MatrixTintButton");
            tintObj.transform.SetParent(panel.transform, false);
            _tintButtonImg = tintObj.AddComponent<Image>();
            _tintButtonImg.color = btnCol;
            LayoutElement tLe = tintObj.AddComponent<LayoutElement>();
            tLe.preferredWidth = 420f;
            tLe.preferredHeight = 42f;

            Button tintBtn = tintObj.AddComponent<Button>();
            tintBtn.onClick.AddListener(ToggleMatrixTint);
            _tintButtonLabel = CreateText("TintLabel", tintObj.transform, font, 16, FontStyle.Bold, phosphor, "MATRIX GREEN TINT:  ON");
            Stretch(_tintButtonLabel.rectTransform);

            // Matrix Tint Strength label row
            GameObject strRow = new GameObject("TintStrengthRow");
            strRow.transform.SetParent(panel.transform, false);
            HorizontalLayoutGroup strHlg = strRow.AddComponent<HorizontalLayoutGroup>();
            strHlg.childAlignment = TextAnchor.MiddleCenter;
            strHlg.spacing = 16f;
            LayoutElement strLe = strRow.AddComponent<LayoutElement>();
            strLe.preferredWidth = 420f;
            strLe.preferredHeight = 26f;

            CreateText("TintStrLabel", strRow.transform, font, 15, FontStyle.Bold, muted, "MATRIX TINT STRENGTH");
            _tintStrengthValueText = CreateText("TintStrValue", strRow.transform, font, 17, FontStyle.Bold, phosphor, "75%");

            // Matrix Tint Strength slider (0% - 100%)
            _tintStrengthSlider = BuildSlider("TintStrengthSlider", panel.transform, 0f, 100f, phosphor);
            _tintStrengthSlider.onValueChanged.AddListener(OnMatrixTintStrengthChanged);

            // Lens Distortion (Fisheye) Strength label row
            GameObject fishRow = new GameObject("FisheyeRow");
            fishRow.transform.SetParent(panel.transform, false);
            HorizontalLayoutGroup fishHlg = fishRow.AddComponent<HorizontalLayoutGroup>();
            fishHlg.childAlignment = TextAnchor.MiddleCenter;
            fishHlg.spacing = 16f;
            LayoutElement fishLe = fishRow.AddComponent<LayoutElement>();
            fishLe.preferredWidth = 420f;
            fishLe.preferredHeight = 26f;

            CreateText("FisheyeLabel", fishRow.transform, font, 15, FontStyle.Bold, muted, "LENS DISTORTION (FISHEYE)");
            _fisheyeValueText = CreateText("FisheyeValue", fishRow.transform, font, 17, FontStyle.Bold, phosphor, "40%");

            _fisheyeSlider = BuildSlider("FisheyeSlider", panel.transform, 0f, 100f, phosphor);
            _fisheyeSlider.onValueChanged.AddListener(OnFisheyeStrengthChanged);

            // Resume button
            GameObject btnObj = new GameObject("CloseButton");
            btnObj.transform.SetParent(panel.transform, false);
            Image btnImg = btnObj.AddComponent<Image>();
            btnImg.color = btnCol;
            LayoutElement bLe = btnObj.AddComponent<LayoutElement>();
            bLe.preferredWidth = 300f;
            bLe.preferredHeight = 46f;

            Button btn = btnObj.AddComponent<Button>();
            btn.onClick.AddListener(() => SetOpen(false));
            Text lbl = CreateText("Label", btnObj.transform, font, 16, FontStyle.Bold, phosphor, "[  CLOSE / RESUME  (O / 0)  ]");
            Stretch(lbl.rectTransform);
        }

        private static Slider BuildSlider(string name, Transform parent, float min, float max, Color fillCol)
        {
            GameObject sliderObj = new GameObject(name);
            sliderObj.transform.SetParent(parent, false);
            LayoutElement sLe = sliderObj.AddComponent<LayoutElement>();
            sLe.preferredWidth = 420f;
            sLe.preferredHeight = 26f;

            Slider slider = sliderObj.AddComponent<Slider>();
            slider.minValue = min;
            slider.maxValue = max;
            slider.wholeNumbers = true;

            GameObject track = new GameObject("Background");
            track.transform.SetParent(sliderObj.transform, false);
            Image trackImg = track.AddComponent<Image>();
            trackImg.color = new Color(0.15f, 0.22f, 0.18f, 1f);
            RectTransform tRect = trackImg.rectTransform;
            tRect.anchorMin = new Vector2(0f, 0.35f);
            tRect.anchorMax = new Vector2(1f, 0.65f);
            tRect.offsetMin = Vector2.zero;
            tRect.offsetMax = Vector2.zero;

            GameObject fillArea = new GameObject("Fill Area");
            fillArea.transform.SetParent(sliderObj.transform, false);
            RectTransform faRect = fillArea.AddComponent<RectTransform>();
            Stretch(faRect);

            GameObject fill = new GameObject("Fill");
            fill.transform.SetParent(fillArea.transform, false);
            Image fillImg = fill.AddComponent<Image>();
            fillImg.color = fillCol;
            RectTransform fRect = fillImg.rectTransform;
            fRect.anchorMin = new Vector2(0f, 0.35f);
            fRect.anchorMax = new Vector2(1f, 0.65f);
            fRect.offsetMin = Vector2.zero;
            fRect.offsetMax = Vector2.zero;
            slider.fillRect = fRect;

            GameObject handleArea = new GameObject("Handle Slide Area");
            handleArea.transform.SetParent(sliderObj.transform, false);
            RectTransform haRect = handleArea.AddComponent<RectTransform>();
            Stretch(haRect);

            GameObject handle = new GameObject("Handle");
            handle.transform.SetParent(handleArea.transform, false);
            Image handleImg = handle.AddComponent<Image>();
            handleImg.color = Color.white;
            RectTransform hRect = handleImg.rectTransform;
            hRect.sizeDelta = new Vector2(18f, 26f);
            slider.targetGraphic = handleImg;
            slider.handleRect = hRect;
            return slider;
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private static Text CreateText(string name, Transform parent, Font font, int size, FontStyle style, Color color, string text)
        {
            GameObject obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            Text t = obj.AddComponent<Text>();
            t.font = font;
            t.fontSize = size;
            t.fontStyle = style;
            t.color = color;
            t.alignment = TextAnchor.MiddleCenter;
            t.text = text;
            return t;
        }
    }
}
