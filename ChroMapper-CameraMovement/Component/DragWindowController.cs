using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ChroMapper_CameraMovement.Component
{
    public class DragWindowController : MonoBehaviour, IDragHandler
    {
        public Canvas canvas { set; get; }
        public event Action OnDragWindow;
        private void OnDestroy() { OnDragWindow = null; canvas = null; }

        public void OnDrag(PointerEventData eventData)
        {
            if (Plugin.movement != null && Plugin.movement.CanUseRuntime && Plugin.movement.dragWindowKeyEnable && canvas != null)
            {
                gameObject.GetComponent<RectTransform>().anchoredPosition += eventData.delta / canvas.scaleFactor;
                OnDragWindow?.Invoke();
            }
        }
    }
}
