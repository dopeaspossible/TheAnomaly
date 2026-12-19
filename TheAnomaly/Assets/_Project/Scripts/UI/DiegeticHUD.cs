using TheAnomaly.Core;
using TheAnomaly.Player;
using TheAnomaly.Simulation;
using TheAnomaly.SystemLocks;
using TheAnomaly.Vehicles;
using UnityEngine;
using UnityEngine.UI;

namespace TheAnomaly.UI
{
    /// <summary>
    /// Diegetic 1999 Neo-Noir HUD showing Permission tier, Focus meter,
    /// Bullet Time indicator, Exception Trace placeholder, crosshair reticle,
    /// and context interaction prompts.
    /// </summary>
    public class DiegeticHUD : MonoBehaviour
    {
        [SerializeField] private VehicleInteraction vehicleInteraction;
        [SerializeField] private DisruptorWeapon weapon;

        private readonly Color _phosphor = new Color(0.224f, 1f, 0.478f, 1f);     // #39FF7A
        private readonly Color _muted = new Color(0.494f, 0.659f, 0.557f, 0.85f); // #7EA88E
        private readonly Color _warnRed = new Color(1f, 0.165f, 0.235f, 1f);      // #FF2A3C
        private readonly Color _darkBg = new Color(0.039f, 0.055f, 0.051f, 0.72f);

        private GameObject _canvasRoot;
        private Text _statusHeader;
        private Text _objectiveText;
        private Text _toastText;
        private Text _promptText;
        private Image _focusFill;
        private RectTransform _reticleRect;
        private Image _reticleImage;
        private Texture2D _reticleDotTex;
        private Sprite _reticleDotSprite;

        private float _focusNormalized = 1f;
        private float _traceValue;
        private bool _bulletTimeActive;
        private float _currentTimeScale = 1f;
        private float _reticlePunch;
        private PermissionLevel _permission = PermissionLevel.Guest;

        private bool _lastVisible = true;
        private string _lastHeader;
        private Color _lastHeaderColor;
        private string _lastObjective;
        private string _lastToast;
        private Color _lastToastColor;
        private string _lastPrompt;
        private float _lastFocusShown = -1f;
        private Color _lastFocusColor;
        private bool _lastReticleVisible = true;
        private float _lastReticleSize = -1f;
        private Color _lastReticleColor;
        private int _lastSpeedKmh = -1;
        private string _lastGear;
        private int _lastTraceInt = -1;
        private int _lastAgentCount = -1;
        private bool _lastBtHeader;
        private float _lastBtScaleHeader = -1f;
        private PermissionLevel _lastPermHeader = (PermissionLevel)(-1);

        private void Awake()
        {
            if (vehicleInteraction == null) vehicleInteraction = FindAnyObjectByType<VehicleInteraction>();
            if (weapon == null) weapon = FindAnyObjectByType<DisruptorWeapon>();
            BuildCanvas();
        }

        private void OnEnable()
        {
            GameEvents.OnFocusChanged += HandleFocusChanged;
            GameEvents.OnBulletTimeChanged += HandleBulletTimeChanged;
            GameEvents.OnAnomalyTraceChanged += HandleTraceChanged;
            GameEvents.OnPermissionChanged += HandlePermissionChanged;
            if (weapon != null) weapon.OnFired += HandleWeaponFired;
        }

        private void OnDisable()
        {
            GameEvents.OnFocusChanged -= HandleFocusChanged;
            GameEvents.OnBulletTimeChanged -= HandleBulletTimeChanged;
            GameEvents.OnAnomalyTraceChanged -= HandleTraceChanged;
            GameEvents.OnPermissionChanged -= HandlePermissionChanged;
            if (weapon != null) weapon.OnFired -= HandleWeaponFired;
        }

        private void Update()
        {
            if (_canvasRoot == null) return;

            bool visible = WebGLPointerLock.Instance == null ||
                           (WebGLPointerLock.Instance.IsGameplayActive && !WebGLPointerLock.Instance.IsPaused);
            if (visible != _lastVisible)
            {
                _lastVisible = visible;
                _canvasRoot.SetActive(visible);
            }
            if (!visible) return;

            UpdateHeader();
            UpdateObjectiveAndToast();
            UpdateFocusBar();
            UpdateReticle(Time.unscaledDeltaTime);
            UpdatePrompt();
        }

