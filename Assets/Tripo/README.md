# Tripo Unity UGUI 接入

## 使用

1. 打开 `Assets/Scenes/TripoWorkbench.unity`，点击 Play。
2. 输入 Tripo 开发者平台 API Key。也可在启动 Unity 前设置 `TRIPO_API_KEY` 环境变量。Key 只留在本次会话内，不写入场景、PlayerPrefs、任务记录。
3. 选择 PNG/JPEG 图片、输入文字描述，或同时提供两者。
4. 选择可写输出目录，点击「开始生成」。后续模型生成、贴图烘焙、文件保存、材质映射与显示自动完成。

场景与 `Assets/Tripo/TripoWorkbench.prefab` 已创建。其他场景可拖入 prefab，或使用 `Tools > Tripo > Add UGUI Page To Current Scene`。UI 在运行时由 `TripoPage.Build()` 创建。运行时脚本采用 Unity 2020 API 与 C# 7 语法，无额外 JSON/glTF 导入包依赖；使用 UGUI，存在新 Input System 时自动选择相应 UI 输入模块。

`TripoPage.options` 在 Inspector 配置 API 根地址、几何/贴图/图像编辑模型版本、面数、质量、请求超时、任务超时和轮询间隔。默认三角网格 30000 面，标准纹理。不要添加 `compress=geometry`、quad 或 generate_parts；当前导入器使用不压缩、内嵌 PNG/JPEG 的静态 GLB 2.0。

## 实际 API 工作流

基于 2026-11-06 核对的 Tripo v3 官方文档：

- 文字：`POST /generation/text-to-model`，先提交 `texture=false,pbr=false,export_uv=true` 的几何任务。
- 图片：`POST /files` 的 multipart `file` 上传，获得 `file_token`，交给 `POST /generation/image-to-model`。
- 图片 + 文字：自动先调用 `/generation/image-to-image`，等待编辑参考图生成后，再用图像任务 ID 发起 image-to-model。描述参与参考图编辑；不会把不受 image-to-model 支持的 prompt 字段直接发送给它。
- 每个任务由 `GET /tasks/{task_id}` 轮询，处理 queued/running/success/failed/cancelled 等状态。
- 几何完成后提交 `POST /models/texture`，明确指定 `bake=true,pbr=true`。图片分支使用原图 token 或编辑图公开 URL 作为纹理指导。
- 下载最终 `output.model_url` 的 GLB，提取内嵌图片与 BIN，保留原始 glTF 材质/节点/primitive 关联，加载并赋给 MeshRenderer。

烘焙由 Tripo 服务执行，随后本地完成 glTF/Unity 材质映射。这是物体 PBR 纹理流程，不是 Unity 场景 Lightmap 烘焙。多阶段调用会按 Tripo 账户规则消耗积分；没有 Key 时不会发起真实任务。

官方参考：

- https://developers.tripo3d.com/en/docs/files
- https://developers.tripo3d.com/en/docs/generation-text-to-model/standard
- https://developers.tripo3d.com/en/docs/generation-image-to-model/standard
- https://developers.tripo3d.com/en/docs/generation-image-to-image
- https://developers.tripo3d.com/en/docs/models-texture
- https://developers.tripo3d.com/en/docs/task-query

## 本地输出

每次生成建立独立的 UTC 时间 + 随机后缀子目录：

```text
job.json                    # 阶段状态、任务 ID、时间、错误、保存路径；不含 Key
input.png / input.jpg       # 原始输入（如有）
edited-reference.png        # 图片+文字的编辑参考结果（如有）
model.glb                   # 服务端生成的完整原文件
source-gltf.json            # GLB 内原始 JSON，保留完整元数据
model.gltf + model.bin      # 可离线使用的展开模型
texture_N.png / jpg         # 每张内嵌原始纹理
metallic_smoothness_N.png   # Unity 金属度R / 光滑度A；存在相应贴图时生成
normal_unity_N.png          # Unity 当前图形后端法线通道转换
occlusion_unity_N.png       # glTF AO 红通道转 Unity 绿通道
material_N.json             # 材质源定义、Shader、Unity 转换贴图文件
```

GLB/glTF 是完整可移植模型。`material_N.json` 是运行时材质记录；通过「加载本地 GLB」会自动重建 Mesh、Texture2D、Material，无需手动挂贴图。运行时不使用 Editor-only 的 AssetDatabase，也不会把输出目录误当成 Unity 项目 Asset 导入目录。

