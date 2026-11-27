using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using TripoUnity;
#if PICO_MS_SDK
using ByteDance.PICO.SpatialAdapter;
#endif

namespace GeoSandbox
{
    public sealed class GeoSandboxOfflineModels : MonoBehaviour
    {
        public GeoSandboxController sandbox;
        public Transform modelRoot;
        public GameObject example;
        public TripoSpatialModel spatialModel;
        public float Progress { get; private set; }
        public string ModelsDirectory => Path.Combine(Application.persistentDataPath, "OfflineModels");
        GameObject current;
        Coroutine operation;
        IEnumerator loading;
        string selected = "示例沙盘";
        string workingDirectory;
        float elevation;

        public void Reload() { Search(selected); }
        public void Search(string query)
        {
            query = (query ?? "").Trim();
            Cancel();
            Directory.CreateDirectory(ModelsDirectory);
            if (query == "示例沙盘" || query == "示例" || query.Equals("demo", StringComparison.OrdinalIgnoreCase))
            {
                if (current != null && current != example) Destroy(current);
                current = example; current.SetActive(true);
                selected = "示例沙盘"; elevation = 0; modelRoot.localPosition = Vector3.zero;
                Progress = 100;
                sandbox.SetLocalState("本地示例已就绪 · 无需联网", "示例沙盘（非真实地图）");
                if (Debug.isDebugBuild)
                    Debug.Log("[GeoSandboxOffline] example=Ready meshes=" +
                        example.GetComponentsInChildren<MeshFilter>(true).Length + " network=NotRequired");
                return;
            }
            string path = Directory.GetFiles(ModelsDirectory, "*.glb", SearchOption.TopDirectoryOnly)
                .FirstOrDefault(file => Path.GetFileName(file).Equals(query, StringComparison.OrdinalIgnoreCase) ||
                    Path.GetFileNameWithoutExtension(file).Equals(query, StringComparison.OrdinalIgnoreCase));
            if (path == null)
            {
                string names = string.Join("、", Directory.GetFiles(ModelsDirectory, "*.glb")
                    .Select(Path.GetFileNameWithoutExtension).Take(5));
                sandbox.SetLocalState("未找到本地模型。可用：示例沙盘" +
                    (names.Length > 0 ? "、" + names : "；请先放入 GLB 文件。"), sandbox.Location);
                return;
            }
            if (new FileInfo(path).Length > 128L * 1024 * 1024)
            { sandbox.SetLocalState("模型超过 128 MB，请先简化后导入。", sandbox.Location); return; }
            selected = Path.GetFileNameWithoutExtension(path);
            loading = GuardedLoad(path);
            var running = StartCoroutine(loading);
            operation = loading != null ? running : null;
        }

        IEnumerator GuardedLoad(string path)
        {
            Progress = 0;
            sandbox.SetLocalState("正在读取本地 GLB…", Path.GetFileNameWithoutExtension(path));
            workingDirectory = Path.Combine(Application.temporaryCachePath, "GeoSandboxOffline", Guid.NewGuid().ToString("N"));
            GameObject replacement = null;
            var steps = new Stack<IEnumerator>();
            Exception failure = null;
            try
            {
                try
                {
                    Directory.CreateDirectory(workingDirectory);
                    string copy = Path.Combine(workingDirectory, "model.glb");
                    File.Copy(path, copy);
                    steps.Push(Load(copy, model => replacement = model));
                }
                catch (Exception error) { failure = error; }
                while (steps.Count > 0 && failure == null)
                {
                    var iterator = steps.Peek();
                    bool more = false;
                    try { more = iterator.MoveNext(); }
                    catch (Exception error) { failure = error; }
                    if (failure != null) break;
                    if (!more) { (steps.Pop() as IDisposable)?.Dispose(); continue; }
                    if (iterator.Current is IEnumerator nested) steps.Push(nested);
                    else yield return iterator.Current;
                }
                if (failure != null)
                {
                    if (replacement != null) Destroy(replacement);
                    sandbox.SetLocalState("本地模型加载失败：" + failure.Message, sandbox.Location);
                    Progress = current != null ? 100 : 0;
                }
            }
            finally
            {
                while (steps.Count > 0) (steps.Pop() as IDisposable)?.Dispose();
                CleanupWorkingDirectory();
                operation = null;
                loading = null;
            }
        }

        IEnumerator Load(string path, Action<GameObject> created)
        {
            var importer = new TripoGlbImporter();
            yield return importer.Import(path, modelRoot, () => !isActiveAndEnabled, value => Progress = value * 80);
            var replacement = importer.Root;
            created(replacement);
            bool committed = false;
            try
            {
                var filters = replacement.GetComponentsInChildren<MeshFilter>();
                Vector3 localMin = Vector3.one * float.PositiveInfinity;
                Vector3 localMax = Vector3.one * float.NegativeInfinity;
                foreach (var filter in filters)
                {
                    if (filter.sharedMesh == null) continue;
                    var bounds = filter.sharedMesh.bounds;
                    for (int corner = 0; corner < 8; corner++)
                    {
                        var point = bounds.center + Vector3.Scale(bounds.extents, new Vector3(
                            (corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1));
                        point = modelRoot.InverseTransformPoint(filter.transform.TransformPoint(point));
                        localMin = Vector3.Min(localMin, point); localMax = Vector3.Max(localMax, point);
                    }
                }
                float extent = Mathf.Max(localMax.x - localMin.x, localMax.z - localMin.z);
                if (!float.IsFinite(extent) || extent < .0001f)
                    throw new InvalidDataException("模型没有有效的水平范围。");
                float factor = sandbox.AreaWidth * .82f / extent;
                replacement.transform.localScale *= factor;
                replacement.transform.localPosition = -new Vector3((localMin.x + localMax.x) * .5f,
                    localMin.y, (localMin.z + localMax.z) * .5f) * factor;
#if PICO_MS_SDK
                if (!Application.isEditor && SpatialAdapterRuntime.Instance != null &&
                    SpatialAdapterRuntime.Instance.EnableSpatialAdapter)
                    yield return spatialModel.Prepare(replacement);
#endif
                if (current != null && current != example) Destroy(current);
                example.SetActive(false);
                current = replacement;
                elevation = 0; modelRoot.localPosition = Vector3.zero;
                Progress = 100; committed = true;
                sandbox.SetLocalState("本地模型已加载 · 无需联网", selected);
                if (Debug.isDebugBuild)
                    Debug.Log("[GeoSandboxOffline] glb=Ready meshes=" + filters.Length + " network=NotRequired");
            }
            finally { if (!committed && replacement != null) Destroy(replacement); }
        }
        public void AdjustHeight(float meters)
        {
            elevation += meters;
            modelRoot.localPosition = Vector3.down * elevation;
            sandbox.SetLocalState("已调整模型高度", selected + " · 高度偏移 " + (-elevation).ToString("F0") + " m");
        }
        public void Cancel()
        {
            if (operation == null) return;
            var routine = loading;
            StopCoroutine(operation);
            (routine as IDisposable)?.Dispose();
            operation = null; loading = null;
            CleanupWorkingDirectory();
            Progress = current != null ? 100 : 0;
            sandbox.SetLocalState("已取消本地模型加载", current == example ? "示例沙盘（非真实地图）" : selected);
        }
        void CleanupWorkingDirectory()
        {
            if (string.IsNullOrEmpty(workingDirectory)) return;
            try { if (Directory.Exists(workingDirectory)) Directory.Delete(workingDirectory, true); }
            catch (IOException) { }
            workingDirectory = null;
        }
        void OnDisable() { Cancel(); }
    }
}
