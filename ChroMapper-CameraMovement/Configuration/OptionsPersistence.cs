using System;
using System.IO;
using System.Collections.Generic;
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
                var commands = optionsNode?["quickCommands"];
                if (commands != null)
                {
                    // Reject a malformed list as a whole and retain the legacy slots.
                    var array = commands as JSONArray;
                    var values = new List<string>();
                    bool valid = array != null;
                    if (array != null)
                        foreach (JSONNode item in array.Children)
                        {
                            if (!(item is JSONString) || string.IsNullOrWhiteSpace(item.Value)) { valid = false; break; }
                            values.Add(item.Value);
                        }
                    if (valid) options.SetQuickCommands(values);
                    else Debug.LogWarning("Invalid quickCommands list; using the legacy command slots.");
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
            if (options.HasQuickCommandList)
            {
                var commands = new JSONArray();
                foreach (var command in options.QuickCommands) commands.Add(command);
                optionsNode["quickCommands"] = commands;
            }
            using (var jsonWriter = new StreamWriter(path, false))
                jsonWriter.Write(optionsNode.ToString(2));
        }

    }
}
