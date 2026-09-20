using UnityEngine;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.Controller;

namespace ChroMapper_CameraMovement.UserInterface
{
    public partial class SettingMenuUI
    {
        public GameObject _scriptMapperMenu;
        private TMPro.TextMeshProUGUI scriptMapperStatus;
        private TMPro.TextMeshProUGUI scriptMapperDetails;
        public void UpdateScriptMapperStatus()
        {
            UpdateErrorNotification();
            if(_scriptMapperMenu==null||!_scriptMapperMenu.activeSelf)return;
            scriptMapperStatus.text=ScriptMapperController.Instance.Status;
        }
        private void AddScriptMapperMenu(CanvasGroup canvas)
        {
            _scriptMapperMenu=UI.SetMenu(new GameObject("ScriptMapper Settings"),canvas,()=>{},540,340,-55,-20);
            UI.AddLabel(_scriptMapperMenu.transform,"Title","ScriptMapper",new Vector2(0,-16),500);
            var engine=UI.AddCheckbox(_scriptMapperMenu.transform,"CSharp","Use C# (Off: Python)",Options.Instance.scriptMapperCSharp,v=>{Options.Instance.scriptMapperCSharp=v;ScriptMapperController.Instance.InvalidatePreview();Options.Instance.SettingSave();});
            UI.MoveTransform(engine.Item3.transform,25,20,0,1,20,-48,0,0.5f);UI.MoveTransform(engine.Item1,420,20,0,1,55,-48,0,0.5f);
            var auto=UI.AddCheckbox(_scriptMapperMenu.transform,"Auto Preview","Auto Preview on Edit (C# only)",Options.Instance.scriptMapperAutoPreview,v=>{Options.Instance.scriptMapperAutoPreview=v;ScriptMapperController.Instance.InvalidatePreview();Options.Instance.SettingSave();});
            UI.MoveTransform(auto.Item3.transform,25,20,0,1,20,-75,0,0.5f);UI.MoveTransform(auto.Item1,420,20,0,1,55,-75,0,0.5f);
            var playing=UI.AddCheckbox(_scriptMapperMenu.transform,"While Playing","Apply During Playback (Off: Apply on Stop)",Options.Instance.scriptMapperApplyWhilePlaying,v=>{Options.Instance.scriptMapperApplyWhilePlaying=v;ScriptMapperController.Instance.NotifyChanged();Options.Instance.SettingSave();});
            UI.MoveTransform(playing.Item3.transform,25,20,0,1,20,-102,0,0.5f);UI.MoveTransform(playing.Item1,460,20,0,1,55,-102,0,0.5f);
            var warnings=UI.AddCheckbox(_scriptMapperMenu.transform,"Warning Notifications","Show Warning Notifications",Options.Instance.scriptMapperShowWarnings,v=>{Options.Instance.scriptMapperShowWarnings=v;Options.Instance.SettingSave();});
            UI.MoveTransform(warnings.Item3.transform,25,20,0,1,20,-130,0,0.5f);UI.MoveTransform(warnings.Item1,420,20,0,1,55,-130,0,0.5f);
            var delay=UI.AddTextInput(_scriptMapperMenu.transform,"Delay","Preview Delay (ms)",Options.Instance.scriptMapperDebounceMs.ToString(),v=>{if(int.TryParse(v,out int ms)){Options.Instance.scriptMapperDebounceMs=Mathf.Clamp(ms,100,1500);Options.Instance.SettingSave();}});
            UI.MoveTransform(delay.Item1,130,22,0,1,20,-160,0,0.5f);UI.MoveTransform(delay.Item3.transform,80,22,0,1,165,-160,0,0.5f);
            var python=UI.AddTextInput(_scriptMapperMenu.transform,"Python executable","Python EXE",Options.Instance.scriptMapperExe,v=>{if(!string.IsNullOrWhiteSpace(v)){Options.Instance.scriptMapperExe=v;Options.Instance.SettingSave();}});
            UI.MoveTransform(python.Item1,110,22,0,1,20,-188,0,0.5f);UI.MoveTransform(python.Item3.transform,340,22,0,1,140,-188,0,0.5f);
            scriptMapperStatus=UI.AddLabel(_scriptMapperMenu.transform,"Status","Ready",new Vector2(0,-222),500,40).Item2;
            scriptMapperDetails=UI.AddLabel(_scriptMapperMenu.transform,"Details","Auto Preview does not save files. Press F3 to save and generate.",new Vector2(0,-265),500,44).Item2;
            scriptMapperDetails.fontSize=12;
            scriptMapperDetails.overflowMode=TMPro.TextOverflowModes.Ellipsis;
            scriptMapperStatus.overflowMode=TMPro.TextOverflowModes.Ellipsis;
            var run=UI.AddButton(_scriptMapperMenu.transform,"Generate","Generate & Save",()=>ScriptMapperController.Instance.ScriptMapperRun());UI.MoveTransform(run.transform,130,25,0,1,20,-308,0,0.5f);
            var log=UI.AddButton(_scriptMapperMenu.transform,"Diagnostics","Log",()=>{ShowDiagnostics();});UI.MoveTransform(log.transform,70,25,0,1,160,-308,0,0.5f);
            var jump=UI.AddButton(_scriptMapperMenu.transform,"Error Location","Go to Issue",()=>{var grid=ScriptMapperController.Instance.DiagnosticGrid;if(grid.HasValue)ChroMapper_CameraMovement.Component.CameraMovementController.atsc.MoveToJsonTime((float)grid.Value);});UI.MoveTransform(jump.transform,100,25,0,1,240,-308,0,0.5f);
            var close=UI.AddButton(_scriptMapperMenu.transform,"Close","Close",()=>UI.HideMenu(_scriptMapperMenu));UI.MoveTransform(close.transform,80,25,0,1,440,-308,0,0.5f);
            var open=UI.AddButton(_cameraMovementSettingMenu.transform,"ScriptMapper Settings","ScriptMapper Settings",()=>{UI.HideMenu(_cameraMovementSettingMenu,false);_scriptMapperMenu.SetActive(true);UI.KeyDisableCheck();});UI.MoveTransform(open.transform,180,25,0,1,190,-250);
            _scriptMapperMenu.SetActive(false);
            CreateDiagnostics(canvas);
        }

