using System.Collections;
using System.Collections.Generic;
using UnityEngine;
#if PICO_MS_SDK
using ByteDance.PICO.SpatialAdapter;
#endif

namespace GeoSandbox
{
    /// <summary>Clones an exported native entity for each streamed Cesium primitive.</summary>
    public sealed class GeoSandboxSpatialTiles : MonoBehaviour
    {
        public GeoSandboxController sandbox;
        public GameObject piecePrefab;
        public Transform exportedSeed;
        readonly List<Piece> pieces = new List<Piece>();
        Coroutine worker;

        sealed class Piece
        {
            public MeshFilter source, target;
            public MeshRenderer sourceRenderer, targetRenderer;
            public Mesh mesh;
            public Material material;
            public Texture2D textureCopy;
            public int textureId = -1;
            public Matrix4x4 matrix;
            public float halfWidth;
            public float textureRetryAt;
            public int textureAttempts;
            public bool ready, failed, uploaded;
        }

        void Start()
        {
#if PICO_MS_SDK
            if (Application.isEditor)
            {
                Debug.LogWarning("[GeoSandboxPreview] Dynamic native map preview unavailable in this SDK. " +
                    "View Cesium in Unity; run the APK for native map rendering.");
                return;
            }
            if (piecePrefab == null || SpatialAdapterRuntime.Instance == null ||
                !SpatialAdapterRuntime.Instance.EnableSpatialAdapter)
            { Debug.LogError("地图空间瓦片桥接缺少原生模板或 SpatialAdapter。"); return; }
            sandbox.tileset.OnTileGameObjectCreated += OnTileCreated;
            sandbox.MapChanging += ResetMap;
            foreach (var filter in sandbox.tileset.GetComponentsInChildren<MeshFilter>(true)) Add(filter);
            if (exportedSeed != null) exportedSeed.gameObject.SetActive(false);
            worker = StartCoroutine(Process());
#endif
        }

        void OnTileCreated(GameObject tile)
        {
            foreach (var filter in tile.GetComponentsInChildren<MeshFilter>(true)) Add(filter);
        }

        void ResetMap()
        {
            // Stop a clip/upload that yielded midway before releasing its mesh and texture.
            if (worker != null) StopCoroutine(worker);
            foreach (var piece in pieces)
            {
                if (piece.target != null) piece.target.gameObject.SetActive(false);
                Release(piece);
            }
            pieces.Clear();
            worker = StartCoroutine(Process());
        }

        void Add(MeshFilter source)
        {
            if (source == null || source.sharedMesh == null || source.GetComponent<MeshRenderer>() == null) return;
            foreach (var existing in pieces) if (existing.source == source) return;
            var obj = Instantiate(piecePrefab, sandbox.sandboxContainer);
            obj.name = "Spatial Map Tile";
            obj.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            obj.transform.localScale = Vector3.one;
            var piece = new Piece { source = source, sourceRenderer = source.GetComponent<MeshRenderer>(),
                target = obj.GetComponent<MeshFilter>(), targetRenderer = obj.GetComponent<MeshRenderer>(),
                mesh = new Mesh { name = "Spatial Clipped Map Mesh" } };
            // Exported seed remains assigned until native clone registration completes.
            piece.material = new Material(piece.targetRenderer.sharedMaterial);
            piece.targetRenderer.sharedMaterial = piece.material;
            // Play-to-PICO still needs a native clone; Unity renders the original Cesium mesh.
            piece.targetRenderer.forceRenderingOff = Application.isEditor;
            var original = piece.sourceRenderer.sharedMaterial;
            piece.material.color = original != null && original.HasProperty("_baseColorFactor")
                ? original.GetColor("_baseColorFactor") : Color.white;
            piece.targetRenderer.enabled = false;
            pieces.Add(piece);
        }

