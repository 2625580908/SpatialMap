# 国内在线真实 3D 沙盘

本版本通过国内网络在线请求 Mars3D 公开倾斜摄影示例，不需要 Google 服务、Cesium ion 账号或 Token。Cesium for Unity 仍作为本地 3D Tiles 解码、调度引擎使用。

- APK：`Builds/GeoSandbox-PICO-Spatial-Domestic.apk`
- 独立包名：`com.picoxr.geosandbox.domestic`
- 独立场景：`Assets/Scenes/GeoSandboxDomestic.unity`
- 配置：`Assets/GeoSandbox/GeoSandboxDomesticSettings.asset`
- 数据地址：<https://data.mars3d.cn/3dtiles/qx-dyt/tileset.json>
- 数据来源：Mars3D 公开示例。

原联网版和之前生成的离线版均保留，可与国内在线版同时安装。

## 使用和覆盖范围

默认加载真实倾斜摄影示例区域，中心 WGS84 坐标为 `34.219614236,108.959399826`，椭球高约 445.02 米，根包围盒半对角线约 287.24 米。坐标来自数据根节点的包围盒与变换矩阵。该范围是数据边界的近似描述，不保证范围内每一点都有建筑。

默认沙盘定位高度现为 402 米，位于该数据包围盒最低高度（约 403.91 米）下方，避免托盘遮住地面。445.02 米是包围盒中心高度，不能直接当作地面高度。

搜索“国内示例区域”“示例区域”“复位”可返回中心；也支持范围内的 `纬度,经度`。本版本没有全国城市地址搜索，范围外坐标会提示返回示例区域。旋转、缩放、移动高度、放置锁定和 PICO Spatial 原生网格/贴图桥接继续使用。

需要联网。公共示例源的可用性由数据提供方决定。要展示指定城市或园区，可把国内服务器上的 3D Tiles 根地址填入 `domesticTilesetUrl`，同时更新中心坐标、高度、范围、初始名称和来源署名，再重建 APK；子瓦片和纹理也应由国内可访问地址提供。没有自动回退到 Google 或 ion。

当前引擎要求瓦片内部使用 glTF 2；已淘汰旧社区示例的 glTF 1 数据。初始加载持续约 100 秒且仍没有网格时，国内版自动重试，最多 3 次；仍失败可点击“重新加载”。已观察到公共源下载耗时约 56 秒及传输中断，指定项目部署应使用稳定的国内数据服务器。

## 构建与校验

```powershell
./Tools/Check-GeoSandboxDomestic.ps1
./Tools/Prepare-GeoSandboxUnityMirror.ps1
./Tools/Build-GeoSandboxDomestic-Isolated.ps1
python ./Tools/Verify-GeoSandboxDomestic.py
./Tools/Install-GeoSandboxDomestic.ps1
```

隔离副本用于构建，原编辑器不退出。构建前清理副本内旧 Android/Spatial 导出数据，排除原版凭据，仅打包国内场景。镜像工具使用当前 Unity 6000.0.70f1 引擎，并以本机较新版本的 ILPP Trigger 绕过旧 Trigger 的命名管道检查问题。

数据源对 Cesium 默认 User-Agent 曾返回 HTTP 503。`Tools/Prepare-GeoSandboxDomesticCesium.py` 从原始本地 Cesium 1.26.1 包生成兼容包，只在向 `data.mars3d.cn` 发送请求前设置兼容 User-Agent；所有平台的原生请求回调均包含此处理。原始 `.tgz` 保留，其它域名请求行为不变。隔离副本同时禁用无关的自动测试 APK / Tripo 构建入口，使用专用批处理方法运行。

网络探测：`Tools/Probe-GeoSandboxDomestic.py`；真机自身网络下载真实瓦片：`Tools/Probe-GeoSandboxDomesticDevice.py`。真实 Unity 网格加载记录、渲染预览、APK manifest/凭据检查和设备启动记录分别输出到 `Logs/GeoSandbox-domestic-*`。头显中最终可读性与原生瓦片贴图显示以佩戴头显时的视觉结果为准。

`Tools/Check-GeoSandboxDomesticTile.py` 检查头显下载文件的完整长度、glTF 2 网格与贴图，以及外部图片/缓冲区域名。已检查的首个真实瓦片为 427,204 字节，含 1 个网格和 1 张内嵌贴图，没有外部图片或缓冲区 URL。

2026-11-23 实测：PC 根索引及真实瓦片探测通过；PICO 自身 Wi-Fi 下载通过；Cesium Unity 在线解码出 1 个可见网格、9,883 个顶点，检查时加载进度为 87.5%，预览中已出现真实建筑。该记录证明首个真实模型已加载，不代表全区域所有细节均已完成加载。

APK 构建成功，大小 118,267,018 字节。生成及打包后的 Android manifest 均包含 SpatialAdapter activity 和 PICO Stage metadata，ARM64、联网权限、18 个原生导出文字标签与原版凭据排除检查通过。原联网版和离线版 APK 的 SHA256 均未变化。项目使用本地兼容 Cesium 包，原始 Cesium 包仍保留。