        private void UpdateHeader()
        {
            int agents = AgentPossession.Instance != null ? AgentPossession.Instance.ActiveAgentCount : 0;
            int traceInt = Mathf.RoundToInt(_traceValue);
            bool btChanged = _bulletTimeActive != _lastBtHeader || (_bulletTimeActive && Mathf.Abs(_currentTimeScale - _lastBtScaleHeader) >= 0.01f);
            if (traceInt == _lastTraceInt && agents == _lastAgentCount && _permission == _lastPermHeader && !btChanged)
            {
                return;
            }

            _lastTraceInt = traceInt;
            _lastAgentCount = agents;
            _lastPermHeader = _permission;
            _lastBtHeader = _bulletTimeActive;
            _lastBtScaleHeader = _currentTimeScale;

            string btTag = _bulletTimeActive ? $"   [BULLET_TIME {_currentTimeScale:0.00}x]" : string.Empty;
            string agentTag = agents > 0 ? $"   [DAEMONS: {agents}]" : string.Empty;
            string header = $"SECTOR_04  //  PERM: {_permission.ToString().ToUpperInvariant()}  //  TRACE: {traceInt:000}%{agentTag}{btTag}";
            if (header != _lastHeader)
            {
                _lastHeader = header;
                _statusHeader.text = header;
            }

            Color col = (agents > 0 || _traceValue >= 65f) ? _warnRed : (_bulletTimeActive ? _phosphor : _muted);
            if (col != _lastHeaderColor)
            {
                _lastHeaderColor = col;
                _statusHeader.color = col;
            }
        }

        private void UpdateObjectiveAndToast()
        {
            if (SystemLockManager.Instance == null) return;

            if (_objectiveText != null)
            {
                string objRaw = SystemLockManager.Instance.GetCurrentObjective();
                if (objRaw != _lastObjective)
                {
                    _lastObjective = objRaw;
                    _objectiveText.text = $"OBJ: {objRaw}";
                }
            }

            if (_toastText != null)
            {
                string toast = SystemLockManager.Instance.CurrentToast;
                if (toast != _lastToast)
                {
                    _lastToast = toast;
                    _toastText.text = toast;
                }

                Color tCol = SystemLockManager.Instance.CurrentToastIsWarning ? _warnRed : _phosphor;
                if (tCol != _lastToastColor)
                {
                    _lastToastColor = tCol;
                    _toastText.color = tCol;
                }
            }
        }

        private void UpdateFocusBar()
        {
            if (_focusFill == null) return;
            if (Mathf.Abs(_focusNormalized - _lastFocusShown) > 0.002f)
            {
                _lastFocusShown = _focusNormalized;
                _focusFill.rectTransform.anchorMax = new Vector2(_focusNormalized, 1f);
            }

            Color fCol = _focusNormalized < 0.2f ? _warnRed : (_bulletTimeActive ? _phosphor : _muted);
            if (fCol != _lastFocusColor)
            {
                _lastFocusColor = fCol;
                _focusFill.color = fCol;
            }
        }

        private void UpdateReticle(float udt)
        {
            if (_reticleRect == null) return;
            bool inVehicle = vehicleInteraction != null && vehicleInteraction.IsInVehicle;
            bool showReticle = !inVehicle;
            if (showReticle != _lastReticleVisible)
            {
                _lastReticleVisible = showReticle;
                _reticleRect.gameObject.SetActive(showReticle);
            }
            if (!showReticle) return;

            if (_reticlePunch > 0.01f)
            {
                _reticlePunch = Mathf.Lerp(_reticlePunch, 0f, 1f - Mathf.Exp(-14f * udt));
            }
            else
            {
                _reticlePunch = 0f;
            }

            bool combatReady = weapon != null && (weapon.IsDrawn || weapon.IsForcePalmActive);
            float size = (_bulletTimeActive ? 8f : (combatReady ? 6.4f : 4f)) + _reticlePunch;
            if (Mathf.Abs(size - _lastReticleSize) > 0.05f)
            {
                _lastReticleSize = size;
                _reticleRect.sizeDelta = new Vector2(size, size);
            }

            Color rCol = (_bulletTimeActive || combatReady) ? _phosphor : new Color(0.494f, 0.659f, 0.557f, 0.55f);
            if (rCol != _lastReticleColor)
            {
                _lastReticleColor = rCol;
                _reticleImage.color = rCol;
            }
        }

