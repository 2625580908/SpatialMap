using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;

namespace GeoSandbox
{
    public sealed class GeoSandboxPage : MonoBehaviour
    {
        public GeoSandboxController sandbox;
        public Font font;
        public Texture2D googleMapsLogo;
        public bool spatialMode;
        [SerializeField] GameObject page;
        [SerializeField] InputField credentials, geocodeCredential, search;
        [SerializeField] Text status, location, scaleLabel;
        [SerializeField] Slider progress, zoom;
        [SerializeField] Button connect, find, cancel, reset, rotateLeft, rotateRight, heightUp, heightDown;
        [SerializeField] Toggle placementLock;
        readonly Color ink = new Color(.86f, .93f, .97f);
        readonly Color accent = new Color(.16f, .79f, .7f);
        readonly Color muted = new Color(.59f, .71f, .78f);
        readonly Color surface = new Color(.052f, .086f, .12f, .99f);
        readonly Color stroke = new Color(.16f, .25f, .31f);

        void Start()
        {
            Build();
            if (!sandbox.enabled)
            { SetStatus(sandbox.Status); connect.interactable = find.interactable = false; return; }
            connect.onClick.AddListener(() => sandbox.Connect("", ""));
            search.onValueChanged.AddListener(_ => UpdateSearchVisibility());
            UpdateSearchVisibility();
            find.onClick.AddListener(() => sandbox.Search(search.text));
            search.onEndEdit.AddListener(value =>
            {
                if (UnityEngine.InputSystem.Keyboard.current?.enterKey.isPressed == true) sandbox.Search(value);
            });
            cancel.onClick.AddListener(sandbox.CancelSearch);
            reset.onClick.AddListener(() => { sandbox.ResetView(); zoom.SetValueWithoutNotify(1); });
            rotateLeft.onClick.AddListener(() => sandbox.Rotate(-15));
            rotateRight.onClick.AddListener(() => sandbox.Rotate(15));
            heightUp.onClick.AddListener(() => sandbox.AdjustHeight(25));
            heightDown.onClick.AddListener(() => sandbox.AdjustHeight(-25));
            zoom.onValueChanged.AddListener(sandbox.SetZoom);
            placementLock.SetIsOnWithoutNotify(sandbox.IsPlacementLocked);
            placementLock.onValueChanged.AddListener(sandbox.SetPlacementLocked);
            sandbox.StatusChanged += SetStatus;
            sandbox.LocationChanged += SetLocation;
            SetStatus(sandbox.Status); SetLocation(sandbox.Location);
        }
        void OnDestroy()
        {
            if (sandbox == null) return;
            sandbox.StatusChanged -= SetStatus;
            sandbox.LocationChanged -= SetLocation;
        }
        void SetStatus(string value) { status.text = value; }
        void SetLocation(string value) { location.text = value; }
        void UpdateSearchVisibility()
        {
            bool hasText = !string.IsNullOrEmpty(search.text);
            search.placeholder.gameObject.SetActive(!hasText);
            search.textComponent.gameObject.SetActive(hasText);
        }
        void Update()
        {
            if (page == null || !sandbox.enabled) return;
            progress.value = sandbox.Progress / 100;
            zoom.SetValueWithoutNotify(sandbox.Zoom);
            scaleLabel.text = sandbox.IsOffline ? sandbox.Zoom.ToString("F2") + " ×    /    本地沙盘" :
                sandbox.Zoom.ToString("F2") + " ×    /    视野 " + sandbox.AreaWidth.ToString("F0") + " m";
        }