PB311XKGL4300135G 安装成功，Spatial activity 启动返回 `Status: ok`，采样时进程存在，日志未发现致命崩溃。设备处于 `Asleep` 并进入后台，尚未完成佩戴头显后的原生地图贴图、文字可读性和交互验证。三个版本均已安装并存。

现有 PICO SpatialAudio 的三个 ARM64 库仍有 16KB 对齐构建警告；当前设备安装和启动通过，不代表已验证其它 16KB 页大小设备的兼容性。设备日志另有 `PxrPlatform` 库加载警告，同时 Spatial Input 子系统报告加载成功。详细证据在 `Logs/GeoSandbox-domestic-*`。

构建副本及 Unity 镜像可在校验和文件回拷完成后运行 `python Tools/Clean-GeoSandboxDomesticScratch.py` 清理。重新构建时先重建镜像，并使用不带 `-ReuseCopy` 的构建命令。

## 真机与电脑预览修复

真机旧版曾出现 6 次“地图瓦片贴图同步失败”。SDK 的 `RendererMetaData.SyncComponent` 仅为可见渲染器映射实例材质；旧桥接在贴图上传前禁用渲染器，上传失败后永久隐藏瓦片。现调整为网格同步、启用渲染器、等待材质注册后绑定贴图；暂时绑定失败保留网格并重试，成功日志为 `[GeoSandboxSpatialTiles] upload=Success`。

电脑 Play-to-PICO 另需 SDK 预览服务，单独插入 USB 并不会建立预览连接。运行 `./Tools/Start-GeoSandboxPicoPreview.ps1` 安装并启动项目自带 `com.spatialadapter.server`，建立 USB `tcp:27182` 转发，再重启 Unity Play 模式。脚本不需要 root 或卸载应用。

本机 SDK 的 `RegisterDynamicTexture` 在 USB 预览中将 PC 内存指针传给头显：预览服务在 `CreateTextureResourceFromMemory` / `PlayToPicoSession::relay` 中发生 SIGSEGV。PC 上的上传成功返回值不能证明远端显示成功。文件协议替代测试未通过：`SendFile` 拒绝项目外路径，目录连接在 Unity Mono 下写入失败。因此编辑器禁用动态原生地图和文字上传，USB 预览仅用于已导出的静态场景；Unity 继续显示原始 Cesium 地图和 UGUI，已实际观察到真实建筑。动态原生地图、文字更新和完整交互请运行已安装的 APK。Android 上传路径正常保留。这个限制尚未通过更换 SDK 解决，不能把电脑显示成功当作 USB 远端动态地图已验证。

2026-11-23 修复版 APK 校验通过：118,266,730 字节，SHA256 为 `43a43781720ed81db595a3e45d1af959b256b17bb0534b4591ac4bf7d787e7ed`。生成及打包后的 manifest、18 个导出文字标签、原凭据排除及两个原版 APK 未改变检查均通过。已在 PB311XKGL4300135G 覆盖安装并启动，采样 PID 为 16541，日志出现多块真实地图网格 `upload=Success`，未发现致命崩溃。采样时设备休眠，最终地图可见性、文字和交互仍需佩戴验证。此次日志及构建缓存位于系统临时目录 `GeoSandbox-Pico-Visibility`。

最终电脑 Game 视图仍实际显示真实建筑；最终 ADB 设备列表为空，设备已无法连接，故未完成修复后 USB 服务稳定性及佩戴视觉验证。重新连接设备后可运行预览启动脚本；完整原生地图验证请打开已安装的国内在线版。

## 建筑表面镂空修复

后续佩戴反馈为“能看到一些，但大部分透明、镂空”。旧 APK 地图材质实际为 OPAQUE，但没有 `doubleSided`，启用了背面剔除；不能把这种现象直接认定为贴图透明。网格裁剪原实现也没有在变换行列式为负时修正三角面方向。

已检查的头显下载真实瓦片贴图为 RGB、506×1024，没有 alpha 通道；这是单个瓦片的证据，不代表所有瓦片都已检查。

现将空间地图模板设为双面、不透明、写入深度，并在裁剪时按镜像变换修正三角面方向。构建校验检查普通及镜像三角面的朝向；APK 校验检查实际导出的地图模板材质 `doubleSided=true`、`alphaMode=OPAQUE`。这些检查不能代替佩戴头显验证，也不能补齐数据源本身未建模的表面。

双面修复 APK 已构建、校验并覆盖安装到 PB311XKGL4300135G：118,259,802 字节，SHA256 为 `86d86f581d399f715a827262e84c97c2341e2444afad0821dd338c0fe62a4f1b`。普通和镜像面朝向校验通过；实际打包的原生地图材质双面、不透明校验通过；Cesium 检查解码 2 个网格、17,599 个顶点，进度 100%。安装后 PID 为 21890，启动采样未发现致命崩溃，设备仍处于休眠；镂空现象是否消除尚待佩戴验证。上一版备份为 `Builds/GeoSandbox-PICO-Spatial-Domestic-before-double-sided.apk`，原联网版和离线版的 APK 校验值仍未改变。
