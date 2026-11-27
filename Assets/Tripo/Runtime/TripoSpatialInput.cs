using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if PICO_MS_SDK
using ByteDance.PICO.SpatialAdapter;
using UnityEngine.InputSystem.EnhancedTouch;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;
#endif

namespace TripoUnity
{
    /// <summary>Converts Spatial Engine hit objects and world positions to UGUI events.</summary>
    public sealed class TripoSpatialInput : BaseInputModule
    {
        public Camera eventCamera;
        readonly Dictionary<int, PointerEventData> pointers = new Dictionary<int, PointerEventData>();
        readonly HashSet<int> seen = new HashSet<int>();
        readonly List<int> stale = new List<int>();
        protected override void OnEnable()
        {
            base.OnEnable();
#if PICO_MS_SDK
            EnhancedTouchSupport.Enable();
#endif
        }
        public override bool ShouldActivateModule()
        {
#if PICO_MS_SDK && UNITY_ANDROID && !UNITY_EDITOR
            return enabled && gameObject.activeInHierarchy;
#else
            return false;
#endif
        }
        public override void Process()
        {
#if PICO_MS_SDK
            if (eventCamera == null) return;
            seen.Clear();
            foreach (var touch in Touch.activeTouches)
            {
                var state = SpatialInputSupport.GetInputState(touch);
                int id = state.interactionId;
                seen.Add(id);
                PointerEventData data;
                if (!pointers.TryGetValue(id, out data))
                {
                    data = new PointerEventData(eventSystem) { pointerId = id, button = PointerEventData.InputButton.Left };
                    pointers.Add(id, data);
                }
                var hit = state.targetObject;
                if (hit != null && hit.GetComponentInParent<Canvas>() == null) hit = null;
                Vector2 position = eventCamera.WorldToScreenPoint(state.currentPosition);
                data.delta = position - data.position;
                data.position = position;
                data.pointerCurrentRaycast = new RaycastResult
                {
                    gameObject = hit, worldPosition = state.currentPosition,
                    screenPosition = position, module = hit != null ? hit.GetComponentInParent<GraphicRaycaster>() : null
                };
                HandlePointerExitAndEnter(data, hit);
                if (state.phase == TouchPhase.Began && hit != null)
                {
                    data.pressPosition = position;
                    data.pointerPressRaycast = data.pointerCurrentRaycast;
                    data.eligibleForClick = true;
                    data.dragging = false;
                    data.pointerPress = ExecuteEvents.ExecuteHierarchy(hit, data, ExecuteEvents.pointerDownHandler)
                        ?? ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit);
                    data.rawPointerPress = hit;
                    data.pointerDrag = ExecuteEvents.GetEventHandler<IDragHandler>(hit);
                    if (data.pointerDrag != null)
                        ExecuteEvents.Execute(data.pointerDrag, data, ExecuteEvents.initializePotentialDrag);
                }
                if (state.phase == TouchPhase.Moved && data.pointerDrag != null &&
                    (position - data.pressPosition).sqrMagnitude > eventSystem.pixelDragThreshold * eventSystem.pixelDragThreshold)
                {
                    if (!data.dragging)
                    {
                        data.dragging = true;
                        data.eligibleForClick = false;
                        ExecuteEvents.Execute(data.pointerDrag, data, ExecuteEvents.beginDragHandler);
                    }
                    ExecuteEvents.Execute(data.pointerDrag, data, ExecuteEvents.dragHandler);
                }
                if (state.phase == TouchPhase.Ended || state.phase == TouchPhase.Canceled)
                {
                    Release(data, state.phase == TouchPhase.Ended);
                    pointers.Remove(id);
                }
            }
            stale.Clear();
            foreach (var entry in pointers) if (!seen.Contains(entry.Key)) stale.Add(entry.Key);
            foreach (int id in stale) { Release(pointers[id], false); pointers.Remove(id); }
            if (eventSystem.currentSelectedGameObject != null)
                ExecuteEvents.Execute(eventSystem.currentSelectedGameObject, GetBaseEventData(), ExecuteEvents.updateSelectedHandler);
#endif
        }
        void Release(PointerEventData data, bool click)
        {
            ExecuteEvents.Execute(data.pointerPress, data, ExecuteEvents.pointerUpHandler);
            var target = ExecuteEvents.GetEventHandler<IPointerClickHandler>(data.pointerCurrentRaycast.gameObject);
            if (click && data.eligibleForClick && target == data.pointerPress)
            {
                ExecuteEvents.Execute(data.pointerPress, data, ExecuteEvents.pointerClickHandler);
                var field = target != null ? target.GetComponent<InputField>() : null;
#if UNITY_ANDROID && !UNITY_EDITOR
                if (field != null && field.IsInteractable())
                {
                    var picker = field.GetComponentInParent<TripoFilePicker>();
                    if (picker != null) picker.PickAndroidText(field, message => Debug.LogWarning(message));
                }
#endif
            }
            if (data.dragging) ExecuteEvents.Execute(data.pointerDrag, data, ExecuteEvents.endDragHandler);
            HandlePointerExitAndEnter(data, null);
            data.pointerPress = data.pointerDrag = null;
        }
        public override void DeactivateModule()
        {
            foreach (var data in pointers.Values) Release(data, false);
            pointers.Clear();
            base.DeactivateModule();
        }
    }
}