        public GameObject _scriptMapperErrorNotice, _scriptMapperDiagnostics;
        private TMPro.TextMeshProUGUI errorNoticeText, errorNoticeLocation, diagnosticText;
        private UnityEngine.UI.Button errorNoticeJump;
        private UnityEngine.UI.ScrollRect diagnosticScroll;
        private int shownErrorVersion, shownWarningVersion;
        private bool warningNotificationsEnabled;
        private UIButton noticeDetails;
        private void UpdateErrorNotification()
        {
            var controller=ScriptMapperController.Instance;
            if(_scriptMapperErrorNotice==null)return;
            bool warning=controller.ShowWarningNotification;
            bool newlyEnabled=Options.Instance.scriptMapperShowWarnings&&!warningNotificationsEnabled;
            warningNotificationsEnabled=Options.Instance.scriptMapperShowWarnings;
            if(!controller.HasError&&!warning){_scriptMapperErrorNotice.SetActive(false);return;}
            var grid=controller.DiagnosticGrid;
            bool located=grid.HasValue && !double.IsNaN(grid.Value) && !double.IsInfinity(grid.Value) && System.Math.Abs(grid.Value)<=float.MaxValue;
            errorNoticeJump.interactable=located;
            errorNoticeLocation.text=located?BookmarkErrorLocation(grid.Value,controller.HasError?controller.ErrorBookmarkCommand:controller.WarningCommand):"Bookmark location unknown";
            if(controller.HasError){if(shownErrorVersion==controller.ErrorVersion)return;shownErrorVersion=controller.ErrorVersion;}
            else {if(shownWarningVersion==controller.WarningVersion&&!newlyEnabled)return;shownWarningVersion=controller.WarningVersion;}
            errorNoticeText.color=controller.HasError?new Color(1,0.65f,0.6f):new Color(1,0.85f,0.3f);
            errorNoticeText.text=controller.HasError?controller.ErrorSummary:controller.WarningSummary;
            noticeDetails.SetText(controller.HasError?"Error Details":"Warning Details");
            _scriptMapperErrorNotice.SetActive(true);
            _scriptMapperErrorNotice.transform.SetAsLastSibling();
        }
        private static string BookmarkErrorLocation(double beat,string command)
        {
            // Match the editor's container order, not the expanded ScriptMapper command index.
            var containers=Plugin.movement?._bookmarkController?.bookmarkContainers;
            int? number=null;
            if(containers!=null && command!=null) {
                for(int i=0;i<containers.Count;i++) {
                    var data=containers[i].Data;
                    if(data.JsonTime==(float)beat && data.Name==command) {
                        if(number.HasValue){number=null;break;} // Duplicate commands cannot be uniquely identified.
                        number=i+1;
                    }
                }
            }
            return "Bookmark No."+(number.HasValue?number.Value.ToString():"Unknown")+" / BEAT "+beat.ToString("0.0000",System.Globalization.CultureInfo.InvariantCulture);
        }
        private void ShowDiagnostics()
        {
            var controller=ScriptMapperController.Instance;
            diagnosticText.text=controller.HasError?controller.ErrorDetails:(controller.HasWarnings?controller.WarningDetails:controller.LastLog);
            if(string.IsNullOrEmpty(diagnosticText.text))diagnosticText.text="No log available.";
            _scriptMapperDiagnostics.SetActive(true);
            _scriptMapperDiagnostics.transform.SetAsLastSibling();
            Canvas.ForceUpdateCanvases();diagnosticScroll.verticalNormalizedPosition=1;
            UI.KeyDisableCheck();
        }
        private void CreateDiagnostics(CanvasGroup canvas)
        {
            _scriptMapperErrorNotice=UI.SetMenu(new GameObject("ScriptMapper Error"),canvas,()=>{},510,115,-55,-20);
            errorNoticeText=UI.AddLabel(_scriptMapperErrorNotice.transform,"Error","",new Vector2(0,-25),470,40).Item2;
            errorNoticeText.fontSize=13;errorNoticeText.color=new Color(1,0.65f,0.6f);
            errorNoticeText.richText=false;errorNoticeText.overflowMode=TMPro.TextOverflowModes.Ellipsis;
            errorNoticeLocation=UI.AddLabel(_scriptMapperErrorNotice.transform,"Location","",new Vector2(0,-59),470,22).Item2;
            errorNoticeLocation.fontSize=13;
            var jumpToError=UI.AddButton(_scriptMapperErrorNotice.transform,"Jump to error","Go to Bookmark",()=>{var grid=ScriptMapperController.Instance.DiagnosticGrid;if(grid.HasValue)ChroMapper_CameraMovement.Component.CameraMovementController.atsc.MoveToJsonTime((float)grid.Value);});
            UI.MoveTransform(jumpToError.transform,145,24,0,1,182,-92,0,0.5f);
            errorNoticeJump=jumpToError.Button;
            errorNoticeJump.interactable=false;
            var details=UI.AddButton(_scriptMapperErrorNotice.transform,"Details","Error Details",ShowDiagnostics);noticeDetails=details;
            UI.MoveTransform(details.transform,130,24,0,1,20,-92,0,0.5f);
            var dismiss=UI.AddButton(_scriptMapperErrorNotice.transform,"Dismiss","Dismiss",()=>_scriptMapperErrorNotice.SetActive(false));
            UI.MoveTransform(dismiss.transform,130,24,0,1,355,-92,0,0.5f);
            _scriptMapperErrorNotice.SetActive(false);

            _scriptMapperDiagnostics=UI.SetMenu(new GameObject("ScriptMapper Diagnostics"),canvas,()=>{},600,430,-55,-20);
            UI.AddLabel(_scriptMapperDiagnostics.transform,"Title","ScriptMapper Log",new Vector2(0,-20),550,26);
            var viewport=new GameObject("Log viewport",typeof(RectTransform),typeof(UnityEngine.UI.Image),typeof(UnityEngine.UI.RectMask2D));
            viewport.transform.SetParent(_scriptMapperDiagnostics.transform,false);
            UI.MoveTransform(viewport.transform,550,315,0,1,20,-42,0,1);
            viewport.GetComponent<UnityEngine.UI.Image>().color=new Color(0.12f,0.12f,0.12f,1);
            var label=UI.AddLabel(viewport.transform,"Diagnostic text","",TMPro.TextAlignmentOptions.TopLeft,12);
            diagnosticText=label.Item2;diagnosticText.richText=false;diagnosticText.enableWordWrapping=true;
            UI.MoveTransform(label.Item1,530,315,0,1,8,-8,0,1);
            var fitter=label.Item1.gameObject.AddComponent<UnityEngine.UI.ContentSizeFitter>();
            fitter.verticalFit=UnityEngine.UI.ContentSizeFitter.FitMode.PreferredSize;
            diagnosticScroll=viewport.AddComponent<UnityEngine.UI.ScrollRect>();
            diagnosticScroll.viewport=(RectTransform)viewport.transform;diagnosticScroll.content=label.Item1;
            diagnosticScroll.horizontal=false;diagnosticScroll.vertical=true;
            diagnosticScroll.movementType=UnityEngine.UI.ScrollRect.MovementType.Clamped;diagnosticScroll.scrollSensitivity=25;
            UI.AddLabel(_scriptMapperDiagnostics.transform,"Hint","Use the mouse wheel over the log to scroll.",new Vector2(0,-371),550,20).Item2.fontSize=11;
            var copy=UI.AddButton(_scriptMapperDiagnostics.transform,"Copy","Copy Details",()=>GUIUtility.systemCopyBuffer=diagnosticText.text);
            UI.MoveTransform(copy.transform,150,26,0,1,20,-405,0,0.5f);
            var jump=UI.AddButton(_scriptMapperDiagnostics.transform,"Jump","Go to Bookmark",()=>{var grid=ScriptMapperController.Instance.DiagnosticGrid;if(grid.HasValue)ChroMapper_CameraMovement.Component.CameraMovementController.atsc.MoveToJsonTime((float)grid.Value);});
            UI.MoveTransform(jump.transform,150,26,0,1,190,-405,0,0.5f);
            var close=UI.AddButton(_scriptMapperDiagnostics.transform,"Close","Close",()=>UI.HideMenu(_scriptMapperDiagnostics));
            UI.MoveTransform(close.transform,100,26,0,1,475,-405,0,0.5f);
            _scriptMapperDiagnostics.SetActive(false);
        }
    }
}
