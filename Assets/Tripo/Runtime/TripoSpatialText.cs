using UnityEngine;
using UnityEngine.UI;
using System.Text;
using System.Reflection;
#if PICO_MS_SDK
using ByteDance.PICO.SpatialAdapter;
using ByteDance.PICO.SpatialAdapter.Component;
#endif

namespace TripoUnity
{
    /// <summary>UGUI still owns text/state/layout; Spatial Engine draws its multilingual native text.</summary>
    [ExecuteAlways]
    public sealed class TripoSpatialText : MonoBehaviour
    {
#if PICO_MS_SDK
        const float MetersPerPoint = 0.000352806f;
        [SerializeField] SpatialAdapterNativeText native;
        static Font displayFont;
        static readonly FieldInfo InsetsField = typeof(SpatialAdapterNativeText)
            .GetField("_insets", BindingFlags.Instance | BindingFlags.NonPublic);
        Text source;
        string lastText;
        Vector2 lastSize;
        Color lastColor;
        int lastFontSize;
        TextAnchor lastAlignment;
        bool auditReported;
        public void Initialize()
        {
            source = GetComponent<Text>();
            if (native == null)
            {
                var child = new GameObject("Spatial Native Text");
                child.transform.SetParent(transform, false);
                child.transform.localScale = Vector3.one / MetersPerPoint;
                native = child.AddComponent<SpatialAdapterNativeText>();
            }
            RestoreFont();
            RemoveNativeInsets();
            source.enabled = Application.isEditor;
            Sync(true);
        }
        void Awake()
        {
            source = GetComponent<Text>();
            RestoreFont();
            RemoveNativeInsets();
        }
        void OnEnable()
        {
            source = GetComponent<Text>();
            RestoreFont();
            RemoveNativeInsets();
        }
        void RemoveNativeInsets()
        {
            if (native == null) return;
            if (InsetsField == null)
                throw new System.InvalidOperationException("当前 Spatial SDK 缺少原生文字内边距字段。");
            if (InsetsField.FieldType == typeof(Rect)) InsetsField.SetValue(native, new Rect(0, 0, 0, 0));
            else if (InsetsField.FieldType == typeof(Vector4)) InsetsField.SetValue(native, Vector4.zero);
            else throw new System.InvalidOperationException("当前 Spatial SDK 的文字内边距类型不受支持。");
            native.TextColor = source.color;
        }
        void RestoreFont()
        {
            // Import a real TTF so Unity can package font data and create its atlas.
            if (displayFont == null)
                displayFont = Resources.Load<Font>("TripoSpatialFont");
            if (displayFont == null)
                throw new System.InvalidOperationException("缺少 TripoSpatialFont.ttf 字体资源。");
            source.font = displayFont;
        }
        void LateUpdate()
        {
            if (source == null || native == null) return;
            bool spatial = !Application.isEditor && SpatialAdapterRuntime.Instance != null && SpatialAdapterRuntime.Instance.EnableSpatialAdapter;
            bool visible = IsTextVisible();
            native.enabled = spatial && visible;
            if (spatial && native.gameObject.activeSelf != visible) native.gameObject.SetActive(visible);
            source.enabled = !spatial && visible;
            if (spatial && visible) Sync();
            if (Debug.isDebugBuild && spatial && visible && !auditReported && Time.frameCount > 100)
            {
                auditReported = true;
                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                int points = (int)typeof(SpatialAdapterNativeText).GetField("_textSize", flags).GetValue(native);
                var box = (Vector2)typeof(SpatialAdapterNativeText).GetField("_backgroundSize", flags).GetValue(native);
                string fittedText = (string)typeof(SpatialAdapterNativeText).GetField("_text", flags).GetValue(native);
                var rect = source.rectTransform.rect;
                float width = 0;
                foreach (char character in source.text ?? "")
                {
                    CharacterInfo info;
                    if (displayFont.GetCharacterInfo(character, out info, points, FontStyle.Normal))
                        width += info.advance;
                }
                Debug.Log($"[SpatialTextAudit] id={source.GetInstanceID()} chars={source.text.Length} " +
                    $"rect={rect.width:F1}x{rect.height:F1} pt={points} " +
                    $"fontWidth={width:F1} boxPixels={box.x / MetersPerPoint:F1}x{box.y / MetersPerPoint:F1} " +
                    $"worldBox={box.x * native.transform.lossyScale.x:F3}x{box.y * native.transform.lossyScale.y:F3} " +
                    $"sourceWorld={rect.width * source.transform.lossyScale.x:F3}x{rect.height * source.transform.lossyScale.y:F3} " +
                    $"legacyEnabled={source.enabled} nativeEnabled={native.enabled} " +
                    $"fittedLines={fittedText.Split('\n').Length} expectedLines={Mathf.Max(1, (int)(rect.height / (points * 1.8f)))}");
            }
        }
        bool IsTextVisible()
        {
            var field = source.GetComponentInParent<InputField>();
            if (field != null)
            {
                if (field.placeholder == source) return string.IsNullOrEmpty(field.text);
                if (field.textComponent == source) return !string.IsNullOrEmpty(field.text);
            }
            return true;
        }
        void Sync(bool force = false)
        {
            var rect = source.rectTransform.rect;
            var size = rect.size;
            if (!force && lastText == source.text && lastSize == size && lastColor == source.color &&
                lastFontSize == source.fontSize && lastAlignment == source.alignment) return;
            lastText = source.text; lastSize = size; lastColor = source.color;
            lastFontSize = source.fontSize; lastAlignment = source.alignment;
            native.transform.localScale = Vector3.one / MetersPerPoint;
            // Native text uses a system font, so Unity's font advances are not exact device metrics.
            // Reserve room on both axes rather than packing glyphs against a minimal line-height box.
            int fontSize = Mathf.Max(10, Mathf.Min(Mathf.RoundToInt(source.fontSize * 0.85f),
                Mathf.FloorToInt(rect.height / 1.8f)));
            float lineHeight = fontSize * Mathf.Max(1.8f, source.lineSpacing);
            var field = source.GetComponentInParent<InputField>();
            bool singleLine = source.GetComponentInParent<Button>() != null ||
                (field != null && field.lineType == InputField.LineType.SingleLine);
            int lineCount;
            string fitted = FitText(source.text, fontSize, Mathf.Max(1, (rect.width - 16) * .9f),
                singleLine ? 1 : Mathf.Max(1, Mathf.FloorToInt(rect.height / lineHeight)), out lineCount);
            native.transform.localPosition = new Vector3(rect.center.x, rect.center.y, -1.5f);
            native.Text = fitted;
            native.TextSize = fontSize;
            native.TextColor = source.color;
            native.BackgroundColor = Color.clear;
            native.BackgroundSize = size * MetersPerPoint;
            native.Justification = source.alignment == TextAnchor.MiddleCenter ? TextJustification.Center : TextJustification.Left;
        }
        static string FitText(string value, int fontSize, float width, int maxLines, out int lineCount)
        {
            value = value ?? "";
            displayFont.RequestCharactersInTexture(value + "…", fontSize, FontStyle.Normal);
            var lines = new System.Collections.Generic.List<string>();
            var line = new StringBuilder();
            float used = 0;
            bool truncated = false;
            foreach (char character in value)
            {
                if (character == '\r') continue;
                CharacterInfo info;
                float advance = displayFont.GetCharacterInfo(character, out info, fontSize, FontStyle.Normal)
                    ? info.advance : fontSize;
                // CJK fallback metrics must never collapse to the advance of a missing glyph.
                if (character >= '\u2e80') advance = Mathf.Max(advance, fontSize);
                if (character == '\n' || (used + advance > width && line.Length > 0))
                {
                    if (lines.Count + 1 >= maxLines) { truncated = true; break; }
                    lines.Add(line.ToString()); line.Length = 0; used = 0;
                    if (character == '\n') continue;
                }
                line.Append(character); used += advance;
            }
            if (truncated)
            {
                while (line.Length > 0 && used + fontSize > width)
                {
                    char tail = line[line.Length - 1]; line.Length--;
                    CharacterInfo info;
                    used -= displayFont.GetCharacterInfo(tail, out info, fontSize, FontStyle.Normal) ? info.advance : fontSize;
                }
                line.Append('…');
            }
            lines.Add(line.ToString());
            lineCount = lines.Count;
            return string.Join("\n", lines.ToArray());
        }
#else
        public void Initialize() { }
#endif
    }
}
