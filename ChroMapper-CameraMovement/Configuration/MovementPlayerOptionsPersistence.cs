using System;
using System.IO;
using System.Reflection;
using SimpleJSON;
using UnityEngine;

namespace ChroMapper_CameraMovement.Configuration
{
    // Keep the song path lookups and whole-profile reset policy at their original boundaries.
    internal static class MovementPlayerOptionsPersistence
    {
        internal static MovementPlayerOptions Load(Func<string> getSettingFile)
        {
            var options = new MovementPlayerOptions();
            if (!File.Exists(getSettingFile()))
                return options;
            var members = options.GetType().GetMembers(BindingFlags.Instance | BindingFlags.Public);
            using (var jsonReader = new StreamReader(getSettingFile()))
            {
                var optionsNode = JSON.Parse(jsonReader.ReadToEnd());
                foreach (var member in members)
                {
                    try
                    {
                        if (!(member is FieldInfo field))
                            continue;
                        var optionValue = optionsNode[field.Name];
                        if (optionValue != null)
                            field.SetValue(options, Convert.ChangeType(optionValue.Value, field.FieldType));
                    }
                    catch (Exception e)
                    {
                        Debug.LogError($"Optiong {member.Name} member to load ERROR!.\n{e}");
                        options = new MovementPlayerOptions();
                    }
                }
            }
            return options;
        }
        internal static void Save(MovementPlayerOptions options, Func<string> getSettingFile)
        {
            var dir = Path.GetDirectoryName(getSettingFile());
            if (!Directory.Exists(dir))
                Directory.CreateDirectory(dir);
            var optionsNode = new JSONObject();
            var members = options.GetType().GetMembers(BindingFlags.Instance | BindingFlags.Public);
            foreach (var member in members)
            {
                if (!(member is FieldInfo field))
                    continue;
                optionsNode[field.Name] = field.GetValue(options).ToString();
            }
            using (var jsonWriter = new StreamWriter(getSettingFile(), false))
                jsonWriter.Write(optionsNode.ToString(2));
        }

    }
}
