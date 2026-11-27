# 实时 3D 地图沙盘

全国地址搜索与星图统一白模入口：独立场景 `GeoSandboxNationalSearch.unity`、
APK `GeoSandbox-PICO-Spatial-National-Search.apk`。已移除国内搜索模式的固定城市范围；
需要自己的星图白模授权 Token 与天地图 Key，见 [README-National-Search.md](README-National-Search.md)。

新增国内在线真实 3D 版本，独立 APK / 包名 / 场景，原版保留。
默认通过国内网络加载 Mars3D 示例社区，不需要 Google 或 Cesium ion 服务。
覆盖范围及构建方法见 [README-Domestic.md](README-Domestic.md)。

新增独立离线版，现有联网版保留。离线版内置虚构示例，并读取设备本地 GLB；
使用方法见 [README-Offline.md](README-Offline.md)。

独立场景：`Assets/Scenes/GeoSandbox.unity`。
使用 `Tools → 3D Map Sandbox → PICO Spatial → Configure Scene` 转换并保存空间场景；
编辑器首次导入本次代码后也会自动执行转换。进入 Play 可以进行编辑器预览。
打包使用 `Tools → 3D Map Sandbox → PICO Spatial → Build APK`，
输出 `Builds/GeoSandbox-PICO-Spatial.apk`，包名 `com.picoxr.geosandbox`。

## 连接真实地图

默认使用 **Cesium ion**，地图加载和城市搜索共用一个 Token，无需另建 Google Cloud 项目或填写 Google Key。

1. 注册并登录 https://ion.cesium.com/ 。在 **Asset Depot** 找到 **Google Photorealistic 3D Tiles**，
   点击 **Add to my assets**。默认资产 ID 为 `2275207`，以账户中显示的 ID 为准。
2. 在 **Access Tokens** 页面复制自己的 **Default Token** 用于本地测试；它默认具有
   `assets:read` 和 `geocode` 权限。也可创建专用 Token，勾选这两项权限，并允许访问上述地图资产。
   Unity 原生客户端测试时不要设置网页 **Allowed URLs** 限制。
3. 将 Token 写入 `Assets/GeoSandbox/Resources/GeoSandboxPicoConfig.json` 的 `cesiumIonToken`。
   进入 Play 或打开空间应用后自动连接地图，界面不提供任何 Key / Token 输入框。
   默认加载东京车站附近；输入城市、具体地址或 `纬度,经度`，点击搜索。
4. 在空间面板中点击城市输入框，使用系统文字输入；点击搜索。
   使用按钮旋转、复位、调整高度，使用缩放条改变沙盘比例。编辑器仍支持鼠标观察。

凭证由配置文件读取，不写入 PlayerPrefs。也可在
`Assets/GeoSandbox/GeoSandboxSettings.asset` 配置默认值，但这些值会进入构建产物。
正式发布时需要适合目标平台的凭证限制或服务端代理。不要把包含 Key 的配置或日志公开。

地点搜索使用 CesiumJS `IonGeocoderService` 所用的
`https://api.cesium.com/v1/geocode/search` 接口，并指定 `geocoder=google` 与 Google 地图数据配套。
GeoJSON 坐标按 **经度、纬度** 解读；界面直接输入坐标仍为 **纬度,经度**。
此接口由 CesiumJS 源码确认，未列入 ion 公共 REST API 的完整端点参考，后续服务变化需适配。
没有搜索结果可尝试英文城市名；找到坐标不代表有 3D 覆盖。

如需直连 Google，在设置资产中切换 `provider = GoogleMaps`，启用 **Map Tiles API** 和
**Geocoding API** 并配置账单，在设置资产填写 Google Key。界面仍不显示凭证输入框。
直接输入经纬度在两种模式下都无需调用地理编码服务。

Cesium 的账户可用性、内容权限和额度以当前账户页面及 https://cesium.com/platform/cesium-ion/pricing/
为准；地图资产 endpoint 授权请求已返回 HTTP 200 / 3DTILES，
实际瓦片在 PICO Spatial 的显示、搜索及交互仍须实机验证。

## PICO 空间应用 JSON 配置

文件：`Assets/GeoSandbox/Resources/GeoSandboxPicoConfig.json`。
配套 JSON Schema：`Assets/GeoSandbox/GeoSandboxPicoConfig.schema.json`（Draft 2020-12）。
使用标准 UTF-8 JSON，不允许注释、尾逗号或重复字段。

- `cesiumIonToken`：填写自己的 Cesium ion Token，需 `assets:read`、`geocode` 权限。
  空字符串表示尚未填写凭证；项目本地配置现已由用户填入 Token。
