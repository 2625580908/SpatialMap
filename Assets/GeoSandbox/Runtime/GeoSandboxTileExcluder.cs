using CesiumForUnity;
using UnityEngine;

namespace GeoSandbox
{
    public sealed class GeoSandboxTileExcluder : CesiumTileExcluder
    {
        public GeoSandboxController sandbox;
        public override bool ShouldExclude(Cesium3DTile tile)
        {
            if (sandbox == null) return false;
            // Cesium supplies bounds in THIS component's local coordinates.
            // This component is on the unscaled, unrotated tileset under the georeference.
            Bounds bounds = tile.bounds;
            float half = sandbox.AreaWidth * .5f / sandbox.Zoom;
            if (half <= 0) half = sandbox.settings.areaWidthMeters * .5f;
            return bounds.max.x < -half || bounds.min.x > half ||
                   bounds.max.z < -half || bounds.min.z > half;
        }
    }
}
