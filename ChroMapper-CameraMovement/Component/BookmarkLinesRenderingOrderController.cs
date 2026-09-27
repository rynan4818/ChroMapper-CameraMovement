using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using ChroMapper_CameraMovement.Util;

namespace ChroMapper_CameraMovement.Component
{
    public class BookmarkLinesRenderingOrderController : MonoBehaviour
    {
        public Canvas effectingCanvas;
        public GameObject bookmarkLines;
        public GameObject cm_MapEditorCamera;
        public GameObject bookmarkLinesCameraObject = null;
        public Camera bookmarkLinesCamera;
        public float beforeFOV;
        public int bookmarkLinesLayer = 26;
        private Camera hostCamera;
        private List<Camera> ownedStack;
        private int ownedLayerMask;
        private int originalLayerBit;
        private int lastLayerBit;

        // Start is called before the first frame update
        private void Update()
        {
            if (bookmarkLinesCameraObject != null && beforeFOV != Settings.Instance.CameraFOV)
                bookmarkLinesCamera.fieldOfView = Settings.Instance.CameraFOV;
        }

        public void BookmakLinesCameraINIT(bool showOnTop)
        {
            UpdateCanvasOrder(showOnTop);
            if (hostCamera == null)
            {
                hostCamera = cm_MapEditorCamera.GetComponent<Camera>();
                ownedLayerMask = 1 << bookmarkLinesLayer;
                originalLayerBit = hostCamera.cullingMask & ownedLayerMask;
            }
            if (showOnTop)
            {
                if (bookmarkLinesCameraObject == null)
                {
                    bookmarkLinesCameraObject = new GameObject("Bookmark Lines Camera");
                    bookmarkLinesCameraObject.transform.position = cm_MapEditorCamera.transform.position;
                    bookmarkLinesCameraObject.transform.rotation = cm_MapEditorCamera.transform.rotation;
                    bookmarkLinesCameraObject.transform.parent = cm_MapEditorCamera.gameObject.transform;
                    bookmarkLinesCamera = bookmarkLinesCameraObject.AddComponent<Camera>();
                    bookmarkLinesCamera.fieldOfView = Settings.Instance.CameraFOV;
                    beforeFOV = Settings.Instance.CameraFOV;
                    bookmarkLinesCamera.GetUniversalAdditionalCameraData().renderType = CameraRenderType.Overlay;
                    bookmarkLinesCamera.cullingMask = 1 << bookmarkLinesLayer;
                    ownedStack = hostCamera.GetUniversalAdditionalCameraData().cameraStack;
                    ownedStack.Add(bookmarkLinesCamera);
                    UnityUtility.AllSetLayer(bookmarkLines, bookmarkLinesLayer);
                }
                bookmarkLinesCameraObject.SetActive(true);
                hostCamera.cullingMask &= ~ownedLayerMask;
            }
            else
            {
                if (bookmarkLinesCameraObject != null)
                    bookmarkLinesCameraObject.SetActive(false);
                hostCamera.cullingMask |= ownedLayerMask;
            }
            lastLayerBit = hostCamera.cullingMask & ownedLayerMask;
        }

        private void OnDestroy() => Shutdown();

        internal void Shutdown()
        {
            if (!ReferenceEquals(bookmarkLinesCamera, null))
                ownedStack?.RemoveAll(camera => ReferenceEquals(camera, bookmarkLinesCamera));
            ownedStack = null;
            if (bookmarkLinesCameraObject != null)
                Destroy(bookmarkLinesCameraObject);
            bookmarkLinesCameraObject = null;
            bookmarkLinesCamera = null;
            if (hostCamera != null && (hostCamera.cullingMask & ownedLayerMask) == lastLayerBit)
                hostCamera.cullingMask = (hostCamera.cullingMask & ~ownedLayerMask) | originalLayerBit;
            hostCamera = null;
        }

        // Update is called once per frame
        private void UpdateCanvasOrder(object obj) =>
            effectingCanvas.sortingLayerName = (bool)obj ? "Background" : "Default";
    }
}
