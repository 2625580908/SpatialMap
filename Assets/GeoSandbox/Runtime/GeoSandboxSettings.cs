using UnityEngine;

namespace GeoSandbox
{
    [CreateAssetMenu(menuName = "Geo Sandbox/Settings")]
    public sealed class GeoSandboxSettings : ScriptableObject
    {
        public enum TileProvider { GoogleMaps, CesiumIon, Domestic3DTiles }
        public TileProvider provider = TileProvider.CesiumIon;
        public string domesticTilesetUrl = "https://data.mars3d.cn/3dtiles/qx-dyt/tileset.json";
        public bool domesticAddressSearch;
        [Tooltip("数据中心到允许定位位置的距离；不是全国地图覆盖。")]
        [Min(1)] public float domesticCoverageRadiusMeters = 287;
        public string domesticAttribution = "Mars3D 公开 3D 示例 · 仅覆盖示例区域";
        [Tooltip("Google Cloud 中启用 Map Tiles API。留空时可在运行界面输入。")]
        public string googleMapsKey = "";
        [Tooltip("启用 Geocoding API 的 Key；留空时使用地图 Key。")]
        public string googleGeocodingKey = "";
        [Tooltip("同时用于地图和城市搜索，需要 assets:read、geocode 权限。")]
        public string cesiumIonToken = "";
        public long cesiumIonAssetId = 2275207;
        public string initialPlace = "东京";
        public double initialLatitude = 35.681236;
        public double initialLongitude = 139.767125;
        [Tooltip("WGS84 椭球高，米。运行时可自动采样地表高度。")]
        public double initialHeight = 40;
        [Min(100)] public float areaWidthMeters = 2000;
        [Range(0.5f, 2)] public float tabletopWidthMeters = 1.2f;
        [Range(2, 64)] public float screenSpaceError = 8;
        [Range(2, 32)] public int simultaneousLoads = 8;
        [Range(64, 1024)] public int cacheMegabytes = 256;
        public bool autoSampleHeight = true;
    }
}
