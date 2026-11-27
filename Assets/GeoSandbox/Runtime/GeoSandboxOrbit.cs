using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace GeoSandbox
{
    public sealed class GeoSandboxOrbit : MonoBehaviour
    {
        public GeoSandboxController sandbox;
        public Transform target;
        float pitch = 42;
        float yaw = -15;
        float distance = 2.6f;
        bool dragging;

        void LateUpdate()
        {
            var mouse = Mouse.current;
            bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            if (mouse != null)
            {
                if (mouse.leftButton.wasPressedThisFrame) dragging = !overUi;
                if (mouse.leftButton.wasReleasedThisFrame) dragging = false;
                if (dragging)
                {
                    var delta = mouse.delta.ReadValue();
                    sandbox.Rotate(-delta.x * 0.18f);
                    pitch = Mathf.Clamp(pitch - delta.y * 0.12f, 15, 78);
                }
                if (!overUi)
                {
                    float scroll = mouse.scroll.ReadValue().y;
                    if (scroll != 0) sandbox.SetZoom(sandbox.Zoom * Mathf.Exp(scroll * 0.0015f));
                    if (mouse.rightButton.isPressed) yaw += mouse.delta.ReadValue().x * 0.18f;
                }
            }
            transform.position = target.position + Quaternion.Euler(pitch, yaw, 0) * new Vector3(0, 0, -distance);
            transform.LookAt(target.position + Vector3.up * 0.08f);
        }
    }
}
