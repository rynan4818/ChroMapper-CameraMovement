using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ChroMapper_CameraMovement.Component
{
    // Own the entire graph gesture so it never falls through to DragWindowController.
    internal sealed class DriftCurveInput : MonoBehaviour, IPointerDownHandler, IPointerUpHandler,
        IInitializePotentialDragHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        internal Action<double, double> Changed;
        private bool dragging;
        private int pointerId;
        private Camera eventCamera;

        public void OnInitializePotentialDrag(PointerEventData data) { data.useDragThreshold = false; }
        public void OnPointerDown(PointerEventData data)
        {
            if (!isActiveAndEnabled || data.button != PointerEventData.InputButton.Left) return;
            dragging = true; pointerId = data.pointerId; eventCamera = data.pressEventCamera;
            UpdatePoint(data);
        }
        public void OnBeginDrag(PointerEventData data) { UpdatePoint(data); }
        public void OnDrag(PointerEventData data) { UpdatePoint(data); }
        public void OnPointerUp(PointerEventData data) { if (data.pointerId == pointerId) dragging = false; }
        public void OnEndDrag(PointerEventData data) { if (data.pointerId == pointerId) dragging = false; }
        private void OnDisable() { dragging = false; }
        private void UpdatePoint(PointerEventData data)
        {
            if (!dragging || !isActiveAndEnabled || data.pointerId != pointerId) return;
            if (GetComponent<EasingCurveGraphic>().TryGetValue(data.position, eventCamera, out var point))
                Changed?.Invoke(Math.Max(.1, Math.Min(9.9, Math.Round(point.x * 10.0, 1, MidpointRounding.AwayFromZero))),
                    Math.Max(0, Math.Min(10, Math.Round(point.y * 10.0, 1, MidpointRounding.AwayFromZero))));
            data.Use();
        }
    }
}
