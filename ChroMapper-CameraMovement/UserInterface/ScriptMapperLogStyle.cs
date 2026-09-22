using TMPro;
using UnityEngine;

namespace ChroMapper_CameraMovement.UserInterface
{
    internal static class ScriptMapperLogStyle
    {
        // Resolve on opening: PersistentUI may not have loaded its console at construction time.
        // Share the host font/material; TMP retains the host global language fallbacks.
        internal static void Apply(TextMeshProUGUI target)
        {
            if (target == null) return;
            foreach (var row in Resources.FindObjectsOfTypeAll<LogLineUI>()) {
                if (row == null || !row.gameObject.scene.IsValid()) continue;
                var source = row.TextMesh;
                if (source == null || source.font == null || source.fontSharedMaterial == null) continue;
                target.font = source.font;
                target.fontSharedMaterial = source.fontSharedMaterial;
                return;
            }
        }
    }
}