支持 Built-in Standard 和 URP Lit。模板材质与常用材质 ShaderVariantCollection 存放在 `Resources`，用于保留动态加载需要的 Shader/变体；目标管线的额外 stripping 设置仍需纳入实际设备构建验证。坐标由 glTF 右手系转为 Unity 左手系，翻转三角形绕序，保持切线与法线一致；处理纹理上下方向、sRGB/Linear、金属粗糙度通道、AO、透明/裁剪材质。

导入限制：静态三角网格、单个内嵌 BIN、PNG/JPEG、TEXCOORD_0；不支持 Draco、Meshopt、KTX2、骨骼、morph target、sparse accessor 或旋转 UV 变换。发现不支持的必需扩展时显示错误并保留下载原文件。几何参数限制与无压缩请求确保正常生成使用支持的路径。它不是通用动画 GLB 查看器。

## 文件选择与平台

- Editor / Windows / macOS / Linux：内置 UGUI 文件浏览器，可输入目录、进入子目录、返回上级、选择图片或输出文件夹。无需额外 native DLL。
- Android：图片按钮调用系统 Storage Access Framework。选择结果从 content URI 自动拷贝至应用缓存，限制 20 MB；无需用户处理 URI，也无需广泛存储权限。
- Android 本地保存：默认 `Application.persistentDataPath/TripoModels`，也可选择或输入应用有权限写入的目录。Android scoped storage 不允许应用随意写其他私有目录；系统图片授权不等于任意目录写权限。
- Android `.androidlib` 自带 Picker Activity 与 INTERNET 权限的合并 Manifest，不替换现有 PICO Activity。
- WebGL/iOS 文件选择不在此实现覆盖范围。

### PICO 空间应用

空间版场景为 `Assets/Scenes/TripoSpatial.unity`，Android 启动场景切换到该场景，包名 `com.picoxr.tripospatial`。使用 PICO Volume Space SpatialCamera，空间尺寸 3.6 × 2.6 × 3.2 米；UGUI 面板预先创建并导出，启动时重新绑定事件。普通版 `TripoWorkbench` 继续用于桌面工作流检查。

- `TripoSpatialInput` 把 SpatialInputSupport 的命中对象和世界坐标转换为 UGUI 点击、焦点与滚动事件。`TripoSpatialPreviewCamera` 在 Unity 编辑器显示界面，在设备上禁用普通 Camera，空间应用输出由 SpatialCamera 完成。
- `TripoSpatialText` 保留 UGUI 的文字状态与布局，使用 SDK 原生文字组件绘制中文及动态内容，避免 Spatial GLTF 导出器不支持动态字体的问题。
- 点击输入框打开 Android 文本编辑 Activity，使用系统键盘，确定后返回工作台；图片选择使用系统 SAF。系统键盘/文件选择界面的空间呈现由设备 ROM 决定。
- 生成模型放在面板右侧的固定展示位，最大尺寸约 0.55 米。预先导出的展示位碰撞体接受双手等比缩放（0.5–2.5 倍），锁定位置和旋转，不添加默认拖拽行为。
- `TripoSpatialModel` 使用已导出的网格/材质模板克隆原生实体，通过 `SyncMesh` 上传动态网格，通过动态纹理接口上传颜色贴图。各 primitive 保留独立材质；模型删除时释放上传的纹理资源。
- SpatialAdapter 6.1.0 的动态纹理接口实际只更新原生材质的主纹理，参数名不选择额外 PBR 纹理槽。因此空间展示同步颜色贴图和金属度/光滑度等标量；完整法线、AO、金属粗糙度贴图仍自动保存并在原始 GLB/普通 Unity 材质中保留。空间版完整多贴图 PBR 显示需要 SDK 提供相应接口后进一步接入。

构建菜单：`Tools > Tripo > PICO Spatial > Build APK`，输出 `Builds/Tripo-PICO-Spatial.apk`。首次导入自动创建空间场景并尝试构建；后续修改使用菜单重新构建。需要支持 PICO Spatial Engine 的设备系统，并保留工程已有的 Spatial Activity、PICO_MS_SDK、Vulkan、IL2CPP、ARM64 和 Android API 29 配置。构建记录写入 `Logs/Tripo-spatial-build.txt`。

