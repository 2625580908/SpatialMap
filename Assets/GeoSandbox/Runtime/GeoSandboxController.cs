using System;
using System.Collections;
using System.Globalization;
using CesiumForUnity;
using UnityEngine;
using UnityEngine.Networking;

namespace GeoSandbox
{
    public sealed class GeoSandboxController : MonoBehaviour
    {
        public GeoSandboxSettings settings;
        public GeoSandboxOfflineModels offline;
        public bool IsOffline => offline != null;
        public bool IsDomestic => !IsOffline && settings != null &&
            settings.provider == GeoSandboxSettings.TileProvider.Domestic3DTiles;
        public bool IsDomesticSearch => IsDomestic && settings.domesticAddressSearch;
        public Transform placementRoot;
        public Transform rotationRoot;
        public Transform sandboxContainer;
        public CesiumGeoreference georeference;
        public Cesium3DTileset tileset;
        public Camera viewCamera;
        public Material clippedTileMaterial;
        public event Action<string> StatusChanged;
        public event Action<string> LocationChanged;
        public event Action MapChanging;
        public string Status { get; private set; } = "正在读取地图配置…";
        public string Location { get; private set; } = "";
        public float Zoom { get; private set; } = 1;
        public float Progress => IsOffline ? offline.Progress : connected && tileset != null ? tileset.ComputeLoadProgress() : 0;
        public bool IsConnected => connected;
        public float AreaWidth => areaWidth;
        public bool IsPlacementLocked { get; private set; }
        public string TargetEnvironment { get; private set; } = "";
        public string HeightStatus { get; private set; } = "";

        GeoSandboxSettings runtimeSettings;
        GeoSandboxDomesticConfig domesticConfig;
        GeoSandboxGeovisAuth geovisAuth;
        CesiumIonServer directIonServer, relayIonServer;
        Coroutine connectionRoutine;
        bool usingTileRelay;
        string mapKey, geocodeKey, ionToken;
        bool connected, failed, preserveStatus;
        readonly GeoSandboxHeightSampler heightSampler = new GeoSandboxHeightSampler();
        Coroutine heightRoutine;
        string mapStatus = "正在读取地图配置…";
        float areaWidth, lastProgressTime, mapStartedTime;
        float domesticRetryAt;
        int domesticRetries;
        int searchVersion;
        Coroutine searchRoutine;
        UnityWebRequest request;
        double latitude, longitude, height;

        void Awake()
        {
            if (IsOffline)
            {
                if (settings == null || sandboxContainer == null || placementRoot == null || rotationRoot == null)
                { enabled = false; Debug.LogError("离线沙盘场景引用不完整。"); return; }
                areaWidth = settings.areaWidthMeters;
                TargetEnvironment = "PICO_SPATIAL_OFFLINE";
                UpdateScale();
                SetLocalState("正在加载本地沙盘…", settings.initialPlace);
                return;
            }
            if (settings == null || georeference == null || tileset == null)
            { enabled = false; Debug.LogError("沙盘场景缺少配置或 Cesium 组件。"); return; }
            if (IsDomesticSearch)
            {
                if (!GeoSandboxDomesticConfig.TryLoad(out domesticConfig, out string domesticError))
                { SetStatus(domesticError); enabled = false; return; }
                runtimeSettings = Instantiate(settings);
                settings = runtimeSettings;
                ApplyDomesticConfig();
                settings.googleMapsKey = settings.googleGeocodingKey = settings.cesiumIonToken = "";
            }
            if (settings.provider == GeoSandboxSettings.TileProvider.CesiumIon)
            {
                if (!GeoSandboxPicoConfig.TryLoad(out var config, out string error))
                {
                    SetStatus(error);
                    enabled = false;
                    Debug.LogError(error);
                    return;
                }
                // Do not write credentials back into the shared asset while playing.
                runtimeSettings = Instantiate(settings);
                settings = runtimeSettings;
                config.ApplyTo(settings);
                TargetEnvironment = config.targetEnvironment;
            }
            mapKey = settings.googleMapsKey.Trim();
            geocodeKey = settings.googleGeocodingKey.Trim();
            ionToken = settings.cesiumIonToken.Trim();
            directIonServer = tileset.ionServer;
            if (IsDomestic)
            {
                TargetEnvironment = "PICO_SPATIAL_DOMESTIC_ONLINE";
                SetStatus("国内在线 3D 数据配置已读取。");
            }
            if (settings.provider == GeoSandboxSettings.TileProvider.GoogleMaps)
                SetStatus("地图配置已读取。");
            areaWidth = settings.areaWidthMeters;
            latitude = settings.initialLatitude;
            longitude = settings.initialLongitude;
            height = settings.initialHeight;
            tileset.opaqueMaterial = clippedTileMaterial;
            tileset.maximumScreenSpaceError = settings.screenSpaceError;
            tileset.maximumSimultaneousTileLoads = (uint)settings.simultaneousLoads;
            tileset.maximumCachedBytes = (long)settings.cacheMegabytes * 1024 * 1024;
            tileset.preloadSiblings = false;
            tileset.enableFogCulling = false;
            tileset.createPhysicsMeshes = false;
            tileset.showCreditsOnScreen = !IsDomestic;
            tileset.updateInEditor = false;
            UpdateScale();
            SetLocation(settings.initialPlace);
        }

