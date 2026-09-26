using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ChroMapper_CameraMovement;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.UserInterface;
using HarmonyLib;
using UnityEngine;
using Object=UnityEngine.Object;
using CameraPlugin=ChroMapper_CameraMovement.Plugin;

internal static class MovementPlayerUiChecks
{
    private static readonly List<string> calls=new List<string>();
    private static bool Save(MethodBase __originalMethod){calls.Add(__originalMethod.DeclaringType.Name);return false;}
    private static bool Reload(){calls.Add("Reload");return false;}
    internal static void Run(Action<bool,string> check,CanvasGroup canvas)
    {
        const BindingFlags flags=BindingFlags.Static|BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        var optionField=typeof(Options).GetField("instance",flags);var savedOptions=optionField.GetValue(null);
        var savedPlayer=CameraMovementController.movementPlayerOptions;var savedMovement=CameraPlugin.movement;var savedUi=UI._movementPlayerUI;
        var savedPlace=CameraMovementController.playersPlace;
        var keyField=typeof(UI).GetField("<keyDisable>k__BackingField",flags);var savedKey=keyField.GetValue(null);
        var owner=new GameObject("Owned Movement UI controller");owner.SetActive(false);
        var place=new GameObject("Owned PlayersPlace");
        var menu=new MovementPlayerUI();var harmony=new Harmony("CameraMovement.Tests.MovementUI");
        void Assert(bool ok,string message)=>check(ok,"Movement UI: "+message);
        void Click(string name)=>menu._movementPlayerMenu.GetComponentsInChildren<UIButton>(true).Single(b=>b.name==name).Button.onClick.Invoke();
        try
        {
            optionField.SetValue(null,new Options {mappingDisable=false,cameraMovementEnable=true,saberFileName="default.saber"});
            CameraPlugin.movement=owner.AddComponent<CameraMovementController>();CameraPlugin.movement.playersPlaceDefault=5;
            CameraMovementController.playersPlace=place;UI._movementPlayerUI=menu;
            CameraMovementController.movementPlayerOptions=new MovementPlayerOptions {movementFileName="before.mvrec",saberFileName="before.saber",playersPlaceOffset=3,saberEnabled=true};
            menu.AddMenu(canvas);menu.settingBackup();menu._movementPlayerMenu.SetActive(true);
            harmony.Patch(typeof(MovementPlayerOptions).GetMethod("SettingSave"),new HarmonyMethod(typeof(MovementPlayerUiChecks).GetMethod(nameof(Save),flags)));
            harmony.Patch(typeof(Options).GetMethod("SettingSave"),new HarmonyMethod(typeof(MovementPlayerUiChecks).GetMethod(nameof(Save),flags)));
            harmony.Patch(typeof(CameraMovementController).GetMethod("Reload"),new HarmonyMethod(typeof(MovementPlayerUiChecks).GetMethod(nameof(Reload),flags)));
            Assert(menu._movementFileInputText.InputField.text=="before.mvrec"&&menu._saberFileInputText.InputField.text=="before.saber","backup populates fields");
            menu._movementFileInputText.InputField.text="changed.mvrec";menu._saberFileInputText.InputField.text="changed.saber";
            menu._playersPlaceOffsetCheck.InputField.text="8";menu._saberEnabledCheck.isOn=false;
            Assert(CameraMovementController.movementPlayerOptions.movementFileName=="changed.mvrec"&&place.transform.position.y==13,"edit callbacks update draft and place");
            Click("Cancel");
            Assert(CameraMovementController.movementPlayerOptions.movementFileName=="before.mvrec"&&CameraMovementController.movementPlayerOptions.saberFileName=="before.saber"&&
                CameraMovementController.movementPlayerOptions.playersPlaceOffset==3&&place.transform.position.y==8,"ordinary text changes restore via callbacks");
            Assert(!menu._movementPlayerMenu.activeSelf&&!menu._setDefaultSaber&&!menu._setDefaultSaberCheck.isOn,"cancel closes and clears default choice");
            Assert(!CameraMovementController.movementPlayerOptions.saberEnabled,"OBSERVE cancel leaves edited saber enable");
            menu._movementPlayerMenu.SetActive(true);
            CameraMovementController.movementPlayerOptions.movementFileName="model-only.mvrec";Click("Cancel");
            Assert(CameraMovementController.movementPlayerOptions.movementFileName=="model-only.mvrec","OBSERVE unchanged text masks wrong cancel assignment");
            Console.WriteLine("OBSERVE Movement UI Cancel: unchanged text keeps model-only path; Saber Enabled remains edited");
            calls.Clear();Click("Save");
            Assert(string.Join(",",calls)=="MovementPlayerOptions,Options","save order through real button");
            menu._movementPlayerMenu.SetActive(true);menu._saberFileInputText.InputField.text="selected.saber";menu._setDefaultSaberCheck.isOn=true;
            calls.Clear();Click("Open");
            Assert(Options.Instance.saberFileName=="selected.saber"&&string.Join(",",calls)=="Reload","open applies default Saber then reloads once");
            Assert(!menu._movementPlayerMenu.activeSelf&&!menu._setDefaultSaber&&!menu._setDefaultSaberCheck.isOn,"open closes and clears choice");
        }
        finally
        {
            harmony.UnpatchSelf();calls.Clear();
            if(menu._movementPlayerMenu!=null)
            {
                var registry=(IDictionary)typeof(UI).GetField("focusMoveList",flags).GetValue(null);
                foreach(var input in menu._movementPlayerMenu.GetComponentsInChildren<UITextInput>(true))registry.Remove(input);
                Object.DestroyImmediate(menu._movementPlayerMenu);
            }
            optionField.SetValue(null,savedOptions);CameraMovementController.movementPlayerOptions=savedPlayer;CameraMovementController.playersPlace=savedPlace;
            CameraPlugin.movement=savedMovement;UI._movementPlayerUI=savedUi;keyField.SetValue(null,savedKey);
            Object.DestroyImmediate(owner);Object.DestroyImmediate(place);
        }
    }
}
