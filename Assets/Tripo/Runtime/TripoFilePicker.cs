using System;
using UnityEngine;

namespace TripoUnity
{
    public sealed class TripoFilePicker : MonoBehaviour
    {
        Action<string> selected;
        Action<string> failed;
        public bool IsPicking { get { return selected != null; } }
        public void PickAndroidText(UnityEngine.UI.InputField field, Action<string> onError)
        {
            if (IsPicking) return;
            selected = value =>
            {
                if (field == null) return;
                field.text = value;
                field.onEndEdit.Invoke(field.text);
                field.DeactivateInputField();
            };
            failed = onError;
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var editor = new AndroidJavaClass("com.tripounity.TripoTextActivity"))
                    editor.CallStatic("launch", activity, gameObject.name, field.text,
                        field.contentType == UnityEngine.UI.InputField.ContentType.Password,
                        field.lineType != UnityEngine.UI.InputField.LineType.SingleLine, field.characterLimit);
            }
            catch (Exception e) { OnPickerError(e.Message); }
#else
            OnPickerError("系统文本输入仅用于 Android。");
#endif
        }
        [UnityEngine.Scripting.Preserve]
        public void OnTextEdited(string value)
        {
            var callback = selected; selected = null; failed = null;
            if (callback != null) callback(value);
        }
        public void PickAndroidImage(Action<string> onSelected, Action<string> onError)
        {
            if (IsPicking) return;
            selected = onSelected; failed = onError;
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var picker = new AndroidJavaClass("com.tripounity.TripoPickerActivity"))
                    picker.CallStatic("launch", activity, gameObject.name);
            }
            catch (Exception e) { OnPickerError(e.Message); }
#else
            OnPickerError("系统图片选择器仅用于 Android。");
#endif
        }
        [UnityEngine.Scripting.Preserve]
        public void OnImagePicked(string path)
        {
            var callback = selected; selected = null; failed = null;
            if (callback != null && !string.IsNullOrEmpty(path)) callback(path);
        }
        [UnityEngine.Scripting.Preserve]
        public void OnPickerError(string message)
        {
            var callback = failed; selected = null; failed = null;
            if (callback != null) callback(message);
        }
        [UnityEngine.Scripting.Preserve]
        public void OnPickerCancelled(string ignored) { selected = null; failed = null; }
    }
}
