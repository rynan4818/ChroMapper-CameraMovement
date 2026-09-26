using System.IO;

namespace ChroMapper_CameraMovement.Configuration
{
    public class MovementPlayerOptions
    {
        public static readonly string settingJsonFile = "Movement_Player_Setting.json";

        public string movementFileName = "";
        public string saberFileName = "";
        public bool saberEnabled = true;
        public float playersPlaceOffset = 0;
        public static string GetSettingFile()
        {
            return Path.Combine(BeatSaberSongContainer.Instance.Info.Directory, settingJsonFile);
        }
        public static MovementPlayerOptions SettingLoad()
        {
            return MovementPlayerOptionsPersistence.Load(GetSettingFile);
        }

        public void SettingSave()
        {
            MovementPlayerOptionsPersistence.Save(this, GetSettingFile);
        }

    }
}
