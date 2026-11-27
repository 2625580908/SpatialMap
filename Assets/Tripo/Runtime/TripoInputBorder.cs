using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace TripoUnity
{
    /// <summary>A real UGUI border that identifies editable and focused input fields.</summary>
    [RequireComponent(typeof(InputField))]
    public sealed class TripoInputBorder : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        [SerializeField] Image[] edges = new Image[4];
        readonly Color idle = new Color(0.4f, 0.56f, 0.7f);
        readonly Color disabled = new Color(0.24f, 0.3f, 0.38f);
        [SerializeField] Color focused;
        Color lastColor;
        InputField field;
        bool hovered;

        void Awake() { field = GetComponent<InputField>(); }

        public void Initialize(Color focusColor)
        {
            field = GetComponent<InputField>();
            focused = focusColor;
            edges[0] = Edge("Top", new Vector2(0, 1), Vector2.one, new Vector2(0, -2), Vector2.zero);
            edges[1] = Edge("Bottom", Vector2.zero, new Vector2(1, 0), Vector2.zero, new Vector2(0, 2));
            edges[2] = Edge("Left", Vector2.zero, new Vector2(0, 1), Vector2.zero, new Vector2(2, 0));
            edges[3] = Edge("Right", new Vector2(1, 0), Vector2.one, new Vector2(-2, 0), Vector2.zero);
            Apply(idle);
        }

        Image Edge(string name, Vector2 minimum, Vector2 maximum, Vector2 offsetMin, Vector2 offsetMax)
        {
            var go = new GameObject("Input Border " + name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(transform, false);
            var rect = go.GetComponent<RectTransform>();
            rect.anchorMin = minimum;
            rect.anchorMax = maximum;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
            var image = go.GetComponent<Image>();
            image.raycastTarget = false;
            return image;
        }

        void Update()
        {
            if (field == null) return;
            Color color = !field.IsInteractable() ? disabled :
                field.isFocused ? focused : hovered ? Color.Lerp(idle, focused, 0.5f) : idle;
            if (color != lastColor) Apply(color);
        }

        void Apply(Color color)
        {
            lastColor = color;
            foreach (var edge in edges) if (edge != null) edge.color = color;
        }

        public void OnPointerEnter(PointerEventData eventData) { hovered = true; }
        public void OnPointerExit(PointerEventData eventData) { hovered = false; }
        void OnDisable() { hovered = false; }
    }
}