        private void UpdatePrompt()
        {
            string nextPrompt;
            SystemLockNode node = SystemLockNode.ActiveNearbyNode;
            HardlinePhone phone = HardlinePhone.ActiveNearbyPhone;
            if (node != null)
            {
                _lastSpeedKmh = -1;
                int filled = Mathf.RoundToInt(node.HoldProgress * 10f);
                string bar = new string('#', filled) + new string('-', 10 - filled);
                nextPrompt = $"HOLD [F] DISABLE {node.DisplayName} [{bar}]";
            }
            else if (phone != null)
            {
                _lastSpeedKmh = -1;
                int filled = Mathf.RoundToInt(phone.HoldProgress * 10f);
                string bar = new string('#', filled) + new string('-', 10 - filled);
                nextPrompt = $"HOLD [F] {phone.PhoneLabel} — FLUSH TRACE [{bar}]";
            }
            else if (vehicleInteraction != null && vehicleInteraction.IsInVehicle && vehicleInteraction.CurrentVehicle != null)
            {
                ArcadeCarController car = vehicleInteraction.CurrentVehicle;
                int kmh = Mathf.RoundToInt(car.SpeedKmh);
                string gear = car.GearLabel;
                if (kmh == _lastSpeedKmh && gear == _lastGear) return;
                _lastSpeedKmh = kmh;
                _lastGear = gear;
                nextPrompt = $"{kmh:000} KM/H   [G:{gear}]   |   [SPACE] DRIFT   |   [F] EXIT";
            }
            else if (vehicleInteraction != null && vehicleInteraction.NearestVehicle != null)
            {
                _lastSpeedKmh = -1;
                nextPrompt = "[F] JACK SEDAN_1999";
            }
            else if (_bulletTimeActive)
            {
                _lastSpeedKmh = -1;
                nextPrompt = "[SPACE] PARKOUR SUPER-JUMP READY";
            }
            else if (weapon != null && weapon.IsForcePalmActive)
            {
                _lastSpeedKmh = -1;
                nextPrompt = "FORCE PALM READY   |   [LMB] TELEKINETIC PUSH   |   [H] LOWER";
            }
            else if (weapon != null && weapon.IsDrawn)
            {
                _lastSpeedKmh = -1;
                nextPrompt = "PISTOL DRAWN   |   [LMB] SHOOT   |   [G] HOLSTER";
            }
            else
            {
                _lastSpeedKmh = -1;
                nextPrompt = string.Empty;
            }

            if (nextPrompt != _lastPrompt)
            {
                _lastPrompt = nextPrompt;
                _promptText.text = nextPrompt;
            }
        }

        private void HandleFocusChanged(float norm) => _focusNormalized = norm;
        private void HandleBulletTimeChanged(bool active, float scale) { _bulletTimeActive = active; _currentTimeScale = scale; }
        private void HandleTraceChanged(float trace) => _traceValue = trace;
        private void HandlePermissionChanged(PermissionLevel level) => _permission = level;
        private void HandleWeaponFired() => _reticlePunch = 8f;

        private void BuildCanvas()
        {
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            _canvasRoot = new GameObject("DiegeticHUD_Canvas");
            _canvasRoot.transform.SetParent(transform, false);

            Canvas canvas = _canvasRoot.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;

            CanvasScaler scaler = _canvasRoot.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);

            // Top-left header
            _statusHeader = CreateText("StatusHeader", _canvasRoot.transform, font, 14, FontStyle.Bold, _muted, TextAnchor.UpperLeft);
            RectTransform hRect = _statusHeader.rectTransform;
            hRect.anchorMin = new Vector2(0f, 1f);
            hRect.anchorMax = new Vector2(0f, 1f);
            hRect.pivot = new Vector2(0f, 1f);
            hRect.anchoredPosition = new Vector2(20f, -16f);
            hRect.sizeDelta = new Vector2(820f, 28f);

            // Top-left Focus Bar background
            GameObject barBg = new GameObject("FocusBarBg");
            barBg.transform.SetParent(_canvasRoot.transform, false);
            Image bgImg = barBg.AddComponent<Image>();
            bgImg.color = _darkBg;
            RectTransform bgRect = bgImg.rectTransform;
            bgRect.anchorMin = new Vector2(0f, 1f);
            bgRect.anchorMax = new Vector2(0f, 1f);
            bgRect.pivot = new Vector2(0f, 1f);
            bgRect.anchoredPosition = new Vector2(20f, -44f);
            bgRect.sizeDelta = new Vector2(240f, 10f);

            // Focus Bar fill
            GameObject barFill = new GameObject("FocusBarFill");
            barFill.transform.SetParent(barBg.transform, false);
            _focusFill = barFill.AddComponent<Image>();
            _focusFill.color = _muted;
            RectTransform fRect = _focusFill.rectTransform;
            fRect.anchorMin = Vector2.zero;
            fRect.anchorMax = Vector2.one;
            fRect.offsetMin = new Vector2(1f, 1f);
            fRect.offsetMax = new Vector2(-1f, -1f);

