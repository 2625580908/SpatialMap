using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace TripoUnity
{
    public sealed class TripoPage : MonoBehaviour
    {
        public TripoOptions options = new TripoOptions();
        public bool worldSpace;
        public Transform modelAnchor;
        public Font uiFont;
        [SerializeField] InputField apiKey, prompt, outputPath, modelVersion, imagePath, taskRecord;
        [SerializeField] Text status, details, imageLabel, modelHint;
        [SerializeField] Slider progress;
        [SerializeField] RawImage imagePreview, modelPreview;
        [SerializeField] Button generate, cancel, resume, reload;
        [SerializeField] GameObject page;
        GameObject pickerPanel;
        TripoFilePicker filePicker;
        TripoService service;
        Coroutine running;
        Texture2D preview;
        RenderTexture renderTexture;
        Camera previewCamera;
        GameObject model, previewRig;
        bool busy;
        bool localCancelled;
        float rotation;
        public string LastDirectory { get; private set; }
        readonly Color panelColor = new Color(0.055f, 0.08f, 0.13f);
        readonly Color accent = new Color(0.15f, 0.8f, 0.72f);

        void Start() { Build(); }
        public void Build()
        {
            if (page != null)
            {
                if (Application.isPlaying) BindSpatialPage();
                return;
            }
            filePicker = gameObject.GetComponent<TripoFilePicker>();
            if (filePicker == null) filePicker = gameObject.AddComponent<TripoFilePicker>();
            gameObject.name = "TripoPage_" + GetInstanceID();
            if (uiFont == null)
            {
                string[] fonts = { "Microsoft YaHei", "PingFang SC", "Noto Sans CJK SC", "Droid Sans Fallback", "Arial" };
                uiFont = Font.CreateDynamicFontFromOSFont(fonts, 20);
                if (uiFont == null)
#if UNITY_2022_2_OR_NEWER
                    uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
#else
                    uiFont = Resources.GetBuiltinResource<Font>("Arial.ttf");
#endif
            }
            page = new GameObject("Tripo UGUI Page", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            page.transform.SetParent(transform, false);
            var canvas = page.GetComponent<Canvas>();
            canvas.renderMode = worldSpace ? RenderMode.WorldSpace : RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            if (worldSpace)
            {
                var rect = page.GetComponent<RectTransform>();
                rect.sizeDelta = new Vector2(1280, 900);
                rect.localScale = Vector3.one * 0.00155f;
                rect.localPosition = new Vector3(-0.55f, 0.58f, 0.15f);
                canvas.worldCamera = Camera.main;
            }
            else
            {
                var scaler = page.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1280, 800);
                scaler.matchWidthOrHeight = 0.5f;
            }
            EnsureEventSystem();
            var background = Box(page.transform, "Background", new Color(0.025f, 0.04f, 0.07f), 0, 0, 1, 1);
            Label(background.transform, "TRIPO  /  3D 创作工作台", 30, 0.035f, 0.9f, 0.75f, 0.98f, Color.white);
            Label(background.transform, "上传参考 · 描述需求 · 自动生成 / 烘焙 / 保存", 16, 0.035f, 0.86f, 0.9f, 0.9f, accent);
            var left = Box(background.transform, "Inputs", panelColor, 0.025f, 0.17f, 0.49f, 0.84f);
            var right = Box(background.transform, "Preview", panelColor, 0.51f, 0.17f, 0.975f, 0.84f);
            Label(left.transform, "01  输入与生成设置", 21, 0.04f, 0.91f, 0.96f, 0.98f, accent);
            apiKey = Field(left.transform, "API Key（仅本次会话）", 0.04f, 0.80f, 0.96f, 0.89f);
            apiKey.contentType = InputField.ContentType.Password;
            apiKey.text = Application.isPlaying ? Environment.GetEnvironmentVariable("TRIPO_API_KEY") ?? "" : "";
            modelVersion = Field(left.transform, "模型版本", 0.04f, 0.70f, 0.68f, 0.78f);
            modelVersion.text = options.model;
            ButtonAt(left.transform, "PBR 自动烘焙", null, 0.70f, 0.70f, 0.96f, 0.78f, accent).interactable = false;
            imagePath = Field(left.transform, "PNG / JPG 文件路径", 0.04f, 0.60f, 0.72f, 0.68f);
            ButtonAt(left.transform, "选择图片", ChooseImage, 0.74f, 0.60f, 0.96f, 0.68f, accent);
            imagePath.onEndEdit.AddListener(path => { if (!string.IsNullOrWhiteSpace(path)) SelectImage(path); });
            ButtonAt(left.transform, "清除图片", () => { if (busy) return; imagePath.text = ""; ClearImage(); }, 0.74f, 0.51f, 0.96f, 0.58f, new Color(0.23f, 0.3f, 0.4f));
            Label(left.transform, "描述形状、风格、材质（最多 1024 字）", 16, 0.04f, 0.51f, 0.72f, 0.58f, Color.white);
            prompt = Field(left.transform, "例如：一个低多边形木质宝箱，带金属包边和旧锁", 0.04f, 0.28f, 0.96f, 0.49f, true);
            prompt.characterLimit = 1024;
            outputPath = Field(left.transform, "本地输出目录", 0.04f, 0.17f, 0.72f, 0.25f);
            outputPath.text = PlayerPrefs.GetString("Tripo.OutputRoot", Path.Combine(Application.persistentDataPath, "TripoModels"));
            ButtonAt(left.transform, "选择目录", () => Browse(outputPath.text, true, path => outputPath.text = path), 0.74f, 0.17f, 0.96f, 0.25f, accent);
            generate = ButtonAt(left.transform, "开始生成", Generate, 0.04f, 0.04f, 0.70f, 0.14f, accent);
            cancel = ButtonAt(left.transform, "取消", Cancel, 0.72f, 0.04f, 0.96f, 0.14f, new Color(0.7f, 0.27f, 0.3f));
            Label(right.transform, "02  参考与模型预览", 21, 0.04f, 0.91f, 0.96f, 0.98f, accent);
            var imageSlot = Box(right.transform, "Reference Image Slot", new Color(0.12f, 0.17f, 0.24f), 0.04f, 0.54f, 0.38f, 0.88f);
            imagePreview = Raw(imageSlot.transform, "Reference Image", 0, 0, 1, 1);
            imagePreview.gameObject.AddComponent<AspectRatioFitter>().aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            imageLabel = Label(right.transform, "未选择图片\n可直接用文字生成", 16, 0.43f, 0.57f, 0.96f, 0.88f, Color.white);
            modelPreview = Raw(right.transform, "Model Preview", 0.04f, 0.18f, 0.96f, 0.52f);
            modelHint = Label(modelPreview.transform, "3D PREVIEW\n模型生成后自动显示", 18, 0.05f, 0.1f, 0.95f, 0.9f, new Color(0.6f, 0.7f, 0.8f));
            modelHint.alignment = TextAnchor.MiddleCenter;
            Label(right.transform, worldSpace ? "生成后模型显示在空间中" : "生成后显示 3D 模型 · 自动旋转", 15, 0.04f, 0.12f, 0.96f, 0.18f, accent);
            resume = ButtonAt(right.transform, "恢复下载", Resume, 0.04f, 0.02f, 0.48f, 0.10f, new Color(0.23f, 0.3f, 0.4f));
            reload = ButtonAt(right.transform, "加载本地 GLB", LoadLocal, 0.52f, 0.02f, 0.96f, 0.10f, new Color(0.23f, 0.3f, 0.4f));
            taskRecord = Field(background.transform, "恢复任务的 job.json / 本地 GLB 路径（也可点按钮浏览）", 0.025f, 0.105f, 0.975f, 0.15f);
            status = Label(background.transform, "就绪 · 请填写 API Key 与输入", 18, 0.025f, 0.055f, 0.8f, 0.10f, Color.white);
            var progressObject = Box(background.transform, "Progress", new Color(0.12f, 0.18f, 0.24f), 0.025f, 0.035f, 0.975f, 0.049f);
            progress = progressObject.AddComponent<Slider>();
            var fill = Box(progressObject.transform, "Fill", accent, 0, 0, 1, 1);
            progress.fillRect = fill.GetComponent<RectTransform>();
            progress.interactable = false;
            details = Label(background.transform, "文件落地：GLB / glTF / BIN / 原始贴图 / Unity 贴图 / 材质记录 / 任务记录", 13, 0.025f, 0.003f, 0.975f, 0.03f, new Color(0.65f, 0.73f, 0.82f));
            if (modelAnchor == null)
            {
                var anchor = new GameObject("Tripo Model Anchor");
                anchor.transform.SetParent(transform, false);
                modelAnchor = anchor.transform;
            }
            SetBusy(false);
        }
        void BindSpatialPage()
        {
            filePicker = GetComponent<TripoFilePicker>();
            if (filePicker == null) filePicker = gameObject.AddComponent<TripoFilePicker>();
            gameObject.name = "TripoPage_" + GetInstanceID();
            apiKey.text = Environment.GetEnvironmentVariable("TRIPO_API_KEY") ?? "";
            outputPath.text = PlayerPrefs.GetString("Tripo.OutputRoot", Path.Combine(Application.persistentDataPath, "TripoModels"));
            imagePath.text = taskRecord.text = "";
            imagePath.onEndEdit.RemoveAllListeners();
            imagePath.onEndEdit.AddListener(path => { if (!string.IsNullOrWhiteSpace(path)) SelectImage(path); });
            foreach (var button in page.GetComponentsInChildren<Button>(true))
            {
                button.onClick.RemoveAllListeners();
                Action action = null;
                switch (button.name)
                {
                    case "选择图片": action = ChooseImage; break;
                    case "清除图片": action = () => { if (!busy) { imagePath.text = ""; ClearImage(); } }; break;
                    case "选择目录": action = () => Browse(outputPath.text, true, path => outputPath.text = path); break;
                    case "开始生成": action = Generate; break;
                    case "取消": action = Cancel; break;
                    case "恢复下载": action = Resume; break;
                    case "加载本地 GLB": action = LoadLocal; break;
                }
                if (action != null) button.onClick.AddListener(() => action());
            }
            var input = FindObjectOfType<TripoSpatialInput>();
            if (input != null) page.GetComponent<Canvas>().worldCamera = input.eventCamera;
            ClearImage();
            SetBusy(false);
        }
        public static void EnsureEventSystem()
        {
            if (UnityEngine.Object.FindObjectOfType<EventSystem>() != null) return;
            var system = new GameObject("Tripo EventSystem", typeof(EventSystem));
#if ENABLE_INPUT_SYSTEM
            system.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
#else
            system.AddComponent<StandaloneInputModule>();
#endif
        }
        void ChooseImage()
        {
            if (busy) return;
#if UNITY_ANDROID && !UNITY_EDITOR
            filePicker.PickAndroidImage(SelectImage, ShowError);
#else
            Browse(string.IsNullOrEmpty(imagePath.text) ? Environment.GetFolderPath(Environment.SpecialFolder.MyPictures) :
                Path.GetDirectoryName(imagePath.text), false, SelectImage, "*.png;*.jpg;*.jpeg");
#endif
        }
        void SelectImage(string path)
        {
            if (busy) return;
            try
            {
                byte[] bytes = TripoService.ReadImage(path);
                var texture = new Texture2D(2, 2);
                if (!texture.LoadImage(bytes)) { Destroy(texture); throw new InvalidDataException("无法解码图片。"); }
                if (texture.width > 8192 || texture.height > 8192 || (long)texture.width * texture.height > 36000000)
                { Destroy(texture); throw new InvalidDataException("图片分辨率过大（最大 36 MP、边长 8192）。"); }
                ClearImage();
                preview = texture;
                imagePath.text = path;
                imagePreview.texture = texture;
                var spatial = GetComponent<TripoSpatialModel>();
                if (worldSpace && spatial != null) spatial.SetReferenceTexture(imagePreview, texture);
                imagePreview.color = Color.white;
                imagePreview.GetComponent<AspectRatioFitter>().aspectRatio = (float)texture.width / texture.height;
                imageLabel.text = Path.GetFileName(path) + "\n" + texture.width + " × " + texture.height + "\n图片 + 文字会先自动编辑参考图";
                status.text = "图片已就绪";
            }
            catch (Exception e) { imagePath.text = ""; ClearImage(); ShowError(e.Message); }
        }
        void ClearImage()
        {
            var spatial = GetComponent<TripoSpatialModel>();
            if (worldSpace && spatial != null) spatial.ClearReferenceTexture(imagePreview);
            imagePreview.texture = null;
            imagePreview.color = new Color(0.12f, 0.17f, 0.24f);
            if (preview != null) Destroy(preview);
            preview = null;
            imageLabel.text = "未选择图片\n可直接用文字生成";
        }
        void Generate()
        {
            if (busy) return;
            try
            {
                if (string.IsNullOrWhiteSpace(prompt.text) && string.IsNullOrWhiteSpace(imagePath.text))
                    throw new ArgumentException("请填写描述或选择图片。");
                if (options.faceLimit < 500 || options.faceLimit > 50000) throw new ArgumentException("移动预览面数须为 500–50000。");
                options.model = modelVersion.text.Trim();
                if (string.IsNullOrWhiteSpace(options.model)) throw new ArgumentException("请填写模型版本。");
                service = new TripoService(options, apiKey.text);
                service.Progress += UpdateProgress;
                PlayerPrefs.SetString("Tripo.OutputRoot", outputPath.text);
                Run(GenerateAndImport());
            }
            catch (Exception e) { ShowError(e.Message); }
        }
        IEnumerator GenerateAndImport()
        {
            yield return service.Generate(prompt.text, imagePath.text.Trim(), outputPath.text.Trim());
            LastDirectory = service.Result.directory;
            taskRecord.text = Path.Combine(LastDirectory, "job.json");
            yield return Import(service.Result.modelPath);
            service.Persist("complete");
            UpdateProgress("完成 · 模型、贴图与材质已保存", 1);
            details.text = LastDirectory;
        }
        void Resume()
        {
            if (busy) return;
            if (!File.Exists(taskRecord.text) || Path.GetExtension(taskRecord.text).ToLowerInvariant() != ".json")
            {
                Browse(outputPath.text, false, path => { taskRecord.text = path; Resume(); }, "*.json");
                return;
            }
            try
            {
                var result = JsonUtility.FromJson<TripoResult>(File.ReadAllText(taskRecord.text));
                if (result == null || string.IsNullOrEmpty(result.textureTask)) throw new InvalidDataException("job.json 缺少贴图任务 ID。");
                result.directory = Path.GetDirectoryName(Path.GetFullPath(taskRecord.text));
                service = new TripoService(options, apiKey.text);
                service.Progress += UpdateProgress;
                Run(ResumeAndImport(result));
            }
            catch (Exception e) { ShowError(e.Message); }
        }
        IEnumerator ResumeAndImport(TripoResult result)
        {
            yield return service.Resume(result);
            LastDirectory = result.directory;
            yield return Import(result.modelPath);
            service.Persist("complete");
            UpdateProgress("恢复完成 · 已保存并显示模型", 1);
            details.text = LastDirectory;
        }
        void LoadLocal()
        {
            if (busy) return;
            if (!File.Exists(taskRecord.text) || Path.GetExtension(taskRecord.text).ToLowerInvariant() != ".glb")
            { Browse(outputPath.text, false, path => { taskRecord.text = path; LoadLocal(); }, "*.glb"); return; }
            service = null;
            Run(LocalImport(taskRecord.text));
        }
        IEnumerator LocalImport(string path)
        {
            var file = new FileInfo(path);
            if (!file.Exists || file.Length == 0 || file.Length > 200 * 1024 * 1024)
                throw new InvalidDataException("本地 GLB 不存在、为空或超过 200 MB。");
            // Extract into our own directory; never overwrite files next to a user-selected model.
            string directory = Path.Combine(Application.persistentDataPath, "TripoModels", "LocalImports",
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            string local = Path.Combine(directory, "model.glb");
            File.Copy(path, local);
            yield return Import(local);
            LastDirectory = directory;
            details.text = directory;
            UpdateProgress("本地模型加载完成", 1);
        }
        IEnumerator Import(string path)
        {
            UpdateProgress("解析模型与材质", 0.95f);
            var importer = new TripoGlbImporter();
            yield return importer.Import(path, modelAnchor, () => localCancelled || (service != null && service.Cancelled),
                p => UpdateProgress("应用模型材质 · " + (p * 100).ToString("F0") + "%", 0.95f + 0.05f * p));
            if (model != null) Destroy(model);
            model = importer.Root;
            FitModel();
            var spatial = GetComponent<TripoSpatialModel>();
            if (worldSpace && spatial != null) yield return spatial.Prepare(model);
        }
        void FitModel()
        {
            modelHint.gameObject.SetActive(false);
            var renderers = model.GetComponentsInChildren<Renderer>();
            Bounds bounds = renderers[0].bounds;
            foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
            float size = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
            if (size <= 0 || float.IsNaN(size)) return;
            float scale = (worldSpace ? 0.55f : 2f) / size;
            model.transform.localScale *= scale;
            model.transform.position -= (bounds.center - modelAnchor.position) * scale;
            if (worldSpace)
            {
                return;
            }
            if (previewRig == null)
            {
                previewRig = new GameObject("Tripo Preview Camera");
                previewRig.transform.SetParent(transform, false);
                previewCamera = previewRig.AddComponent<Camera>();
                previewCamera.clearFlags = CameraClearFlags.SolidColor;
                previewCamera.backgroundColor = new Color(0.04f, 0.07f, 0.12f);
                previewCamera.fieldOfView = 35;
                previewCamera.nearClipPlane = 0.01f;
                previewCamera.farClipPlane = 100;
                previewCamera.cullingMask = 1 << 30;
                float aspect = modelPreview.rectTransform.rect.width / Mathf.Max(1, modelPreview.rectTransform.rect.height);
                renderTexture = new RenderTexture(Mathf.Clamp(Mathf.RoundToInt(512 * aspect), 512, 2048), 512, 24);
                previewCamera.targetTexture = renderTexture;
                modelPreview.texture = renderTexture;
                modelPreview.color = Color.white;
                var lightObject = new GameObject("Preview Light");
                lightObject.transform.SetParent(previewRig.transform, false);
                var light = lightObject.AddComponent<Light>();
                light.type = LightType.Directional; light.intensity = 1.5f; light.cullingMask = 1 << 30;
                lightObject.transform.rotation = Quaternion.Euler(35, -35, 0);
            }
            modelAnchor.position = new Vector3(10000, 10000, 10000);
            foreach (Transform child in model.GetComponentsInChildren<Transform>()) child.gameObject.layer = 30;
            previewCamera.transform.position = modelAnchor.position + new Vector3(0, 0.65f, -4.8f);
            previewCamera.transform.LookAt(modelAnchor.position);
        }
        void Update()
        {
            if (!worldSpace && model != null)
            {
                rotation += Time.unscaledDeltaTime * 16;
                modelAnchor.localRotation = Quaternion.Euler(0, rotation, 0);
            }
        }
        void Run(IEnumerator routine)
        {
            localCancelled = false;
            SetBusy(true);
            running = StartCoroutine(Execute(routine));
        }
        IEnumerator Execute(IEnumerator routine)
        {
            Exception failure = null;
            yield return CoroutineGuard.Run(routine, e => failure = e);
            running = null;
            SetBusy(false);
            if (failure != null)
            {
                string message = failure is OperationCanceledException
                    ? "已取消本地等待 / 下载。云端任务可能继续运行，可通过任务记录恢复。" : failure.Message;
                try
                {
                    if (service != null)
                    {
                        service.Persist(failure is OperationCanceledException ? "cancelled" : "error", message);
                        if (service.Result != null) taskRecord.text = Path.Combine(service.Result.directory, "job.json");
                    }
                }
                catch (Exception writeError) { message += "\n保存任务记录失败：" + writeError.Message; }
                ShowError(message);
            }
        }
        void Cancel()
        {
            localCancelled = true;
            if (service != null) service.Cancel();
        }
        void SetBusy(bool value)
        {
            busy = value;
            if (generate == null) return;
            generate.interactable = resume.interactable = reload.interactable = !value;
            cancel.interactable = value;
            apiKey.interactable = prompt.interactable = outputPath.interactable = modelVersion.interactable = imagePath.interactable = taskRecord.interactable = !value;
        }
        void UpdateProgress(string message, float value) { status.text = message; status.color = Color.white; progress.value = value; }
        void ShowError(string message) { if (status != null) { status.text = message; status.color = new Color(1, 0.55f, 0.48f); } }

        void Browse(string initial, bool directory, Action<string> selected, string filter = "*")
        {
            if (busy) return;
            if (pickerPanel != null) Destroy(pickerPanel);
            pickerPanel = Box(page.transform, "Local File Browser", new Color(0.06f, 0.10f, 0.16f), 0.1f, 0.12f, 0.9f, 0.9f);
            var browser = pickerPanel;
            Label(browser.transform, directory ? "选择本地保存目录" : "选择本地文件", 24, 0.04f, 0.9f, 0.9f, 0.97f, accent);
            var pathInput = Field(browser.transform, "目录路径", 0.04f, 0.81f, 0.81f, 0.88f);
            pathInput.text = Directory.Exists(initial) ? initial : Application.persistentDataPath;
            var list = Box(browser.transform, "Files", panelColor, 0.04f, 0.17f, 0.96f, 0.79f);
            var scroll = list.AddComponent<ScrollRect>();
            list.AddComponent<Mask>().showMaskGraphic = false;
            var content = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            content.transform.SetParent(list.transform, false);
            var rect = content.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0, 1); rect.anchorMax = new Vector2(1, 1); rect.pivot = new Vector2(0.5f, 1);
            rect.sizeDelta = Vector2.zero;
            content.GetComponent<VerticalLayoutGroup>().spacing = 5;
            content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = rect; scroll.viewport = list.GetComponent<RectTransform>(); scroll.horizontal = false;
            Action refresh = null;
            refresh = () =>
            {
                try
                {
                    string current = Path.GetFullPath(pathInput.text);
                    if (!Directory.Exists(current)) throw new DirectoryNotFoundException("目录不存在。");
                    foreach (Transform child in content.transform) Destroy(child.gameObject);
                    string[] folders = Directory.GetDirectories(current).OrderBy(p => p).ToArray();
                    string[] files = directory ? new string[0] : Directory.GetFiles(current)
                        .Where(p => filter == "*" || filter.Split(';').Any(f => Path.GetExtension(p).Equals(f.Substring(1), StringComparison.OrdinalIgnoreCase)))
                        .OrderBy(p => p).ToArray();
                    foreach (string entry in folders.Concat(files).Take(500))
                    {
                        string item = entry; bool isFolder = Directory.Exists(item);
                        var button = ButtonAt(content.transform, (isFolder ? "[目录]  " : "") + Path.GetFileName(item),
                            () =>
                            {
                                if (isFolder) { pathInput.text = item; refresh(); }
                                else { Destroy(browser); selected(item); }
                            }, 0, 0, 1, 1, new Color(0.16f, 0.23f, 0.32f));
                        button.gameObject.AddComponent<LayoutElement>().preferredHeight = 40;
                    }
                }
                catch (Exception e) { ShowError("文件浏览失败：" + e.Message); }
            };
            ButtonAt(browser.transform, "前往", () => refresh(), 0.83f, 0.81f, 0.96f, 0.88f, accent);
            ButtonAt(browser.transform, "上一级", () =>
            {
                try { var parent = Directory.GetParent(pathInput.text); if (parent != null) pathInput.text = parent.FullName; refresh(); }
                catch (Exception e) { ShowError(e.Message); }
            }, 0.04f, 0.04f, 0.27f, 0.13f, accent);
            ButtonAt(browser.transform, directory ? "使用当前目录" : "刷新", () =>
            {
                if (directory && Directory.Exists(pathInput.text)) { Destroy(browser); selected(Path.GetFullPath(pathInput.text)); }
                else refresh();
            }, 0.3f, 0.04f, 0.70f, 0.13f, accent);
            ButtonAt(browser.transform, "关闭", () => Destroy(browser), 0.73f, 0.04f, 0.96f, 0.13f, new Color(0.55f, 0.26f, 0.3f));
            refresh();
        }
        GameObject Box(Transform parent, string name, Color color, float x0, float y0, float x1, float y1)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            Position(go, x0, y0, x1, y1);
            go.GetComponent<Image>().color = color;
            return go;
        }
        static void Position(GameObject go, float x0, float y0, float x1, float y1)
        {
            var rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(x0, y0); rect.anchorMax = new Vector2(x1, y1);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
        Text Label(Transform parent, string value, int size, float x0, float y0, float x1, float y1, Color color)
        {
            var go = new GameObject("Label", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false); Position(go, x0, y0, x1, y1);
            var text = go.GetComponent<Text>();
            text.font = uiFont; text.text = value; text.fontSize = size; text.color = color;
            text.alignment = TextAnchor.MiddleLeft; text.raycastTarget = false;
            if (worldSpace) go.AddComponent<TripoSpatialText>().Initialize();
            return text;
        }
        InputField Field(Transform parent, string hint, float x0, float y0, float x1, float y1, bool multiline = false)
        {
            var go = Box(parent, hint, new Color(0.10f, 0.15f, 0.22f), x0, y0, x1, y1);
            var field = go.AddComponent<InputField>();
            field.textComponent = Label(go.transform, "", 17, 0.02f, 0.02f, 0.98f, 0.98f, Color.white);
            field.placeholder = Label(go.transform, hint, 16, 0.02f, 0.02f, 0.98f, 0.98f, new Color(0.57f, 0.65f, 0.75f));
            field.lineType = multiline ? InputField.LineType.MultiLineNewline : InputField.LineType.SingleLine;
            if (multiline)
            {
                field.textComponent.alignment = TextAnchor.UpperLeft;
                ((Text)field.placeholder).alignment = TextAnchor.UpperLeft;
            }
            go.AddComponent<TripoInputBorder>().Initialize(accent);
            return field;
        }
        Button ButtonAt(Transform parent, string label, Action action, float x0, float y0, float x1, float y1, Color color)
        {
            var go = Box(parent, label, color, x0, y0, x1, y1);
            var button = go.AddComponent<Button>();
            var text = Label(go.transform, label, 17, 0.03f, 0, 0.97f, 1, Color.white);
            text.alignment = TextAnchor.MiddleCenter;
            if (action != null) button.onClick.AddListener(() => action());
            return button;
        }
        RawImage Raw(Transform parent, string name, float x0, float y0, float x1, float y1)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(RawImage));
            go.transform.SetParent(parent, false); Position(go, x0, y0, x1, y1);
            var image = go.GetComponent<RawImage>();
            image.color = new Color(0.12f, 0.17f, 0.24f); image.raycastTarget = false;
            return image;
        }
        void OnDisable()
        {
            Cancel();
            if (running != null)
            {
                StopCoroutine(running); running = null;
                SetBusy(false);
                try { if (service != null) service.Persist("cancelled", "页面关闭，中止本地等待。"); }
                catch (Exception e) { Debug.LogWarning(e.Message); }
            }
        }
        void OnDestroy()
        {
            if (service != null) service.Cancel();
            if (running != null) StopCoroutine(running);
            if (preview != null) Destroy(preview);
            if (renderTexture != null) { renderTexture.Release(); Destroy(renderTexture); }
        }
    }
}