        public void Build()
        {
            if (page != null)
            {
                page.GetComponent<CanvasScaler>().matchWidthOrHeight = 1;
                RemoveCredentialControls();
                return;
            }
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (FindFirstObjectByType<EventSystem>() == null)
            {
                var events = new GameObject("Geo Sandbox EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
                events.transform.SetParent(transform, false);
                events.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
            }
            page = new GameObject("Map Sandbox UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            page.transform.SetParent(transform, false);
            page.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = page.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(720, 1020);
            scaler.matchWidthOrHeight = 1;
            var root = page.GetComponent<RectTransform>();
            var panel = FramedBox(root, "Controls", 0, 0, 720, 1020,
                new Color(.024f, .044f, .067f, .99f), stroke);
            Box(panel, "Brand Accent", 24, 24, 5, 44, accent);
            Label(panel, sandbox.IsOffline ? "离线沙盘" : sandbox.IsDomestic ? "国内在线沙盘" : "地图沙盘", 44, 16, 460, 58, 36);
            connect = Action(panel, "重新加载", 528, 20, 168, 60, false);
            search = Field(panel, sandbox.IsOffline ? "本地模型名称" : sandbox.IsDomesticSearch ?
                "全国地址或纬度,经度" : sandbox.IsDomestic ?
                "示例区域或范围内经纬度" : "城市、地址或经纬度", 24, 104, 488, 76);
            search.text = sandbox.settings.initialPlace;
            find = Action(panel, "搜索", 532, 104, 164, 76);
            location = Label(panel, sandbox.settings.initialPlace, 24, 204, 488, 72, 24, muted);
            cancel = Action(panel, "取消", 532, 202, 164, 60, false);
            Box(panel, "Search Divider", 24, 290, 672, 1, stroke);
            scaleLabel = Label(panel, sandbox.IsOffline ? "1.00 ×    /    本地沙盘" :
                "1.00 ×    /    桌面视野", 24, 312, 672, 46, 28, accent);
            zoom = Bar(panel, "Zoom", 24, 378, 672, 48, .5f, 2.5f, 1);
            Label(panel, "0.5 ×", 24, 432, 160, 34, 22, muted);
            Label(panel, "2.5 ×", 600, 432, 96, 34, 22, muted);
            rotateLeft = Action(panel, "左转 15°", 24, 486, 208, 68, false);
            reset = Action(panel, "复位", 256, 486, 208, 68, false);
            rotateRight = Action(panel, "右转 15°", 488, 486, 208, 68, false);
            heightDown = Action(panel, "地面上移 25 m", 24, 578, 324, 68, false);
            heightUp = Action(panel, "地面下移 25 m", 372, 578, 324, 68, false);
            placementLock = LockToggle(panel, 24, 674);
            Box(panel, "Status Divider", 24, 748, 672, 1, stroke);
            status = Label(panel, sandbox.Status, 24, 766, 672, 82, 24);
            progress = Bar(panel, "Progress", 24, 858, 672, 8, 0, 1, 0);
            progress.interactable = false;
            if (sandbox.IsDomestic)
                Label(panel, sandbox.IsDomesticSearch ?
                    "天地图地址搜索 · 星图地球白模\n全国统一入口 · 在线按视野加载\n实际建筑覆盖以已授权服务为准" :
                    sandbox.settings.domesticAttribution +
                    "\n国内网络在线加载 · 非全国城市搜索\n当前仅覆盖示例区域 · 需保持联网",
                    24, 884, 672, 120, 20, muted);
            if (!sandbox.IsDomestic && googleMapsLogo != null)
            {
                var logo = Rect(panel, "Google Maps Attribution", 24, 984,
                    24f * googleMapsLogo.width / googleMapsLogo.height, 24).gameObject.AddComponent<RawImage>();
                logo.texture = googleMapsLogo; logo.raycastTarget = false;
            }
            UpdateSearchVisibility();
            RemoveCredentialControls();
        }

        public void Rebuild()
        {
            if (Application.isPlaying) return;
            if (page != null) DestroyImmediate(page);
            page = null;
            credentials = geocodeCredential = null;
            Build();
        }

        void RemoveCredentialControls()
        {
            // Backwards compatibility for existing serialized scenes.
            if (credentials != null) { credentials.text = ""; credentials.gameObject.SetActive(false); }
            if (geocodeCredential != null) { geocodeCredential.text = ""; geocodeCredential.gameObject.SetActive(false); }
            page.transform.Find("Controls/Ion Token Help")?.gameObject.SetActive(false);
        }

        RectTransform Rect(Transform parent, string name, float x, float y, float width, float height)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, -y); rect.sizeDelta = new Vector2(width, height);
            return rect;
        }
        RectTransform Box(Transform parent, string name, float x, float y, float width, float height, Color color)
        {
            var rect = Rect(parent, name, x, y, width, height);
            rect.gameObject.AddComponent<Image>().color = color;
            return rect;
        }
        RectTransform FramedBox(Transform parent, string name, float x, float y, float width, float height,
            Color color, Color border)
        {
            var rect = Box(parent, name, x, y, width, height, color);
            Box(rect, "Top Edge", 0, 0, width, 1, border).GetComponent<Image>().raycastTarget = false;
            Box(rect, "Bottom Edge", 0, height - 1, width, 1, border).GetComponent<Image>().raycastTarget = false;
            Box(rect, "Left Edge", 0, 0, 1, height, border).GetComponent<Image>().raycastTarget = false;
            Box(rect, "Right Edge", width - 1, 0, 1, height, border).GetComponent<Image>().raycastTarget = false;
            return rect;
        }
        Text Label(Transform parent, string value, float x, float y, float width, float height, int size, Color? color = null)
        {
            var text = Rect(parent, value, x, y, width, height).gameObject.AddComponent<Text>();
            text.font = font; text.fontSize = size; text.color = color ?? ink;
            text.lineSpacing = 1.35f;
            text.text = value; text.supportRichText = false; text.raycastTarget = false;
            text.alignment = TextAnchor.MiddleLeft;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            return text;
        }
        InputField Field(Transform parent, string hint, float x, float y, float width, float height, bool secret = false)
        {
            var rect = FramedBox(parent, hint, x, y, width, height, new Color(.024f, .044f, .067f), accent);
            var field = rect.gameObject.AddComponent<InputField>();
            field.targetGraphic = rect.GetComponent<Image>();
            field.textComponent = Label(rect, "", 24, 16, width - 48, height - 32, 30);
            field.placeholder = Label(rect, hint, 24, 16, width - 48, height - 32, 28, muted);
            field.textComponent.alignment = TextAnchor.MiddleLeft;
            ((Text)field.placeholder).alignment = TextAnchor.MiddleLeft;
            field.contentType = secret ? InputField.ContentType.Password : InputField.ContentType.Standard;
            field.characterLimit = secret ? 512 : 256;
            field.selectionColor = new Color(.16f, .79f, .7f, .35f);
            var colors = field.colors; colors.selectedColor = new Color(.4f, .85f, .75f); field.colors = colors;
            return field;
        }
        Button Action(Transform parent, string value, float x, float y, float width, float height, bool primary = true)
        {
            var rect = FramedBox(parent, value, x, y, width, height,
                primary ? accent : new Color(.095f, .155f, .20f), primary ? accent : stroke);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = rect.GetComponent<Image>();
            var text = Label(rect, value, 12, 8, width - 24, height - 16, 28, primary ? new Color(.03f, .11f, .12f) : ink);
            text.alignment = TextAnchor.MiddleCenter;
            var colors = button.colors;
            colors.highlightedColor = new Color(.82f, 1, .96f);
            colors.pressedColor = new Color(.58f, .79f, .74f);
            colors.selectedColor = new Color(.82f, 1, .96f);
            colors.disabledColor = new Color(.4f, .48f, .52f, .7f);
            button.colors = colors;
            return button;
        }
        Slider Bar(Transform parent, string name, float x, float y, float width, float height, float min, float max, float value)
        {
            var rect = Rect(parent, name, x, y, width, height);
            var hitTarget = rect.gameObject.AddComponent<Image>();
            hitTarget.color = Color.clear;
            var slider = rect.gameObject.AddComponent<Slider>();
            var track = Box(rect, "Track", 0, height > 12 ? (height - 12) * .5f : 0, width, Mathf.Min(12, height), stroke);
            track.GetComponent<Image>().raycastTarget = false;
            var fill = Box(track, "Fill", 0, 0, width, Mathf.Min(12, height), accent);
            fill.GetComponent<Image>().raycastTarget = false;
            fill.anchorMin = Vector2.zero; fill.anchorMax = Vector2.one; fill.offsetMin = fill.offsetMax = Vector2.zero;
            slider.fillRect = fill; slider.targetGraphic = hitTarget;
            if (height > 12)
            {
                var handleArea = Rect(rect, "Handle Area", 20, 0, width - 40, height);
                var handle = Box(handleArea, "Handle", 0, 0, 40, height, ink);
                handle.anchorMin = Vector2.zero;
                handle.anchorMax = new Vector2(0, 1);
                handle.pivot = new Vector2(.5f, .5f);
                handle.sizeDelta = new Vector2(40, 0);
                handle.anchoredPosition = Vector2.zero;
                slider.handleRect = handle;
                slider.targetGraphic = handle.GetComponent<Image>();
            }
            slider.minValue = min; slider.maxValue = max; slider.value = value;
            return slider;
        }
        Toggle LockToggle(Transform parent, float x, float y)
        {
            var rect = Rect(parent, "Lock Placement", x, y, 656, 52);
            var background = FramedBox(rect, "Box", 0, 0, 48, 48, surface, stroke);
            var mark = Box(background, "Check", 10, 10, 28, 28, accent);
            var toggle = rect.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = background.GetComponent<Image>(); toggle.graphic = mark.GetComponent<Image>();
            Label(rect, "锁定沙盘位置", 68, 2, 580, 48, 28);
            toggle.isOn = sandbox.IsPlacementLocked;
            return toggle;
        }
    }
}
