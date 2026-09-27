using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.UserInterface;
using HarmonyLib;
using SFB;
using TMPro;
using UnityEngine;
using Object=UnityEngine.Object;
using CameraPlugin=ChroMapper_CameraMovement.Plugin;
using Export=ChroMapper_CameraMovement.Controller.PackageExportController;

internal static class PackageExportUiChecks
{
    private const BindingFlags Flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static;
    private static Export.PackageExportFormData data;
    private static int folders,zips,writes, hashDisposed;
    private static Action<string> deliverHash, deliverStatus, deliverError;
    private static IEnumerator PendingHash() { try { yield return null; } finally { hashDisposed++; } }
    private static bool HashReader(Action<string> setHash, Action<string> setStatus, Action<string> showError, ref IEnumerator __result)
    { deliverHash=setHash; deliverStatus=setStatus; deliverError=showError; __result=PendingHash(); return false; }
    private static bool Defaults(ref Export.PackageExportFormData __0,ref string __1,ref bool __result){__0=data;__1="";__result=true;return false;}
    private static bool Folder(ref string[] __result){folders++;__result=new string[0];return false;}
    private static bool Zip(ref string __result){zips++;__result="";return false;}
    private static bool Write(){writes++;return false;}
    internal static void Run(Action<bool,string> check,CanvasGroup canvas,string output)
    {
        void Assert(bool ok,string why)=>check(ok,"Package UI: "+why);
        var field=typeof(Options).GetField("instance",Flags);var options=field.GetValue(null);
        var movement=CameraPlugin.movement;var keyField=typeof(UI).GetField("<keyDisable>k__BackingField",Flags);var key=keyField.GetValue(null);
        var owner=new GameObject("Owned package UI");owner.SetActive(false);
        var menu=new PackageExportMenuUI();var harmony=new Harmony("CameraMovement.Tests.PackageUI");
        var script=Path.Combine(output,"owned-package-ui.json");File.WriteAllText(script,"{\"Movements\":[]}");
        T Get<T>(string name)=>(T)typeof(PackageExportMenuUI).GetField(name,Flags).GetValue(menu);
        Export.PackageExportFormData Form()=>(Export.PackageExportFormData)typeof(PackageExportMenuUI).GetMethod("BuildFormData",Flags).Invoke(menu,null);
        void Click(string name)=>menu._cameraMovementPackageExportMenu.GetComponentsInChildren<UIButton>(true).Single(b=>b.name==name).Button.onClick.Invoke();
        void Patch(Type type,string name,string prefix,params Type[] types)
        {var method=types.Length==0?type.GetMethod(name,Flags):type.GetMethod(name,Flags,null,types,null);harmony.Patch(method,new HarmonyMethod(typeof(PackageExportUiChecks).GetMethod(prefix,Flags)));}
        try
        {
            field.SetValue(null,new Options {mappingDisable=false,cameraMovementEnable=true});CameraPlugin.movement=owner.AddComponent<CameraMovementController>();
            data=new Export.PackageExportFormData {ScriptPath=script,SourceDirectory=output,OriginalFileName=Path.GetFileName(script),MapId="a123",SongName="Selected Song",Bpm="120",Duration="10",AvatarHeight="",NamingMode=Export.NamingModeDefault,PackagingMode=Export.PackagingFolderSongScriptJson};
            Patch(typeof(Export),"TryBuildDefaultFormData",nameof(Defaults));
            Patch(typeof(StandaloneFileBrowser),"OpenFolderPanel",nameof(Folder),typeof(string),typeof(string),typeof(bool));
            Patch(typeof(StandaloneFileBrowser),"SaveFilePanel",nameof(Zip),typeof(string),typeof(string),typeof(string),typeof(string));
            Patch(typeof(Export),"ExportToDirectory",nameof(Write));Patch(typeof(Export),"ExportToZip",nameof(Write));
            menu.AddMenu(canvas);menu.OpenMenu();Assert(menu._cameraMovementPackageExportMenu.activeSelf&&Form().ScriptPath==script,"open keeps selected source");
            Get<UITextInput>("songNameInput").InputField.text="Edited Song";
            Assert(Form().SongName=="Edited Song"&&Form().OriginalFileName==Path.GetFileName(script),"fields build request data");
            Get<UIDropdown>("packagingModeDropdown").Dropdown.value=1;
            Assert(Form().PackagingMode==Export.PackagingFlatRenameJson&&Get<TextMeshProUGUI>("previewText").text.EndsWith("a123_Edited Song.json"),"mode selection updates preview");
            var label=Get<TextMeshProUGUI>("sourceText");string text=label.text;label.text="Display text only";
            Assert(Form().ScriptPath==script,"display text cannot change selected source");label.text=text;
            folders=zips=writes=0;Click("Export as Folder");Click("Export as ZIP");
            Assert(folders==1&&zips==1&&writes==0,"canceled dialogs do not write output");
            Assert(File.ReadAllText(script)=="{\"Movements\":[]}","UI cancel leaves source unchanged");
            Patch(typeof(Export), "FetchHashCoroutine", nameof(HashReader));
            hashDisposed = 0;
            var pending = menu.BeginHashFetch(); pending.MoveNext();
            var oldHash = deliverHash; var oldError = deliverError;
            deliverHash("first"); deliverStatus("received");
            Assert(Get<UITextInput>("hashInput").InputField.text == "first" && Get<TextMeshProUGUI>("statusText").text == "received", "current hash and status apply");
            var newer = menu.BeginHashFetch(); newer.MoveNext();
            oldHash("obsolete"); oldError("must not show a dialog");
            Assert(Get<UITextInput>("hashInput").InputField.text == "first" && hashDisposed == 1, "replacement disposes old request and rejects callbacks");
            Get<UITextInput>("mapIdInput").InputField.text = "b456";
            deliverHash("wrong-map"); deliverError("wrong-map error");
            Assert(Get<UITextInput>("hashInput").InputField.text == "first", "edited map ID rejects old response");
            var reloaded = deliverHash; Click("Reload Defaults"); reloaded("before-reload");
            Assert(Get<UITextInput>("hashInput").InputField.text == data.Hash && hashDisposed == 2, "reload cancels request before replacing form");
            pending = menu.BeginHashFetch(); pending.MoveNext(); oldHash = deliverHash;
            Click("Close"); oldHash("closed");
            Assert(!menu._cameraMovementPackageExportMenu.activeSelf&&Get<TextMeshProUGUI>("statusText").text=="","close clears status");
            Assert(Get<UITextInput>("hashInput").InputField.text == data.Hash && hashDisposed == 3, "close cancels request and ignores late hash");
            menu.OpenMenu(); pending = menu.BeginHashFetch(); pending.MoveNext(); oldHash = deliverHash;
            menu._cameraMovementPackageExportMenu.SetActive(false); oldHash("hidden");
            Assert(hashDisposed == 4 && Get<UITextInput>("hashInput").InputField.text == data.Hash, "external hide cancels request");
            menu.OpenMenu(); pending = menu.BeginHashFetch(); pending.MoveNext(); oldHash = deliverHash; oldError = deliverError;
            Object.DestroyImmediate(menu._cameraMovementPackageExportMenu);
            oldHash("destroyed"); oldError("destroyed error");
            Assert(hashDisposed == 5, "destroy cancels network iterator and prevents late UI access");
        }
        finally
        {
            menu.CancelHashFetch(); deliverHash = deliverStatus = deliverError = null;
            harmony.UnpatchSelf();
            if(menu._cameraMovementPackageExportMenu!=null)
            {
                var registry=(IDictionary)typeof(UI).GetField("focusMoveList",Flags).GetValue(null);
                foreach(var input in menu._cameraMovementPackageExportMenu.GetComponentsInChildren<UITextInput>(true))registry.Remove(input);
                Object.DestroyImmediate(menu._cameraMovementPackageExportMenu);
            }
            field.SetValue(null,options);CameraPlugin.movement=movement;keyField.SetValue(null,key);Object.DestroyImmediate(owner);data=null;
        }
    }
}
