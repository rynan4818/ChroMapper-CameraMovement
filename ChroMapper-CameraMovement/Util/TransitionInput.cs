using System;
using System.Collections.Generic;
using System.Linq;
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
        internal EasingChoice(string name, string code, string family, int direction, EaseUtils.EasingFunc function)
        { Name = name; Code = code; Family = family; Direction = direction; Function = function; }

        internal static readonly string[] Families = { "Sine", "Quad", "Cubic", "Quart", "Quint", "Expo", "Circ", "Back", "Elastic", "Bounce" };
        internal static readonly EasingChoice Linear = new EasingChoice("Linear", "False", "Linear", 0, t => t);
        internal static readonly IReadOnlyList<EasingChoice> Standard = Array.AsReadOnly(
            EaseUtils.SupportedEasingNames.Select(name => {
                int direction = name.StartsWith("InOut", StringComparison.Ordinal) ? 2 : name.StartsWith("Out", StringComparison.Ordinal) ? 1 : 0;
                string family = name.Substring(direction == 2 ? 5 : direction == 1 ? 3 : 2);
                string code = (direction == 2 ? "IO" : direction == 1 ? "O" : "I") + family;
                return new EasingChoice(name, code, family, direction, EaseUtils.ParseEasingFunc(name, null).func);
            }).OrderBy(c => Array.IndexOf(Families, c.Family)).ThenBy(c => c.Direction).ToArray());

        internal static EasingChoice Find(string code) => code == "False" ? Linear : Standard.FirstOrDefault(c => c.Code == code);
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
            } else {
                string name = token.Trim().Equals("ease", StringComparison.OrdinalIgnoreCase) ? "InOutCubic" :
                    EaseUtils.ParseEasingFunc(token, null).name;
                var choice = EasingChoice.Standard.FirstOrDefault(c => c.Name == name);
                result.CurrentName = name ?? (string.IsNullOrWhiteSpace(token) ? "Not set" : "Custom");
                result.CurrentCode = choice?.Code;
            }
            return result;
        }
        private TransitionInput Block(string reason) { Reason = reason; CurrentName = "Copy only"; return this; }
        internal static bool TryReplace(string text, string code, out string updated, out string reason)
        {
            var input = Read(text); updated = text; reason = input.Reason;
            if (!input.CanInsert) return false;
            if (EasingChoice.Find(code) == null) { reason = "Choose an easing from the list."; return false; }
            updated = input.source.Substring(0, input.start) + input.append + code + input.source.Substring(input.start + input.length);
            return true;
        }
    }
}
