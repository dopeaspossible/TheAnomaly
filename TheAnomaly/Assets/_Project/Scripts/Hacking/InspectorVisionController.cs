using System.Collections.Generic;
using TheAnomaly.Core;
using TheAnomaly.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace TheAnomaly.Hacking
{
    /// <summary>
    /// Toggles Inspector Vision ([Tab] or [E]): snaps the scene between gritty 1999 Neo-Noir
    /// and pitch-black #000000 void + razor-sharp #39FF7A / #FF2A3C barycentric wireframes.
    /// Drives Variable Injection, Collider Toggle, and 3-clone Prefab Copy/Paste ([C]/[V]).
    /// </summary>
    public class InspectorVisionController : MonoBehaviour
    {
        [Header("Targeting & Clipboard")]
        [SerializeField] private float inspectRange = 55f;
        [SerializeField] private int maxActiveClones = 3;
        [SerializeField] private float powerStep = 0.05f;
        [SerializeField] private LayerMask raycastMask = ~0;

        [Header("Code Layer Materials")]
        [SerializeField] private Material wireframeGreenMaterial;
        [SerializeField] private Material wireframeRedMaterial;

        [Header("Normal State Snapshot")]
        [SerializeField] private Color normalBackground = new Color(0.051f, 0.086f, 0.075f, 1f); // #0D1613

        private bool _isActive;
        private bool _savedFog;
        private Color _savedBg;
        private CameraClearFlags _savedClearFlags;
        private Material _savedSkybox;
        private Material _characterCodeMaterial;
        private Material _playerGoldenMaterial;
        private ParticleSystem _playerAuraPS;
        private Texture2D _auraRayTex;
        private Material _auraRayMat;

        private readonly Dictionary<Renderer, Material[]> _originalMaterials = new Dictionary<Renderer, Material[]>();
        private readonly List<HackOption> _currentOptions = new List<HackOption>();
        private readonly Queue<GameObject> _activeClones = new Queue<GameObject>();

        private IHackable _hoveredTarget;
        private int _selectedOptionIndex;
        private GameObject _clipboardSource;
        private string _clipboardName = "EMPTY";
        private Vector3 _lastAimHitPoint;
        private bool _hasAimHit;

        private AudioSource _audioSource;
        private AudioClip _toggleClip;
        private AudioClip _commitClip;
        private AudioClip _tickClip;
        private InputAction _scrollAction;
        private float _pendingScrollY;
        private int _lastInputSystemScrollFrame = -1;
        private float _scrollCooldown;
        private bool _isAdjustingPower;
        private float _hackPower = 1f;
        private readonly RaycastHit[] _raycastHits = new RaycastHit[16];

        public bool IsActive => _isActive;
        public IHackable HoveredTarget => _hoveredTarget;
        public IReadOnlyList<HackOption> CurrentOptions => _currentOptions;
        public int SelectedOptionIndex => _selectedOptionIndex;
        public bool IsAdjustingPower => _isAdjustingPower;
        public float HackPower => _hackPower;
        public string ClipboardName => _clipboardName;
        public int ActiveCloneCount => _activeClones.Count;
        public int MaxActiveClones => maxActiveClones;

        private void Awake()
        {
            useGUILayout = false;
            SetupAudio();
            _scrollAction = new InputAction("InspectorScroll", InputActionType.Value, binding: "<Mouse>/scroll", expectedControlType: "Vector2");
            _scrollAction.performed += OnScrollPerformed;
        }

        private void OnEnable()
        {
            _scrollAction?.Enable();
        }

        private void OnDisable()
        {
            _scrollAction?.Disable();
        }

        private void OnDestroy()
        {
            if (_scrollAction != null)
            {
                _scrollAction.performed -= OnScrollPerformed;
                _scrollAction.Dispose();
            }
            if (_characterCodeMaterial != null)
            {
                Destroy(_characterCodeMaterial);
            }
            if (_playerGoldenMaterial != null)
            {
                Destroy(_playerGoldenMaterial);
            }
            if (_auraRayMat != null)
            {
                Destroy(_auraRayMat);
            }
            if (_auraRayTex != null)
            {
                Destroy(_auraRayTex);
            }
        }

        private void OnScrollPerformed(InputAction.CallbackContext ctx)
        {
            if (!_isActive) return;
            Vector2 val = ctx.ReadValue<Vector2>();
            if (!Mathf.Approximately(val.y, 0f))
            {
                _pendingScrollY += val.y;
                _lastInputSystemScrollFrame = Time.frameCount;
            }
        }

        private void OnGUI()
        {
            // OS/IMGUI fallback for Unity Editor Game View & WebGL when Mouse.scroll is skipped during pointer lock.
            if (!_isActive || Event.current == null || Event.current.type != EventType.ScrollWheel) return;
            if (_lastInputSystemScrollFrame == Time.frameCount) return;

            float dy = -Event.current.delta.y; // Invert so scroll up = positive
            if (!Mathf.Approximately(dy, 0f))
            {
                _pendingScrollY += dy;
            }
        }

        private void Update()
        {
            if (WebGLPointerLock.Instance != null && (WebGLPointerLock.Instance.IsPaused || !WebGLPointerLock.Instance.IsGameplayActive))
            {
                return;
            }

            Keyboard kb = Keyboard.current;
            if (kb != null && (kb.tabKey.wasPressedThisFrame || kb.eKey.wasPressedThisFrame))
            {
                SetInspectorActive(!_isActive);
            }

            if (!_isActive)
            {
                return;
            }

            UpdateAimRaycast();
            HandleHackingInput();
        }

        public void SetInspectorActive(bool active)
        {
            if (_isActive == active) return;
            _isActive = active;

            if (_isActive)
            {
                EnterCodeLayer();
            }
            else
            {
                ExitCodeLayer();
            }

            PlayClip(_toggleClip, _isActive ? 1.15f : 0.8f);
            GameEvents.RaiseInspectorVisionChanged(_isActive);
        }

        private void EnterCodeLayer()
        {
            _savedFog = RenderSettings.fog;
            _savedSkybox = RenderSettings.skybox;
            RenderSettings.fog = false;
            RenderSettings.skybox = null;

            Camera cam = Camera.main;
            if (cam != null)
            {
                _savedBg = cam.backgroundColor;
                _savedClearFlags = cam.clearFlags;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.0f, 0.012f, 0.006f, 1f);
            }

            if (_characterCodeMaterial == null && wireframeGreenMaterial != null)
            {
                _characterCodeMaterial = new Material(wireframeGreenMaterial);
                _characterCodeMaterial.SetFloat("_GlowBoost", 2.1f);
            }

            if (_playerGoldenMaterial == null)
            {
                Shader goldShader = Shader.Find("TheAnomaly/GoldenAnomalyCode");
                if (goldShader != null)
                {
                    _playerGoldenMaterial = new Material(goldShader);
                }
            }

            Transform playerTransform = null;
            _originalMaterials.Clear();
            Renderer[] renderers = FindObjectsByType<Renderer>(FindObjectsSortMode.None);
            foreach (Renderer r in renderers)
            {
                if (r == null || r is LineRenderer || r is ParticleSystemRenderer || r is TrailRenderer) continue;

                _originalMaterials[r] = r.sharedMaterials;

                bool isPlayer = r.CompareTag("Player") || r.GetComponentInParent<PlayerMotor>() != null;
                if (isPlayer && playerTransform == null)
                {
                    PlayerMotor pm = r.GetComponentInParent<PlayerMotor>();
                    playerTransform = pm != null ? pm.transform : r.transform;
                }

                HackableTarget hackable = r.GetComponentInParent<HackableTarget>();
                Material overrideMat;
                if (isPlayer && _playerGoldenMaterial != null)
                {
                    overrideMat = _playerGoldenMaterial;
                }
                else if (hackable != null && hackable.IsAntiPlayerNode && wireframeRedMaterial != null)
                {
                    overrideMat = wireframeRedMaterial;
                }
                else if (r is SkinnedMeshRenderer && _characterCodeMaterial != null)
                {
                    overrideMat = _characterCodeMaterial;
                }
                else
                {
                    overrideMat = wireframeGreenMaterial;
                }

                if (overrideMat == null) continue;

                Material[] mats = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = overrideMat;
                r.sharedMaterials = mats;
            }

            SetPlayerGoldenAuraActive(playerTransform, true);
        }

        private void ExitCodeLayer()
        {
            SetPlayerGoldenAuraActive(null, false);
            RenderSettings.fog = _savedFog;
            RenderSettings.skybox = _savedSkybox;

            Camera cam = Camera.main;
            if (cam != null)
            {
                cam.clearFlags = _savedClearFlags;
                cam.backgroundColor = _savedBg.a > 0f ? _savedBg : normalBackground;
            }

            foreach (KeyValuePair<Renderer, Material[]> kvp in _originalMaterials)
            {
                if (kvp.Key != null)
                {
                    kvp.Key.sharedMaterials = kvp.Value;
                }
            }

            _originalMaterials.Clear();
            _hoveredTarget = null;
            _currentOptions.Clear();
        }

        private void UpdateAimRaycast()
        {
            Camera cam = Camera.main;
            if (cam == null) return;

            Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            int hitCount = Physics.RaycastNonAlloc(ray, _raycastHits, inspectRange, raycastMask, QueryTriggerInteraction.Collide);

            _hasAimHit = false;
            RaycastHit closestHit = default;
            float closestDist = float.MaxValue;

            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit h = _raycastHits[i];
                if (h.collider == null || h.collider.CompareTag("Player")) continue;
                if (h.distance < closestDist)
                {
                    closestDist = h.distance;
                    closestHit = h;
                    _hasAimHit = true;
                }
            }

            _lastAimHitPoint = _hasAimHit ? closestHit.point : ray.origin + ray.direction * 14f;

            IHackable found = _hasAimHit ? closestHit.collider.GetComponentInParent<IHackable>() : null;
            if (!ReferenceEquals(found, _hoveredTarget))
            {
                _hoveredTarget = found;
                _selectedOptionIndex = 0;
                _isAdjustingPower = false;
            }

            _currentOptions.Clear();
            if (_hoveredTarget != null)
            {
                _hoveredTarget.GetAvailableOptions(_currentOptions);
                if (_currentOptions.Count > 0)
                {
                    _selectedOptionIndex = Mathf.Clamp(_selectedOptionIndex, 0, _currentOptions.Count - 1);
                }
            }
        }

        private void HandleHackingInput()
        {
            Mouse mouse = Mouse.current;
            Keyboard kb = Keyboard.current;

            if (_scrollCooldown > 0f)
            {
                _scrollCooldown -= Time.unscaledDeltaTime;
            }

            float scrollY = _pendingScrollY;
            _pendingScrollY = 0f;

            if (Mathf.Approximately(scrollY, 0f) && mouse != null)
            {
                scrollY = mouse.scroll.y.ReadValue();
                if (Mathf.Approximately(scrollY, 0f))
                {
                    scrollY = mouse.scroll.y.ReadUnprocessedValue();
                }
            }

            int scrollDir = 0;
            if (_scrollCooldown <= 0f && !Mathf.Approximately(scrollY, 0f))
            {
                if (scrollY > 0.0001f) scrollDir = 1;       // Scroll UP
                else if (scrollY < -0.0001f) scrollDir = -1; // Scroll DOWN
                if (scrollDir != 0) _scrollCooldown = 0.045f;
            }

            // Middle-click or Backspace toggles between SELECT mode and TUNE POWER mode
            bool toggleModePressed = (mouse != null && mouse.middleButton.wasPressedThisFrame) ||
                                     (kb != null && kb.backspaceKey.wasPressedThisFrame);
            if (toggleModePressed && _hoveredTarget != null && _currentOptions.Count > 0)
            {
                if (_hoveredTarget.SupportsPowerDial(_currentOptions[_selectedOptionIndex].Type))
                {
                    _isAdjustingPower = !_isAdjustingPower;
                    PlayClip(_tickClip, _isAdjustingPower ? 1.3f : 0.85f);
                }
                else
                {
                    _isAdjustingPower = false;
                }
            }

            // Direct selection via 1-4 (top row + numpad) locks into Power Tune mode for numeric hacks
            if (kb != null && _currentOptions.Count > 0)
            {
                if (kb.upArrowKey.wasPressedThisFrame)
                {
                    _isAdjustingPower = false;
                    SelectOption((_selectedOptionIndex - 1 + _currentOptions.Count) % _currentOptions.Count);
                }
                else if (kb.downArrowKey.wasPressedThisFrame)
                {
                    _isAdjustingPower = false;
                    SelectOption((_selectedOptionIndex + 1) % _currentOptions.Count);
                }

                if ((kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame) && _currentOptions.Count >= 1) ChooseOptionAndTune(0);
                else if ((kb.digit2Key.wasPressedThisFrame || kb.numpad2Key.wasPressedThisFrame) && _currentOptions.Count >= 2) ChooseOptionAndTune(1);
                else if ((kb.digit3Key.wasPressedThisFrame || kb.numpad3Key.wasPressedThisFrame) && _currentOptions.Count >= 3) ChooseOptionAndTune(2);
                else if ((kb.digit4Key.wasPressedThisFrame || kb.numpad4Key.wasPressedThisFrame) && _currentOptions.Count >= 4) ChooseOptionAndTune(3);

                // Keyboard power adjustment fallback: Left/Right arrows or - / +
                if (_hoveredTarget != null && _currentOptions.Count > 0 && _hoveredTarget.SupportsPowerDial(_currentOptions[_selectedOptionIndex].Type))
                {
                    if (kb.rightArrowKey.wasPressedThisFrame || kb.equalsKey.wasPressedThisFrame || kb.numpadPlusKey.wasPressedThisFrame)
                    {
                        _isAdjustingPower = true;
                        AdjustPower(powerStep);
                    }
                    else if (kb.leftArrowKey.wasPressedThisFrame || kb.minusKey.wasPressedThisFrame || kb.numpadMinusKey.wasPressedThisFrame)
                    {
                        _isAdjustingPower = true;
                        AdjustPower(-powerStep);
                    }
                }
            }

            // Apply scroll wheel: either tune power [0..1] OR cycle options 1..4
            if (scrollDir != 0 && _currentOptions.Count > 0)
            {
                if (_isAdjustingPower && _hoveredTarget != null && _hoveredTarget.SupportsPowerDial(_currentOptions[_selectedOptionIndex].Type))
                {
                    AdjustPower(scrollDir * powerStep);
                }
                else if (_currentOptions.Count > 1)
                {
                    // Scroll up moves to previous option; scroll down moves to next
                    int next = (_selectedOptionIndex - scrollDir + _currentOptions.Count) % _currentOptions.Count;
                    SelectOption(next);
                }
            }

            // Left-click executes selected variable injection (at current HackPower 0..1) or collider toggle
            if (mouse != null && mouse.leftButton.wasPressedThisFrame && _hoveredTarget != null && _currentOptions.Count > 0)
            {
                HackOption opt = _currentOptions[_selectedOptionIndex];
                if (_hoveredTarget.ExecuteOption(opt.Type, _hackPower))
                {
                    PlayClip(_commitClip, 0.8f + _hackPower * 0.4f);
                    GameEvents.RaiseGlitchBurstRequested(0.25f, 0.1f);
                }
            }

            // [C] Copy prefab to 1-slot clipboard
            if (kb != null && kb.cKey.wasPressedThisFrame && _hoveredTarget != null && _hoveredTarget.CanCopyPrefab)
            {
                _clipboardSource = _hoveredTarget.GameObject;
                _clipboardName = _hoveredTarget.DisplayName;
                PlayClip(_commitClip, 1.35f);
            }

            // [V] Paste cloned prefab at reticle (FIFO 3-clone cap)
            if (kb != null && kb.vKey.wasPressedThisFrame && _clipboardSource != null)
            {
                PasteClipboard();
            }
        }

        private void PasteClipboard()
        {
            // Enforce WebGL-safe FIFO cap
            while (_activeClones.Count >= maxActiveClones)
            {
                GameObject oldest = _activeClones.Dequeue();
                if (oldest != null) Destroy(oldest);
            }

            Vector3 spawnPos = _lastAimHitPoint + Vector3.up * 0.8f;
            Quaternion spawnRot = Quaternion.Euler(0f, Camera.main != null ? Camera.main.transform.eulerAngles.y : 0f, 0f);
            GameObject clone = Instantiate(_clipboardSource, spawnPos, spawnRot);
            clone.name = $"{_clipboardName}_Clone";
            _activeClones.Enqueue(clone);

            // Preserve original (non-wireframe) materials for clones spawned during Inspector Vision.
            if (_isActive)
            {
                Renderer[] srcRenderers = _clipboardSource.GetComponentsInChildren<Renderer>(true);
                Renderer[] dstRenderers = clone.GetComponentsInChildren<Renderer>(true);
                int count = Mathf.Min(srcRenderers.Length, dstRenderers.Length);
                for (int i = 0; i < count; i++)
                {
                    if (srcRenderers[i] != null && dstRenderers[i] != null && _originalMaterials.TryGetValue(srcRenderers[i], out Material[] origMats))
                    {
                        _originalMaterials[dstRenderers[i]] = origMats;
                    }
                }
            }

            RuntimeExploitRegistry.Register($"CLONE {_clipboardName}", clone, spawnPos, 25f, () =>
            {
                if (clone != null) Destroy(clone);
            });

            PlayClip(_commitClip, 0.75f);
            GameEvents.RaiseGlitchBurstRequested(0.35f, 0.14f);
        }

        private void PlayClip(AudioClip clip, float pitch)
        {
            if (_audioSource != null && clip != null)
            {
                _audioSource.pitch = pitch;
                _audioSource.PlayOneShot(clip);
            }
        }

        private void ChooseOptionAndTune(int index)
        {
            _selectedOptionIndex = index;
            if (_hoveredTarget != null && index < _currentOptions.Count && _hoveredTarget.SupportsPowerDial(_currentOptions[index].Type))
            {
                _isAdjustingPower = true;
            }
            else
            {
                _isAdjustingPower = false;
            }
            PlayClip(_tickClip, 1.15f + index * 0.08f);
        }

        private void AdjustPower(float delta)
        {
            float updated = Mathf.Clamp01(Mathf.Round((_hackPower + delta) * 20f) / 20f);
            if (!Mathf.Approximately(updated, _hackPower))
            {
                _hackPower = updated;
                PlayClip(_tickClip, 0.8f + _hackPower * 0.6f);
            }
        }

        private void SelectOption(int index)
        {
            if (index == _selectedOptionIndex) return;
            _selectedOptionIndex = index;
            PlayClip(_tickClip, 1f + index * 0.08f);
        }

        private void SetupAudio()
        {
            _audioSource = gameObject.AddComponent<AudioSource>();
            _audioSource.playOnAwake = false;
            _audioSource.spatialBlend = 0f;
            _audioSource.volume = 0.22f;

            _toggleClip = CreateTone("InspectorToggle", 440f, 880f, 0.09f);
            _commitClip = CreateTone("HackCommit", 740f, 1180f, 0.08f);
            _tickClip = CreateTone("InspectorTick", 900f, 1050f, 0.03f);
        }

        private void SetPlayerGoldenAuraActive(Transform playerRoot, bool active)
        {
            if (!active)
            {
                if (_playerAuraPS != null)
                {
                    _playerAuraPS.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    _playerAuraPS.gameObject.SetActive(false);
                }
                return;
            }

            if (playerRoot == null) return;

            if (_playerAuraPS == null)
            {
                const int w = 64, h = 16;
                _auraRayTex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                _auraRayTex.wrapMode = TextureWrapMode.Clamp;
                Color[] pix = new Color[w * h];
                for (int y = 0; y < h; y++)
                {
                    float vy = Mathf.Abs((y / (float)(h - 1)) * 2f - 1f);
                    float yFall = Mathf.Pow(Mathf.Clamp01(1f - vy), 2.2f);
                    for (int x = 0; x < w; x++)
                    {
                        float vx = Mathf.Abs((x / (float)(w - 1)) * 2f - 1f);
                        float xFall = Mathf.Pow(Mathf.Clamp01(1f - vx), 1.6f);
                        pix[y * w + x] = new Color(1f, 1f, 1f, yFall * xFall);
                    }
                }
                _auraRayTex.SetPixels(pix);
                _auraRayTex.Apply();

                Shader sh = Shader.Find("Sprites/Default");
                _auraRayMat = new Material(sh);
                _auraRayMat.mainTexture = _auraRayTex;

                GameObject auraObj = new GameObject("Neo_GoldenCodeAura");
                auraObj.transform.SetParent(playerRoot, false);
                auraObj.transform.localPosition = new Vector3(0f, 1.05f, 0f);

                _playerAuraPS = auraObj.AddComponent<ParticleSystem>();
                var main = _playerAuraPS.main;
                main.loop = true;
                main.simulationSpace = ParticleSystemSimulationSpace.Local;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.22f, 0.48f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.2f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.16f);
                main.startColor = new ParticleSystem.MinMaxGradient(
                    new Color(1.0f, 0.72f, 0.18f, 0.85f),
                    new Color(1.0f, 0.98f, 0.85f, 0.95f));
                main.maxParticles = 140;

                var em = _playerAuraPS.emission;
                em.rateOverTime = 135f;

                var shape = _playerAuraPS.shape;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = new Vector3(0.42f, 1.38f, 0.30f);

                var colLife = _playerAuraPS.colorOverLifetime;
                colLife.enabled = true;
                Gradient g = new Gradient();
                g.SetKeys(
                    new[] { new GradientColorKey(new Color(1f, 0.98f, 0.88f), 0f), new GradientColorKey(new Color(1f, 0.65f, 0.12f), 1f) },
                    new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.95f, 0.18f), new GradientAlphaKey(0f, 1f) });
                colLife.color = g;

                var psr = auraObj.GetComponent<ParticleSystemRenderer>();
                psr.renderMode = ParticleSystemRenderMode.Stretch;
                psr.velocityScale = 0.09f;
                psr.lengthScale = 3.2f;
                psr.sharedMaterial = _auraRayMat;
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
            }

            _playerAuraPS.gameObject.SetActive(true);
            _playerAuraPS.Play();
        }

        private static AudioClip CreateTone(string name, float f0, float f1, float duration)
        {
            const int sr = 22050;
            int count = Mathf.CeilToInt(sr * duration);
            float[] data = new float[count];
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / sr;
                float norm = t / duration;
                float env = 1f - norm;
                data[i] = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(f0, f1, norm) * t) * env * 0.5f;
            }

            AudioClip clip = AudioClip.Create(name, count, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
