using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RunwaySort
{
    /// <summary>
    /// Full-screen touch catcher that sits behind the HUD in the canvas. Going through the EventSystem means HUD
    /// buttons win over the board automatically, mouse and touch behave the same on both input backends, and only
    /// one finger drives the board at a time. It is a Graphic so it can be raycast, but it draws nothing.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class BoardInput : Graphic, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        public BoardController board;
        public StageCamera stage;

        const int NoPointer = int.MinValue;
        int _pointerId = NoPointer;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear(); // invisible: no vertices, no overdraw, still a raycast target
        }

        public void OnPointerDown(PointerEventData e)
        {
            if (_pointerId != NoPointer) return;
            _pointerId = e.pointerId;
            board.PointerDown(stage.ScreenToWorld(e.position));
        }

        public void OnDrag(PointerEventData e)
        {
            if (e.pointerId != _pointerId) return;
            board.PointerMove(stage.ScreenToWorld(e.position));
        }

        public void OnPointerUp(PointerEventData e)
        {
            if (e.pointerId != _pointerId) return;
            _pointerId = NoPointer;
            board.PointerUp(stage.ScreenToWorld(e.position));
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            if (_pointerId != NoPointer && board != null) board.PointerCancel();
            _pointerId = NoPointer;
        }
    }
}
