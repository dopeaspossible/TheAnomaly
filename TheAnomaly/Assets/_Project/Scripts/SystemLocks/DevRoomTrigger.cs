using TheAnomaly.Core;
using UnityEngine;
using UnityEngine.UI;

namespace TheAnomaly.SystemLocks
{
    /// <summary>
    /// Act IV climax trigger inside the Out-of-Bounds Dev Room behind the North Overpass.
    /// Escalates permission to ADMIN and displays the Abandoned Build Dev Log #01
    /// alongside a button to continue in Free-Roam Sandbox mode.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class DevRoomTrigger : MonoBehaviour
    {
        private bool _triggered;
        private GameObject _overlayRoot;
        private Camera _mirrorCam;
        private Transform _player;
        private float _mirrorRenderTimer;

        private void Awake()
        {
            GetComponent<BoxCollider>().isTrigger = true;
            GameObject mcObj = GameObject.Find("DevRoom_MirrorCam");
            if (mcObj != null)
            {
                _mirrorCam = mcObj.GetComponent<Camera>();
                if (_mirrorCam != null) _mirrorCam.enabled = false; // Manual throttled render saves ~50% GPU work
            }
        }

        private void Update()
        {
            if (_mirrorCam == null) return;
            if (_player == null)
            {
                GameObject p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) _player = p.transform;
                if (_player == null) return;
            }

            // Only render the Recursive Mirror camera when near the North Overpass / Dev Room, at 10 FPS
            if (_player.position.z < 58f) return;
            _mirrorRenderTimer -= Time.unscaledDeltaTime;
            if (_mirrorRenderTimer <= 0f)
            {
                _mirrorRenderTimer = 0.10f;
                _mirrorCam.Render();
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (_triggered || !other.CompareTag("Player")) return;
            _triggered = true;

            SystemLockManager.Instance?.MarkDevRoomReached();
            WebGLPointerLock.Instance?.ReleaseLock(pauseGame: true);
            ShowDevLogOverlay();
        }

        private void ShowDevLogOverlay()
        {
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            _overlayRoot = new GameObject("DevLogOverlayCanvas");
            Canvas canvas = _overlayRoot.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1200;

            CanvasScaler scaler = _overlayRoot.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            _overlayRoot.AddComponent<GraphicRaycaster>();

            Color phosphor = new Color(0.224f, 1f, 0.478f, 1f);
            Color muted = new Color(0.494f, 0.659f, 0.557f, 0.92f);

            GameObject bg = new GameObject("Backdrop");
            bg.transform.SetParent(_overlayRoot.transform, false);
            Image bgImg = bg.AddComponent<Image>();
            bgImg.color = new Color(0f, 0f, 0f, 0.9f);
            RectTransform bgRect = bgImg.rectTransform;
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.offsetMin = Vector2.zero;
            bgRect.offsetMax = Vector2.zero;

            GameObject panel = new GameObject("Panel");
            panel.transform.SetParent(bg.transform, false);
            VerticalLayoutGroup layout = panel.AddComponent<VerticalLayoutGroup>();
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.spacing = 22f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            RectTransform pRect = panel.GetComponent<RectTransform>();
            pRect.anchorMin = new Vector2(0.5f, 0.5f);
            pRect.anchorMax = new Vector2(0.5f, 0.5f);
            pRect.sizeDelta = new Vector2(820f, 440f);

            CreateText("Title", panel.transform, font, 26, FontStyle.Bold, phosphor,
                "PERMISSION ESCALATED: ADMIN  //  SECTOR_04 BREACHED");

            CreateText("Log", panel.transform, font, 17, FontStyle.Normal, muted,
                "RECOVERED FILE:  /DEV_NOTES/LOG_001_ABANDONED_BUILD.TXT\n\n" +
                "\"Day 412. Kept the rain loop and the 2x2 block running.\n" +
                "If I shut the server down, I forget how the street looked.\n" +
                "None of the background loops are supposed to notice the overpass.\"\n\n" +
                "> LOOK AT THE DESK MONITOR — IT IS WATCHING YOUR LIVE SESSION.");

            CreateText("Footer", panel.transform, font, 14, FontStyle.Bold, phosphor,
                "— END OF VERTICAL SLICE —");

            GameObject btnObj = new GameObject("ContinueButton");
            btnObj.transform.SetParent(panel.transform, false);
            Image btnImg = btnObj.AddComponent<Image>();
            btnImg.color = new Color(0.118f, 0.231f, 0.169f, 0.95f);

            LayoutElement le = btnObj.AddComponent<LayoutElement>();
            le.preferredWidth = 440f;
            le.preferredHeight = 52f;

            Button btn = btnObj.AddComponent<Button>();
            btn.onClick.AddListener(CloseAndContinue);

            Text lbl = CreateText("Label", btnObj.transform, font, 16, FontStyle.Bold, phosphor,
                "[  CONTINUE IN FREE-ROAM SANDBOX  ]");
            RectTransform lRect = lbl.rectTransform;
            lRect.anchorMin = Vector2.zero;
            lRect.anchorMax = Vector2.one;
            lRect.offsetMin = Vector2.zero;
            lRect.offsetMax = Vector2.zero;
        }

        private void CloseAndContinue()
        {
            if (_overlayRoot != null) Destroy(_overlayRoot);
            WebGLPointerLock.Instance?.RequestLock();
        }

        private static Text CreateText(string name, Transform parent, Font font, int size, FontStyle style, Color color, string content)
        {
            GameObject obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            Text txt = obj.AddComponent<Text>();
            txt.font = font;
            txt.fontSize = size;
            txt.fontStyle = style;
            txt.color = color;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.lineSpacing = 1.35f;
            txt.text = content;
            return txt;
        }
    }
}
