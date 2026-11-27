# 星图统一白模入口与全国地址搜索

场景：`Assets/Scenes/GeoSandboxNationalSearch.unity`  
APK：`Builds/GeoSandbox-PICO-Spatial-National-Search.apk`  
包名：`com.picoxr.geosandbox.national.search`

这是从国内搜索模式升级出的独立版本。按地址或经纬度改变 Cesium 原点，再从统一星图入口按视野加载建筑；没有合肥、西安名单或距离/矩形范围限制。切换地点会清除旧沙盘并重建 tileset。旧 APK 保留，源码中的 `GeoSandboxDomesticSearch.unity` 同步为新版场景，避免保留旧界面文案。

## 必需配置

编辑 `Assets/GeoSandbox/Resources/GeoSandboxDomesticConfig.json`：

- `geovisToken`：你自己的星图 Token，必须已开通对应白模 3D Tiles 服务权限。
- `tiandituKey`：天地图地理编码服务 Key，中文地址搜索需要；留空仍可用 `纬度,经度`。
- `tilesetUrl`：默认星图官方统一入口，不含 Token：
  `https://tiles.geovisearth.com/base/v1/whitemodel/earth/tileset.json`
- `allowedTileHosts`：明确允许携带 Token 的星图域名。若真实子瓦片使用另一星图主机，取得服务方确认后加入准确主机名；不支持通配符或外部域名。
- 初始地址、经纬度、椭球高、视野宽度都可调整，不影响其他地点搜索。

凭据留空的交付 APK 能定位经纬度，但不会显示建筑。源码配置变更后重新构建，或将完整 schemaVersion=2 JSON 放入应用持久化目录并重启：

`/sdcard/Android/data/com.picoxr.geosandbox.national.search/files/GeoSandboxDomesticConfig.json`

旧 schemaVersion=1 配置不兼容；若该路径有旧文件，替换成新模板。持久化配置优先于打包配置。不要把已填 Token 的配置文件加入公开仓库。

PowerShell 安装与配置示例：

```powershell
$adb = 'C:/Program Files/Unity/Hub/Editor/6000.0.70f1/Editor/Data/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb.exe'
& $adb -s PB311XKGL4300135G install -r 'Builds/GeoSandbox-PICO-Spatial-National-Search.apk'
# 首次启动应用后，把自己已填好的完整配置推送进去
& $adb -s PB311XKGL4300135G push 'Assets/GeoSandbox/Resources/GeoSandboxDomesticConfig.json' '/sdcard/Android/data/com.picoxr.geosandbox.national.search/files/GeoSandboxDomesticConfig.json'
& $adb -s PB311XKGL4300135G shell am force-stop com.picoxr.geosandbox.national.search
& $adb -s PB311XKGL4300135G shell monkey -p com.picoxr.geosandbox.national.search -c android.intent.category.LAUNCHER 1
```

## 网络与格式

国内模式不调用 Google、Cesium ion 搜索或 USB 外网瓦片转发。连接前检查星图根 JSON 的 HTTP 结果及标准 3D Tiles 基本结构。Cesium 的每个原生下载请求均通过定制包的 `CesiumHttpRequestHook`，为允许的 HTTPS 星图主机补齐 query Token，保留其他查询参数并替换旧 Token。禁止自动鉴权重定向；如服务返回 3xx，请确认最终服务地址及其权限后修改配置。

该检查只能排除错误 JSON/HTML，不能证明模型内容兼容。星图此入口的官方说明涉及 GVOL SDK；若授权响应的子内容使用专有压缩/加密格式，当前标准 Cesium 加载器可能不能解码，需要星图 SDK 或服务端标准格式接口。新版官方压缩建筑 3D Tiles 文档按 areaCode/version 提供接口，不能未经确认把某个 areaCode 当作全国入口，也不能直接替换为 PBF 产品地址。