工程内嵌 SpatialAdapter 的 `AssetExportManager.ExportAllResources` 已修正 Windows 路径：将资源扫描得到的绝对路径和反斜杠转换为 Unity AssetDatabase 使用的工程相对路径，避免构建阶段出现 Invalid AssetDatabase path。`AssetExportHelpers.Relativize` 同时将写入场景与资源记录的路径转换为正斜杠，供 Android 原生资源加载器使用。升级 SDK 时需检查上游是否已包含这些修复。

空间相机位于原点，与界面和模型展示位处于同一窗口范围；模板原始相机位置 `(0, 1, -10)` 会将内容移出窗口。文字桥接组件加载真实导入的 `Resources/TripoSpatialFont.ttf`，编辑器使用其动态字形图集，设备使用原生文字。不要将 `Font.CreateDynamicFontFromOSFont` 返回的临时字体保存为 `.fontsettings` 或场景资源，该方式缺少可打包的字体图集和字体数据，会导致 Player 构建失败。`SpatialAdapterSceneExporter.NativeTextExportScope` 只在导出期间暂时排除对应 UGUI 字形网格，导出结束恢复字体，避免动态字体导出错误并保留编辑器可视预览。

面板布局采用 1280 × 900、每像素 0.00155 米，在 Unity 场景内约 1.98 × 1.40 米（设备显示会再按空间窗口尺寸映射）。相较旧版宽度增大约 41%、高度增大约 59%。原生文字去除默认 10 点内边距，根据字形宽度显式换行并限制可见行数，长路径用省略号显示，完整输入值保留。输入框提示与已输入文字互斥显示，避免两个文字层重叠。文字布局仅在内容、区域或样式变化时更新。

## 错误、取消和恢复

显示鉴权/积分/参数错误、非 JSON 响应、网络失败、限流、任务失败、未知任务状态、任务超时、文件写入与 GLB/贴图解析错误。

- GET 轮询遇到网络/HTTP 429/5xx 可重试 4 次；下载最多尝试 3 次。
- POST 不自动重试：服务端可能已创建计费任务，只是本地未收到响应。错误会提示先查看控制台。
- 「取消」中止本地网络与等待并清理 `.part` 下载文件。官方文档未提供取消任务接口，因此不承诺停止云端运算或退积分。
- 贴图任务 ID 已落地后，选择 `job.json` 点击「恢复下载」，重新轮询同一任务并下载，不再创建建模/贴图任务。
- API 响应丢失而没有 task_id，或只完成了几何阶段的记录，不能通过「恢复下载」按钮继续；任务 ID 已知时可查 Tripo 控制台。
- 本地完整 GLB 用「加载本地 GLB」重新显示，无需 API Key。
- 加载外部 GLB 时先拷贝到应用的独立 `LocalImports` 目录再展开，避免覆盖原 GLB 所在目录中的其他模型、贴图或材质文件。

## 验证

`Tools > Tripo > Run Local Integration Checks` 运行本机 HttpListener 模拟 API，结果写到 `Logs/Tripo-check.txt`，测试产物在 `Temp/TripoIntegration`。模拟数据是显式测试夹具，不是真实 Tripo 生成结果。覆盖文字/图片+文字、多阶段任务、429 重试、GLB 下载、内嵌材质绑定、恢复下载、任务失败、超时、取消和损坏模型。

Android Picker 可用 Unity 内置 javac + Android SDK 的 android.jar 编译。代码在当前 Unity 6000.0.70f1 编译验证；Unity 2020 的实际项目与 Android/PICO 真机仍需目标环境验证。没有真实 API Key，尚未执行收费的 Tripo 在线生成。

空间版已在连接的 B3110 设备完成 APK 安装、启动与场景初始化检查。修复了启动清空参考图时误用未注册纹理 ID 引发的原生崩溃，以及空间相机位于窗口内容之外的问题。修复版 APK 的导出相机位置已检查为原点，包含 30 个原生文字节点；设备日志确认完成 `TripoSpatial.unity.glb` 加载。Unity Game 视图已目视确认显示完整界面、中文和输入框边框。构建成功，但日志仍包含模板字体/TMP 资源诊断；设备 SDK 另有 PxrPlatform 与 SpatialAssetBundle 缺失日志。设备截图目前不能提供头显画面验证，头显实际显示仍需佩戴确认。图片/文本交互、真实 API 生成、动态模型显示和双手手势尚未完成实际交互验证。

直接客户端 Key 方式适合本地开发与个人工具。公开发布的应用可将 `apiBase` 指向自己的代理，由服务端持有 Tripo Key，并保持相同的 v3 JSON 响应约定。
