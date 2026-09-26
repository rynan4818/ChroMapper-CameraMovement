using System.Collections.Generic;
using System.IO;
using System.Linq;
using ChroMapper_CameraMovement.Input;
using UnityEngine;

namespace ChroMapper_CameraMovement.Configuration
{
    internal sealed class CoreInputRule
    {
        public bool Normal;
        public bool Camera;
        internal CoreInputRule Copy() => new CoreInputRule { Normal = Normal, Camera = Camera };
    }
    internal sealed class InputSettings
    {
        public int Version = 1;
        public Dictionary<string, ShortcutBinding> Bindings = new Dictionary<string, ShortcutBinding>();
        public Dictionary<string, CoreInputRule> CoreRules = new Dictionary<string, CoreInputRule>();
        private static InputSettings current;
        internal static string LoadWarning { get; private set; }
        internal static string FilePath => Path.Combine(Application.persistentDataPath, "cameramovement-input.json");
        internal static InputSettings Current => current ?? (current = Load(FilePath, Options.Instance, out var warning).WithWarning(warning));
        private InputSettings WithWarning(string warning) { LoadWarning = warning; return this; }

        internal static InputSettings Defaults(Options legacy = null)
        {
            var settings = new InputSettings();
            foreach (var d in ShortcutCatalog.All) settings.Bindings[d.Id] = legacy == null ? d.Default() : d.Legacy(legacy);
            return settings;
        }
        internal ShortcutBinding Binding(string id) => Bindings.TryGetValue(id, out var binding) ? binding : ShortcutCatalog.Find(id).Default();
        internal CoreInputRule Rule(string map, string action)
        {
            var key = map + "/" + action;
            return CoreRules.TryGetValue(key, out var rule) ? rule : CoreInputPolicy.DefaultRule(map);
        }
        internal InputSettings Copy() => new InputSettings { Version = Version,
            Bindings = Bindings.ToDictionary(x => x.Key, x => x.Value.Copy()), CoreRules = CoreRules.ToDictionary(x => x.Key, x => x.Value.Copy()) };

        internal string Validate()
        {
            foreach (var d in ShortcutCatalog.All)
            {
                if (!Binding(d.Id).Valid(d)) return "Invalid binding: " + d.Name;
                if (!d.Exact || Binding(d.Id).Key.Length == 0) continue;
                var duplicate = ShortcutCatalog.All.FirstOrDefault(x => x.Id != d.Id && x.Exact &&
                    CoreInputPolicy.Overlap(d, x) && Binding(x.Id).Signature == Binding(d.Id).Signature);
                if (duplicate != null) return "Same key: " + d.Name + " / " + duplicate.Name + ". Choose another key.";
            }
            string modifier = ShortcutBinding.Modifier(Binding("input100modifierKeyBinding").Key);
            foreach (string id in new[] { "input1upKeyBinding", "input1downKeyBinding", "input10upKeyBinding", "input10downKeyBinding" })
                if (modifier != null && Binding(id).Modifiers.Contains(modifier))
                    return "Use a different 100 / 1000 key: " + ShortcutCatalog.Find(id).Name;
            return null;
        }

        internal static InputSettings Load(string path, Options legacy, out string warning)
        {
            return InputSettingsPersistence.Load(path, legacy, out warning);
        }

        internal bool Save(string path, out string error)
        {
            return InputSettingsPersistence.Save(this, path, out error);
        }

        internal static bool Apply(InputSettings draft, out string error)
        {
            return Apply(draft, FilePath, out error);
        }

        internal static bool Apply(InputSettings draft, string path, out string error)
        {
            var replacement = draft.Copy();
            if (!replacement.Save(path, out error)) return false;
            current = replacement;
            CameraInputBindings.Reapply();
            UIRefresh();
            return true;
        }
        private static void UIRefresh()
        {
            UserInterface.UI.KeyDisableCheck();
            UserInterface.UI._mainMenuUI?.RefreshKeybindLabels();
            UserInterface.UI._cameraControlMenuUI?.RefreshKeybindLabels();
            UserInterface.UI._bookmarkMenuUI?.RefreshShortcutLabels();
        }
    }
}