        void OnEnable() { if (!IsOffline) Cesium3DTileset.OnCesium3DTilesetLoadFailure += OnLoadFailure; }
        void OnDestroy()
        {
            geovisAuth?.Dispose();
            if (runtimeSettings != null) Destroy(runtimeSettings);
            if (relayIonServer != null) Destroy(relayIonServer);
        }
        void OnDisable()
        {
            if (!IsOffline) Cesium3DTileset.OnCesium3DTilesetLoadFailure -= OnLoadFailure;
            CancelSearch();
            geovisAuth?.Dispose();
            geovisAuth = null;
            connected = false;
            if (tileset != null) tileset.gameObject.SetActive(false);
        }
        void Start()
        {
            if (IsOffline) { offline.Reload(); return; }
            georeference.Initialize();
            georeference.SetOriginLongitudeLatitudeHeight(longitude, latitude, height);
            Connect("", "");
        }

        public void Connect(string tileCredential, string geocodingCredential)
        {
            if (IsOffline) { offline.Reload(); return; }
            CancelSearch();
            if (IsDomesticSearch)
            {
                if (!string.IsNullOrWhiteSpace(tileCredential)) domesticConfig.geovisToken = tileCredential.Trim();
                if (!string.IsNullOrWhiteSpace(geocodingCredential)) domesticConfig.tiandituKey = geocodingCredential.Trim();
            }
            if (!string.IsNullOrWhiteSpace(tileCredential))
            {
                if (settings.provider == GeoSandboxSettings.TileProvider.GoogleMaps) mapKey = tileCredential.Trim();
                else ionToken = tileCredential.Trim();
            }
            if (!string.IsNullOrWhiteSpace(geocodingCredential)) geocodeKey = geocodingCredential.Trim();
            if (settings.provider == GeoSandboxSettings.TileProvider.CesiumIon &&
                Application.platform == RuntimePlatform.Android)
            {
                connectionRoutine = StartCoroutine(ConnectWithUsbRelay(searchVersion));
                return;
            }
            BeginConnection();
        }

