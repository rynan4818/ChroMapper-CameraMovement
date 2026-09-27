using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ChroMapper_CameraMovement.UserInterface;
using ChroMapper_CameraMovement.Configuration;
using UnityEngine;
using Object = UnityEngine.Object;

internal static class UiLifetimeChecks
{
    private const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    public static IEnumerator Run(string[] args)
    {
        int count = 0; void Check(bool ok, string why) { count++; if (!ok) throw new Exception("UI lifetime: " + why); }
        var buttons = (IList)typeof(ExtensionButtons).GetField("buttons", Flags).GetValue(null);
        var foreign = new ExtensionButton(); ExtensionButtons.AddButton(foreign);
        var roots = new List<GameObject>();
        var saved = new List<(object Owner, FieldInfo Field, object Value)>();
        UI first = null, second = null;
        var host = new GameObject("Owned host canvas");
        var foreignPanel = new GameObject("Owned foreign panel"); foreignPanel.transform.SetParent(host.transform);
        var optionField = typeof(Options).GetField("instance", Flags); var options = optionField.GetValue(null);
        try
        {
            optionField.SetValue(null, new Options { cameraMovementEnable = true, mappingDisable = true });
            first = new UI();
            var firstIcon = UI._extensionBtn.Icon; var firstTexture = firstIcon.texture;
            Check(firstIcon != null && firstTexture != null && buttons.Cast<object>().Count(b => ReferenceEquals(b, UI._extensionBtn)) == 1,
                "icon resources loaded and button registered once");
            second = new UI(); var secondIcon = UI._extensionBtn.Icon; var secondTexture = secondIcon.texture;
            first.Dispose();
            Check(buttons.Cast<object>().Count(b => ReferenceEquals(b, UI._extensionBtn)) == 1 && ReferenceEquals(secondIcon, UI._extensionBtn.Icon),
                "replacement and old disposal keep one current button");
            yield return null; yield return null;
            Check(firstIcon == null && firstTexture == null && secondIcon != null, "replaced icon and texture released");
            foreach (var field in typeof(UI).GetFields(Flags).Where(f => f.IsStatic && f.Name.EndsWith("UI")))
            {
                var panel = field.GetValue(null); if (panel == null) continue;
                foreach (var rootField in panel.GetType().GetFields(Flags).Where(f => !f.IsStatic && f.FieldType == typeof(GameObject) && f.Name.StartsWith("_")))
                {
                    saved.Add((panel, rootField, rootField.GetValue(panel)));
                    var root = new GameObject("Owned panel " + rootField.Name); root.transform.SetParent(host.transform);
                    rootField.SetValue(panel, root); roots.Add(root);
                }
            }
            Check(roots.Count >= 10 && roots.All(UI.IsPluginUIObject), "all registered panel roots are recognized");
            UI.KeyDisableCheck(); Check(UI.keyDisable, "open settings still activate mapping policy");
            UI.ShutdownMenus(); UI.ShutdownMenus();
            Check(roots.All(r => !r.activeSelf) && !UI.keyDisable && UI._extensionBtn.Click == null,
                "shutdown hides all roots and clears policy and click target");
            yield return null; yield return null;
            Check(roots.All(r => r == null) && host != null && foreignPanel != null, "only plugin roots destroyed");
            UI.KeyDisableCheck(); UI.ShutdownMenus();
            Check(!UI.keyDisable, "already destroyed panels permit repeated cleanup and policy refresh");
            second.Dispose(); second.Dispose();
            Check(!buttons.Contains(UI._extensionBtn) && buttons.Contains(foreign) && !UI._extensionBtn.Visible && UI._extensionBtn.Icon == null,
                "final disposal removes own button only");
            yield return null; yield return null;
            Check(secondIcon == null && secondTexture == null, "final icon and texture destroyed");
            Console.WriteLine("PASS UI lifetime checks=" + count);
        }
        finally
        {
            first?.Dispose(); second?.Dispose(); ExtensionButtons.RemoveButton(foreign);
            foreach (var item in saved) item.Field.SetValue(item.Owner, item.Value);
            Object.DestroyImmediate(host);
            optionField.SetValue(null, options);
        }
    }
}

