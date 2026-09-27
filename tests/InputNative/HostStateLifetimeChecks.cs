using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.Controller;
using UnityEngine;
using Object = UnityEngine.Object;

internal static class HostStateLifetimeChecks
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    public static IEnumerator Run(string[] args)
    {
        int count=0; void Check(bool ok,string why) {count++;if(!ok)throw new Exception("Host state: "+why);}
        var all=new List<GameObject>();
        GameObject Go(string name) {var go=new GameObject(name);go.SetActive(false);all.Add(go);return go;}
        GridChild Grid(string name,int order,Vector3 offset)
        {var child=Go(name).AddComponent<GridChild>();child.Order=order;child.LocalOffset=offset;GridOrderController.RegisterChild(child);return child;}
        var saved=typeof(CameraMovementController).GetFields(Flags).Where(f=>f.IsStatic&&!f.IsLiteral&&!f.IsInitOnly).ToDictionary(f=>f,f=>f.GetValue(null));
        var optionField=typeof(Options).GetField("instance",Flags);var options=optionField.GetValue(null);
        bool invert=Settings.Instance.InvertScrollTime;
        CameraMovementController owner=null; BookmarkController bookmarks=null;
        try
        {
            foreach(var field in saved.Keys)field.SetValue(null,null);
            optionField.SetValue(null,new Options {cameraMovementEnable=true,bookmarkWidth=27});
            owner=Go("Owned host state runtime").AddComponent<CameraMovementController>();owner.BeginRuntime();
            void Call(string name,params object[] values)=>typeof(CameraMovementController).GetMethod(name,Flags).Invoke(owner,values);
            var camera=Go("Owned host camera").AddComponent<Camera>();
            int mapping=1<<11,avatar=1<<25,bookmark=1<<26,foreign=1<<28;
            camera.cullingMask=mapping|avatar|bookmark;
            CameraMovementController.cm_MapEditorCamera=camera.gameObject;
            CameraMovementController.SetCameraLayer(camera,11,false); CameraMovementController.SetCameraLayer(camera,25,false);
            CameraMovementController.SetCameraLayer(camera,25,true); CameraMovementController.SetCameraLayer(camera,25,false);
            CameraMovementController.SetCameraLayer(camera,26,true);
            camera.cullingMask=(camera.cullingMask&~bookmark)|foreign;
            Check(camera.cullingMask==foreign,"layer writes preserve unrelated bits");

            string[] names={"eventGridChild","eventLabelChild","bpmChangesChild","eventsGridChild","bpmChangesGridChild",
                "customEventsChild","customEventsLabelsChild","customEventsGridChild"};
            var grids=new List<GridChild>();
            for(int i=0;i<names.Length;i++)
            {
                var child=Grid("Owned "+names[i],i+20,new Vector3(i+1,2,3));grids.Add(child);
                typeof(CameraMovementController).GetField(names[i]).SetValue(owner,child);
                typeof(CameraMovementController).GetField(names[i]+"LocalOffset").SetValue(owner,child.LocalOffset);
            }
            owner.customEventsObject=true;owner.EventBpmOffset(200);owner.EventBpmOffset(12);
            Check(grids.Select((g,i)=>g.LocalOffset==new Vector3(i+13,2,3)).All(x=>x),"offset arithmetic unchanged on repeated updates");
            grids[1].LocalOffset=new Vector3(90,91,92);

            var spectrogram=Grid("Owned spectrum",-1,new Vector3(3.5f,0,0));
            var waveform=Grid("Owned waveform",-1,new Vector3(1.5f,0,0));
            var swapper=Go("Owned side swapper").AddComponent<SpectrogramSideSwapper>();
            typeof(SpectrogramSideSwapper).GetField("spectrogramGridChild",Flags).SetValue(swapper,spectrogram);
            typeof(SpectrogramSideSwapper).GetField("spectrogramChunksChild",Flags).SetValue(swapper,waveform);
            CameraMovementController.spectrogramSideSwapper=swapper;
            owner.spectrogramGridChild=spectrogram;owner.waveformGridChild=waveform;
            owner.spectrogramGridChildLocalOffset=spectrogram.LocalOffset;owner.waveformGridChildLocalOffset=waveform.LocalOffset;
            Call("SetSpectrogramSide",false);owner.WaveFormOffset();
            Check(!swapper.IsNoteSide&&spectrogram.Order==3&&waveform.Order==3,"side swap updates host grid order");
            var place=Go("Owned players place");place.transform.position=new Vector3(1,4,6);
            CameraMovementController.playersPlace=place;owner.playersPlaceDefault=4;
            CameraMovementController.movementPlayerOptions=new MovementPlayerOptions {playersPlaceOffset=2};
            Call("UpdatePlayersPlace");Check(place.transform.position==new Vector3(1,6,6),"player offset uses captured base");
            place.transform.position=new Vector3(7,6,9);
            Call("PrecisionScrollSet",!invert);Check(Settings.Instance.InvertScrollTime!=invert,"scroll direction changes while owned");

            bookmarks=new BookmarkController {bookmarkContainers=new List<BookmarkContainer>()};
            foreach(int width in new[]{8,9})
            {
                var go=Go("Owned bookmark width");var rect=go.AddComponent<RectTransform>();rect.sizeDelta=new Vector2(width,5);
                bookmarks.bookmarkContainers.Add(go.AddComponent<BookmarkContainer>());
            }
            bookmarks.BookmarkWidthChange();
            var first=(RectTransform)bookmarks.bookmarkContainers[0].transform;
            var second=(RectTransform)bookmarks.bookmarkContainers[1].transform;
            Check(first.sizeDelta.x==27&&second.sizeDelta.x==27,"plugin width applied");
            first.sizeDelta=new Vector2(27,20);second.sizeDelta=new Vector2(44,5);
            owner._bookmarkController=bookmarks;
            owner.ShutdownPluginRuntimeState(true);
            Check(camera.cullingMask==(mapping|avatar|foreign),"shutdown restores own layer writes and preserves foreign bit edits");
            Check(grids.Where((g,i)=>i!=1).Select((g,i)=>g!=null).All(x=>x)&&
                grids.Select((g,i)=>i==1||g.LocalOffset==new Vector3(i+1,2,3)).All(x=>x),"all unchanged event offsets restored");
            Check(grids[1].LocalOffset==new Vector3(90,91,92),"later foreign grid offset preserved");
            Check(swapper.IsNoteSide&&spectrogram.Order==-1&&waveform.Order==-1&&
                spectrogram.LocalOffset==new Vector3(3.5f,0,0)&&waveform.LocalOffset==new Vector3(1.5f,0,0),"spectrum side order and offsets restored");
            var registry=(Dictionary<int,List<GridChild>>)typeof(GridOrderController).GetField("allChilds",Flags).GetValue(null);
            Check(registry[-1].Contains(spectrogram)&&registry[-1].Contains(waveform)&&
                (!registry.ContainsKey(3)||!registry[3].Contains(spectrogram)),"grid registry follows restored order");
            Check(place.transform.position==new Vector3(7,4,9),"player Y restored without reverting later X Z");
            Check(Settings.Instance.InvertScrollTime==invert,"scroll preference restored");
            Check(first.sizeDelta==new Vector2(8,20)&&second.sizeDelta==new Vector2(44,5),"bookmark width restoration preserves height and foreign width");
            owner.EventBpmOffset(500);owner.WaveFormOffset();owner.ShutdownPluginRuntimeState(true);
            Check(grids[0].LocalOffset==new Vector3(1,2,3),"late events and repeated shutdown cannot rewrite host");
            Check(all.All(go=>go!=null),"host objects remain alive");
            Console.WriteLine("PASS host state lifetime checks="+count);
        }
        finally
        {
            owner?.ShutdownPluginRuntimeState(true);bookmarks?.OnDestroy();
            foreach(var go in all)if(go!=null){var child=go.GetComponent<GridChild>();if(child!=null)GridOrderController.DeregisterChild(child);Object.DestroyImmediate(go);}
            foreach(var item in saved)item.Key.SetValue(null,item.Value);
            optionField.SetValue(null,options);Settings.Instance.InvertScrollTime=invert;
        }
        yield break;
    }
}