        IEnumerator ConnectWithUsbRelay(int version)
        {
            SetStatus("正在检查地图网络通路…");
            using (var web = UnityWebRequest.Get("http://127.0.0.1:8765/health"))
            {
                request = web;
                web.timeout = 3;
                yield return web.SendWebRequest();
                if (request == web) request = null;
                if (version != searchVersion) yield break;
                usingTileRelay = web.result == UnityWebRequest.Result.Success &&
                    web.downloadHandler.text.Contains("\"GeoSandboxTileRelay\"");
            }
            if (usingTileRelay)
            {
                if (relayIonServer == null) relayIonServer = ScriptableObject.CreateInstance<CesiumIonServer>();
                relayIonServer.apiUrl = "http://127.0.0.1:8765/ion/";
                relayIonServer.serverUrl = "https://ion.cesium.com";
                tileset.ionServer = relayIonServer;
            }
            else tileset.ionServer = directIonServer;
            Debug.Log("[GeoSandboxNetwork] transport=" + (usingTileRelay ? "USBRelay" : "Direct"));
            connectionRoutine = null;
            BeginConnection();
        }

        void BeginConnection()
        {
            if (IsDomesticSearch)
            {
                connected = false;
                tileset.gameObject.SetActive(false);
                geovisAuth?.Dispose();
                geovisAuth = null;
                if (string.IsNullOrWhiteSpace(domesticConfig.geovisToken))
                {
                    SetStatus("已定位；请在国内配置中填写已开通白模权限的星图 Token，再重新加载。");
                    return;
                }
                geovisAuth = new GeoSandboxGeovisAuth(domesticConfig);
                connectionRoutine = StartCoroutine(CheckGeovisService(searchVersion));
                return;
            }
            ActivateTileset();
        }

        IEnumerator CheckGeovisService(int version)
        {
            SetStatus("正在检查星图白模服务权限与 3D Tiles 格式…");
            using (var web = UnityWebRequest.Get(domesticConfig.tilesetUrl))
            {
                geovisAuth.Apply(web);
                request = web;
                web.timeout = 25;
                yield return web.SendWebRequest();
                if (request == web) request = null;
                if (version != searchVersion) yield break;
                connectionRoutine = null;
                if (web.result != UnityWebRequest.Result.Success)
                {
                    SetStatus("星图服务检查失败（HTTP " + web.responseCode +
                        "）；请检查白模权限、Token、配额及网络。重定向需配置最终 HTTPS 地址。");
                    yield break;
                }
                if (!IsStandardTileset(web.downloadHandler.text))
                {
                    SetStatus("星图返回内容不是可识别的标准 3D Tiles；请确认接口版本，专有压缩格式需星图 SDK 适配。");
                    yield break;
                }
                ActivateTileset();
            }
        }

        [Serializable] sealed class TilesetDocument { public TilesetAsset asset; public RootTile root; }
        [Serializable] sealed class TilesetAsset { public string version; }
        [Serializable] sealed class RootTile { public TileBounds boundingVolume; }
        [Serializable] sealed class TileBounds { public double[] box, sphere, region; }
        public static bool IsStandardTileset(string json)
        {
            try
            {
                var doc = JsonUtility.FromJson<TilesetDocument>(json);
                var bounds = doc?.root?.boundingVolume;
                return (doc?.asset?.version == "1.0" || doc?.asset?.version == "1.1") && bounds != null &&
                    (bounds.box?.Length == 12 || bounds.sphere?.Length == 4 || bounds.region?.Length == 6);
            }
            catch { return false; }
        }

