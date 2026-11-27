using System.Collections.Generic;
using UnityEngine;

#if PICO_MS_SDK
using ByteDance.PICO.SpatialAdapter;
using UnityEngine.InputSystem.EnhancedTouch;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;
#endif

[DisallowMultipleComponent]
[RequireComponent(typeof(Collider))]
public sealed class SpatialScaleOnly : MonoBehaviour
{
    [SerializeField, Min(0.05f)] private float minScaleMultiplier = 0.5f;
    [SerializeField, Min(0.05f)] private float maxScaleMultiplier = 2.5f;

    private Vector3 initialLocalScale;
    private Vector3 lockedLocalPosition;
    private Quaternion lockedLocalRotation;

#if PICO_MS_SDK
    private readonly Dictionary<int, Vector3> pointerPositions = new();
    private readonly HashSet<int> activePointerIds = new();
    private readonly List<int> stalePointerIds = new();

    private int gesturePointerA = -1;
    private int gesturePointerB = -1;
    private float gestureStartDistance;
    private float gestureStartMultiplier = 1f;
#endif

    private void Awake()
    {
        initialLocalScale = transform.localScale;
        lockedLocalPosition = transform.localPosition;
        lockedLocalRotation = transform.localRotation;
        ConfigureRigidbody();
    }

    private void OnEnable()
    {
        ConfigureRigidbody();
#if PICO_MS_SDK
        EnhancedTouchSupport.Enable();
#endif
    }

#if PICO_MS_SDK
    private void Update()
    {
        activePointerIds.Clear();

        foreach (var touch in Touch.activeTouches)
        {
            var state = SpatialInputSupport.GetInputState(touch);
            var pointerId = state.interactionId;
            var targetsThisObject =
                state.targetObject == gameObject ||
                (state.targetObject != null &&
                 state.targetObject.transform.IsChildOf(transform));

            if (targetsThisObject)
            {
                pointerPositions[pointerId] = state.currentPosition;
            }

            if (!pointerPositions.ContainsKey(pointerId))
            {
                continue;
            }

            if (state.phase is TouchPhase.Ended or TouchPhase.Canceled or TouchPhase.None)
            {
                pointerPositions.Remove(pointerId);
                continue;
            }

            pointerPositions[pointerId] = state.currentPosition;
            activePointerIds.Add(pointerId);
        }

        stalePointerIds.Clear();
        foreach (var pointerId in pointerPositions.Keys)
        {
            if (!activePointerIds.Contains(pointerId))
            {
                stalePointerIds.Add(pointerId);
            }
        }

        foreach (var pointerId in stalePointerIds)
        {
            pointerPositions.Remove(pointerId);
        }

        UpdateTwoPointerScale();
    }

    private void UpdateTwoPointerScale()
    {
        if (!TryGetFirstTwoPointers(out var pointerA, out var pointerB))
        {
            ResetGesture();
            return;
        }

        var distance = Vector3.Distance(
            pointerPositions[pointerA],
            pointerPositions[pointerB]);

        if (pointerA != gesturePointerA || pointerB != gesturePointerB)
        {
            gesturePointerA = pointerA;
            gesturePointerB = pointerB;
            gestureStartDistance = Mathf.Max(distance, 0.001f);
            gestureStartMultiplier = GetCurrentScaleMultiplier();
            return;
        }

        var multiplier = gestureStartMultiplier * distance / gestureStartDistance;
        multiplier = Mathf.Clamp(
            multiplier,
            minScaleMultiplier,
            maxScaleMultiplier);
        transform.localScale = initialLocalScale * multiplier;
    }

    private bool TryGetFirstTwoPointers(out int pointerA, out int pointerB)
    {
        pointerA = int.MaxValue;
        pointerB = int.MaxValue;

        foreach (var pointerId in pointerPositions.Keys)
        {
            if (pointerId < pointerA)
            {
                pointerB = pointerA;
                pointerA = pointerId;
            }
            else if (pointerId < pointerB)
            {
                pointerB = pointerId;
            }
        }

        return pointerB != int.MaxValue;
    }

    private float GetCurrentScaleMultiplier()
    {
        var initialMagnitude = initialLocalScale.magnitude;
        return initialMagnitude > Mathf.Epsilon
            ? transform.localScale.magnitude / initialMagnitude
            : 1f;
    }

    private void ResetGesture()
    {
        gesturePointerA = -1;
        gesturePointerB = -1;
        gestureStartDistance = 0f;
    }

    private void OnDisable()
    {
        pointerPositions.Clear();
        activePointerIds.Clear();
        stalePointerIds.Clear();
        ResetGesture();
    }
#endif

    private void LateUpdate()
    {
        transform.SetLocalPositionAndRotation(
            lockedLocalPosition,
            lockedLocalRotation);
    }

    private void ConfigureRigidbody()
    {
        if (!TryGetComponent<Rigidbody>(out var body))
        {
            return;
        }

        body.useGravity = false;
        body.isKinematic = true;
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
    }

    private void OnValidate()
    {
        maxScaleMultiplier = Mathf.Max(maxScaleMultiplier, minScaleMultiplier);
    }
}
