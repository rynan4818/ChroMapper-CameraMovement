using System;
using System.Linq;
using UnityEngine.InputSystem;

namespace ChroMapper_CameraMovement.Input
{
    internal sealed class ShortcutBinding
    {
        public string Key = "";
        public string[] Modifiers = Array.Empty<string>();
        internal static string Normalize(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return "";
            path = path.Trim().Replace("/Keyboard/", "<Keyboard>/").Replace("/Mouse/", "<Mouse>/");
            return path;
        }
        internal static string Modifier(string path)
        {
            var p = Normalize(path).ToLowerInvariant();
            if (p == "<keyboard>/ctrl" || p.EndsWith("/leftctrl") || p.EndsWith("/rightctrl")) return "<Keyboard>/ctrl";
            if (p == "<keyboard>/shift" || p.EndsWith("/leftshift") || p.EndsWith("/rightshift")) return "<Keyboard>/shift";
            if (p == "<keyboard>/alt" || p.EndsWith("/leftalt") || p.EndsWith("/rightalt")) return "<Keyboard>/alt";
            return null;
        }
        internal ShortcutBinding Normalized() => new ShortcutBinding { Key = Normalize(Key),
            Modifiers = (Modifiers ?? Array.Empty<string>()).Select(x => Modifier(x) ?? Normalize(x)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x).ToArray() };
        internal ShortcutBinding Copy() => new ShortcutBinding { Key = Key, Modifiers = (Modifiers ?? Array.Empty<string>()).ToArray() };
        internal bool Valid(ShortcutDefinition definition)
        {
            if (Key == null || Modifiers == null || Modifiers.Length > 2) return false;
            var b = Normalized();
            if (b.Key.Length == 0) return b.Modifiers.Length == 0;
            if (definition.SingleControl && b.Modifiers.Length != 0) return false;
            if (new[] { "input1upKeyBinding", "input1downKeyBinding", "input10upKeyBinding", "input10downKeyBinding" }.Contains(definition.Id) && b.Modifiers.Length > 1) return false;
            if (definition.ModifierOnly && Modifier(b.Key) == null) return false;
            if (b.Modifiers.Any(x => Modifier(x) == null) || b.Modifiers.Contains(Modifier(b.Key))) return false;
            if (b.Key.StartsWith("<Mouse>/", StringComparison.OrdinalIgnoreCase))
                return new[] { "leftButton", "rightButton", "middleButton", "forwardButton", "backButton" }.Contains(b.Key.Substring(8), StringComparer.OrdinalIgnoreCase);
            if (!b.Key.StartsWith("<Keyboard>/", StringComparison.OrdinalIgnoreCase)) return false;
            string name = b.Key.Substring(11);
            if (name.Length == 1 && name[0] >= '0' && name[0] <= '9') return true;
            return Modifier(b.Key) != null || (!int.TryParse(name, out _) && Enum.TryParse(name, true, out Key key) &&
                key != UnityEngine.InputSystem.Key.None && Enum.IsDefined(typeof(Key), key));
        }
        internal string Signature => string.Join("+", Modifiers.OrderBy(x => x).Concat(new[] { Key })).ToLowerInvariant();
        internal string Display => Key.Length == 0 ? "No key" : string.Join(" + ", Modifiers.Concat(new[] { Key }).Select(Pretty));
        internal static string Pretty(string path)
        {
            string text = Normalize(path).Replace("<Keyboard>/", "").Replace("<Mouse>/", "Mouse ");
            text = System.Text.RegularExpressions.Regex.Replace(text, "([a-z])([A-Z])", "$1 $2");
            return text.Length == 0 ? "" : char.ToUpperInvariant(text[0]) + text.Substring(1);
        }
        internal bool SafeInText => Key.StartsWith("<Keyboard>/", StringComparison.OrdinalIgnoreCase) &&
            (System.Text.RegularExpressions.Regex.IsMatch(Key, @"/f\d+$", System.Text.RegularExpressions.RegexOptions.IgnoreCase) ||
             Key.EndsWith("/insert", StringComparison.OrdinalIgnoreCase));
    }
}