        void ActivateTileset()
        {
            if (IsDomestic)
            {
                if (!Uri.TryCreate(settings.domesticTilesetUrl, UriKind.Absolute, out var endpoint) ||
                    endpoint.Scheme != Uri.UriSchemeHttps)
                { SetStatus("请配置国内 3D Tiles HTTPS 数据地址。"); return; }
                tileset.tilesetSource = CesiumDataSource.FromUrl;
                tileset.url = endpoint.AbsoluteUri;
                tileset.ionAccessToken = "";
                tileset.ionAssetID = 0;
            }
            else if (settings.provider == GeoSandboxSettings.TileProvider.GoogleMaps)
            {
                if (mapKey.Length == 0) { SetStatus("请输入已启用 Map Tiles API 的 Google API Key。"); return; }
                tileset.tilesetSource = CesiumDataSource.FromUrl;
                tileset.url = "https://tile.googleapis.com/v1/3dtiles/root.json?key=" + UnityWebRequest.EscapeURL(mapKey);
            }
            else
            {
                if (ionToken.Length == 0) { SetStatus("地图凭证未配置，请在 GeoSandboxPicoConfig.json 填写 cesiumIonToken。"); return; }
                tileset.tilesetSource = CesiumDataSource.FromCesiumIon;
                tileset.ionAssetID = settings.cesiumIonAssetId;
                tileset.ionAccessToken = ionToken;
            }
            failed = false;
            connected = true;
            lastProgressTime = Time.unscaledTime;
            mapStartedTime = Time.unscaledTime;
            domesticRetryAt = Time.unscaledTime + 100;
            domesticRetries = 0;
            MapChanging?.Invoke();
            tileset.gameObject.SetActive(true);
            tileset.RecreateTileset();
            SetStatus(IsDomesticSearch ? "正在从星图服务加载此处建筑 · 覆盖以实际授权数据为准…" :
                IsDomestic ? "正在从国内数据源在线加载真实 3D 区域…" :
                usingTileRelay ? "已连接电脑，正在加载真实 3D 地图…" : "正在连接照片级 3D 地图…", false);
            if (settings.autoSampleHeight) heightRoutine = StartCoroutine(SampleHeight(searchVersion, longitude, latitude));
        }

        public void Search(string query)
        {
            if (IsOffline) { offline.Search(query); return; }
            query = (query ?? "").Trim();
            if (query.Length == 0) { SetStatus("请输入城市、地址，或 纬度,经度。"); return; }
            CancelSearch();
            int version = searchVersion;
            if (IsDomestic)
            {
                if (IsDomesticSearch)
                {
                    if (domesticConfig == null && !GeoSandboxDomesticConfig.TryLoad(out domesticConfig, out string error))
                    { SetStatus(error); return; }
                    if (query == "复位" || query == domesticConfig.initialPlace)
                        MoveDomestic(domesticConfig.initialLatitude, domesticConfig.initialLongitude, domesticConfig.initialPlace, version);
                    else if (TryCoordinates(query, out double searchLat, out double searchLon))
                        MoveDomestic(searchLat, searchLon, query, version);
                    else if (string.IsNullOrWhiteSpace(domesticConfig.tiandituKey))
                        SetStatus("地址搜索需配置天地图服务 Key；可先输入任意地点的纬度,经度。");
                    else searchRoutine = StartCoroutine(GeocodeDomestic(query, version));
                    return;
                }
                if (query == settings.initialPlace || query == "示例区域" || query == "复位")
                    MoveTo(settings.initialLatitude, settings.initialLongitude, settings.initialPlace, version);
                else if (TryCoordinates(query, out double domesticLat, out double domesticLon))
                {
                    double north = (domesticLat - settings.initialLatitude) * Math.PI / 180 * 6378137;
                    double east = (domesticLon - settings.initialLongitude) * Math.PI / 180 * 6378137 *
                        Math.Cos(settings.initialLatitude * Math.PI / 180);
                    if (Math.Sqrt(north * north + east * east) <= settings.domesticCoverageRadiusMeters)
                        MoveTo(domesticLat, domesticLon, query, version);
                    else SetStatus("坐标超出示例区域范围；请输入“示例区域”返回。");
                }
                else SetStatus("当前数据仅覆盖示例区域；请输入“示例区域”或范围内经纬度。");
                return;
            }
            if (TryCoordinates(query, out double lat, out double lon))
            { MoveTo(lat, lon, query, version); return; }
            bool useIon = settings.provider == GeoSandboxSettings.TileProvider.CesiumIon;
            string key = useIon ? ionToken : (geocodeKey.Length > 0 ? geocodeKey : mapKey);
            if (key.Length == 0)
            {
                SetStatus(useIon ? "地图凭证未配置，请检查 GeoSandboxPicoConfig.json。也可输入纬度,经度。" :
                    "城市搜索需要 Google Geocoding API Key；也可直接输入纬度,经度。");
                return;
            }
            searchRoutine = StartCoroutine(Geocode(query, key, useIon, version));
        }

