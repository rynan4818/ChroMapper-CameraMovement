using System;
using System.IO;
using System.Reflection;
using SimpleJSON;
using UnityEngine;

namespace ChroMapper_CameraMovement.Configuration
{
    // Keeps the legacy string format and per-field load failure policy.
    internal static class OptionsPersistence
    {
        internal static Options Load(string path)
        {
            var options = new Options();
            if (!File.Exists(path))
                return options;
            var members = options.GetType().GetMembers(BindingFlags.Instance | BindingFlags.Public);
            using (var jsonReader = new StreamReader(path))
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
                        // Keep other valid settings when one field is invalid.
                    }
                }
            }
            return options;
        }
        internal static void Save(Options options, string path)
        {
            var optionsNode = new JSONObject();
            var members = options.GetType().GetMembers(BindingFlags.Instance | BindingFlags.Public);
            foreach (var member in members)
            {
                if (!(member is FieldInfo field))
                    continue;
                optionsNode[field.Name] = field.GetValue(options).ToString();
            }
            using (var jsonWriter = new StreamWriter(path, false))
                jsonWriter.Write(optionsNode.ToString(2));
        }

    }
}
