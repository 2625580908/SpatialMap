using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace TripoUnity
{
    /// <summary>Local, uncompressed static GLB 2.0 importer. No editor API or external package dependency.</summary>
    public sealed class TripoGlbImporter
    {
        Gltf document;
        byte[] binary;
        string folder;
        string originalJson;
        TripoModelResources resources;
        readonly Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>();
        Material[] materials;
        public GameObject Root { get; private set; }

        public IEnumerator Import(string path, Transform parent, Func<bool> cancelled, Action<float> progress)
        {
            folder = Path.GetDirectoryName(path);
            Parse(File.ReadAllBytes(path));
            Root = new GameObject("Tripo Generated Model");
            Root.SetActive(false);
            Root.transform.SetParent(parent, false);
            resources = Root.AddComponent<TripoModelResources>();
            bool complete = false;
            try
            {
                Check(cancelled);
                Extract();
                materials = new Material[(document.materials == null ? 0 : document.materials.Length) + 1];
                for (int i = 0; i < materials.Length; i++)
                {
                    materials[i] = MakeMaterial(i == materials.Length - 1 ? new GltfMaterial() : document.materials[i], i);
                    progress(0.1f + 0.3f * (i + 1) / materials.Length);
                    Check(cancelled);
                    yield return null;
                }
                if (document.nodes == null || document.scenes == null || document.scenes.Length == 0)
                    throw new InvalidDataException("GLB 缺少场景或节点。");
                int scene = document.scene < 0 ? 0 : document.scene;
                if (scene >= document.scenes.Length) throw new InvalidDataException("GLB 默认场景索引无效。");
                var visited = new HashSet<int>();
                foreach (int index in document.scenes[scene].nodes ?? new int[0])
                    yield return BuildNode(index, Root.transform, visited, cancelled, progress);
                if (Root.GetComponentsInChildren<MeshRenderer>(true).Length == 0)
                    throw new InvalidDataException("生成模型没有可显示的网格。");
                Root.SetActive(true);
                complete = true;
                progress(1);
            }
            finally
            {
                if (!complete && Root != null)
                {
                    if (Application.isPlaying) UnityEngine.Object.Destroy(Root);
                    else UnityEngine.Object.DestroyImmediate(Root);
                }
            }
        }
        static void Check(Func<bool> cancelled)
        {
            if (cancelled != null && cancelled()) throw new OperationCanceledException();
        }
        void Parse(byte[] bytes)
        {
            if (bytes.Length < 20 || BitConverter.ToUInt32(bytes, 0) != 0x46546c67 ||
                BitConverter.ToUInt32(bytes, 4) != 2 || BitConverter.ToUInt32(bytes, 8) != bytes.Length)
                throw new InvalidDataException("下载结果不是有效 GLB 2.0 文件。");
            string json = null;
            int position = 12;
            while (position < bytes.Length)
            {
                if (position > bytes.Length - 8) throw new InvalidDataException("GLB chunk 头损坏。");
                int length = checked((int)BitConverter.ToUInt32(bytes, position));
                uint type = BitConverter.ToUInt32(bytes, position + 4);
                position += 8;
                if (length < 0 || length > bytes.Length - position) throw new InvalidDataException("GLB chunk 越界。");
                if (type == 0x4e4f534a) json = Encoding.UTF8.GetString(bytes, position, length).TrimEnd('\0', ' ');
                if (type == 0x004e4942)
                {
                    binary = new byte[length];
                    Buffer.BlockCopy(bytes, position, binary, 0, length);
                }
                position += length;
            }
            if (json == null || binary == null) throw new InvalidDataException("GLB 缺少 JSON 或 BIN chunk。");
            document = JsonUtility.FromJson<Gltf>(json);
            originalJson = json;
            if (document == null || document.accessors == null || document.bufferViews == null)
                throw new InvalidDataException("GLB 网格数据不完整。");
            foreach (string extension in document.extensionsRequired ?? new string[0])
                if (extension != "KHR_texture_transform")
                    throw new NotSupportedException("GLB 使用不受支持的必需扩展：" + extension +
                        "。请使用无 Draco / Meshopt / KTX 压缩的 GLB。");
            if (document.buffers == null || document.buffers.Length != 1 || !string.IsNullOrEmpty(document.buffers[0].uri))
                throw new NotSupportedException("需要贴图与二进制数据内嵌的单文件 GLB。");
            if (document.skins != null && document.skins.Length > 0)
                throw new NotSupportedException("此页面导入静态生成模型，不支持骨骼动画 GLB。");
            File.WriteAllText(Path.Combine(folder, "source-gltf.json"), json, Encoding.UTF8);
        }
        void Extract()
        {
            File.WriteAllBytes(Path.Combine(folder, "model.bin"), binary);
            document.buffers[0].uri = "model.bin";
            for (int i = 0; i < (document.images == null ? 0 : document.images.Length); i++)
            {
                var image = document.images[i];
                byte[] bytes = ImageBytes(image);
                string extension = image.mimeType == "image/jpeg" ? ".jpg" : ".png";
                string name = "texture_" + i + extension;
                File.WriteAllBytes(Path.Combine(folder, name), bytes);
                image.uri = name;
                image.bufferView = -1;
            }
            // Valid standalone glTF with explicit texture/material/primitive mapping; GLB remains the authoritative original.
            string standalone = ReplaceArray(originalJson, "buffers",
                "[{\"uri\":\"model.bin\",\"byteLength\":" + document.buffers[0].byteLength + "}]");
            if (document.images != null)
            {
                string[] exported = new string[document.images.Length];
                for (int i = 0; i < exported.Length; i++)
                    exported[i] = "{\"uri\":\"" + document.images[i].uri + "\"}";
                standalone = ReplaceArray(standalone, "images", "[" + string.Join(",", exported) + "]");
            }
            File.WriteAllText(Path.Combine(folder, "model.gltf"), standalone, Encoding.UTF8);
        }
        static string ReplaceArray(string json, string key, string replacement)
        {
            // Find an exact JSON property then balance its array while respecting escaped strings.
            string marker = "\"" + key + "\"";
            int start = json.IndexOf(marker, StringComparison.Ordinal);
            if (start < 0) throw new InvalidDataException("GLB 缺少 " + key + "。");
            start = json.IndexOf('[', start + marker.Length);
            if (start < 0) throw new InvalidDataException("GLB " + key + " 数组无效。");
            int depth = 0; bool quoted = false, escaped = false;
            for (int i = start; i < json.Length; i++)
            {
                char c = json[i];
                if (quoted)
                {
                    if (escaped) escaped = false;
                    else if (c == '\\') escaped = true;
                    else if (c == '"') quoted = false;
                }
                else if (c == '"') quoted = true;
                else if (c == '[') depth++;
                else if (c == ']' && --depth == 0)
                    return json.Substring(0, start) + replacement + json.Substring(i + 1);
            }
            throw new InvalidDataException("GLB 数组未闭合。");
        }
        byte[] ImageBytes(GltfImage image)
        {
            if (image.bufferView >= 0)
            {
                var view = View(image.bufferView);
                var result = new byte[view.byteLength];
                Buffer.BlockCopy(binary, view.byteOffset, result, 0, view.byteLength);
                return result;
            }
            if (!string.IsNullOrEmpty(image.uri) && image.uri.StartsWith("data:"))
                return Convert.FromBase64String(image.uri.Substring(image.uri.IndexOf(',') + 1));
            if (!string.IsNullOrEmpty(image.uri) && image.uri.StartsWith("texture_") &&
                Path.GetFileName(image.uri) == image.uri) return File.ReadAllBytes(Path.Combine(folder, image.uri));
            throw new NotSupportedException("模型贴图不是内嵌 PNG/JPEG。");
        }
        Texture2D Texture(GltfTextureInfo info, bool linear)
        {
            if (info == null || info.index < 0) return null;
            if (document.textures == null || info.index >= document.textures.Length)
                throw new InvalidDataException("贴图索引越界。");
            var definition = document.textures[info.index];
            if (document.images == null || definition.source < 0 || definition.source >= document.images.Length)
                throw new InvalidDataException("贴图图片索引越界。");
            string key = info.index + (linear ? "_linear" : "_srgb");
            Texture2D texture;
            if (textures.TryGetValue(key, out texture)) return texture;
            texture = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear);
            resources.assets.Add(texture);
            if (!texture.LoadImage(ImageBytes(document.images[definition.source]), false))
                throw new InvalidDataException("无法解码模型贴图；支持 PNG/JPEG。");
            // Flip pixels, not UVs, so the glTF tangent-space convention is retained.
            var pixels = texture.GetPixels32();
            int w = texture.width, h = texture.height;
            for (int y = 0; y < h / 2; y++)
                for (int x = 0; x < w; x++)
                {
                    int a = y * w + x, b = (h - y - 1) * w + x;
                    var pixel = pixels[a]; pixels[a] = pixels[b]; pixels[b] = pixel;
                }
            texture.SetPixels32(pixels);
            texture.Apply(true, false);
            texture.name = key;
            if (document.samplers != null && definition.sampler >= 0 && definition.sampler < document.samplers.Length)
            {
                var sampler = document.samplers[definition.sampler];
                texture.wrapModeU = Wrap(sampler.wrapS);
                texture.wrapModeV = Wrap(sampler.wrapT);
                texture.filterMode = sampler.magFilter == 9728 ? FilterMode.Point : FilterMode.Bilinear;
            }
            textures.Add(key, texture);
            return texture;
        }
        static TextureWrapMode Wrap(int value)
        {
            return value == 33071 ? TextureWrapMode.Clamp : value == 33648 ? TextureWrapMode.Mirror : TextureWrapMode.Repeat;
        }
        void ApplyTexture(Material material, string property, GltfTextureInfo info, bool linear)
        {
            var texture = Texture(info, linear);
            if (texture == null) return;
            material.SetTexture(property, texture);
            int coord = info.texCoord;
            var transform = info.extensions == null ? null : info.extensions.KHR_texture_transform;
            if (transform != null)
            {
                if (Mathf.Abs(transform.rotation) > 0.0001f) throw new NotSupportedException("暂不支持旋转 UV 贴图变换。");
                if (transform.texCoord >= 0) coord = transform.texCoord;
                if (transform.offset != null && transform.offset.Length == 2) material.SetTextureOffset(property, new Vector2(transform.offset[0], transform.offset[1]));
                if (transform.scale != null && transform.scale.Length == 2) material.SetTextureScale(property, new Vector2(transform.scale[0], transform.scale[1]));
            }
            if (coord != 0) throw new NotSupportedException("生成材质必须使用 TEXCOORD_0。");
        }
        Material MakeMaterial(GltfMaterial definition, int index)
        {
            bool urp = GraphicsSettings.currentRenderPipeline != null;
            var template = Resources.Load<Material>(urp ? "TripoUrpLit" : "TripoStandard");
            Shader shader = template == null ? null : template.shader;
            if (shader == null) shader = Shader.Find(urp ? "Universal Render Pipeline/Lit" : "Standard");
            if (shader == null) throw new InvalidOperationException("找不到 Lit/Standard 着色器。");
            var material = new Material(shader) { name = "Tripo_Material_" + index };
            resources.assets.Add(material);
            var pbr = definition.pbrMetallicRoughness ?? new GltfPbr();
            Color color = pbr.baseColorFactor != null && pbr.baseColorFactor.Length == 4 ?
                new Color(pbr.baseColorFactor[0], pbr.baseColorFactor[1], pbr.baseColorFactor[2], pbr.baseColorFactor[3]) : Color.white;
            material.SetColor(urp ? "_BaseColor" : "_Color", color);
            ApplyTexture(material, urp ? "_BaseMap" : "_MainTex", pbr.baseColorTexture, false);
            material.SetFloat("_Metallic", pbr.metallicFactor);
            material.SetFloat(urp ? "_Smoothness" : "_Glossiness", 1 - pbr.roughnessFactor);
            ApplyTexture(material, "_MetallicGlossMap", pbr.metallicRoughnessTexture, true);
            var mr = material.GetTexture("_MetallicGlossMap") as Texture2D;
            if (mr != null)
            {
                var pixels = mr.GetPixels32();
                for (int i = 0; i < pixels.Length; i++)
                    pixels[i] = new Color32((byte)(pixels[i].b * pbr.metallicFactor), 0, 0,
                        (byte)Mathf.RoundToInt(255 - pixels[i].g * pbr.roughnessFactor));
                var packed = NewTexture(mr.width, mr.height, pixels, true, "metallic_smoothness_" + index);
                packed.wrapModeU = mr.wrapModeU; packed.wrapModeV = mr.wrapModeV;
                material.SetTexture("_MetallicGlossMap", packed);
                material.SetFloat("_Metallic", 1);
                material.SetFloat(urp ? "_Smoothness" : "_GlossMapScale", 1);
                material.EnableKeyword(urp ? "_METALLICSPECGLOSSMAP" : "_METALLICGLOSSMAP");
                File.WriteAllBytes(Path.Combine(folder, packed.name + ".png"), packed.EncodeToPNG());
            }
            ApplyTexture(material, "_BumpMap", definition.normalTexture, true);
            var normal = material.GetTexture("_BumpMap") as Texture2D;
            if (normal != null)
            {
                // Compatible with Unity's RG/AG normal unpacking (x in red and alpha, y in green).
                var pixels = normal.GetPixels32();
                bool rgb = SystemInfo.graphicsDeviceType == GraphicsDeviceType.OpenGLES3 ||
                    SystemInfo.graphicsDeviceType == GraphicsDeviceType.OpenGLES2;
                for (int i = 0; i < pixels.Length; i++)
                    pixels[i] = rgb ? new Color32(pixels[i].r, pixels[i].g, pixels[i].b, 255) :
                        new Color32(255, pixels[i].g, pixels[i].b, pixels[i].r);
                var packed = NewTexture(normal.width, normal.height, pixels, true, "normal_unity_" + index);
                packed.wrapModeU = normal.wrapModeU; packed.wrapModeV = normal.wrapModeV;
                material.SetTexture("_BumpMap", packed);
                material.SetFloat("_BumpScale", definition.normalTexture.scale);
                material.EnableKeyword("_NORMALMAP");
                File.WriteAllBytes(Path.Combine(folder, packed.name + ".png"), packed.EncodeToPNG());
            }
            ApplyTexture(material, "_OcclusionMap", definition.occlusionTexture, true);
            var occlusion = material.GetTexture("_OcclusionMap") as Texture2D;
            if (occlusion != null)
            {
                var pixels = occlusion.GetPixels32();
                for (int i = 0; i < pixels.Length; i++)
                    pixels[i] = new Color32(pixels[i].r, pixels[i].r, pixels[i].r, 255);
                var packed = NewTexture(occlusion.width, occlusion.height, pixels, true, "occlusion_unity_" + index);
                packed.wrapModeU = occlusion.wrapModeU; packed.wrapModeV = occlusion.wrapModeV;
                material.SetTexture("_OcclusionMap", packed);
                material.EnableKeyword("_OCCLUSIONMAP");
                File.WriteAllBytes(Path.Combine(folder, packed.name + ".png"), packed.EncodeToPNG());
            }
            material.SetFloat("_OcclusionStrength", definition.occlusionTexture == null ? 1 : definition.occlusionTexture.strength);
            ApplyTexture(material, "_EmissionMap", definition.emissiveTexture, false);
            if (definition.emissiveFactor != null && definition.emissiveFactor.Length == 3)
            {
                material.SetColor("_EmissionColor", new Color(definition.emissiveFactor[0], definition.emissiveFactor[1], definition.emissiveFactor[2]));
                material.EnableKeyword("_EMISSION");
            }
            material.SetFloat("_Cull", definition.doubleSided ? 0 : 2);
            material.SetFloat("_Cutoff", definition.alphaCutoff);
            if (definition.alphaMode == "MASK")
            {
                material.EnableKeyword("_ALPHATEST_ON");
                material.SetFloat(urp ? "_AlphaClip" : "_Mode", urp ? 1 : 1);
                material.renderQueue = 2450;
            }
            if (definition.alphaMode == "BLEND")
            {
                material.SetFloat(urp ? "_Surface" : "_Mode", urp ? 1 : 3);
                material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                material.SetInt("_ZWrite", 0);
                material.EnableKeyword(urp ? "_SURFACE_TYPE_TRANSPARENT" : "_ALPHABLEND_ON");
                material.renderQueue = 3000;
            }
            File.WriteAllText(Path.Combine(folder, "material_" + index + ".json"),
                JsonUtility.ToJson(new MaterialRecord { name = material.name, shader = shader.name,
                    source = definition, metallicSmoothness = mr == null ? "" : "metallic_smoothness_" + index + ".png",
                    normalUnity = normal == null ? "" : "normal_unity_" + index + ".png" }, true), Encoding.UTF8);
            return material;
        }
        Texture2D NewTexture(int width, int height, Color32[] pixels, bool linear, string name)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, true, linear) { name = name };
            resources.assets.Add(texture);
            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }
        IEnumerator BuildNode(int index, Transform parent, HashSet<int> visited, Func<bool> cancelled, Action<float> progress)
        {
            Check(cancelled);
            if (index < 0 || index >= document.nodes.Length || !visited.Add(index))
                throw new InvalidDataException("GLB 节点越界、重复或存在循环。");
            var node = document.nodes[index];
            var go = new GameObject(string.IsNullOrEmpty(node.name) ? "Node_" + index : node.name);
            go.transform.SetParent(parent, false);
            if (node.matrix != null && node.matrix.Length == 16)
            {
                var matrix = new Matrix4x4();
                for (int i = 0; i < 16; i++) matrix[i % 4, i / 4] = node.matrix[i];
                var reflection = Matrix4x4.Scale(new Vector3(-1, 1, 1));
                matrix = reflection * matrix * reflection;
                go.transform.localPosition = matrix.GetColumn(3);
                go.transform.localRotation = matrix.rotation;
                go.transform.localScale = matrix.lossyScale;
            }
            else
            {
                if (node.translation != null && node.translation.Length == 3) go.transform.localPosition = new Vector3(-node.translation[0], node.translation[1], node.translation[2]);
                if (node.rotation != null && node.rotation.Length == 4) go.transform.localRotation = new Quaternion(node.rotation[0], -node.rotation[1], -node.rotation[2], node.rotation[3]);
                if (node.scale != null && node.scale.Length == 3) go.transform.localScale = new Vector3(node.scale[0], node.scale[1], node.scale[2]);
            }
            if (node.mesh >= 0)
            {
                if (document.meshes == null || node.mesh >= document.meshes.Length) throw new InvalidDataException("mesh 索引越界。");
                foreach (var primitive in document.meshes[node.mesh].primitives)
                {
                    Check(cancelled);
                    var child = new GameObject("Primitive");
                    child.transform.SetParent(go.transform, false);
                    var mesh = MakeMesh(primitive);
                    child.AddComponent<MeshFilter>().sharedMesh = mesh;
                    if (primitive.material >= materials.Length - 1) throw new InvalidDataException("材质索引越界。");
                    child.AddComponent<MeshRenderer>().sharedMaterial = materials[primitive.material < 0 ? materials.Length - 1 : primitive.material];
                    yield return null;
                }
            }
            progress(0.4f + 0.6f * visited.Count / document.nodes.Length);
            foreach (int child in node.children ?? new int[0])
                yield return BuildNode(child, go.transform, visited, cancelled, progress);
        }
        Mesh MakeMesh(GltfPrimitive primitive)
        {
            if (primitive.mode != 4) throw new NotSupportedException("只支持 TRIANGLES 网格。");
            if (primitive.attributes == null || primitive.attributes.POSITION < 0) throw new InvalidDataException("缺少 POSITION。");
            if (primitive.targets != null && primitive.targets.Length > 0) throw new NotSupportedException("不支持 morph target。");
            var position = Read(primitive.attributes.POSITION, 3);
            int count = position.Length / 3;
            if (count > 2000000) throw new InvalidDataException("网格顶点数超过限制。");
            var vertices = new Vector3[count];
            for (int i = 0; i < count; i++) vertices[i] = new Vector3(-position[i * 3], position[i * 3 + 1], position[i * 3 + 2]);
            var mesh = new Mesh { name = "Tripo_Mesh", indexFormat = count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            resources.assets.Add(mesh);
            mesh.vertices = vertices;
            var normal = primitive.attributes.NORMAL < 0 ? null : Read(primitive.attributes.NORMAL, 3);
            if (normal != null)
            {
                if (normal.Length / 3 != count) throw new InvalidDataException("NORMAL 数量不匹配。");
                var normals = new Vector3[count];
                for (int i = 0; i < count; i++) normals[i] = new Vector3(-normal[i * 3], normal[i * 3 + 1], normal[i * 3 + 2]);
                mesh.normals = normals;
            }
            if (primitive.attributes.TEXCOORD_0 >= 0)
            {
                var data = Read(primitive.attributes.TEXCOORD_0, 2);
                if (data.Length / 2 != count) throw new InvalidDataException("UV 数量不匹配。");
                var uv = new Vector2[count];
                for (int i = 0; i < count; i++) uv[i] = new Vector2(data[i * 2], data[i * 2 + 1]);
                mesh.uv = uv;
            }
            int[] indices;
            if (primitive.indices >= 0)
            {
                var data = Read(primitive.indices, 1);
                indices = new int[data.Length];
                for (int i = 0; i < data.Length; i++) indices[i] = checked((int)data[i]);
            }
            else { indices = new int[count]; for (int i = 0; i < count; i++) indices[i] = i; }
            if (indices.Length % 3 != 0) throw new InvalidDataException("三角形索引数量无效。");
            for (int i = 0; i < indices.Length; i += 3)
            {
                for (int j = 0; j < 3; j++) if (indices[i + j] < 0 || indices[i + j] >= count) throw new InvalidDataException("顶点索引越界。");
                int temp = indices[i]; indices[i] = indices[i + 2]; indices[i + 2] = temp;
            }
            mesh.triangles = indices;
            if (normal == null) mesh.RecalculateNormals();
            if (primitive.attributes.TANGENT >= 0)
            {
                var data = Read(primitive.attributes.TANGENT, 4);
                if (data.Length / 4 != count) throw new InvalidDataException("TANGENT 数量不匹配。");
                var tangents = new Vector4[count];
                for (int i = 0; i < count; i++) tangents[i] = new Vector4(-data[i * 4], data[i * 4 + 1], data[i * 4 + 2], -data[i * 4 + 3]);
                mesh.tangents = tangents;
            }
            else if (mesh.uv.Length > 0) mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }
        GltfBufferView View(int index)
        {
            if (index < 0 || index >= document.bufferViews.Length) throw new InvalidDataException("bufferView 索引越界。");
            var view = document.bufferViews[index];
            if (view.buffer != 0 || view.byteOffset < 0 || view.byteLength < 0 || (long)view.byteOffset + view.byteLength > binary.Length)
                throw new InvalidDataException("bufferView 数据越界。");
            return view;
        }
        float[] Read(int index, int components)
        {
            if (index < 0 || index >= document.accessors.Length) throw new InvalidDataException("accessor 索引越界。");
            var accessor = document.accessors[index];
            string expected = components == 1 ? "SCALAR" : "VEC" + components;
            if (accessor.type != expected || accessor.count < 0 || accessor.count > 6000000)
                throw new InvalidDataException("accessor 类型或数量无效。");
            if (accessor.sparse != null && accessor.sparse.count > 0) throw new NotSupportedException("不支持 sparse accessor。");
            var view = View(accessor.bufferView);
            int size;
            switch (accessor.componentType)
            {
                case 5120: case 5121: size = 1; break;
                case 5122: case 5123: size = 2; break;
                case 5125: case 5126: size = 4; break;
                default: throw new InvalidDataException("未知 accessor componentType。");
            }
            int stride = view.byteStride == 0 ? size * components : view.byteStride;
            long end = (long)accessor.byteOffset + (long)Math.Max(0, accessor.count - 1) * stride + size * components;
            if (accessor.byteOffset < 0 || stride < size * components || end > view.byteLength)
                throw new InvalidDataException("accessor 数据越界。");
            var values = new float[checked(accessor.count * components)];
            for (int i = 0; i < accessor.count; i++)
                for (int j = 0; j < components; j++)
                {
                    int offset = view.byteOffset + accessor.byteOffset + i * stride + j * size;
                    float value;
                    switch (accessor.componentType)
                    {
                        case 5120: value = (sbyte)binary[offset]; if (accessor.normalized) value = Mathf.Max(-1, value / 127); break;
                        case 5121: value = binary[offset]; if (accessor.normalized) value /= 255; break;
                        case 5122: value = BitConverter.ToInt16(binary, offset); if (accessor.normalized) value = Mathf.Max(-1, value / 32767); break;
                        case 5123: value = BitConverter.ToUInt16(binary, offset); if (accessor.normalized) value /= 65535; break;
                        case 5125: value = BitConverter.ToUInt32(binary, offset); break;
                        default: value = BitConverter.ToSingle(binary, offset); break;
                    }
                    if (float.IsNaN(value) || float.IsInfinity(value)) throw new InvalidDataException("模型包含无效数值。");
                    values[i * components + j] = value;
                }
            return values;
        }

        [Serializable] class MaterialRecord { public string name, shader, metallicSmoothness, normalUnity; public GltfMaterial source; }
        [Serializable] class Gltf
        {
            public GltfAsset asset; public int scene;
            public GltfScene[] scenes; public GltfNode[] nodes; public GltfMesh[] meshes;
            public GltfAccessor[] accessors; public GltfBufferView[] bufferViews; public GltfBuffer[] buffers;
            public GltfImage[] images; public GltfTexture[] textures; public GltfMaterial[] materials;
            public GltfSampler[] samplers; public string[] extensionsRequired, extensionsUsed;
            public GltfSkin[] skins;
        }
        [Serializable] class GltfAsset { public string version, generator; }
        [Serializable] class GltfSkin { public int[] joints; }
        [Serializable] class GltfScene { public int[] nodes; }
        [Serializable] class GltfNode { public string name; public int mesh = -1; public int[] children; public float[] translation, rotation, scale, matrix; }
        [Serializable] class GltfMesh { public string name; public GltfPrimitive[] primitives; }
        [Serializable] class GltfPrimitive { public GltfAttributes attributes; public int indices = -1, material = -1, mode = 4; public GltfAttributes[] targets; }
        [Serializable] class GltfAttributes { public int POSITION = -1, NORMAL = -1, TEXCOORD_0 = -1, TANGENT = -1; }
        [Serializable] class GltfAccessor { public int bufferView = -1, byteOffset, componentType, count; public string type; public bool normalized; public GltfSparse sparse; }
        [Serializable] class GltfSparse { public int count; }
        [Serializable] class GltfBufferView { public int buffer, byteOffset, byteLength, byteStride; }
        [Serializable] class GltfBuffer { public string uri; public int byteLength; }
        [Serializable] class GltfImage { public string uri, mimeType; public int bufferView = -1; }
        [Serializable] class GltfTexture { public int source = -1, sampler = -1; }
        [Serializable] class GltfSampler { public int wrapS = 10497, wrapT = 10497, magFilter = 9729, minFilter = 9987; }
        [Serializable] class GltfTextureInfo { public int index = -1, texCoord; public float scale = 1, strength = 1; public GltfTextureExtensions extensions; }
        [Serializable] class GltfTextureExtensions { public GltfTextureTransform KHR_texture_transform; }
        [Serializable] class GltfTextureTransform { public float[] offset, scale; public float rotation; public int texCoord = -1; }
        [Serializable] class GltfPbr { public float[] baseColorFactor; public float metallicFactor = 1, roughnessFactor = 1; public GltfTextureInfo baseColorTexture, metallicRoughnessTexture; }
        [Serializable] class GltfMaterial
        {
            public string name, alphaMode = "OPAQUE"; public float alphaCutoff = 0.5f; public bool doubleSided;
            public GltfPbr pbrMetallicRoughness; public GltfTextureInfo normalTexture, occlusionTexture, emissiveTexture;
            public float[] emissiveFactor;
        }
    }
}