        void ApplyDomesticConfig()
        {
            settings.domesticTilesetUrl = domesticConfig.tilesetUrl;
            settings.domesticAttribution = domesticConfig.attribution;
            settings.initialLatitude = domesticConfig.initialLatitude;
            settings.initialLongitude = domesticConfig.initialLongitude;
            settings.initialHeight = domesticConfig.initialHeight;
            settings.initialPlace = domesticConfig.initialPlace;
            settings.areaWidthMeters = domesticConfig.areaWidthMeters;
        }

        void MoveDomestic(double lat, double lon, string label, int version)
        {
            if (version != searchVersion) return;
            MapChanging?.Invoke();
            connected = false;
            tileset.gameObject.SetActive(false);
            latitude = lat; longitude = lon;
            height = domesticConfig.initialHeight;
            UpdateScale();
            georeference.SetOriginLongitudeLatitudeHeight(lon, lat, height);
            SetLocation(label);
            BeginConnection();
            Debug.Log("[GeoSandboxDomestic] source=GeovisUnified locationChanged=True");
        }

        IEnumerator GeocodeDomestic(string query, int version)
        {
            SetStatus("天地图正在查找：" + query);
            string url = "https://api.tianditu.gov.cn/geocoder?ds=" +
                UnityWebRequest.EscapeURL(GeoSandboxDomesticConfig.AddressPayload(query)) +
                "&tk=" + UnityWebRequest.EscapeURL(domesticConfig.tiandituKey.Trim());
            using (var web = UnityWebRequest.Get(url))
            {
                request = web;
                web.timeout = 20;
                yield return web.SendWebRequest();
                if (request == web) request = null;
                if (version != searchVersion) yield break;
                searchRoutine = null;
                if (web.result != UnityWebRequest.Result.Success)
                { SetStatus("天地图请求失败（HTTP " + web.responseCode + "），请检查国内网络或服务 Key。"); yield break; }
                if (!GeoSandboxDomesticConfig.TryLocation(web.downloadHandler.text, out double lat, out double lon, out string error))
                { SetStatus(error); yield break; }
                MoveDomestic(lat, lon, query, version);
            }
        }

        IEnumerator Geocode(string query, string key, bool useIon, int version)
        {
            SetStatus("正在查找：" + query);
            // Use the same Pelias-compatible endpoint as CesiumJS IonGeocoderService.
            // Google geocoding matches the Google photorealistic tiles displayed by this scene.
            string url = useIon ?
                "https://api.cesium.com/v1/geocode/search?text=" + UnityWebRequest.EscapeURL(query) +
                "&geocoder=google&access_token=" + UnityWebRequest.EscapeURL(key) :
                "https://maps.googleapis.com/maps/api/geocode/json?address=" + UnityWebRequest.EscapeURL(query) +
                "&language=zh-CN&key=" + UnityWebRequest.EscapeURL(key);
            using (var web = UnityWebRequest.Get(url))
            {
                request = web;
                web.timeout = 25;
                yield return web.SendWebRequest();
                if (request == web) request = null;
                if (version != searchVersion) yield break;
                searchRoutine = null;
                if (web.result != UnityWebRequest.Result.Success)
                {
                    SetStatus(useIon ?
                        "Cesium 地点搜索失败（HTTP " + web.responseCode + "）。请检查网络、Token 的 geocode 权限及配额。" :
                        "地理编码请求失败（HTTP " + web.responseCode + "），请检查网络和 API 权限。");
                    yield break;
                }
                if (useIon)
                {
                    if (!TryIonLocation(web.downloadHandler.text, out double lat, out double lon,
                        out string label, out string error))
                    { SetStatus(error); yield break; }
                    MoveTo(lat, lon, string.IsNullOrWhiteSpace(label) ? query : label, version);
                    yield break;
                }
                GeocodeResponse response;
                try { response = JsonUtility.FromJson<GeocodeResponse>(web.downloadHandler.text); }
                catch { SetStatus("地理编码返回了无法解析的数据。"); yield break; }
                if (response == null || response.status != "OK" || response.results == null || response.results.Length == 0)
                {
                    string code = response == null ? "EMPTY_RESPONSE" : response.status;
                    SetStatus(code == "ZERO_RESULTS" ? "未找到该地点，请输入更具体的城市或地址。" :
                        "地理编码失败：" + code + "。请检查 Geocoding API、账单和配额。");
                    yield break;
                }
                var result = response.results[0];
                if (result == null || result.geometry == null || result.geometry.location == null ||
                    !ValidCoordinates(result.geometry.location.lat, result.geometry.location.lng))
                { SetStatus("该地点没有有效坐标。"); yield break; }
                MoveTo(result.geometry.location.lat, result.geometry.location.lng, result.formatted_address, version);
            }
            searchRoutine = null;
        }

