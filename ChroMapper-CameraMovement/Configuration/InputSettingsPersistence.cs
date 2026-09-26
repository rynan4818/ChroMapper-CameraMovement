using System;
using System.IO;
using ChroMapper_CameraMovement.Input;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ChroMapper_CameraMovement.Configuration
{
    internal static class InputSettingsPersistence
    {
        internal static InputSettings Load(string path, Options legacy, out string warning)
        {
            var result = InputSettings.Defaults(legacy); warning = "";
            if (!File.Exists(path)) return result;
            try
            {
                var json = JObject.Parse(File.ReadAllText(path));
                if ((int?)json["Version"] != 1) throw new InvalidDataException("Unsupported input settings version.");
                foreach (var d in ShortcutCatalog.All)
                {
                    var token = json["Bindings"]?[d.Id];
                    if (token == null) continue;
                    try
                    {
                        var binding = token.ToObject<ShortcutBinding>();
                        if (binding == null || !binding.Valid(d)) throw new InvalidDataException(d.Id);
                        result.Bindings[d.Id] = binding.Normalized();
                    }
                    catch { warning += d.Name + ": key could not be loaded. Using the old or default key.\n"; }
                }
                if (json["CoreRules"] is JObject rules)
                    foreach (var entry in rules.Properties())
                    {
                        try
                        {
                            if (entry.Value["Normal"]?.Type != JTokenType.Boolean || entry.Value["Camera"]?.Type != JTokenType.Boolean)
                                throw new InvalidDataException(entry.Name);
                            result.CoreRules[entry.Name] = entry.Value.ToObject<CoreInputRule>();
                        }
                        catch { warning += entry.Name + ": rule could not be loaded. Using the default.\n"; }
                    }
            }
            catch (Exception e) { warning = "Cannot load input settings: " + e.Message; }
            return result;
        }

        internal static bool Save(InputSettings settings, string path, out string error)
        {
            error = null;
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                string validation = settings.Validate();
                if (validation != null) throw new InvalidDataException(validation);
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
                File.WriteAllText(temp, JsonConvert.SerializeObject(settings, Formatting.Indented));
                if (File.Exists(path)) File.Replace(temp, path, path + ".bak");
                else File.Move(temp, path);
                return true;
            }
            catch (Exception e) { error = e.Message; return false; }
            finally { try { if (File.Exists(temp)) File.Delete(temp); } catch { } }
        }
    }
}
