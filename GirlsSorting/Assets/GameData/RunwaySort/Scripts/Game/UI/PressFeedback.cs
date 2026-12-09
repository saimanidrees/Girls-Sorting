using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RunwaySort
{
    /// <summary>Makes a button feel pressed: it dips while held, springs back on release, and clicks.</summary>
    public sealed class PressFeedback : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerClickHandler
    {
        public Transform target;
        public float pressedScale = 0.92f;
        public bool clickSound = true;

        Selectable _selectable;

        void Awake()
        {
            if (target == null) target = transform;
            _selectable = GetComponent<Selectable>();
        }

        bool Usable { get { return _selectable == null || _selectable.IsInteractable(); } }

        public void OnPointerDown(PointerEventData e)
        {
            if (Usable) Tween.Scale(target, pressedScale, 0.08f, Ease.OutQuad);
        }

        public void OnPointerUp(PointerEventData e)
        {
            Tween.Scale(target, 1f, 0.22f, Ease.OutBack);
        }

        public void OnPointerClick(PointerEventData e)
        {
            if (clickSound && Usable) AudioService.PlaySfx(Sfx.Button);
        }

        void OnDisable()
        {
            if (target == null) return;
            Tween.Kill(target);
            target.localScale = Vector3.one;
        }
    }
}