        public void CancelSearch()
        {
            if (IsOffline) { offline.Cancel(); return; }
            bool wasSearching = request != null || searchRoutine != null;
            ++searchVersion;
            if (connectionRoutine != null) { StopCoroutine(connectionRoutine); connectionRoutine = null; }
            if (heightRoutine != null) { StopCoroutine(heightRoutine); heightRoutine = null; }
            SetHeightStatus("");
            if (request != null) { request.Abort(); request = null; }
            if (searchRoutine != null) { StopCoroutine(searchRoutine); searchRoutine = null; }
            if (wasSearching) SetStatus("已取消地点搜索。");
        }

        void MoveTo(double lat, double lon, string label, int version)
        {
            MapChanging?.Invoke();
            latitude = lat; longitude = lon; height = settings.initialHeight;
            georeference.SetOriginLongitudeLatitudeHeight(lon, lat, height);
            if (connected) tileset.RecreateTileset();
            SetLocation(label);
            failed = false;
            lastProgressTime = Time.unscaledTime;
            mapStartedTime = Time.unscaledTime;
            domesticRetryAt = Time.unscaledTime + 100;
            domesticRetries = 0;
            SetStatus(connected ? "已定位，正在加载新地点；是否显示建筑取决于 3D 数据覆盖。" :
                "已定位；连接地图后开始加载。", false);
            if (connected && settings.autoSampleHeight) heightRoutine = StartCoroutine(SampleHeight(version, lon, lat));
        }

        IEnumerator SampleHeight(int version, double lon, double lat)
        {
            // Map streaming owns the network requests. Calibration only reads decoded geometry.
            // This iterator can be stopped immediately without leaving a detailed-height query behind.
            SetHeightStatus("等待地图地表自动校准");
            float waited = 0, retryAt = Time.unscaledTime + 1;
            while (version == searchVersion && connected && !failed)
            {
                yield return null;
                waited += Mathf.Min(Time.unscaledDeltaTime, .25f);
                if (Time.unscaledTime < retryAt) continue;
                float? delta = null;
                yield return heightSampler.Sample(tileset, sandboxContainer, value => delta = value);
                if (version != searchVersion || !connected || failed) yield break;
                if (delta.HasValue)
                {
                    height += delta.Value;
                    georeference.SetOriginLongitudeLatitudeHeight(lon, lat, height);
                    SetLocation(Location.Split('\n')[0]);
                    SetHeightStatus("地面已自动校准");
                    if (Debug.isDebugBuild) Debug.Log("[GeoSandboxHeight] state=Ready source=LoadedMesh");
                    heightRoutine = null;
                    yield break;
                }
                if (waited >= 25 && HeightStatus != "地面尚未校准 · 可用高度按钮调整")
                {
                    SetHeightStatus("地面尚未校准 · 可用高度按钮调整");
                    if (Debug.isDebugBuild) Debug.Log("[GeoSandboxHeight] state=Waiting source=LoadedMesh");
                }
                retryAt = Time.unscaledTime + (waited >= 25 ? 5 : 2);
            }
            heightRoutine = null;
        }

