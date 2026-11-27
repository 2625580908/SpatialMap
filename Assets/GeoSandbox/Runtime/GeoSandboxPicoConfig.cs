using System;
using UnityEngine;

namespace GeoSandbox
{
    /// <summary>
    /// Application-owned configuration, not a PICO SDK manifest or Cesium REST request.
    /// Resources keeps loading identical in the Editor and an Android APK.
    /// </summary>
    [Serializable]
    public sealed class GeoSandboxPicoConfig
    {
        public const string ResourceName = "GeoSandboxPicoConfig";
        public int schemaVersion;
        public string targetEnvironment;
        public string provider;
        public string cesiumIonToken;
        public long cesiumIonAssetId;
        public PicoEnvironment pico;

        [Serializable]
        public sealed class PicoEnvironment
        {
            public string platform;
            public string architecture;
            public string scriptingBackend;
            public string graphicsApi;
            public int minSdkVersion;
            public string spaceType;
            public bool enableSpatialAdapter;
        }

        public static bool TryLoad(out GeoSandboxPicoConfig config, out string error)
        {
            config = null;
            var asset = Resources.Load<TextAsset>(ResourceName);
            if (asset == null)
            { error = "缺少 GeoSandboxPicoConfig.json 配置文件。"; return false; }
            try { config = JsonUtility.FromJson<GeoSandboxPicoConfig>(asset.text); }
            catch
            { error = "GeoSandboxPicoConfig.json 不是可解析的 JSON 对象。"; return false; }
            if (config == null)
            { error = "GeoSandboxPicoConfig.json 配置为空。"; return false; }
            return config.Validate(out error);
        }

        public bool Validate(out string error)
        {
            // Error messages intentionally never contain token values or JSON contents.
            error = null;
            if (schemaVersion != 1 || targetEnvironment != "PICO_SPATIAL" || provider != "CesiumIon")
                error = "配置需要 schemaVersion=1、targetEnvironment=PICO_SPATIAL、provider=CesiumIon。";
            else if (cesiumIonToken == null || cesiumIonAssetId <= 0)
                error = "配置需要 cesiumIonToken 字符串和正整数 cesiumIonAssetId。";
            else if (pico == null || pico.platform != "Android" || pico.architecture != "ARM64" ||
                pico.scriptingBackend != "IL2CPP" || pico.graphicsApi != "Vulkan" ||
                pico.minSdkVersion < 29 || pico.spaceType != "Unconstrained" || !pico.enableSpatialAdapter)
                error = "PICO 配置需要 Android、ARM64、IL2CPP、Vulkan、minSdkVersion>=29、Unconstrained 和已启用 SpatialAdapter。";
            else
            {
                foreach (char character in cesiumIonToken)
                    if (char.IsWhiteSpace(character))
                    { error = "cesiumIonToken 不允许包含空白字符。"; break; }
            }
            return error == null;
        }

        public void ApplyTo(GeoSandboxSettings settings)
        {
            if (!Validate(out string error)) throw new InvalidOperationException(error);
            settings.provider = GeoSandboxSettings.TileProvider.CesiumIon;
            settings.cesiumIonAssetId = cesiumIonAssetId;
            // A blank distributed config does not erase a locally configured credential.
            if (cesiumIonToken.Length > 0) settings.cesiumIonToken = cesiumIonToken;
        }
    }
}
