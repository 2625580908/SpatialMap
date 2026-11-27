# 地址搜索联网版

APK：`Builds/GeoSandbox-PICO-Spatial-Search.apk`  
应用名称：`GeoSandbox Search Online`  
包名：`com.picoxr.geosandbox.search`

若头显一直显示建筑 0%，但电脑可以访问 Google 瓦片，可通过 USB 借用电脑网络。接上头显、允许 USB 调试并保持唤醒，在项目目录运行：

```powershell
.\Tools\Start-GeoSandboxTileRelay.ps1 -Install
# 后续无需重装：
.\Tools\Start-GeoSandboxTileRelay.ps1
```

脚本建立 `adb reverse tcp:8765 tcp:8765`，启动电脑瓦片转发服务后重新打开应用。应用启动时检查本机转发服务，找到服务后使用电脑下载真实 Google 地图；未找到则使用原来的直连通路。加载和使用地图期间保持 USB 与转发窗口连接，Ctrl+C 结束转发。断线后重新运行脚本。只有电脑能访问 Google 服务时此方案才有效，不会增加国内照片级 3D 数据覆盖。

服务仅监听电脑 `127.0.0.1`，固定允许配置中的 Cesium 资产及 Google 3D Tiles 路径。源服务仍使用 HTTPS；Android 本地 HTTP 通路仅允许环回域名。根数据与后续 JSON 中的瓦片地址均改为本地通路，保留 key/session、资产署名及模型原始字节。日志仅显示瓦片数量和错误类型。配置仍沿用原文件，未增加公网代理或替代城市模型。

直连时连续 30 秒没有建筑网格，界面会提示检查瓦片网络或启用电脑 USB 转发。转发模式下则提示检查电脑窗口与 USB 连接。

此版本使用 Cesium ion 的照片级 3D 地图资产，输入地址或 `纬度,经度` 后切换地图。与只覆盖固定示例区域的 `GeoSandbox Domestic Online` 是两个独立应用。

可先搜索 `Tokyo Station`（东京站），再搜索 `Eiffel Tower Paris`（巴黎埃菲尔铁塔）。也可直接输入 `35.681236,139.767125` 或 `48.8584,2.2945`。点击“搜索”后，面板应更新经纬度，旧地点瓦片会清理，新地点建筑随后联网加载。

修复了地点接口只返回 `bbox` 而没有 `geometry.coordinates` 时无法定位的问题，同时兼容原来的 Point 坐标。切换地点会重建 Cesium 瓦片，并停止旧空间网格的裁剪和贴图上传，释放旧网格与纹理。无结果、无有效坐标、网络或权限错误会显示提示，定时进度刷新不会覆盖搜索错误。

找到地址不代表该区域有照片级 3D 建筑覆盖。未覆盖的地区可能为空白，不能用固定城市建筑代替。应用需要能访问 Cesium 与 Google 瓦片服务的网络，国内网络条件可能影响加载。

自动高度校准现使用当前坐标处已加载、可见三角网格的竖直交点，不再在运行时发起 `SampleHeightMostDetailed` 网络请求。地表暂未加载时，地图继续流式显示，面板单独提示等待校准或手动调整；后续网格到达后仍会尝试校准。校准扫描分帧执行，换地点、取消搜索或手动调高会停止旧扫描。选中点位于屋顶时交点可能是屋顶表面，仍可用高度按钮调整。

2026-11-24 在真机执行 HTTPS 对照检查：`api.cesium.com` 返回 HTTP 405（根路径不支持 HEAD，但 HTTPS 已连通），`tile.googleapis.com` 连接在 8 秒后超时。此网络条件下地址搜索与瓦片下载可能表现不同，尚无地表时无法完成自动校准。代码修复不等于恢复 Google 瓦片网络连接；应分别验证服务可达性、实际瓦片加载和头显显示。

配置沿用 `Assets/GeoSandbox/Resources/GeoSandboxPicoConfig.json`。配置随 APK 打包；更换配置后需要重新构建。请不要公开包含个人地图凭证的 APK。

构建使用已有隔离项目及 Unity 镜像，避免关闭正在使用的 Unity 编辑器：

```powershell
.\Tools\Build-GeoSandboxSearch-Isolated.ps1
# 仅更新运行代码时可复用已经验证的搜索场景：
.\Tools\Build-GeoSandboxSearch-Isolated.ps1 -ReuseScene
# 先启动 python .\Tools\GeoSandboxTileRelay.py，再用实际加载器验证转发并构建：
.\Tools\Build-GeoSandboxSearch-Isolated.ps1 -ReuseScene -VerifyRelay
python .\Tools\Verify-GeoSandboxSearch.py `
  --scratch-root "$env:LOCALAPPDATA/Temp/GeoSandbox-Pico-Visibility/Project" `
  --logs-dir "$env:LOCALAPPDATA/Temp/GeoSandbox-Pico-Visibility"
```

