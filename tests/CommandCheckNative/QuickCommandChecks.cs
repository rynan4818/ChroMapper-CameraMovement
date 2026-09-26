using System;
using System.Linq;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.UserInterface;
using UnityEngine.Events;

static class QuickCommandChecks
{
    public static void Run(Action<bool, string> check, BookmarkMenuUI menu)
    {
        var fields = Enumerable.Range(1, 6).Select(i => typeof(Options).GetField("quickCommand" + i)).ToArray();
        var options = Options.Instance;
        var savedCommands = fields.Select(f => (string)f.GetValue(options)).ToArray();
        var buttons = new[] { menu.quickCommand1Button, menu.quickCommand2Button, menu.quickCommand3Button,
            menu.quickCommand4Button, menu.quickCommand5Button };
        var savedCaptions = buttons.Select(b => b.Text.text).ToArray();
        var input = menu.bookmarkMenuInputText.InputField;
        string savedText = input.text;
        bool savedSet = menu.commandSet, savedToggle = menu.bookmarkSetCheckboxToggle.isOn;
        var bookmarkNames = BeatSaberSongContainer.Instance.Map.Bookmarks.Select(b => b.Name).ToArray();
        int inputChanges = 0;
        UnityAction<string> onInput = _ => inputChanges++;
        input.onValueChanged.AddListener(onInput);
        try
        {
            for (int slot = 0; slot < buttons.Length; slot++)
            {
                var button = buttons[slot];
                var untouched = fields.Select(f => (string)f.GetValue(options)).ToArray();
                string live = " live " + slot + " ";
                fields[slot].SetValue(options, live);
                input.SetTextWithoutNotify("prefix|");
                menu.commandSet = false;
                menu.bookmarkSetCheckboxToggle.SetIsOnWithoutNotify(false);
                inputChanges = 0;
                button.Button.onClick.Invoke();
                check(input.text == "prefix|" + live, "quick command reads current slot without trimming: " + slot);
                check(inputChanges == 1, "quick command append notifies input exactly once: " + slot);

                menu.commandSet = true;
                menu.bookmarkSetCheckboxToggle.SetIsOnWithoutNotify(true);
                input.SetTextWithoutNotify("ignored initial draft");
                inputChanges = 0;
                int toggleChanges = 0;
                string registered = "registered " + slot;
                UnityAction<bool> onToggle = value => {
                    toggleChanges++;
                    check(!value && !menu.commandSet, "quick command clears Set before toggle notification: " + slot);
                    input.text = "  " + registered + "  ";
                };
                menu.bookmarkSetCheckboxToggle.onValueChanged.AddListener(onToggle);
                try { button.Button.onClick.Invoke(); }
                finally { menu.bookmarkSetCheckboxToggle.onValueChanged.RemoveListener(onToggle); }
                check(toggleChanges == 1 && !menu.commandSet && !menu.bookmarkSetCheckboxToggle.isOn,
                    "quick command consumes Set once: " + slot);
                check((string)fields[slot].GetValue(options) == registered && button.Text.text == registered,
                    "quick command registers post-notification trimmed text in its own slot: " + slot);
                check(input.text == "  " + registered + "  " && inputChanges == 1,
                    "quick command registration leaves input and input notifications alone: " + slot);
                check(fields.Where((f, i) => i != slot).All(f => (string)f.GetValue(options) == untouched[Array.IndexOf(fields, f)]),
                    "quick command leaves other slots including slot six unchanged: " + slot);

                menu.commandSet = true;
                menu.bookmarkSetCheckboxToggle.SetIsOnWithoutNotify(true);
                input.SetTextWithoutNotify(" \t ");
                inputChanges = 0;
                button.Button.onClick.Invoke();
                check((string)fields[slot].GetValue(options) == registered && button.Text.text == registered,
                    "blank registration preserves command and caption: " + slot);
                check(!menu.commandSet && !menu.bookmarkSetCheckboxToggle.isOn && input.text == " \t " && inputChanges == 0,
                    "blank registration only clears Set: " + slot);
            }
            check(bookmarkNames.SequenceEqual(BeatSaberSongContainer.Instance.Map.Bookmarks.Select(b => b.Name)),
                "quick commands do not change map bookmarks");
        }
        finally
        {
            input.onValueChanged.RemoveListener(onInput);
            for (int i = 0; i < fields.Length; i++) fields[i].SetValue(options, savedCommands[i]);
            for (int i = 0; i < buttons.Length; i++) buttons[i].SetText(savedCaptions[i]);
            input.SetTextWithoutNotify(savedText);
            menu.bookmarkSetCheckboxToggle.SetIsOnWithoutNotify(savedToggle);
            menu.commandSet = savedSet;
        }
    }
}
