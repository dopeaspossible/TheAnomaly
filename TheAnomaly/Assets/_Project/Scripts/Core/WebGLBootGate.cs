using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace TheAnomaly.Core
{
    /// <summary>
    /// Diegetic 1999 terminal overlay for browser WebGL boot (unlocks AudioContext & Pointer Lock)
    /// and graceful pause/resume when the user presses Esc or P.
    /// Automatically builds its uGUI canvas at runtime if no UI panel is assigned.
    /// </summary>
    [RequireComponent(typeof(WebGLPointerLock))]
    public class WebGLBootGate : MonoBehaviour
    {
        [Header("Optional Scene Transition")]
        [Tooltip("Leave empty to stay in the current scene (e.g. M0 Boot smoke test).")]
        [SerializeField] private string nextSceneName = string.Empty;

        [Header("Terminal Styling")]
        [SerializeField] private Color backgroundColor = new Color(0.039f, 0.055f, 0.051f, 0.92f); // #0A0E0D
        [SerializeField] private Color phosphorGreen = new Color(0.224f, 1f, 0.478f, 1f);          // #39FF7A
        [SerializeField] private Color mutedGreen = new Color(0.494f, 0.659f, 0.557f, 0.85f);      // #7EA88E
        [SerializeField] private Color warningRed = new Color(1f, 0.165f, 0.235f, 1f);             // #FF2A3C

        private WebGLPointerLock _pointerLock;
        private GameObject _overlayRoot;
        private Text _headerText;
        private Text _statusText;
        private Text _buttonText;
        private AudioSource _audioSource;
        private AudioClip _connectBeep;
        private bool _hasBooted;

        private void Awake()
        {
            _pointerLock = GetComponent<WebGLPointerLock>();
            EnsureEventSystem();
            SetupAudio();
            BuildRuntimeOverlay();
        }

        private void OnEnable()
        {
            GameEvents.OnPauseChanged += HandlePauseChanged;
        }

        private void OnDisable()
        {
            GameEvents.OnPauseChanged -= HandlePauseChanged;
        }

        private void Start()
        {
            ShowBootState();
        }

        private void OnConnectClicked()
        {
            PlayConnectBeep();
            _pointerLock.RequestLock();

            if (_overlayRoot != null)
            {
                _overlayRoot.SetActive(false);
            }

            if (!_hasBooted)
            {
                _hasBooted = true;
                GameEvents.RaiseBootConnected();

                if (!string.IsNullOrWhiteSpace(nextSceneName) &&
                    SceneManager.GetActiveScene().name != nextSceneName &&
                    Application.CanStreamedLevelBeLoaded(nextSceneName))
                {
                    SceneManager.LoadScene(nextSceneName);
                }
            }
        }

        private void HandlePauseChanged(bool isPaused)
        {
            if (!_hasBooted || _overlayRoot == null)
            {
                return;
            }

            if (isPaused)
            {
                ShowPauseState();
            }
            else
            {
                _overlayRoot.SetActive(false);
            }
        }

        private void ShowBootState()
        {
            if (_overlayRoot == null) return;
            _overlayRoot.SetActive(true);
            _headerText.text = "THE ANOMALY  //  BUILD 0.1_SECTOR_04";
            _headerText.color = phosphorGreen;
            _statusText.text = "> MEMORY SIMULATION DETECTED\n> PERMISSION TIER: GUEST\n> AUDIO + POINTER LOCK REQUIRE USER GESTURE";
            _buttonText.text = "[  CLICK TO ATTACH TO PROCESS  ]";
        }

        private void ShowPauseState()
        {
            if (_overlayRoot == null) return;
            _overlayRoot.SetActive(true);
            _headerText.text = "// CONNECTION SUSPENDED";
            _headerText.color = warningRed;
            _statusText.text = "> POINTER LOCK RELEASED (ESC / P)\n> SIMULATION CLOCK FROZEN";
            _buttonText.text = "[  CLICK TO RE-ATTACH  ]";
        }

        private void SetupAudio()
        {
            _audioSource = gameObject.AddComponent<AudioSource>();
            _audioSource.playOnAwake = false;
            _audioSource.ignoreListenerPause = true;
            _audioSource.spatialBlend = 0f;
            _audioSource.volume = 0.25f;

            // Synthesize a short two-tone terminal chime to confirm Web Audio unlocked.
            const int sampleRate = 44100;
            const float duration = 0.16f;
            int sampleCount = Mathf.CeilToInt(sampleRate * duration);
            float[] samples = new float[sampleCount];

            for (int i = 0; i < sampleCount; i++)
            {
                float t = (float)i / sampleRate;
                float freq = t < 0.07f ? 660f : 990f;
                float env = 1f - (t / duration);
                samples[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * env * 0.5f;
            }

            _connectBeep = AudioClip.Create("TerminalConnectBeep", sampleCount, 1, sampleRate, false);
            _connectBeep.SetData(samples, 0);
        }

        private void PlayConnectBeep()
        {
            if (_audioSource != null && _connectBeep != null)
            {
                _audioSource.PlayOneShot(_connectBeep);
            }
        }

        private static void EnsureEventSystem()
        {
            EventSystem existing = FindAnyObjectByType<EventSystem>();
            if (existing != null)
            {
                if (existing.GetComponent<InputSystemUIInputModule>() == null)
                {
                    existing.gameObject.AddComponent<InputSystemUIInputModule>();
                }
                return;
            }

            GameObject esObj = new GameObject("EventSystem");
            esObj.AddComponent<EventSystem>();
            esObj.AddComponent<InputSystemUIInputModule>();
            DontDestroyOnLoad(esObj);
        }

        private void BuildRuntimeOverlay()
        {
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            GameObject canvasObj = new GameObject("BootGateCanvas");
            canvasObj.transform.SetParent(transform, false);

            Canvas canvas = canvasObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1000;

            CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.matchWidthOrHeight = 0.5f;

            canvasObj.AddComponent<GraphicRaycaster>();
            _overlayRoot = canvasObj;

            // Fullscreen dimmed backdrop
            GameObject bgObj = new GameObject("Backdrop");
            bgObj.transform.SetParent(canvasObj.transform, false);
            Image bgImg = bgObj.AddComponent<Image>();
            bgImg.color = backgroundColor;
            RectTransform bgRect = bgImg.rectTransform;
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.offsetMin = Vector2.zero;
            bgRect.offsetMax = Vector2.zero;

            // Centered terminal container
            GameObject panelObj = new GameObject("TerminalPanel");
            panelObj.transform.SetParent(bgObj.transform, false);
            VerticalLayoutGroup layout = panelObj.AddComponent<VerticalLayoutGroup>();
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.spacing = 24f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            RectTransform panelRect = panelObj.GetComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0.5f, 0.5f);
            panelRect.anchorMax = new Vector2(0.5f, 0.5f);
            panelRect.sizeDelta = new Vector2(760f, 340f);

            // Header
            _headerText = CreateText("Header", panelObj.transform, font, 28, FontStyle.Bold, phosphorGreen, TextAnchor.MiddleCenter);

            // Status lines
            _statusText = CreateText("Status", panelObj.transform, font, 16, FontStyle.Normal, mutedGreen, TextAnchor.MiddleCenter);
            _statusText.lineSpacing = 1.4f;

            // Connect / Resume button
            GameObject btnObj = new GameObject("ConnectButton");
            btnObj.transform.SetParent(panelObj.transform, false);
            Image btnImg = btnObj.AddComponent<Image>();
            btnImg.color = new Color(0.118f, 0.231f, 0.169f, 0.9f); // #1E3B2B

            LayoutElement btnLayout = btnObj.AddComponent<LayoutElement>();
            btnLayout.preferredWidth = 420f;
            btnLayout.preferredHeight = 56f;

            Button button = btnObj.AddComponent<Button>();
            ColorBlock colors = button.colors;
            colors.normalColor = new Color(0.118f, 0.231f, 0.169f, 0.95f);
            colors.highlightedColor = new Color(0.224f, 1f, 0.478f, 0.35f);
            colors.pressedColor = new Color(0.224f, 1f, 0.478f, 0.65f);
            colors.selectedColor = colors.highlightedColor;
            button.colors = colors;
            button.onClick.AddListener(OnConnectClicked);

            _buttonText = CreateText("Label", btnObj.transform, font, 18, FontStyle.Bold, phosphorGreen, TextAnchor.MiddleCenter);
            RectTransform lblRect = _buttonText.rectTransform;
            lblRect.anchorMin = Vector2.zero;
            lblRect.anchorMax = Vector2.one;
            lblRect.offsetMin = Vector2.zero;
            lblRect.offsetMax = Vector2.zero;

            // Hint footer
            CreateText("Hint", panelObj.transform, font, 13, FontStyle.Normal, new Color(0.494f, 0.659f, 0.557f, 0.55f), TextAnchor.MiddleCenter)
                .text = "PRESS [ESC] OR [P] ANYTIME TO SUSPEND POINTER LOCK";
        }

        private static Text CreateText(string name, Transform parent, Font font, int fontSize, FontStyle style, Color color, TextAnchor alignment)
        {
            GameObject obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            Text text = obj.AddComponent<Text>();
            text.font = font;
            text.fontSize = fontSize;
            text.fontStyle = style;
            text.color = color;
            text.alignment = alignment;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }
    }
}
