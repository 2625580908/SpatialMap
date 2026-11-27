using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
#if PICO_MS_SDK
using ByteDance.PICO.SpatialAdapter;
#endif

namespace TripoUnity
{
    /// <summary>Uses an exported mesh/material seed so Spatial Engine can clone a native entity.</summary>
    public sealed class TripoSpatialModel : MonoBehaviour
    {
        public GameObject piecePrefab;
        TripoSpatialTextureResources referenceTextures;
        public IEnumerator Prepare(GameObject model)
        {
            if (piecePrefab == null) throw new InvalidOperationException("空间模型展示模板缺失，请重新创建 Tripo Spatial 场景。");
            var resources = model.GetComponent<TripoModelResources>();
            var textures = model.AddComponent<TripoSpatialTextureResources>();
            var filters = model.GetComponentsInChildren<MeshFilter>();
            var pieces = new List<MeshFilter>();
            foreach (var source in filters)
            {
                var renderer = source.GetComponent<MeshRenderer>();
                if (renderer == null || source.sharedMesh == null) continue;
                var piece = Instantiate(piecePrefab, source.transform);
                piece.name = "Spatial " + source.name;
                piece.transform.localPosition = Vector3.zero;
                piece.transform.localRotation = Quaternion.identity;
                piece.transform.localScale = Vector3.one;
                var filter = piece.GetComponent<MeshFilter>();
                filter.sharedMesh = source.sharedMesh;
                var nativeRenderer = piece.GetComponent<MeshRenderer>();
                var material = new Material(nativeRenderer.sharedMaterial);
                var original = renderer.sharedMaterial;
                if (original != null)
                {
                    material.color = original.color;
                    foreach (string property in new[] { "_Metallic", "_Smoothness", "_Glossiness", "_Cutoff" })
                        if (material.HasProperty(property) && original.HasProperty(property))
                            material.SetFloat(property, original.GetFloat(property));
                    material.mainTexture = original.mainTexture;
                    material.mainTextureScale = original.mainTextureScale;
                    material.mainTextureOffset = original.mainTextureOffset;
                }
                nativeRenderer.sharedMaterial = material;
                resources.assets.Add(material);
                renderer.enabled = false;
                pieces.Add(filter);
            }
            // Let the SDK's clone/entity and material queues register before uploading mesh buffers.
            yield return null;
            yield return null;
#if PICO_MS_SDK
            var runtime = SpatialAdapterRuntime.Instance;
            if (runtime != null && runtime.EnableSpatialAdapter)
            {
                foreach (var piece in pieces)
                {
                    var mesh = piece.sharedMesh;
                    var flags = VertexAttributeFlags.POSITION;
                    if (mesh.normals.Length == mesh.vertexCount) flags |= VertexAttributeFlags.NORMAL;
                    if (mesh.tangents.Length == mesh.vertexCount) flags |= VertexAttributeFlags.TANGENT;
                    if (mesh.uv.Length == mesh.vertexCount) flags |= VertexAttributeFlags.UV0;
                    runtime.SyncMesh(piece, flags);
                    var material = piece.GetComponent<MeshRenderer>().sharedMaterial;
                    var texture = material.mainTexture as Texture2D;
                    if (texture != null)
                    {
                        int id = textures.Register(texture);
                        if (id == -1 || !SpatialAdapterRuntime.UpdateMaterialDynamicTexture(material, id, "_BaseMap"))
                            throw new InvalidOperationException("Spatial Engine 未能同步模型贴图。GLB 已保存在本地。");
                    }
                    yield return null;
                }
            }
#endif
        }
        public void SetReferenceTexture(RawImage image, Texture2D texture)
        {
#if PICO_MS_SDK
            if (SpatialAdapterRuntime.Instance == null || !SpatialAdapterRuntime.Instance.EnableSpatialAdapter) return;
            StartCoroutine(UpdateReference(image, texture));
#endif
        }
        public void ClearReferenceTexture(RawImage image)
        {
#if PICO_MS_SDK
            if (SpatialAdapterRuntime.Instance == null || !SpatialAdapterRuntime.Instance.EnableSpatialAdapter) return;
            // On first launch nothing was uploaded. Asset texture instance IDs are not dynamic resource IDs.
            if (referenceTextures == null) return;
            var white = image.material.mainTexture as Texture2D;
            if (white == null) return;
            var replacement = image.gameObject.AddComponent<TripoSpatialTextureResources>();
            int id = replacement.Register(white);
            if (id != -1) SpatialAdapterRuntime.UpdateMaterialDynamicTexture(image.material, id, "_MainTex");
            Destroy(referenceTextures);
            referenceTextures = replacement;
#endif
        }
#if PICO_MS_SDK
        IEnumerator UpdateReference(RawImage image, Texture2D texture)
        {
            yield return null;
            yield return null;
            if (image == null || texture == null) yield break;
            // This RawImage has its own exported material, whose asset ID is already native.
            var previous = referenceTextures;
            var textures = image.gameObject.AddComponent<TripoSpatialTextureResources>();
            var material = image.material;
            yield return null;
            yield return null;
            int id = textures.Register(texture);
            if (id != -1) SpatialAdapterRuntime.UpdateMaterialDynamicTexture(material, id, "_MainTex");
            referenceTextures = textures;
            if (previous != null) Destroy(previous);
        }
#endif
    }
    public sealed class TripoSpatialTextureResources : MonoBehaviour
    {
        readonly Dictionary<Texture2D, int> textureIds = new Dictionary<Texture2D, int>();
        readonly List<Texture2D> copies = new List<Texture2D>();
        public Material material;
#if PICO_MS_SDK
        public int Register(Texture2D texture)
        {
            int id;
            if (textureIds.TryGetValue(texture, out id)) return id;
            var copy = new Texture2D(texture.width, texture.height, TextureFormat.RGBA32, false);
            copy.SetPixels32(texture.GetPixels32());
            copy.Apply();
            copies.Add(copy);
            id = SpatialAdapterRuntime.RegisterDynamicTexture(copy);
            textureIds.Add(texture, id);
            return id;
        }
#endif
        void OnDestroy()
        {
#if PICO_MS_SDK
            foreach (int id in textureIds.Values)
                if (id != -1 && SpatialAdapterRuntime.Instance != null)
                    SpatialAdapterRuntime.RemoveTextureResource(id);
#endif
            if (material != null) Destroy(material);
            foreach (var texture in copies) if (texture != null) Destroy(texture);
            copies.Clear();
            textureIds.Clear();
        }
    }
}
