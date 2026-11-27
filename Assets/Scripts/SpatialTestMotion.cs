using UnityEngine;

public sealed class SpatialTestMotion : MonoBehaviour
{
    [SerializeField] private float rotationSpeed = 28f;
    [SerializeField] private float bobHeight = 0.08f;
    [SerializeField] private float bobSpeed = 1.4f;

    private Vector3 startPosition;

    private void Awake()
    {
        startPosition = transform.localPosition;
    }

    private void Update()
    {
        transform.Rotate(Vector3.up, rotationSpeed * Time.deltaTime, Space.Self);
        var offset = Mathf.Sin(Time.time * bobSpeed) * bobHeight;
        transform.localPosition = startPosition + Vector3.up * offset;
    }
}