- `cesiumIonAssetId`：默认 `2275207`，须有该地图资产的访问权限。
- `targetEnvironment`：固定为 `PICO_SPATIAL`，明确表示 PICO 空间应用目标环境。
- `pico`：Android / ARM64 / IL2CPP / Vulkan / API 29 及以上 / Unconstrained / SpatialAdapter。
  这些值对应当前项目的 PICO 空间开发方案，字段名称属于本项目配置约定。

`GeoSandboxPicoConfig.TryLoad` 通过 `Resources.Load<TextAsset>` 和 `JsonUtility` 读取；
兼容编辑器及 Android APK，不依赖普通文件路径。CesiumIon 模式下，
`GeoSandboxController.Awake` 自动校验并应用配置。非空 JSON Token 优先于设置资产；
空 Token 保留设置资产的默认值；当前界面没有凭证输入入口。
JSON 的 `cesiumIonToken` 映射到现有设置同名字段，再赋给 Cesium SDK 的 `ionAccessToken`；
搜索请求使用服务的 `access_token` 参数。

目标环境与 `pico` 对象是部署声明，不会修改 Unity PlayerSettings、AndroidManifest、
SDK 设置或场景类型；不是 PICO SDK 会自动读取的官方配置文件。
空间场景转换和 APK 构建由上述编辑器菜单完成；单独修改 JSON 不会转换场景。
Token 写入 Resources 文件后会随 APK 打包。

## 沙盘结构

```
Realtime 3D Map Sandbox
  Tabletop Placement Root       放置位置
    Sandbox Rotation            沙盘和边框共同旋转
      Sandbox Container         真实米 → 桌面米，默认 1.2 / 2000
        Cesium Georeference     经纬度 / WGS84 椭球高
          Google 3D Tiles       根据 Unity 相机流式加载
      Tabletop Base / Frame     固定桌面尺寸
```

缩放范围 0.5–2.5 倍。裁剪范围随缩放同步缩小或扩大，始终保留 1.2 米宽的桌面。
CesiumTileExcluder 排除完全在边界外的瓦片，URP 自定义材质逐像素裁剪穿过边界的瓦片。
照片纹理使用 Cesium 的标准 baseColor 属性和 UV 变换，采用 unlit 显示，避免重复光照。
默认并发 8、屏幕误差 8、内存瓦片预算 256 MB；这是运行内存预算，不是离线地图下载。

自动高度采样采用 Cesium `SampleHeightMostDetailed`。采样可能落在建筑屋顶而非道路，
可用高度按钮调整原点（+25m 提高原点，使地图下降）。地形起伏仍然保留。
城市搜索只定位坐标，不保证目标区域有照片级 3D 数据。
“实时”指网络流式加载与视角细化，数据来自服务提供方的既有采集，不是实时摄影。

底部保留 CesiumCreditSystem 的动态版权信息，并使用官方 Google Maps 署名资源。
不要关闭 Show Credits On Screen 或遮挡署名。

## 放置与 PICO

`GeoSandboxController.PlaceOnPlane(Pose)` 接收平面检测得到的姿态；
`SetPlacementLocked(true)` 锁定位置。当前桌面场景用固定的初始桌面位置。
XR 场景可将 `placementRoot` 挂到设备创建的持久空间锚点下，并由平面检测或射线命中调用上述入口。
**当前场景没有创建或持久化 PICO 空间锚点，也没有绑定头显手势。**

空间场景使用 **PICO Stage SpatialCamera + Unconstrained 输出模式**，不再受 Volume 盒子显示范围限制。
应用打开时进入无边界空间。地图 APK 构建期间也使用无边界默认相机配置生成 Stage Manifest 元数据。
操作面板收为单个紧凑面板，约 0.86 × 1.22 米
（720 × 1020 像素，0.0012 米/像素）。使用深色底、青绿主操作和细边框分组：
搜索地点、调整视野、地表高度、位置锁定、加载状态依次排列。
输入文字 30 像素、按钮 28 像素、主标题 36 像素。
地图面板使用 `GeoSandboxRasterText`：Unity 根据真实中文 TTF 排版，
将文字生成两倍分辨率的透明贴图，再显示在与源文字框同尺寸的空间四边形上。
设备不再对这些文字使用原生系统字体排版；文字无法画到自身四边形之外。
文字、颜色或框尺寸变化时更新动态纹理，输入内容与提示继续互斥显示。
搜索按钮与取消按钮分级显示，缩放条包含 0.5–2.5 倍刻度和可见拖动柄；
地表高度按钮文案表示地图实际移动方向。文本与提示互斥显示。
地图独立显示，已移除第二个标题面板；动态版权和 Google Maps 标志均放在控制面板底部。
`GeoSandbox-UI-Preview.png` 是新布局的离线 Unity 预览，不包含联网地图瓦片。
普通 Camera 仅用于编辑器预览、UI 投影和 Cesium 瓦片 LOD；设备上该 Camera 禁用，
CesiumCameraManager 的 additionalCameras 仍使用它计算加载视角。
空间输入复用 `TripoSpatialInput`；地图面板中文显示使用 `GeoSandboxRasterText`。
其他 Tripo 场景仍保留原来的文字组件。