        IEnumerator Process()
        {
            // Entity cloning and material mapping are asynchronous in SpatialAdapter.
            yield return null; yield return null;
            while (true)
            {
                for (int i = 0; i < pieces.Count; i++)
                {
                    var piece = pieces[i];
                    if (piece.source == null || piece.source.sharedMesh == null)
                    { Release(piece); pieces.RemoveAt(i--); continue; }
                    bool visible = piece.source.gameObject.activeInHierarchy && piece.sourceRenderer.enabled;
                    piece.target.gameObject.SetActive(visible);
                    if (!visible) { piece.uploaded = false; continue; }
                    if (piece.failed) continue;
                    Matrix4x4 matrix = sandbox.sandboxContainer.worldToLocalMatrix * piece.source.transform.localToWorldMatrix;
                    float halfWidth = sandbox.AreaWidth * .5f / sandbox.Zoom;
                    if (!piece.ready || piece.matrix != matrix || !Mathf.Approximately(piece.halfWidth, halfWidth))
                    {
                        if (!piece.ready) piece.targetRenderer.enabled = false;
                        if (!piece.source.sharedMesh.isReadable)
                        {
                            piece.failed = true;
                            Debug.LogError("Cesium 瓦片网格不可读，无法同步到空间引擎。");
                            continue;
                        }
                        yield return GeoSandboxMeshClipper.Build(piece.source.sharedMesh, matrix, halfWidth,
                            piece.sourceRenderer.sharedMaterial, piece.mesh);
                        if (piece.source == null) continue;
                        piece.target.sharedMesh = piece.mesh;
                        piece.matrix = matrix; piece.halfWidth = halfWidth;
                        if (piece.mesh.vertexCount == 0)
                        { piece.ready = true; continue; }
#if PICO_MS_SDK
                        SpatialAdapterRuntime.Instance.SyncMesh(piece.target,
                            VertexAttributeFlags.POSITION | VertexAttributeFlags.NORMAL | VertexAttributeFlags.UV0);
                        // The SDK maps instance materials only while their renderer is visible.
                        // An uploaded mesh must be enabled before its texture can be bound.
                        piece.targetRenderer.enabled = true;
                        if (Debug.isDebugBuild)
                            Debug.Log("[GeoSandboxSpatialTiles] mesh=Synced vertices=" + piece.mesh.vertexCount);
                        yield return null;
                        yield return null;
                        if (piece.source == null) continue;
#endif
                        piece.ready = true;
                        piece.targetRenderer.enabled = piece.mesh.vertexCount > 0;
                        yield return null;
                    }
#if PICO_MS_SDK
                    if (!piece.uploaded && piece.mesh.vertexCount > 0 &&
                        Time.unscaledTime >= piece.textureRetryAt)
                    {
                        piece.textureRetryAt = Time.unscaledTime + 1;
                        if (piece.textureCopy == null)
                        {
                            Texture texture = piece.sourceRenderer.sharedMaterial.GetTexture("_baseColorTexture");
                            if (texture != null)
                            {
                                piece.textureCopy = ReadTexture(texture);
                            }
                            else { piece.uploaded = true; continue; }
                        }
                        if (piece.textureId == -1)
                            piece.textureId = SpatialAdapterRuntime.RegisterDynamicTexture(piece.textureCopy);
                        ++piece.textureAttempts;
                        if (piece.textureId != -1 &&
                            SpatialAdapterRuntime.UpdateMaterialDynamicTexture(piece.material, piece.textureId, "_BaseMap"))
                        {
                            piece.uploaded = true;
                            Debug.Log("[GeoSandboxSpatialTiles] upload=Success vertices=" + piece.mesh.vertexCount +
                                " texture=" + piece.textureCopy.width + "x" + piece.textureCopy.height +
                                " attempts=" + piece.textureAttempts + " doubleSided=True mirrored=" +
                                (piece.matrix.determinant < 0));
                        }
                        else if (piece.textureAttempts == 1)
                            Debug.LogWarning("[GeoSandboxSpatialTiles] upload=Pending native material registration; mesh remains visible.");
                    }
#endif
                }
                yield return null;
            }
        }

        static Texture2D ReadTexture(Texture source)
        {
            // GPU copy works for non-readable or compressed Cesium textures as well.
            int width = Mathf.Min(1024, source.width), height = Mathf.Min(1024, source.height);
            var renderTexture = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);
            var previous = RenderTexture.active;
            try
            {
                Graphics.Blit(source, renderTexture);
                RenderTexture.active = renderTexture;
                var copy = new Texture2D(width, height, TextureFormat.RGBA32, false);
                copy.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                copy.Apply();
                return copy;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(renderTexture);
            }
        }

        void Release(Piece piece)
        {
#if PICO_MS_SDK
            if (piece.textureId != -1 && SpatialAdapterRuntime.Instance != null)
                SpatialAdapterRuntime.RemoveTextureResource(piece.textureId);
#endif
            if (piece.target != null) Destroy(piece.target.gameObject);
            if (piece.mesh != null) Destroy(piece.mesh);
            if (piece.material != null) Destroy(piece.material);
            if (piece.textureCopy != null) Destroy(piece.textureCopy);
        }

        void OnDestroy()
        {
            if (sandbox != null) sandbox.MapChanging -= ResetMap;
            if (sandbox != null && sandbox.tileset != null) sandbox.tileset.OnTileGameObjectCreated -= OnTileCreated;
            if (worker != null) StopCoroutine(worker);
            foreach (var piece in pieces) Release(piece);
            pieces.Clear();
        }
    }

}