转发服务可用时，`python .\Tools\Verify-GeoSandboxTileRelay.py` 会检查真实嵌套 JSON、模型下载逐字节一致、署名保留及不支持的路由被拒绝。电脑加载验证与头显建筑显示应分别记录。

构建入口会校验 bbox、Point、跨日期变更线及无效结果，再向真实服务请求东京站和埃菲尔铁塔，检查原点变化及各地点实际 Cesium 网格。构建和验证日志、电脑预览保存在上述临时目录。

电脑网格加载、APK 安装和进程启动分别验证，不能替代头显中的操作与视觉验证。

2026-11-23 验证结果：

- 生产 `Geocode` 迭代器成功查询东京站与埃菲尔铁塔，位置分别为 `35.680462,139.766185` 和 `48.858033,2.294858`。
- 电脑实际预览显示不同建筑；东京有 14 个可见网格、61,749 个沙盘裁剪顶点，巴黎有 11 个可见网格、25,357 个裁剪顶点。这是加载阶段的网格量，后续细节仍可继续流式加载。
- 无效搜索的错误提示不会被定时进度覆盖；已取消的旧地址请求不会覆盖新坐标。
- 已验证 APK 中实际打包的配置与源配置相同，ARM64、空间 Activity、Stage metadata 和双面不透明材质均通过检查。三个原有 APK 的 SHA256 未改变。
- 新 APK 已安装到已连接的 B3110 并启动，进程 PID 为 `25444`。随后日志显示 `onPause`，启动暂停期间有 `pauseTimeout` 记录；设备截图为黑屏。没有获得头显中地图显示、输入地址和换城操作的视觉证据，需佩戴后验证。

原搜索版（已保留为 `GeoSandbox-PICO-Spatial-Search-before-height-fix.apk`）大小为 `120814227` 字节；SHA256：
`04e294a8c7b09ec12548901d99d5a4b62eb3c7157c317b58eea968e6e69c08da`

2026-11-24 高度校准修复版：

- 斜面、反向三角面、范围外与退化三角面检查通过。实际 Unity 网格夹具验证了旋转、桌面缩放、镜像和重叠表面，最高交点为 20 m；关闭网格显示后正确返回无可采样表面。
- APK 清单、空间场景、配置、双面材质及三个原 APK 的保留检查通过。拆分 Unity 资源中的中文字体与源字体逐字节相同。
- 已安装并启动到 B3110，PID 为 `28783`，限定日志未发现致命崩溃。检查结束时设备为 `Asleep`，未获得佩戴后界面、地面校准成功及换城的真机视觉证据。Google 瓦片 HTTPS 网络连接仍需恢复。
- 当前 APK 为 `120813761` 字节，SHA256 为 `9bbff778753645ab90ba16868126d31019a22ff9d4222273f4f71aaa85307adc`。

2026-11-24 建筑 0% 的 USB 网络转发修复版（当前 APK）：

- 电脑直接请求 Cesium 资产入口及 Google 地图根数据均返回 HTTP 200；此前头显 Google HTTPS 连接超时，地址搜索服务可达。
- 转发模式下，Unity 实际加载器验证东京站 14 个可见网格、124,857 个原始顶点；巴黎 11 个可见网格、43,254 个原始顶点。两地当前视角进度均为 100%，渲染图显示不同建筑。此处是原始网格顶点数，与早期记录的裁剪顶点数不同。
- 真实二进制瓦片通过转发与直接下载逐字节相同；嵌套 URI、key/session 和 Cesium 资产署名检查通过。验证期间转发累计处理 78 个 JSON、191 个二进制响应，无上游错误。
- APK 中实际打包的空间场景大小与上一版本相同，没有导出的下载瓦片节点；配置、中文字体、双面材质、空间清单及本地 HTTP 策略检查通过。三种原有 APK 的校验值未改变。
- 编辑器两地验证期间关闭运行时自动校准，由验证入口采样高度，避免重复采样。交付场景仍开启基于已加载网格的运行时自动校准。
- APK 为 `142396643` 字节，SHA256：`23c2bba049a82a3402d50bcc506877cfa99d18b9bd86481cf1a78eed2931d166`。此前高度修复包保留为 `Builds/GeoSandbox-PICO-Spatial-Search-before-network-fix.apk`。
- 构建完成后 ADB 设备列表为空，尚未安装本次 APK，也未验证头显中的建筑上传、自动校准或换城显示。重新接上头显并运行上述 `Start-GeoSandboxTileRelay.ps1 -Install` 后才能进行真机验证。此方案使用期间需保持电脑和 USB 连接。
- Unity 仍报告 PICO SpatialAudio 的三个 ARM64 库未 16 KB 对齐；这是既有构建告警，仍需在 Android 15+ 设备验证时跟踪。