        public void AdjustHeight(float meters)
        {
            if (IsOffline) { offline.AdjustHeight(meters); return; }
            CancelSearch();
            height += meters;
            georeference.SetOriginLongitudeLatitudeHeight(longitude, latitude, height);
            SetLocation(Location.Split('\n')[0]);
            SetHeightStatus("已手动调整高度");
        }
        public void SetAreaWidth(float meters)
        { areaWidth = Mathf.Clamp(meters, 250, 10000); UpdateScale(); }
        public void SetZoom(float zoom)
        { Zoom = Mathf.Clamp(zoom, 0.5f, 2.5f); UpdateScale(); }
        public void Rotate(float degrees)
        { rotationRoot.Rotate(Vector3.up, degrees, Space.Self); }
        public void ResetView()
        { rotationRoot.localRotation = Quaternion.identity; SetZoom(1); }
        public void SetPlacementLocked(bool locked) { IsPlacementLocked = locked; }
        public bool PlaceOnPlane(Pose pose)
        {
            if (IsPlacementLocked) return false;
            placementRoot.SetPositionAndRotation(pose.position, pose.rotation);
            return true;
        }
        void UpdateScale()
        {
            // Container carries tabletop scale. Cesium stays at real-world scale in its local coordinate system.
            sandboxContainer.localScale = Vector3.one * (settings.tabletopWidthMeters / areaWidth * Zoom);
        }
        void LateUpdate()
        {
            if (IsOffline) return;
            Shader.SetGlobalMatrix("_GeoSandboxWorldToLocal", sandboxContainer.worldToLocalMatrix);
            Shader.SetGlobalFloat("_GeoSandboxHalfWidth", areaWidth * 0.5f / Zoom);
            if (IsDomestic && connected && Time.unscaledTime >= domesticRetryAt && domesticRetries < 3)
            {
                domesticRetryAt = Time.unscaledTime + 100;
                if (tileset.GetComponentsInChildren<MeshFilter>().Length == 0)
                {
                    ++domesticRetries;
                    failed = false;
                    tileset.RecreateTileset();
                    SetStatus("国内网络加载较慢，正在重试 " + domesticRetries + "/3…");
                    lastProgressTime = Time.unscaledTime;
                }
            }
            if (!connected || failed || preserveStatus || request != null || Time.unscaledTime - lastProgressTime < 1) return;
            lastProgressTime = Time.unscaledTime;
            float p = Progress;
            bool hasMesh = tileset.GetComponentsInChildren<MeshFilter>().Length > 0;
            SetStatus(!hasMesh && Time.unscaledTime - mapStartedTime >= 30 ?
                IsDomestic ? "30 秒未收到建筑 · 请检查国内数据源；当前范围也可能没有建筑" :
                usingTileRelay ? "尚未收到建筑数据 · 请检查电脑转发窗口与 USB 连接" :
                "30 秒未收到建筑数据 · 检查瓦片网络，或启动电脑 USB 转发" :
                p >= 99.9f && hasMesh ? "当前视角加载完成 · 可旋转或缩放" :
                p >= 99.9f ? "尚未加载到建筑 · 请检查覆盖与网络" :
                "正在加载建筑：" + p.ToString("F0") + "%", false);
        }
        void OnLoadFailure(Cesium3DTilesetLoadFailureDetails details)
        {
            if (details.tileset != tileset) return;
            failed = true;
            SetStatus(IsDomesticSearch ? "星图建筑加载失败（HTTP " + details.httpStatusCode +
                "）；请检查白模授权、子瓦片鉴权及格式兼容性。" :
                IsDomestic ? "国内 3D 数据加载失败（HTTP " + details.httpStatusCode +
                "）。请检查国内网络和数据源，点击重新加载。" :
                settings.provider == GeoSandboxSettings.TileProvider.CesiumIon ?
                "地图加载失败（HTTP " + details.httpStatusCode + "）。请检查 Token 的 assets:read 权限、地图资产授权、配额和网络。" :
                "地图加载失败（HTTP " + details.httpStatusCode + "）。请检查 Key、API 开通、配额和网络。");
            // Do not echo Cesium's URL-bearing message: it can contain credentials.
        }
        void SetLocation(string label)
        {
            Location = label + "\n" + latitude.ToString("F6", CultureInfo.InvariantCulture) + ", " +
                longitude.ToString("F6", CultureInfo.InvariantCulture) + "  ·  椭球高 " + height.ToString("F1") + " m";
            LocationChanged?.Invoke(Location);
        }
        void SetStatus(string text, bool preserve = true)
        { preserveStatus = preserve; mapStatus = text; PublishStatus(); }
        void SetHeightStatus(string text) { HeightStatus = text; PublishStatus(); }
        void PublishStatus()
        {
            Status = mapStatus + (!preserveStatus && HeightStatus.Length > 0 ? "\n" + HeightStatus : "");
            StatusChanged?.Invoke(Status);
        }
        public void SetLocalState(string status, string location)
        {
            if (!IsOffline) return;
            connected = true;
            Location = location;
            LocationChanged?.Invoke(location);
            SetStatus(status);
        }
        public static bool TryCoordinates(string text, out double lat, out double lon)
        {
            lat = lon = 0;
            if (string.IsNullOrWhiteSpace(text)) return false;
            var parts = text.Replace('，', ',').Split(',');
            return parts.Length == 2 &&
                double.TryParse(parts[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out lat) &&
                double.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out lon) &&
                ValidCoordinates(lat, lon);
        }
        static bool ValidCoordinates(double lat, double lon) =>
            !double.IsNaN(lat) && !double.IsNaN(lon) && Math.Abs(lat) <= 90 && Math.Abs(lon) <= 180;
        [Serializable] sealed class IonGeocodeResponse { public IonFeature[] features; }
        public static bool TryIonLocation(string json, out double lat, out double lon,
            out string label, out string error)
        {
            lat = lon = 0; label = null;
            error = "Cesium 地点搜索返回格式异常，请检查服务状态。";
            IonGeocodeResponse response;
            try { response = JsonUtility.FromJson<IonGeocodeResponse>(json); }
            catch { return false; }
            if (response?.features == null) return false;
            if (response.features.Length == 0)
            { error = "未找到该地点，请输入更具体的地址，也可尝试英文名称。"; return false; }
            var feature = response.features[0];
            var point = feature?.geometry?.coordinates;
            if (feature?.geometry?.type == "Point" && point != null && point.Length >= 2 &&
                ValidCoordinates(point[1], point[0]))
            { lat = point[1]; lon = point[0]; }
            else
            {
                var box = feature?.bbox;
                if (box == null || box.Length != 4 || !ValidCoordinates(box[1], box[0]) ||
                    !ValidCoordinates(box[3], box[2]) || box[1] > box[3])
                { error = "该地点没有有效坐标。"; return false; }
                lat = (box[1] + box[3]) * .5;
                // A west > east box crosses the antimeridian.
                lon = (box[0] + box[2] + (box[0] > box[2] ? 360 : 0)) * .5;
                if (lon > 180) lon -= 360;
            }
            label = feature.properties?.label;
            error = null;
            return true;
        }
        [Serializable] sealed class IonFeature { public IonGeometry geometry; public IonProperties properties; public double[] bbox; }
        [Serializable] sealed class IonGeometry { public string type; public double[] coordinates; }
        [Serializable] sealed class IonProperties { public string label; }
        [Serializable] sealed class GeocodeResponse { public string status; public GeocodeResult[] results; }
        [Serializable] sealed class GeocodeResult { public string formatted_address; public Geometry geometry; }
        [Serializable] sealed class Geometry { public Coordinates location; }
        [Serializable] sealed class Coordinates { public double lat; public double lng; }
    }
}
