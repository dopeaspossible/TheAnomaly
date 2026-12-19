using System.Collections.Generic;
using System.Text;
using TheAnomaly.Core;
using TheAnomaly.Hacking;
using UnityEngine;
using UnityEngine.UI;

namespace TheAnomaly.UI
{
    /// <summary>
    /// Crisp vector HUD overlay active during Inspector Vision, displaying hovered
    /// HackableTarget runtime properties, selectable [LMB] actions, and [C]/[V] clipboard state.
    /// </summary>
    public class InspectorTagUI : MonoBehaviour
    {
        [SerializeField] private InspectorVisionController inspector;

        private readonly Color _phosphor = new Color(0.224f, 1f, 0.478f, 1f);
        private readonly Color _warnRed = new Color(1f, 0.165f, 0.235f, 1f);
        private readonly Color _panelBg = new Color(0f, 0f, 0f, 0.82f);

        private GameObject _root;
        private Text _bannerText;
        private Text _targetText;
        private Text _clipboardText;
        private GameObject _targetPanel;
        private readonly StringBuilder _sb = new StringBuilder(256);
        private bool _lastShow = true;

        private void Awake()
        {
            if (inspector == null) inspector = FindAnyObjectByType<InspectorVisionController>();
            BuildCanvas();
        }

        private void Update()
        {
            if (_root == null || inspector == null) return;

            bool paused = WebGLPointerLock.Instance != null && (WebGLPointerLock.Instance.IsPaused || !WebGLPointerLock.Instance.IsGameplayActive);
            bool show = inspector.IsActive && !paused;
            if (show != _lastShow)
            {
                _lastShow = show;
                _root.SetActive(show);
            }
            if (!show) return;

            _clipboardText.text = $"CLIPBOARD: {inspector.ClipboardName}   |   CLONES: {inspector.ActiveCloneCount}/{inspector.MaxActiveClones}   ([C] COPY / [V] PASTE)";

            IHackable target = inspector.HoveredTarget;
            if (target == null)
            {
                _targetPanel.SetActive(false);
                return;
            }

            _targetPanel.SetActive(true);
            _sb.Clear();
            string modeTag = inspector.IsAdjustingPower ? "MODE: TUNE POWER" : "MODE: SELECT";
            _sb.AppendLine($"> {target.DisplayName}   [{modeTag}]");
            _sb.AppendLine("--------------------------------");
            string summary = target.GetStatusSummary();
            if (!string.IsNullOrEmpty(summary))
            {
                _sb.AppendLine(summary);
                _sb.AppendLine();
            }

            IReadOnlyList<HackOption> options = inspector.CurrentOptions;
            for (int i = 0; i < options.Count; i++)
            {
                string prefix = i == inspector.SelectedOptionIndex ? $">> [{i + 1}] " : $"   [{i + 1}] ";
                _sb.AppendLine($"{prefix}{options[i].Label}");
            }

            if (options.Count > 0 && target.SupportsPowerDial(options[inspector.SelectedOptionIndex].Type))
            {
                int filled = Mathf.RoundToInt(inspector.HackPower * 10f);
                string bar = new string('#', filled) + new string('-', 10 - filled);
                string tuneHint = inspector.IsAdjustingPower ? "(SCROLL / ←→ / -+)" : "(PRESS 1-4 OR MMB TO TUNE)";
                _sb.AppendLine();
                _sb.AppendLine($"POWER [{bar}] {inspector.HackPower:0.00}  {tuneHint}");
            }

            if (target.CanCopyPrefab)
            {
                _sb.AppendLine("[C] COPY PREFAB   |   [LMB] APPLY");
            }

            _targetText.text = _sb.ToString();
            _targetText.color = target.IsAntiPlayerNode ? _warnRed : _phosphor;
        }

        private void BuildCanvas()
        {
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            _root = new GameObject("InspectorTagCanvas");
            _root.transform.SetParent(transform, false);

            Canvas canvas = _root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 150;

            CanvasScaler scaler = _root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);

            // Top-center Code Layer banner
            _bannerText = CreateText("Banner", _root.transform, font, 16, FontStyle.Bold, _phosphor, TextAnchor.UpperCenter);
            _bannerText.text = "[ INSPECTOR_VISION  //  SCROLL/[↑↓] SELECT  •  [1-4] CHOOSE & TUNE POWER (0–1)  •  [MMB] SWITCH MODE  •  [LMB] APPLY ]";
            RectTransform bRect = _bannerText.rectTransform;
            bRect.anchorMin = new Vector2(0.5f, 1f);
            bRect.anchorMax = new Vector2(0.5f, 1f);
            bRect.pivot = new Vector2(0.5f, 1f);
            bRect.anchoredPosition = new Vector2(0f, -18f);
            bRect.sizeDelta = new Vector2(980f, 28f);

            // Floating target panel offset right of center reticle
            _targetPanel = new GameObject("TargetPanel");
            _targetPanel.transform.SetParent(_root.transform, false);
            Image bg = _targetPanel.AddComponent<Image>();
            bg.color = _panelBg;
            RectTransform pRect = bg.rectTransform;
            pRect.anchorMin = new Vector2(0.5f, 0.5f);
            pRect.anchorMax = new Vector2(0.5f, 0.5f);
            pRect.pivot = new Vector2(0f, 0.5f);
            pRect.anchoredPosition = new Vector2(28f, 0f);
            pRect.sizeDelta = new Vector2(400f, 255f);

            _targetText = CreateText("TargetInfo", _targetPanel.transform, font, 13, FontStyle.Bold, _phosphor, TextAnchor.UpperLeft);
            _targetText.lineSpacing = 1.25f;
            RectTransform tRect = _targetText.rectTransform;
            tRect.anchorMin = Vector2.zero;
            tRect.anchorMax = Vector2.one;
            tRect.offsetMin = new Vector2(12f, 10f);
            tRect.offsetMax = new Vector2(-12f, -10f);

            // Bottom-left clipboard badge
            _clipboardText = CreateText("Clipboard", _root.transform, font, 13, FontStyle.Bold, _phosphor, TextAnchor.LowerLeft);
            RectTransform cRect = _clipboardText.rectTransform;
            cRect.anchorMin = new Vector2(0f, 0f);
            cRect.anchorMax = new Vector2(0f, 0f);
            cRect.pivot = new Vector2(0f, 0f);
            cRect.anchoredPosition = new Vector2(20f, 40f);
            cRect.sizeDelta = new Vector2(680f, 24f);

            _root.SetActive(false);
        }

        private static Text CreateText(string name, Transform parent, Font font, int size, FontStyle style, Color color, TextAnchor align)
        {
            GameObject obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            Text txt = obj.AddComponent<Text>();
            txt.font = font;
            txt.fontSize = size;
            txt.fontStyle = style;
            txt.color = color;
            txt.alignment = align;
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            return txt;
        }
    }
}
