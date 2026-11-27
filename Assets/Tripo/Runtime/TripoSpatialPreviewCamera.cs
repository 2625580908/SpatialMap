using UnityEngine;
using UnityEngine.EventSystems;

namespace TripoUnity
{
    /// <summary>Shows the world-space page in Unity; device output belongs to SpatialCamera.</summary>
    [ExecuteAlways, RequireComponent(typeof(Camera))]
    public sealed class TripoSpatialPreviewCamera : MonoBehaviour
    {
        void OnEnable()
        {
            Configure();
            var system = FindObjectOfType<EventSystem>();
            if (system == null) return;
            foreach (var module in system.GetComponents<BaseInputModule>())
                module.enabled = module is TripoSpatialInput ? !Application.isEditor : Application.isEditor;
        }
        void Update() { Configure(); }
        void Configure()
        {
            var camera = GetComponent<Camera>();
            camera.enabled = Application.isEditor;
            camera.cullingMask = Application.isEditor ? ~0 : 0;
        }
    }
}
