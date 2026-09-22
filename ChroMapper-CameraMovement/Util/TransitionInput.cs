using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using ScriptMapper.Core.Utils;

namespace ChroMapper_CameraMovement.Util
{
    internal sealed class EasingChoice
    {
        internal string Name { get; }
        internal string Code { get; }
        internal string Family { get; }
        internal int Direction { get; }
        internal EaseUtils.EasingFunc Function { get; }
        internal bool HasOvershoot => Family == "Back" || Family == "Elastic";
        private readonly string powerText;
        internal EasingChoice(string name, string code, string family, int direction, EaseUtils.EasingFunc function, string powerText = null)
        { Name = name; Code = code; Family = family; Direction = direction; Function = function; this.powerText = powerText; }

        internal static readonly string[] Families = { "Sine", "Quad", "Cubic", "Quart", "Quint", "Expo", "Circ", "Back", "Elastic", "Bounce" };
        internal static readonly EasingChoice Linear = new EasingChoice("Linear", "False", "Linear", 0, t => t);
        internal static readonly IReadOnlyList<EasingChoice> Standard = Array.AsReadOnly(
            EaseUtils.SupportedEasingNames.Select(name => {
                int direction = name.StartsWith("InOut", StringComparison.Ordinal) ? 2 : name.StartsWith("Out", StringComparison.Ordinal) ? 1 : 0;
                string family = name.Substring(direction == 2 ? 5 : direction == 1 ? 3 : 2);
                string code = (direction == 2 ? "IO" : direction == 1 ? "O" : "I") + family;
                return new EasingChoice(name, code, family, direction, EaseUtils.ParseEasingFunc(name, null).func);
            }).OrderBy(c => Array.IndexOf(Families, c.Family)).ThenBy(c => c.Direction).ToArray());

        internal static EasingChoice Find(string code)
        {
            if (code == "False") return Linear;
            var standard = Standard.FirstOrDefault(c => c.Code == code);
            if (standard != null || string.IsNullOrWhiteSpace(code)) return standard;
            var match = Regex.Match(code.Trim(), @"^(?:EASE)?(INOUT|IO|IN|I|OUT|O)([0-9]+(?:\.[0-9]*)?)$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!match.Success) return null;
            string prefix = match.Groups[1].Value.ToUpperInvariant();
            int direction = prefix == "INOUT" || prefix == "IO" ? 2 : prefix == "OUT" || prefix == "O" ? 1 : 0;
            return CreatePower(direction, match.Groups[2].Value);
        }

        internal static EasingChoice CreatePower(int direction, string powerText)
        {
            if (direction < 0 || direction > 2 || powerText == null) return null;
            string text = powerText.Trim();
            if (!Regex.IsMatch(text, @"^[0-9]+(?:\.[0-9]*)?$", RegexOptions.CultureInvariant) ||
                !double.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double power) ||
                double.IsNaN(power) || double.IsInfinity(power) || power < 1) return null;
            string code = (direction == 2 ? "IO" : direction == 1 ? "O" : "I") + text;
            var parsed = EaseUtils.ParseEasingFunc(code, null);
            if (parsed.func == null) return null;
            // Keep handwritten digits; display synchronization must not quantize
            // a precise value to the slider's float precision or step size.
            string name = (direction == 2 ? "InOut" : direction == 1 ? "Out" : "In") + text;
            return new EasingChoice(name, code, "Power", direction, parsed.func, text);
        }

        internal bool TryGetPower(out int direction, out string text)
        {
            direction = Direction;
            text = powerText;
            if (text != null) return true;
            switch (Family) {
                case "Linear": text = "1"; break;
                case "Quad": text = "2"; break;
                case "Cubic": text = "3"; break;
                case "Quart": text = "4"; break;
                case "Quint": text = "5"; break;
                default: return false;
            }
            return true;
        }
        internal string Description => Name + " · " + Code + "\n" +
            (Direction == 0 ? "Slow start, then accelerate." : Direction == 1 ? "Fast start, then slow down." : "Slow start and finish; faster in the middle.") +
            (HasOvershoot ? "\nAmber: progress outside 0–100%. The camera moves beyond the start or end value." : "") +
            "\nCurve: time → progress. Click to try it in the camera preview.";
    }

