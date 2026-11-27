# 国内地址搜索与国内建筑数据

更新：以下仅记录旧的合肥/西安局部示例 APK。当前国内搜索源码及场景已升级为星图统一入口，请使用 `GeoSandboxNationalSearch.unity` 和 [全国版配置说明](README-National-Search.md)。`GeoSandboxDomesticSearch.unity` 也同步为新版。旧 schemaVersion=1 地区配置不再用于当前搜索模式。

新场景 `Assets/Scenes/GeoSandboxDomesticSearch.unity`，APK `Builds/GeoSandbox-PICO-Spatial-Domestic-Search.apk`，
包名 `com.picoxr.geosandbox.domestic.search`。

这个场景走天地图 HTTPS 地址解析、按覆盖范围选择国内 HTTPS 3D Tiles，
不进入 Google、Cesium ion 或电脑 USB 转发的联网分支。Cesium for Unity 仅作为本地 3D Tiles 解码和渲染组件使用。

## 当前配置

- 合肥局部实景公开示例：`data.mars3d.cn/3dtiles/qx-teh/tileset.json`，约 2 km 范围。
- 西安局部实景公开示例：`data.mars3d.cn/3dtiles/qx-dyt/tileset.json`，仅数百米范围。
- 地址搜索：`api.tianditu.gov.cn/geocoder`，需要用户自己的天地图服务 Key。

这两份公开示例数据不等于全国建筑服务，也不是目标城市数据采购的替代品。
范围来自真实瓦片根节点边界，边界内仍可能没有建筑。公开数据服务器可能暂时返回 503；
正式使用应接入具备授权、稳定托管且覆盖目标地区的数据。
曾调查合肥建筑白膜 `jzw-hefei`，首个 GLB 约 7.3 MiB；
实测 Unity 在整块传输中反复断流、180 秒未得到网格，因此未将其纳入默认配置。
改用 `qx-teh` 局部实景，其首层模型约 170 KiB；细节层仍需要联网加载。

无 Key 时可输入“合肥实景示例”“西安实景示例”，或者输入 `纬度,经度`。
普通城市名称和地址由天地图解析；示例别名只用于直接加载明确标注的示例。
无覆盖坐标会移动原点、清除旧建筑并显示“尚未配置国内 3D 建筑覆盖”，不会显示上一地点的建筑冒充搜索结果。

## 配置地址服务和目标地区

编辑 `Assets/GeoSandbox/Resources/GeoSandboxDomesticConfig.json`：

1. 将自己的天地图服务 Key 填入 `tiandituKey`。
2. 将目标地区的 3D Tiles HTTPS 根索引地址加入 `regions`。
3. 依据供应方的真实坐标和范围设置 `south/north/west/east`、默认中心及椭球高；
   将托管域名加入 `allowedTileHosts`。所有子索引、网格和纹理也必须由国内域名提供。
4. 按实际坐标基准验证搜索结果和模型位置。当前天地图经纬度直接用于地理原点，
   不应用高德/百度偏移；真实地址精度及与供应方模型对齐需在取得 Key 后验证。
5. 重新构建；或者将完整 JSON 放入 Android 应用的外部持久目录：
   `/sdcard/Android/data/com.picoxr.geosandbox.domestic.search/files/GeoSandboxDomesticConfig.json`，
   重启应用即可读取覆盖配置。外部文件存在但无效时明确报错。

无需在聊天或日志中公开 Key。安装包内的 Key 能被提取，生产部署可改为国内自有后端代理。

## 构建与验证

使用已配置的隔离 Unity 缓存：

```powershell
./Tools/Build-GeoSandboxSearch-Isolated.ps1 -DomesticSearch
python Tools/Audit-GeoSandboxDomesticReferences.py --prefix-bytes 65536
python Tools/Verify-GeoSandboxDomesticSearch.py --logs-dir C:/Users/Admin/AppData/Local/Temp/GeoSandbox-Pico-Visibility --scratch-root C:/Users/Admin/AppData/Local/Temp/GeoSandbox-Pico-Visibility/Project --device PB311XKGL4300135G
```

构建入口解析官方字符串/数字响应、检查缺 Key 提示、实际加载两个国内区域并裁剪检查本地非空几何，
验证无覆盖时清除旧数据，然后导出独立 APK。旧版 ion 凭证资源在此次构建期间移出 Resources 并恢复。
APK 检查生成与打包 manifest、PICO Activity/Stage、字体、配置、原凭证排除和旧 APK 保留；
设备检查安装、启动、进程及限定日志。设备 Mesh Sync 记录与头显视觉可读性应分别判断。

尚未取得个人天地图 Key，不能声称已完成真实地址联网解析验证。
2026-11-24 调研审计确认白膜候选与西安局部源的索引均指向国内域名，
抽查的 glTF 2 模型没有海外缓冲或图片引用；白膜候选可访问文件头但未通过完整加载检查，已替换。

当前交付验证：合肥局部实景裁剪后 14994 顶点，西安局部实景 10056 顶点；
两区均通过真实 Cesium 加载及无覆盖位置清理检查。
最终源引用检查涵盖合肥 96 份索引、8908 个模型引用及首层 glTF，合肥索引树未全量遍历；
西安 65 份索引已遍历完成，92 个模型引用均为国内域名，首层 glTF 未含海外图片或缓冲地址。
APK 实际体积为 110849505 字节，SHA256：
`52222c757ab30fc4edc0272f3c0c552d0d46e133ed3a6be10900f981dd339b14`。
已通过打包配置、字体、生成及打包 manifest、旧凭证排除和旧 APK 保留检查，并完成头显安装及 Activity 启动。
两次设备采集均显示 `wakefulness=Asleep`、原生网格及纹理同步记录为 0，截图全黑。
临时 USB 保持唤醒设置已恢复。当前只能确认安装、Activity 启动和进程存活，
不能证明真机建筑显示正常；需要佩戴头显、保持唤醒后继续验证。

## 官方接口与数据说明

- https://lbs.tianditu.gov.cn/server/geocodinginterface.html
- https://mars3d.cn/docs/basis/tileset/
