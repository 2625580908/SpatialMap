using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace TripoUnity
{
    [Serializable] public class TripoOptions
    {
        public string apiBase = "https://openapi.tripo3d.com/v3";
        public string model = "v3.1-20260211";
        public string textureModel = "v3.5-20260815";
        public string imageModel = "seedream_v5";
        public string quality = "standard";
        public int faceLimit = 30000;
        public int requestTimeout = 120;
        public int taskTimeout = 1200;
        public float pollInterval = 3;
    }

    [Serializable] public class TripoOutput
    {
        public string model_url, rendered_image_url, generated_image_url;
    }
    [Serializable] public class TripoData
    {
        public string task_id, file_token, status, error_message;
        public int progress, error_code;
        public TripoOutput output;
    }
    [Serializable] public class TripoEnvelope
    {
        public int code = -1;
        public string message, suggestion, request_id;
        public TripoData data;
    }
    [Serializable] public class TripoTexturePrompt
    {
        public string text;
    }
    [Serializable] public class TripoResult
    {
        public string directory, modelPath, generationTask, textureTask, imageTask, prompt;
        public string status = "started", error;
        public string createdUtc;
    }

    /// <summary>Exceptions are propagated through nested enumerators to the page's guarded runner.</summary>
    public sealed class TripoService
    {
        readonly TripoOptions options;
        readonly string key;
        public bool Cancelled { get; private set; }
        public UnityWebRequest ActiveRequest { get; private set; }
        public TripoResult Result { get; private set; }
        public event Action<string, float> Progress;

        public TripoService(TripoOptions options, string apiKey)
        {
            this.options = options;
            key = apiKey.Trim();
            Uri uri;
            if (!Uri.TryCreate(options.apiBase, UriKind.Absolute, out uri) ||
                (uri.Scheme != "https" && !(uri.IsLoopback && uri.Scheme == "http")))
                throw new ArgumentException("API 地址必须是 HTTPS（本机测试可使用 HTTP）。");
            if (string.IsNullOrEmpty(key)) throw new ArgumentException("请填写 Tripo API Key。");
            if (options.requestTimeout < 1 || options.taskTimeout < 1 || options.pollInterval < 0.5f)
                throw new ArgumentException("超时与轮询参数无效。");
        }

        public void Cancel()
        {
            Cancelled = true;
            if (ActiveRequest != null) ActiveRequest.Abort();
        }
        void Check() { if (Cancelled) throw new OperationCanceledException("操作已取消。"); }
        void Report(string message, float value)
        {
            Check();
            if (Progress != null) Progress(message, Mathf.Clamp01(value));
        }
        string Endpoint(string path) { return options.apiBase.TrimEnd('/') + path; }

        public static byte[] ReadImage(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext != ".png" && ext != ".jpg" && ext != ".jpeg")
                throw new ArgumentException("请选择 PNG 或 JPEG 图片。");
            var info = new FileInfo(path);
            if (!info.Exists || info.Length == 0 || info.Length > 20 * 1024 * 1024)
                throw new ArgumentException("图片不存在、为空或超过 20 MB。");
            return File.ReadAllBytes(path);
        }

        public IEnumerator Generate(string prompt, string imagePath, string outputRoot)
        {
            prompt = (prompt ?? "").Trim();
            if (prompt.Length > 1024) throw new ArgumentException("文字描述最多 1024 字符。");
            bool hasImage = !string.IsNullOrEmpty(imagePath);
            if (!hasImage && prompt.Length == 0) throw new ArgumentException("请填写描述或选择图片。");
            string root = Path.GetFullPath(outputRoot);
            Directory.CreateDirectory(root);
            string dir = Path.Combine(root, DateTime.UtcNow.ToString("yyyyMMdd_HHmmss") + "_" +
                Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(dir);
            Result = new TripoResult { directory = dir, prompt = prompt,
                createdUtc = DateTime.UtcNow.ToString("o") };
            Persist();
            string token = null, input = null, textureGuide = null;
            if (hasImage)
            {
                Report("上传参考图片", 0.03f);
                byte[] bytes = ReadImage(imagePath);
                File.WriteAllBytes(Path.Combine(dir, "input" + Path.GetExtension(imagePath).ToLowerInvariant()), bytes);
                yield return Upload(bytes, Path.GetFileName(imagePath), data => token = Required(data.file_token, "file_token"));
                input = token;
                textureGuide = token;
            }

            // The image-to-model endpoint has no prompt field. Edit the reference first when both are provided.
            if (hasImage && prompt.Length > 0)
            {
                Report("根据文字描述编辑参考图", 0.09f);
                var edit = new ImageEditRequest { input = token, prompt = prompt, model = options.imageModel };
                yield return Post("/generation/image-to-image", JsonUtility.ToJson(edit), d => Result.imageTask = Required(d.task_id, "task_id"));
                Persist();
                TripoData edited = null;
                yield return Poll(Result.imageTask, "编辑参考图", 0.09f, 0.19f, d => edited = d);
                input = Result.imageTask;
                string imageUrl = Required(edited.output == null ? null : edited.output.generated_image_url, "generated_image_url");
                textureGuide = imageUrl;
                yield return Download(imageUrl, Path.Combine(dir, "edited-reference.png"), 0.19f, 0.02f);
            }

            Report("提交几何建模任务", 0.22f);
            string body = hasImage
                ? JsonUtility.ToJson(new ImageModelRequest { input = input, model = options.model, face_limit = options.faceLimit })
                : JsonUtility.ToJson(new TextModelRequest { prompt = prompt, model = options.model, face_limit = options.faceLimit });
            yield return Post(hasImage ? "/generation/image-to-model" : "/generation/text-to-model",
                body, d => Result.generationTask = Required(d.task_id, "task_id"));
            Persist();
            yield return Poll(Result.generationTask, "生成几何模型", 0.23f, 0.28f, d => { });

            Report("提交 PBR 贴图与烘焙任务", 0.52f);
            // Edited image already includes both shape and text guidance.
            string textureBody;
            if (!hasImage)
            {
                var request = new TextureTextRequest { input = Result.generationTask, model = options.textureModel,
                    texture_quality = options.quality,
                    texture_prompt = new TripoTexturePrompt { text = prompt } };
                textureBody = JsonUtility.ToJson(request);
            }
            else textureBody = JsonUtility.ToJson(new TextureImageRequest { input = Result.generationTask,
                model = options.textureModel, texture_quality = options.quality,
                texture_prompt = new TextureImagePrompt { image = textureGuide } });
            yield return Post("/models/texture", textureBody, d => Result.textureTask = Required(d.task_id, "task_id"));
            Persist();
            TripoData finished = null;
            yield return Poll(Result.textureTask, "生成贴图并烘焙材质", 0.53f, 0.30f, d => finished = d);
            string url = Required(finished.output == null ? null : finished.output.model_url, "model_url");
            Result.modelPath = Path.Combine(dir, "model.glb");
            yield return Download(url, Result.modelPath, 0.84f, 0.10f);
            Check();
            Result.status = "downloaded";
            Persist();
            Report("模型已保存，正在解析贴图与材质", 0.95f);
        }

        public void Persist(string status = null, string error = null)
        {
            if (Result == null) return;
            if (status != null) Result.status = status;
            Result.error = error;
            File.WriteAllText(Path.Combine(Result.directory, "job.json"), JsonUtility.ToJson(Result, true), Encoding.UTF8);
        }
        public IEnumerator Resume(TripoResult result)
        {
            Result = result;
            if (string.IsNullOrEmpty(result.textureTask))
                throw new InvalidOperationException("该记录尚无贴图任务 ID，无法恢复下载。");
            TripoData finished = null;
            yield return Poll(result.textureTask, "恢复贴图任务", 0.1f, 0.65f, d => finished = d);
            result.modelPath = Path.Combine(result.directory, "model.glb");
            yield return Download(Required(finished.output == null ? null : finished.output.model_url, "model_url"),
                result.modelPath, 0.76f, 0.18f);
            Persist("downloaded");
        }
        static string Required(string value, string field)
        {
            if (string.IsNullOrEmpty(value)) throw new InvalidDataException("API 未返回 " + field + "。");
            return value;
        }

        IEnumerator Upload(byte[] bytes, string filename, Action<TripoData> done)
        {
            var form = new List<IMultipartFormSection> { new MultipartFormFileSection("file", bytes, filename,
                Path.GetExtension(filename).ToLowerInvariant() == ".png" ? "image/png" : "image/jpeg") };
            using (var req = UnityWebRequest.Post(Endpoint("/files"), form))
                yield return SendApi(req, done);
        }
        IEnumerator Post(string path, string body, Action<TripoData> done)
        {
            using (var req = new UnityWebRequest(Endpoint(path), "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                // Never automatically retry POST: a lost response may already have created a paid task.
                yield return SendApi(req, done);
            }
        }
        IEnumerator SendApi(UnityWebRequest req, Action<TripoData> done)
        {
            req.SetRequestHeader("Authorization", "Bearer " + key);
            req.timeout = options.requestTimeout;
            ActiveRequest = req;
            try
            {
                Check();
                var operation = req.SendWebRequest();
                while (!operation.isDone) { Check(); yield return null; }
                Check();
                if (req.isNetworkError) throw new IOException("网络请求失败或超时：" + req.error +
                    (req.method == "POST" ? "。提交结果未知，请先在 Tripo 控制台确认任务，避免重复计费。" : ""));
                if (req.responseCode == 429 || req.responseCode >= 500)
                    throw new TransientException("服务器暂时不可用（HTTP " + req.responseCode + "）。");
                TripoEnvelope envelope;
                try { envelope = JsonUtility.FromJson<TripoEnvelope>(req.downloadHandler.text); }
                catch (Exception e) { throw new InvalidDataException("API 响应不是有效 JSON。", e); }
                if (envelope == null || envelope.code != 0 || req.isHttpError)
                    throw new InvalidOperationException("Tripo 请求失败（HTTP " + req.responseCode + " / code " +
                        (envelope == null ? -1 : envelope.code) + "）：" +
                        (envelope == null ? req.error : envelope.message + " " + envelope.suggestion + " request_id=" + envelope.request_id));
                if (envelope.data == null) throw new InvalidDataException("API 响应缺少 data。");
                done(envelope.data);
            }
            finally { ActiveRequest = null; }
        }
        IEnumerator Poll(string id, string label, float start, float span, Action<TripoData> done)
        {
            float deadline = Time.realtimeSinceStartup + options.taskTimeout;
            int consecutiveErrors = 0;
            while (true)
            {
                Check();
                if (Time.realtimeSinceStartup > deadline)
                    throw new TimeoutException(label + "超过等待时间；云端任务可能仍在运行，任务 ID：" + id);
                TripoData data = null;
                Exception failure = null;
                using (var req = UnityWebRequest.Get(Endpoint("/tasks/" + UnityWebRequest.EscapeURL(id))))
                {
                    // Drive this subroutine ourselves so only safe GET failures are retried.
                    yield return CoroutineGuard.Run(SendApi(req, d => data = d), e => failure = e);
                }
                if (failure != null)
                {
                    if (!(failure is IOException) && !(failure is TransientException)) throw failure;
                    if (++consecutiveErrors > 4) throw failure;
                    Report(label + "：网络重试 " + consecutiveErrors + "/4", start);
                    yield return Delay(Mathf.Min(15, options.pollInterval * consecutiveErrors));
                    continue;
                }
                consecutiveErrors = 0;
                Report(label + " · " + data.status + " · " + data.progress + "%", start + span * data.progress / 100f);
                if (data.status == "success") { done(data); yield break; }
                if (data.status == "failed" || data.status == "cancelled" || data.status == "banned" || data.status == "expired")
                    throw new InvalidOperationException(label + "失败：" + data.error_code + " " + data.error_message + "，任务 ID：" + id);
                if (data.status != "queued" && data.status != "running")
                    throw new InvalidDataException("未知任务状态：" + data.status);
                yield return Delay(options.pollInterval);
            }
        }
        IEnumerator Delay(float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until) { Check(); yield return null; }
        }
        IEnumerator Download(string url, string path, float start, float span)
        {
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri) || (uri.Scheme != "https" && !uri.IsLoopback))
                throw new InvalidDataException("模型下载地址无效。");
            string temporary = path + ".part";
            bool saved = false;
            try
            {
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    using (var req = UnityWebRequest.Get(url))
                    {
                        req.downloadHandler = new DownloadHandlerFile(temporary);
                        req.timeout = options.requestTimeout;
                        ActiveRequest = req;
                        try
                        {
                            var op = req.SendWebRequest();
                            while (!op.isDone)
                            {
                                Report("下载资源 · " + (req.downloadProgress * 100).ToString("F0") + "%",
                                    start + span * Mathf.Max(0, req.downloadProgress));
                                if (req.downloadedBytes > 200 * 1024 * 1024)
                                    throw new IOException("输出文件超过 200 MB 限制。");
                                yield return null;
                            }
                            Check();
                            if (!req.isNetworkError && !req.isHttpError)
                            {
                                long size = new FileInfo(temporary).Length;
                                if (size == 0 || size > 200 * 1024 * 1024) throw new IOException("下载文件大小无效。");
                                if (File.Exists(path)) File.Delete(path);
                                File.Move(temporary, path);
                                saved = true;
                                yield break;
                            }
                            if (attempt == 2 || (req.isHttpError && req.responseCode != 429 && req.responseCode < 500))
                                throw new IOException("下载失败（HTTP " + req.responseCode + "）：" + req.error);
                        }
                        finally { ActiveRequest = null; }
                    }
                    yield return Delay(2 * (attempt + 1));
                }
            }
            finally { if (!saved && File.Exists(temporary)) File.Delete(temporary); }
        }
        sealed class TransientException : Exception { public TransientException(string s) : base(s) { } }

        [Serializable] class ImageEditRequest { public string input, prompt, model; public string size = "2K"; }
        [Serializable] class TextModelRequest { public string prompt, model; public int face_limit; public bool texture = false, pbr = false, export_uv = true; }
        [Serializable] class ImageModelRequest { public string input, model; public int face_limit; public bool texture = false, pbr = false, export_uv = true; }
        [Serializable] class TextureTextRequest
        {
            public string input, model, texture_quality;
            public bool pbr = true, bake = true;
            public TripoTexturePrompt texture_prompt;
        }
        [Serializable] class TextureImageRequest
        {
            public string input, model, texture_quality;
            public bool pbr = true, bake = true;
            public TextureImagePrompt texture_prompt;
        }
        [Serializable] class TextureImagePrompt { public string image; }
    }

    /// <summary>Unity does not route exceptions in nested coroutines to their caller; flatten them explicitly.</summary>
    public static class CoroutineGuard
    {
        public static IEnumerator Run(IEnumerator routine, Action<Exception> failed)
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(routine);
            try
            {
                while (stack.Count > 0)
                {
                    object current = null;
                    bool more = false;
                    Exception error = null;
                    try { more = stack.Peek().MoveNext(); if (more) current = stack.Peek().Current; }
                    catch (Exception e) { error = e; }
                    if (error != null) { failed(error); yield break; }
                    if (!more)
                    {
                        var finished = stack.Pop() as IDisposable;
                        if (finished != null) finished.Dispose();
                    }
                    else if (current is IEnumerator) stack.Push((IEnumerator)current);
                    else yield return current;
                }
            }
            finally
            {
                while (stack.Count > 0)
                {
                    var disposable = stack.Pop() as IDisposable;
                    if (disposable != null) disposable.Dispose();
                }
            }
        }
    }
}
