using HarmonyLib;
using ChroMapper_CameraMovement.Controller;

namespace ChroMapper_CameraMovement.HarmonyPatches
{
    [HarmonyPatch(typeof(RefreshMapController), "RefreshMap")]
    internal static class ScriptMapperMapRefreshPatch
    {
        private static void Postfix() => ScriptMapperController.Instance.NotifyHostInputChanged();
    }
    [HarmonyPatch(typeof(Beatmap.Info.BaseInfo), nameof(Beatmap.Info.BaseInfo.BeatsPerMinute), MethodType.Setter)]
    internal static class ScriptMapperBaseBpmPatch
    {
        private static void Postfix(Beatmap.Info.BaseInfo __instance)
        {
            if (ReferenceEquals(BeatSaberSongContainer.Instance?.Info, __instance))
                ScriptMapperController.Instance.NotifyHostInputChanged();
        }
    }
    [HarmonyPatch(typeof(Settings), nameof(Settings.ManuallyNotifySettingUpdatedEvent))]
    internal static class ScriptMapperInputSettingsPatch
    {
        private static void Postfix(string name)
        {
            if (name == nameof(Settings.MapVersion) || name == nameof(Settings.TimeValueDecimalPrecision) ||
                name == nameof(Settings.BpmTimeValueDecimalPrecision) || name == nameof(Settings.SaveWithoutDefaultValues))
                ScriptMapperController.Instance.NotifyHostInputChanged();
        }
    }
}
