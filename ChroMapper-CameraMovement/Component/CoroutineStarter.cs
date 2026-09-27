using UnityEngine;

namespace ChroMapper_CameraMovement.Component
{
    public class CoroutineStarter : MonoBehaviour
    {
        private static CoroutineStarter instance;

        internal static void Shutdown()
        {
            var current = instance;
            instance = null;
            if (current == null) return;
            current.StopAllCoroutines();
            current.gameObject.SetActive(false);
            Destroy(current.gameObject);
        }

        private void OnDestroy()
        {
            if (ReferenceEquals(instance, this)) instance = null;
        }
        public static CoroutineStarter Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = new GameObject("CoroutineStarter").AddComponent<CoroutineStarter>();
                    DontDestroyOnLoad(instance.gameObject);
                }
                return instance;
            }
        }
    }
}