`GeoSandboxSpatialTiles` 监听 Cesium 新瓦片，为每个 glTF primitive 克隆已导出的网格模板，
通过 SpatialAdapter `SyncMesh` 同步顶点和 UV，通过动态纹理资源同步照片贴图。
`GeoSandboxMeshClipper` 在 CPU 上裁剪桌面边界并插值 UV，避免依赖原生引擎不支持的 Cesium Shader。
为控制资源占用，空间贴图最长边限制在 1024 像素；几何转换按帧分段执行。
城市更换、原点高度变化或缩放时重新裁剪；瓦片卸载时释放其网格、材质及动态纹理。
文字版权信息同步到空间面板，Google Maps 标志使用导出材质。

当前使用固定虚拟相机驱动 LOD，尚未绑定真实头部视角。
2026-11-06 19:46:13 已生成固定尺寸文字贴图 APK（135708833 字节），
随后 `adb install -r` 返回 Success，并在连接的 PICO B3110 启动。
最终 BuildReport 为 Succeeded、0 错误。
新版空间 GLB 已在设备完成加载；安装包含 18 个文字四边形，无地图原生文字节点。
真机记录 17 个可见文字组件动态纹理上传成功；标题贴图已确认方向正确、四字完整。
安装包包含 `pico.spatial.stage.id/style`，不含 Volume 的窗口尺寸限制声明；
设备日志确认容器 `type=stage`、空间引擎绑定成功、GeoSandbox 空间 GLB 场景加载成功。
启动日志仍出现 PICO SDK 的 `PxrPlatform` 动态库缺失异常，随后空间场景正常完成加载；
尚未验证该异常对 SDK 功能的影响。
19:31 的真机文字审计记录 17 个可见文字组件：旧 UGUI 文字均关闭，
原生背景框与源文字框尺寸一致，实际行数均未超过预算。
随后用户提供的真机镜像截图确认：文字仍明显超出按钮和面板边界。
旧尺寸审计测量的是组件参数，不能证明原生字体实际尺寸或可读性。
因此地图文字改为上述固定尺寸贴图显示，不再依赖原生文字的字号与字宽换算。
原生瓦片显示及搜索交互仍待佩戴实测。
旧版参数审计日志为 `Logs/GeoSandbox-text-audit-after.txt`，不能作为新版画面验证。
当前设备屏幕处于 OFF，ADB 截图为黑屏；还需佩戴头显确认显示。
新版开发构建仅记录一次 `[SpatialRasterText]` 尺寸与上传状态，不记录文字内容或凭证。
使用地图专用 Build APK 菜单明确选择地图场景，避免误打包现有 Tripo 场景。
若菜单自动化无响应，可在 `Temp/GeoSandbox-build-request.txt` 写入本地构建请求；
`GeoSandboxBuildRequest` 会在编辑器空闲且退出 Play 后消费该文件并调用同一构建方法。

## 校验

`GeoSandboxSceneBuilder.CreateAndVerify`：编译、场景引用、坐标格式、Shader 检查。
`GeoSandboxPreviewCheck.Run`：离线 Play Mode 检查定位、缩放边界、放置锁以及 UI 渲染，
输出 `Logs/GeoSandbox-preview.png`。校验不会请求收费地图内容。
联网地图、覆盖和地理编码实测需要有效凭证。

Cesium for Unity 固定版本 1.26.1，官方包保存在 `Packages/com.cesium.unity-1.26.1.tgz`。
Unity Package Manager 将其及依赖导入后即可编译。

参考：
- https://cesium.com/learn/unity/unity-quickstart/
- https://cesium.com/learn/ion/cesium-ion-access-tokens/
- https://cesium.com/learn/ion-sdk/ref-doc/IonGeocoderService.html
- https://cesium.com/learn/unity/unity-photorealistic-3d-tiles/
- https://cesium.com/learn/cesium-unity/ref-doc/classCesiumForUnity_1_1CesiumTileExcluder.html
- https://developers.google.cn/maps/documentation/tile/3d-tiles
- https://developers.google.cn/maps/documentation/tile/policies
