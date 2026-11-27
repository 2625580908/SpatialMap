using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
#if PICO_MS_SDK
using ByteDance.PICO.SpatialAdapter;
#endif

namespace GeoSandbox
{
    /// <summary>Uses Unity glyph geometry, clipped to a fixed texture, in the spatial engine.</summary>
    public sealed class GeoSandboxRasterText : MonoBehaviour
    {
        public MeshRenderer display;
        Text source;
        Material runtimeMaterial;
        Texture2D uploadedTexture;
        string previousText;
        Color previousColor;
        Vector2 previousSize;
        int textureId = -1;
        float retryAt;
        bool reported;

        void Awake() { source = GetComponent<Text>(); }
        void LateUpdate()
        {
            if (source == null || display == null) return;
            bool spatial = false;
#if PICO_MS_SDK
            spatial = SpatialAdapterRuntime.Instance != null &&
                SpatialAdapterRuntime.Instance.EnableSpatialAdapter;
#endif
            var field = source.GetComponentInParent<InputField>();
            bool visible = field == null || (field.placeholder == source
                ? string.IsNullOrEmpty(field.text) : !string.IsNullOrEmpty(field.text));
            source.enabled = (!spatial || Application.isEditor) && visible;
            display.forceRenderingOff = Application.isEditor;
            display.enabled = spatial && visible;
            // USB SDK memory upload relays a host pointer and crashes the server.
            if (Application.isEditor) return;
            if (!spatial || !visible || Time.frameCount < 30 || Time.unscaledTime < retryAt) return;
            var size = source.rectTransform.rect.size;
            if (uploadedTexture != null && previousText == source.text &&
                previousColor == source.color && previousSize == size) return;
            retryAt = Time.unscaledTime + .2f;
#if PICO_MS_SDK
            var replacement = Bake(source);
            if (runtimeMaterial == null)
            {
                runtimeMaterial = new Material(display.sharedMaterial);
                display.sharedMaterial = runtimeMaterial;
            }
            int replacementId = SpatialAdapterRuntime.RegisterDynamicTexture(replacement);
            if (replacementId == -1 ||
                !SpatialAdapterRuntime.UpdateMaterialDynamicTexture(runtimeMaterial, replacementId, "_BaseMap"))
            {
                if (replacementId != -1) SpatialAdapterRuntime.RemoveTextureResource(replacementId);
                Destroy(replacement);
                return;
            }
            // Release the previous resource only after the replacement is mapped.
            if (textureId != -1) SpatialAdapterRuntime.RemoveTextureResource(textureId);
            if (uploadedTexture != null) Destroy(uploadedTexture);
            uploadedTexture = replacement;
            textureId = replacementId;
            previousText = source.text; previousColor = source.color; previousSize = size;
            if (Debug.isDebugBuild && !reported)
            {
                reported = true;
                Debug.Log($"[SpatialRasterText] texture={replacement.width}x{replacement.height} " +
                    $"rect={size.x:F0}x{size.y:F0} nativeText=False upload=Success");
            }
#endif
        }

        public static Texture2D Bake(Text text)
        {
            var rect = text.rectTransform.rect;
            int width = Mathf.Max(1, Mathf.CeilToInt(rect.width * 2));
            int height = Mathf.Max(1, Mathf.CeilToInt(rect.height * 2));
            text.font.RequestCharactersInTexture(text.text ?? "", text.fontSize, text.fontStyle);
            var generator = new TextGenerator();
            generator.Populate(text.text ?? "", text.GetGenerationSettings(rect.size));
            var vertices = generator.verts;
            // Unity 6's UGUI consumes every generated vertex (no trailing dummy quad).
            int count = vertices.Count;
            var positions = new Vector3[count];
            var uv = new Vector2[count];
            var colors = new Color32[count];
            var triangles = new int[count / 4 * 6];
            for (int i = 0; i < count; i++)
            {
                positions[i] = vertices[i].position / text.pixelsPerUnit;
                uv[i] = vertices[i].uv0;
                colors[i] = vertices[i].color;
            }
            for (int quad = 0; quad < count / 4; quad++)
            {
                int v = quad * 4, t = quad * 6;
                triangles[t] = v; triangles[t + 1] = v + 1; triangles[t + 2] = v + 2;
                triangles[t + 3] = v + 2; triangles[t + 4] = v + 3; triangles[t + 5] = v;
            }
            var mesh = new Mesh { vertices = positions, uv = uv, colors32 = colors, triangles = triangles };
            var material = new Material(Shader.Find("UI/Default"));
            material.mainTexture = text.font.material.mainTexture;
            // Dynamic font atlases store coverage in alpha; CanvasRenderer normally adds white RGB.
            material.SetVector("_TextureSampleAdd", new Vector4(1, 1, 1, 0));
            material.SetColor("_Color", Color.white);
            var target = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);
            var previous = RenderTexture.active;
            var commands = new CommandBuffer { name = "Bounded spatial text" };
            try
            {
                commands.SetRenderTarget(target);
                commands.ClearRenderTarget(true, true, Color.clear);
                commands.SetViewProjectionMatrices(Matrix4x4.identity,
                    GL.GetGPUProjectionMatrix(Matrix4x4.Ortho(rect.xMin, rect.xMax, rect.yMin, rect.yMax, -10, 10), false));
                if (count > 0) commands.DrawMesh(mesh, Matrix4x4.identity, material);
                Graphics.ExecuteCommandBuffer(commands);
                RenderTexture.active = target;
                var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
                texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                texture.Apply();
                texture.wrapMode = TextureWrapMode.Clamp;
                return texture;
            }
            finally
            {
                RenderTexture.active = previous;
                commands.Release();
                RenderTexture.ReleaseTemporary(target);
                if (Application.isPlaying) { Destroy(mesh); Destroy(material); }
                else { DestroyImmediate(mesh); DestroyImmediate(material); }
            }
        }

        void OnDestroy()
        {
#if PICO_MS_SDK
            if (textureId != -1 && SpatialAdapterRuntime.Instance != null)
                SpatialAdapterRuntime.RemoveTextureResource(textureId);
#endif
            if (uploadedTexture != null) Destroy(uploadedTexture);
            if (runtimeMaterial != null) Destroy(runtimeMaterial);
        }
    }
}