            // Top-left Objective line under Focus Bar
            _objectiveText = CreateText("Objective", _canvasRoot.transform, font, 12, FontStyle.Normal, _phosphor, TextAnchor.UpperLeft);
            RectTransform oRect = _objectiveText.rectTransform;
            oRect.anchorMin = new Vector2(0f, 1f);
            oRect.anchorMax = new Vector2(0f, 1f);
            oRect.pivot = new Vector2(0f, 1f);
            oRect.anchoredPosition = new Vector2(20f, -62f);
            oRect.sizeDelta = new Vector2(860f, 24f);

            // Upper-center Anti-Player Tell / System Toast
            _toastText = CreateText("SystemToast", _canvasRoot.transform, font, 16, FontStyle.Bold, _warnRed, TextAnchor.UpperCenter);
            RectTransform tRect = _toastText.rectTransform;
            tRect.anchorMin = new Vector2(0.5f, 1f);
            tRect.anchorMax = new Vector2(0.5f, 1f);
            tRect.pivot = new Vector2(0.5f, 1f);
            tRect.anchoredPosition = new Vector2(0f, -68f);
            tRect.sizeDelta = new Vector2(900f, 30f);

            // Center minimal circular dot reticle (20% smaller, same colors)
            GameObject retObj = new GameObject("Reticle");
            retObj.transform.SetParent(_canvasRoot.transform, false);
            _reticleImage = retObj.AddComponent<Image>();
            _reticleImage.sprite = CreateReticleDotSprite();
            _reticleImage.color = _muted;
            _reticleRect = _reticleImage.rectTransform;
            _reticleRect.anchorMin = new Vector2(0.5f, 0.5f);
            _reticleRect.anchorMax = new Vector2(0.5f, 0.5f);
            _reticleRect.sizeDelta = new Vector2(4.8f, 4.8f);

            // Bottom-center prompt
            _promptText = CreateText("InteractPrompt", _canvasRoot.transform, font, 17, FontStyle.Bold, _phosphor, TextAnchor.LowerCenter);
            RectTransform pRect = _promptText.rectTransform;
            pRect.anchorMin = new Vector2(0.5f, 0f);
            pRect.anchorMax = new Vector2(0.5f, 0f);
            pRect.pivot = new Vector2(0.5f, 0f);
            pRect.anchoredPosition = new Vector2(0f, 34f);
            pRect.sizeDelta = new Vector2(700f, 36f);

            // Bottom-right compact controls legend
            Text legend = CreateText("ControlsLegend", _canvasRoot.transform, font, 12, FontStyle.Normal, new Color(0.494f, 0.659f, 0.557f, 0.62f), TextAnchor.LowerRight);
            legend.text = "[WASD] MOVE  [V] FLY  [Q/RMB] BULLET TIME  [G] GUN  [H] FORCE  [TAB/E] INSPECTOR  [F] CAR  [0/O] SETTINGS  [ESC/P] PAUSE";
            RectTransform lRect = legend.rectTransform;
            lRect.anchorMin = new Vector2(1f, 0f);
            lRect.anchorMax = new Vector2(1f, 0f);
            lRect.pivot = new Vector2(1f, 0f);
            lRect.anchoredPosition = new Vector2(-18f, 12f);
            lRect.sizeDelta = new Vector2(900f, 24f);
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

        private Sprite CreateReticleDotSprite()
        {
            const int s = 32;
            _reticleDotTex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            _reticleDotTex.wrapMode = TextureWrapMode.Clamp;
            _reticleDotTex.filterMode = FilterMode.Bilinear;
            Color[] pix = new Color[s * s];
            float half = (s - 1) * 0.5f;
            float radius = half - 1.5f;
            for (int y = 0; y < s; y++)
            {
                for (int x = 0; x < s; x++)
                {
                    float dx = x - half;
                    float dy = y - half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = Mathf.Clamp01(radius + 1.0f - dist);
                    pix[y * s + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            _reticleDotTex.SetPixels(pix);
            _reticleDotTex.Apply();
            _reticleDotSprite = Sprite.Create(_reticleDotTex, new Rect(0f, 0f, s, s), new Vector2(0.5f, 0.5f), s);
            return _reticleDotSprite;
        }

        private void OnDestroy()
        {
            if (_reticleDotSprite != null) Destroy(_reticleDotSprite);
            if (_reticleDotTex != null) Destroy(_reticleDotTex);
        }
    }
}
