using System;
using System.IO;
using System.Globalization;
using System.Text.RegularExpressions;
using UnityEngine;

namespace GeoSandbox
{
    [Serializable]
    public sealed class GeoSandboxDomesticConfig
    {
        public const string ResourceName = "GeoSandboxDomesticConfig";
        public int schemaVersion = 2;
        public string tiandituKey = "";
        public string geovisToken = "";
        public string tilesetUrl = "https://tiles.geovisearth.com/base/v1/whitemodel/earth/tileset.json";
        public string[] allowedTileHosts = { "tiles.geovisearth.com", "api.open.geovisearth.com" };
        public string initialPlace = "北京";
        public double initialLatitude = 39.9042, initialLongitude = 116.4074, initialHeight = 40;
        public float areaWidthMeters = 2000;
        public string attribution = "星图地球建筑白模 · 显示范围以已授权服务的实际覆盖为准";

        public static bool TryLoad(out GeoSandboxDomesticConfig config, out string error)
        {
            config = null;
            error = "国内配置无效，请检查 GeoSandboxDomesticConfig.json。";
            try
            {
                string path = Path.Combine(Application.persistentDataPath, ResourceName + ".json");
                var asset = Resources.Load<TextAsset>(ResourceName);
                string json = File.Exists(path) ? File.ReadAllText(path) : asset != null ? asset.text : "";
                config = JsonUtility.FromJson<GeoSandboxDomesticConfig>(json);
                if (config != null && config.schemaVersion != 2)
                {
                    error = "国内配置版本已升级；请将持久化目录的 GeoSandboxDomesticConfig.json 替换为 schemaVersion=2 模板。";
                    return false;
                }
                if (config == null || !config.Validate()) return false;
                error = null;
                return true;
            }
            catch { return false; } // Never publish JSON, credentials, or request URLs.
        }

        public bool Validate()
        {
            if (schemaVersion != 2 || tiandituKey == null || geovisToken == null ||
                allowedTileHosts == null || allowedTileHosts.Length == 0 ||
                string.IsNullOrWhiteSpace(initialPlace) ||
                !Finite(initialLatitude) || Math.Abs(initialLatitude) > 90 ||
                !Finite(initialLongitude) || Math.Abs(initialLongitude) > 180 ||
                !Finite(initialHeight) || !Finite(areaWidthMeters) ||
                areaWidthMeters < 250 || areaWidthMeters > 10000) return false;
            foreach (string host in allowedTileHosts)
                if (string.IsNullOrWhiteSpace(host) ||
                    !(host.Equals("geovisearth.com", StringComparison.OrdinalIgnoreCase) ||
                      host.EndsWith(".geovisearth.com", StringComparison.OrdinalIgnoreCase))) return false;
            return IsAuthorizedUrl(tilesetUrl);
        }

        public bool IsAuthorizedUrl(string url) =>
            Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
            uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort &&
            string.IsNullOrEmpty(uri.UserInfo) &&
            Array.Exists(allowedTileHosts, host => string.Equals(host, uri.Host, StringComparison.OrdinalIgnoreCase));

        static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

        [Serializable] sealed class Request { public string keyWord; }
        public static string AddressPayload(string query) => JsonUtility.ToJson(new Request { keyWord = query });
        [Serializable] sealed class Response { public string status; public Point location; }
        [Serializable] sealed class Point { public string lat, lon; }
        public static bool TryLocation(string json, out double lat, out double lon, out string error)
        {
            lat = lon = 0;
            error = "天地图返回格式异常。";
            Response response;
            try
            {
                // Official example uses strings; documented Double fields may also be numeric.
                json = Regex.Replace(json ?? "", "\"(lat|lon|status)\"\\s*:\\s*(-?\\d+(?:\\.\\d+)?(?:[eE][+-]?\\d+)?)(?=\\s*[,}])",
                    "\"$1\":\"$2\"");
                response = JsonUtility.FromJson<Response>(json);
            }
            catch { return false; }
            if (response == null || response.status != "0")
            {
                error = response?.status == "101" ? "天地图未找到该地址，请补充省市和街道。" :
                    "天地图搜索失败，请检查服务 Key、权限及配额。";
                return false;
            }
            if (response.location == null ||
                !double.TryParse(response.location.lat, NumberStyles.Float, CultureInfo.InvariantCulture, out lat) ||
                !double.TryParse(response.location.lon, NumberStyles.Float, CultureInfo.InvariantCulture, out lon) ||
                !Finite(lat) || !Finite(lon) || Math.Abs(lat) > 90 || Math.Abs(lon) > 180) return false;
            error = null;
            return true;
        }
    }
}
