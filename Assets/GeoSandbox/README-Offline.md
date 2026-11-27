# 离线沙盘与联网版并存

离线场景：`Assets/Scenes/GeoSandboxOffline.unity`。
离线 APK：`Builds/GeoSandbox-PICO-Spatial-Offline.apk`。
包名：`com.picoxr.geosandbox.offline`，应用名：`GeoSandbox Offline`。

原来的 `GeoSandbox.unity`、`GeoSandbox-PICO-Spatial.apk` 和
`com.picoxr.geosandbox` 保留。两个应用可以同时安装。

离线版启动即显示内置的“示例沙盘（非真实地图）”，不需要账号、Token 或外网。
示例是虚构的建筑与道路，用于展示和操作验证，不代表东京或任何真实城市。
真实区域需使用自己已有的本地模型数据。

## 使用本地 GLB

1. 首次运行离线应用，应用会建立 `OfflineModels` 文件夹。
2. 通过 USB 将模型放入应用数据目录：
   `/sdcard/Android/data/com.picoxr.geosandbox.offline/files/OfflineModels/`。
   路径基于 Android 的 `Application.persistentDataPath`，具体设备以实际目录为准。
3. 在面板输入文件名，例如 `campus` 或 `campus.glb`，点击“搜索”。
   搜索只匹配该目录中的文件名，不进行在线地点搜索。
4. 输入 `示例沙盘`、`示例` 或 `demo` 可切回内置示例。

仅支持数据与 PNG/JPEG 贴图内嵌的静态 GLB 2.0，单文件不超过 128 MB。
不支持 Draco、Meshopt、KTX 压缩、骨骼动画、morph targets 或外部贴图依赖。
模型按水平尺寸居中缩放到沙盘，保留自身形状和相对高度；可旋转、缩放、调整高度和锁定位置。
导入使用临时副本，原始 GLB 文件不会被改写。
加载失败或取消时保留先前的模型。

PowerShell 示例（ADB 已在 PATH，头显已连接）：

```powershell
adb install -r Builds/GeoSandbox-PICO-Spatial-Offline.apk
adb shell am start -n com.picoxr.geosandbox.offline/com.unity3d.player.SpatialAdapterPlayerActivity
adb shell mkdir -p /sdcard/Android/data/com.picoxr.geosandbox.offline/files/OfflineModels
adb push campus.glb /sdcard/Android/data/com.picoxr.geosandbox.offline/files/OfflineModels/campus.glb
```

## 构建与验证

Unity 菜单：`Tools → 3D Map Sandbox → Offline → Build APK`。
也可在 `Temp/GeoSandbox-offline-build-request.txt` 写入任意文字，
编辑器空闲时会消费请求并执行同一构建方法。

离线场景移除了 Cesium 地图、地理定位和在线版权桥接组件。
控制器在离线路径不会读取 `GeoSandboxPicoConfig.json`，
也不会执行地图连接、地理编码或地表高度网络采样。
构建期间联网配置暂移至 Editor 文件夹，结束后恢复；离线 APK 不打包该 Token 配置。
离线构建启用清理构建缓存，避免旧联网 APK 的资源文件残留在新包中。
空间导出仅启用离线场景，构建后恢复原场景列表。
界面沿用紧凑的单个空间面板与固定尺寸文字贴图。

本次编辑器功能检查与 APK 检查通过，离线包中确认没有联网 Token 或原联网场景 GLB，
原联网 APK 的 SHA256 未变化。离线示例有 16 栋建筑、6 条道路和地面；
空间场景导出包含 18 个固定尺寸文字贴图面。

已在 USB 连接的 PICO B3110（Android 16）安装独立离线包，两个应用同时存在。
关闭 Wi-Fi 后系统成功启动离线 Activity 和进程，日志未见致命崩溃标记。
但设备报告 `Asleep`，应用反复进入 `onPause/onStop`，即使连续发送唤醒事件，
仍未取得 `example=Ready` 或文字贴图上传成功的日志。截图为黑屏。
因此本次没有验证完成真机断网场景加载、字体可读性或手柄交互；
需佩戴并保持头显唤醒后再次运行安装验证脚本，编辑器预览不能替代这项实测。
测试结束后已恢复原 Wi-Fi 状态。

核验记录分别写入 `Logs/GeoSandbox-offline-runtime-check.txt`（编辑器功能检查）、
`Logs/GeoSandbox-offline-apk-check.txt`（APK 配置与资源检查）和
`Logs/GeoSandbox-offline-device-check.txt`（USB 真机安装与关闭 Wi-Fi 后的启动检查）。
编辑器预览和设备截图分别为 `GeoSandbox-offline-preview.png`、
`GeoSandbox-offline-device.png`，保存在 `Logs` 中。

PICO SpatialAudio 原生库存在构建时的 16 KB 对齐警告；
当前设备安装成功不能替代 Android 15 及以上设备的完整运行兼容性验证。