    // Only identifies the editable span. The complete draft is validated by ScriptMapper.
    internal sealed class TransitionInput
    {
        internal bool CanInsert { get; private set; }
        internal string Reason { get; private set; } = "";
        internal string CurrentName { get; private set; } = "Custom";
        internal string CurrentCode { get; private set; }
        internal EasingChoice CurrentChoice { get; private set; }
        internal EaseUtils.EasingFunc CurrentFunction => CurrentChoice?.Function;
        private string source, append;
        private int start, length;

        internal static TransitionInput Read(string text)
        {
            var result = new TransitionInput { source = text ?? "" };
            string source = result.source;
            string trimmed = source.TrimStart();
            if (string.IsNullOrWhiteSpace(source)) return result.Block("Enter a start command first.");
            if (new[] { "#", "fill", "copy", "spline", "bspline", "rotate", "vibro", "script" }
                .Any(prefix => trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
                return result.Block("This command uses a different format. Copy an easing name for manual editing.");

            int leading = source.Length - trimmed.Length;
            bool arrow = trimmed.StartsWith("->", StringComparison.Ordinal);
            int first = arrow ? leading + 2 : 0;
            if (source.IndexOf("->", first, StringComparison.Ordinal) >= 0)
                return result.Block("This shorthand cannot be edited automatically. Use Copy.");
            var commas = new List<int>();
            for (int i = first; i < source.Length; i++) if (source[i] == ',') commas.Add(i);
            int beforeTransition = arrow ? 1 : 2;
            if (commas.Count > beforeTransition)
                return result.Block("This transition has extra parameters. Use Copy for manual editing.");
            var operands = source.Substring(first).Split(',');
            int operandCount = Math.Min(beforeTransition, operands.Length);
            for (int i = 0; i < operandCount; i++)
                if (string.IsNullOrWhiteSpace(operands[i])) return result.Block("Complete the start and end commands first.");

            string token = null;
            if (commas.Count == beforeTransition) {
                result.start = commas[beforeTransition - 1] + 1;
                result.length = source.Length - result.start;
                token = source.Substring(result.start);
                string effect = token.TrimStart();
                if (new[] { "rot", "vib", "rvib" }.Any(p => effect.StartsWith(p, StringComparison.OrdinalIgnoreCase)))
                    return result.Block("This effect has its own easing parameter. Use Copy for manual editing.");
            } else {
                result.start = source.Length;
                result.append = !arrow && commas.Count == 0 ? ",stop," : ",";
            }
            result.CanInsert = true;
            if (token == null || token == "False") {
                result.CurrentName = "Linear"; result.CurrentCode = "False";
                result.CurrentChoice = EasingChoice.Linear;
            } else {
                var parsed = EaseUtils.ParseEasingFunc(token.Trim().Equals("ease", StringComparison.OrdinalIgnoreCase) ? "InOutCubic" : token, null);
                var choice = EasingChoice.Find(token) ?? EasingChoice.Standard.FirstOrDefault(c => c.Name == parsed.name);
                result.CurrentName = choice?.Name ?? parsed.name ?? (string.IsNullOrWhiteSpace(token) ? "Not set" : "Custom");
                result.CurrentCode = choice?.Code;
                result.CurrentChoice = choice ?? (parsed.func == null ? null :
                    new EasingChoice(result.CurrentName, token.Trim(), "Custom", -1, parsed.func));
            }
            return result;
        }
        private TransitionInput Block(string reason) { Reason = reason; CurrentName = "Copy only"; return this; }
        internal static bool TryReplace(string text, string code, out string updated, out string reason)
        {
            var input = Read(text); updated = text; reason = input.Reason;
            if (!input.CanInsert) return false;
            var choice = EasingChoice.Find(code);
            if (choice == null) { reason = "Choose an easing from the list or a valid power of at least 1."; return false; }
            updated = input.source.Substring(0, input.start) + input.append + choice.Code + input.source.Substring(input.start + input.length);
            return true;
        }
    }
}
