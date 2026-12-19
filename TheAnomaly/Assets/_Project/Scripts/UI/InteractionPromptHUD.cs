using TheAnomaly.Core;
using TheAnomaly.Vehicles;
using UnityEngine;
using UnityEngine.UI;

namespace TheAnomaly.UI
{
    /// <summary>
    /// Minimal M1 diegetic prompt showing vehicle enter/exit hints and basic controls
    /// without cluttering the 1999 Neo-Noir frame.
    /// </summary>
    public class InteractionPromptHUD : MonoBehaviour
    {
        [SerializeField] private VehicleInteraction vehicleInteraction;

        private GameObject _canvasRoot;
        private Text _promptText;
        private Text _controlsHint;
        private bool _lastVisible = true;
        private string _lastPrompt;

        private void Awake()
        {
            if (vehicleInteraction == null)
            {
                vehicleInteraction = FindAnyObjectByType<VehicleInteraction>();
            }
            BuildCanvas();
        }

        private void Update()
        {
            if (_canvasRoot == null) return;

            bool gameplayVisible = WebGLPointerLock.Instance == null ||
                                   (WebGLPointerLock.Instance.IsGameplayActive && !WebGLPointerLock.Instance.IsPaused);
            if (gameplayVisible != _lastVisible)
            {
                _lastVisible = gameplayVisible;
                _canvasRoot.SetActive(gameplayVisible);
            }
            if (!gameplayVisible || vehicleInteraction == null) return;

            string next;
            if (vehicleInteraction.IsInVehicle)
            {
                next = "[F] EXIT VEHICLE   |   [SPACE] HANDBRAKE";
            }
            else if (vehicleInteraction.NearestVehicle != null)
            {
                next = "[F] JACK SEDAN_1999";
            }
            else
            {
                next = string.Empty;
            }

            if (next != _lastPrompt)
            {
                _lastPrompt = next;
                _promptText.text = next;
            }
        }

        private void BuildCanvas()
        {
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            _canvasRoot = new GameObject("M1_PromptCanvas");
            _canvasRoot.transform.SetParent(transform, false);

            Canvas canvas = _canvasRoot.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;

            CanvasScaler scaler = _canvasRoot.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);

            // Top-left subtle sector header
            GameObject headerObj = new GameObject("SectorBadge");
            headerObj.transform.SetParent(_canvasRoot.transform, false);
            _controlsHint = headerObj.AddComponent<Text>();
            _controlsHint.font = font;
            _controlsHint.fontSize = 14;
            _controlsHint.color = new Color(0.494f, 0.659f, 0.557f, 0.78f); // #7EA88E
            _controlsHint.alignment = TextAnchor.UpperLeft;
            _controlsHint.text = "SECTOR_04 // PERMISSION: GUEST\n[WASD] MOVE/DRIVE  [SHIFT] SPRINT  [SPACE] JUMP/BRAKE  [F] CAR  [ESC/P] PAUSE";

            RectTransform hRect = _controlsHint.rectTransform;
            hRect.anchorMin = new Vector2(0f, 1f);
            hRect.anchorMax = new Vector2(0f, 1f);
            hRect.pivot = new Vector2(0f, 1f);
            hRect.anchoredPosition = new Vector2(20f, -18f);
            hRect.sizeDelta = new Vector2(760f, 60f);

            // Bottom-center interaction prompt
            GameObject promptObj = new GameObject("InteractPrompt");
            promptObj.transform.SetParent(_canvasRoot.transform, false);
            _promptText = promptObj.AddComponent<Text>();
            _promptText.font = font;
            _promptText.fontSize = 18;
            _promptText.fontStyle = FontStyle.Bold;
            _promptText.color = new Color(0.224f, 1f, 0.478f, 1f); // #39FF7A
            _promptText.alignment = TextAnchor.LowerCenter;

            RectTransform pRect = _promptText.rectTransform;
            pRect.anchorMin = new Vector2(0.5f, 0f);
            pRect.anchorMax = new Vector2(0.5f, 0f);
            pRect.pivot = new Vector2(0.5f, 0f);
            pRect.anchoredPosition = new Vector2(0f, 34f);
            pRect.sizeDelta = new Vector2(640f, 40f);
        }
    }
}
