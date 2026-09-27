using System;
using UnityEngine;

namespace ChroMapper_CameraMovement.UserInterface
{
    internal sealed class PanelLifetime : MonoBehaviour
    {
        internal Action Closed;
        private void OnDisable() => Closed?.Invoke();
        private void OnDestroy() { Closed?.Invoke(); Closed = null; }
    }
}

