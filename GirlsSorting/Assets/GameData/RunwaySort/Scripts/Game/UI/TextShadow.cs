using TMPro;
using UnityEngine;

namespace RunwaySort
{
    /// <summary>
    /// A solid drop shadow for a TextMeshPro label: a darker copy drawn just before it (its sibling), kept in step
    /// with the label's text, size, placement and fade. Cheaper on mobile than an outline material per label.
    /// </summary>
    [RequireComponent(typeof(TMP_Text))]
    public sealed class TextShadow : MonoBehaviour
    {
        public TMP_Text shadow;
        public Vector2 offset = new Vector2(0f, -4f);
        public Color color = new Color(0f, 0f, 0f, 0.6f);

        TMP_Text _label;

        /// <summary>Editor-time setup: makes the shadow copy next to the label.</summary>
        public void Create(Color shadowColor, Vector2 shadowOffset)
        {
            color = shadowColor;
            offset = shadowOffset;
            _label = GetComponent<TMP_Text>();
            var go = new GameObject(name + "Shadow", typeof(RectTransform));
            go.transform.SetParent(transform.parent, false);
            go.transform.SetSiblingIndex(transform.GetSiblingIndex());
            var copy = go.AddComponent<TextMeshProUGUI>();
            copy.font = _label.font;
            copy.fontStyle = _label.fontStyle;
            copy.alignment = _label.alignment;
            copy.characterSpacing = _label.characterSpacing;
            copy.textWrappingMode = _label.textWrappingMode;
            copy.overflowMode = _label.overflowMode;
            copy.raycastTarget = false;
            shadow = copy;
            Sync();
        }

        void LateUpdate()
        {
            // In the editor it follows only while playing; edit-time syncing would keep marking the scene dirty
            // (auto-sized labels settle on a slightly different size each load). Create() lines it up at build time.
            if (Application.isPlaying) Sync();
        }

        void Sync()
        {
            if (shadow == null) return;
            if (_label == null) _label = GetComponent<TMP_Text>();

            bool on = _label.isActiveAndEnabled;
            if (shadow.gameObject.activeSelf != on) shadow.gameObject.SetActive(on);
            if (!on) return;

            // Assign only on change: in the editor every write would mark the scene dirty.
            if (shadow.text != _label.text) shadow.text = _label.text;
            if (shadow.enableAutoSizing) shadow.enableAutoSizing = false;
            if (!Mathf.Approximately(shadow.fontSize, _label.fontSize)) shadow.fontSize = _label.fontSize;
            Color c = color;
            c.a *= _label.color.a;
            if (shadow.color != c) shadow.color = c;

            var from = (RectTransform)_label.transform;
            var to = shadow.rectTransform;
            if (to.anchorMin != from.anchorMin) to.anchorMin = from.anchorMin;
            if (to.anchorMax != from.anchorMax) to.anchorMax = from.anchorMax;
            if (to.pivot != from.pivot) to.pivot = from.pivot;
            if (to.sizeDelta != from.sizeDelta) to.sizeDelta = from.sizeDelta;
            Vector2 position = from.anchoredPosition + offset;
            if (to.anchoredPosition != position) to.anchoredPosition = position;
            if (to.localScale != from.localScale) to.localScale = from.localScale;
            if (to.localRotation != from.localRotation) to.localRotation = from.localRotation;
        }
    }
}