“全国统一入口”表示客户端不再按城市限制搜索，不保证全国每栋建筑或农村覆盖。实际覆盖、可用接口、配额和版本由所购服务决定。

官方资料：

- https://datacloud.geovisearth.com/support/advanced/model-3dtiles
- https://open.geovisearth.com/support/document?docId=1000030

## 构建和验证

```powershell
./Tools/Build-GeoSandboxSearch-Isolated.ps1 -NationalSearch
python Tools/Verify-GeoSandboxDomesticSearch.py --national --scratch-root "$env:LOCALAPPDATA/Temp/GeoSandbox-Pico-Visibility/Project" --logs-dir "$env:LOCALAPPDATA/Temp/GeoSandbox-Pico-Visibility"
```

`-DomesticSearch` 作为脚本旧参数别名，现在同样生成全国版本。原来的局部示例构建流程已替换。

构建过程验证：天地图数字/字符串坐标解析、错误响应拒绝、根及子瓦片鉴权和主机隔离、四地跨省定位、缺少 Key/Token 时提示且不回退旧城市；APK 验证检查 Spatial Activity/Stage、ARM64、原版凭证排除、字体和全国配置打包以及五个旧 APK 不变。

构建仍报告已有 PICO SpatialAudio 原生库未做 16 KB 对齐的警告；面向 Android 15+ / 16 KB 页设备时，需要更新对应 SDK 原生库并再次验证。本次地图接入没有解决该 SDK 兼容问题。

2026-11-24 首次检查默认星图入口时，无 Token 请求返回 HTTP 401，接口确实要求鉴权。首次交付使用空凭据配置；后续已填写凭据并重新打包，结果见下方。服务模型解码、建筑覆盖和头显中建筑显示仍待验证。设备休眠时安装/启动成功也不能证明界面或建筑显示正常。

## 首次交付验证结果（空凭据版本）

- 全国 APK 构建成功；实际 APK 为 113,878,367 字节，SHA256：`d3122f1f675dff1aa62277c4e4abecb8126b99ef5d287bd3bf8dd732424e837f`。
- 跨省定位、鉴权、错误响应和缺失凭据校验通过；生成与打包 manifest、18 个原生文本标签、字体字节、白模配置、ARM64 和原版凭证排除检查通过；五个旧 APK 哈希不变。
- 已安装到 `PB311XKGL4300135G` 并启动，观察期间 PID 保持为 18718，无 FATAL EXCEPTION / Fatal signal；原生网格和贴图同步记录均为 0，设备电源状态为 `Asleep`。这不构成头显界面或建筑显示验证。
- 设备日志仍有 `ControllerActionResult` 原生类型尺寸不匹配和 `PxrPlatform` 库加载警告；旧国内 APK 日志也存在这些现象。需在设备佩戴、运行环境匹配后继续检查 SDK 兼容性。
- 校验摘要保存在项目 `Logs/GeoSandbox-national-search-logic-check.txt`、`GeoSandbox-national-search-apk-check.txt` 和 `GeoSandbox-national-search-device-check.txt`。

## 最新重打包结果（已填写凭据）

- 已按当前资源 JSON 重新打包，包内配置与工作区配置一致，包含用户填写的两项凭据。
- 最新 APK 为 135,463,648 字节，SHA256：`91e2af70ad27527ea6d8b4b9872eda1b7639ae42a27ef3b076a088bf6fb6dde3`。
- ARM64、生成与打包 Spatial Activity/Stage、原生场景、18 个文本标签、字体、材质及配置检查通过；五个旧 APK 未改变。本次只重新打包，未安装这个新版本到设备。
- 使用当前凭据从电脑端测试时，星图白模和天地图地理编码接口均返回 HTTP 403。尚不能确认服务可用，需要核对凭据对应的服务授权及访问限制。
- 本次构建及校验日志位于 `%LOCALAPPDATA%/Temp/GeoSandbox-Pico-Visibility/`。
