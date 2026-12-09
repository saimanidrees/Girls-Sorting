using System;
using UnityEngine;
using UnityEngine.UI;

namespace RunwaySort
{
    /// <summary>An ON / OFF switch: one button, two sprites (the ON and OFF art each carry their own label).</summary>
    public sealed class ToggleSwitch : MonoBehaviour
    {
        public Button button;
        public Image image;
        public Sprite onSprite;
        public Sprite offSprite;

        public event Action<bool> Changed;

        bool _on;

        public bool IsOn { get { return _on; } }

        void Awake()
        {
            button.onClick.AddListener(Flip);
        }

        /// <summary>Shows a value without raising <see cref="Changed"/>.</summary>
        public void SetWithoutNotify(bool on)
        {
            _on = on;
            image.sprite = on ? onSprite : offSprite;
        }

        void Flip()
        {
            SetWithoutNotify(!_on);
            Tween.Punch(transform, 0.12f, 0.25f);
            if (Changed != null) Changed(_on);
        }
    }
}
