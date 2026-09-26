using System;
using System.Collections.Generic;
using System.Reflection;
using System.Linq;
using Beatmap.Base;
using Beatmap.Base.Customs;
using ChroMapper_CameraMovement.Controller;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Configuration;
using UnityEngine;
using TMPro;

class Program
{
 static int checks;
 static void Check(bool value, string message) { if(!value) throw new Exception(message); checks++; }
 static void Set(object obj, string name, object value) => obj.GetType().GetField(name, BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic).SetValue(obj,value);
 static T Component<T>(string name) where T: UnityEngine.Component {var go=new GameObject(name);go.SetActive(false);return go.AddComponent<T>();}
 static int Main(string[] args)
 {
  try { Run(); Console.WriteLine("PASS bookmark native checks="+checks); return 0; }
  catch(Exception e) { Console.WriteLine(e); return 1; }
 }
 static void Run()
 {
  Settings.Instance.MapVersion=2; Settings.Instance.BookmarkTooltipTimeInfo=false;
  var song=Component<BeatSaberSongContainer>("Test song");
  typeof(BeatSaberSongContainer).GetField("<Instance>k__BackingField",BindingFlags.NonPublic|BindingFlags.Static).SetValue(null,song);
  song.Info=Beatmap.Info.V2Info.GetFromJson(SimpleJSON.JSON.Parse("{\"_version\":\"2.1.0\",\"_beatsPerMinute\":120,\"_difficultyBeatmapSets\":[]}"));
  song.Map=Beatmap.V2.V2Difficulty.GetFromJson(SimpleJSON.JSON.Parse("{\"_version\":\"2.0.0\",\"_notes\":[],\"_obstacles\":[],\"_events\":[],\"_customData\":{\"_BPMChanges\":[{\"_time\":8,\"_BPM\":240}]}}"),"isolated.dat");
  song.Map.BpmEvents.Clear();song.Map.BpmEvents.Add(new Beatmap.Base.BaseBpmEvent(8,240));
  song.Map.ValidateBpmEventsAndObjectTimes(120);
  song.LoadedSong=AudioClip.Create("test",48000*60,1,48000,false);
  var manager=Component<BookmarkManager>("Manager");
  manager.Atsc=Component<AudioTimeSyncController>("Time"); manager.Atsc.MapInfo=song.Info;
  var timeline=new GameObject("Timeline",typeof(RectTransform)).GetComponent<RectTransform>();timeline.sizeDelta=new Vector2(1000,50);Set(manager,"timelineCanvas",timeline);
  var rendering=Component<BookmarkRenderingController>("Rendering");
  var containers=new List<BookmarkContainer>();
  foreach(var beat in new[]{4f,8f,12f}) {
   var data=Beatmap.V2.Customs.V2Bookmark.GetFromJson(SimpleJSON.JSON.Parse("{\"_time\":"+beat+",\"_name\":\"center\",\"_color\":[0,1,1,1]}"));
   var go=new GameObject("Bookmark",typeof(RectTransform));go.SetActive(false);go.AddComponent<UnityEngine.UI.Image>();go.AddComponent<Tooltip>();
   var container=go.AddComponent<BookmarkContainer>(); container.Init(manager,data);containers.Add(container);
  }
  Set(manager,"bookmarkContainers",containers);song.Map.Bookmarks=containers.Select(x=>x.Data).ToList();
  int updates=0;manager.BookmarksUpdated+=()=>updates++;
  var target=containers[0]; var next=containers[1]; var originalColor=target.Data.Color;var originalName=target.Data.Name;
  var controller=new BookmarkController {bookmarkManager=manager,bookmarkRenderingController=rendering,bookmarkContainers=containers};
  BookmarkMoveHistoryChecks.Run(Check,controller);
  BookmarkLineChecks.Run(Check);
  foreach(float invalid in new[]{-1f,float.NaN,float.PositiveInfinity,float.NegativeInfinity})
   Check(!controller.MoveBookmark(target,invalid,out var error)&&!string.IsNullOrEmpty(error)&&target.Data.JsonTime==4,"Invalid input changed bookmark");
  var actionType=typeof(BookmarkController).Assembly.GetType("ChroMapper_CameraMovement.Controller.BookmarkMoveAction");
  var action=(BeatmapAction)Activator.CreateInstance(actionType,new object[]{manager,rendering,song.Map,target.Data,4f,16f});
  action.Redo(null);
  Check(target.Data.JsonTime==16 && containers[2]==target && song.Map.Bookmarks[2]==target.Data,"Move order/map reference");
  Check(target.Data.SongBpmTime==12,"BPM conversion across 120 to 240 BPM");
  Check(Math.Abs(((RectTransform)target.transform).anchoredPosition.x-980f/120*target.Data.SongBpmTime)<0.001f,"Timeline position");
  Check(target.Data.Color==originalColor&&target.Data.Name==originalName,"Name/color preserved");
  action.Undo(null);Check(target.Data.JsonTime==4&&containers[0]==target&&updates==2,"Undo and events");
  action.Redo(null);Check(target.Data.JsonTime==16&&updates==3,"Redo and events");
  action.Undo(null);
  var equal=(BeatmapAction)Activator.CreateInstance(actionType,new object[]{manager,rendering,song.Map,target.Data,4f,8f});equal.Redo(null);
  Check(containers[0]==target&&containers[1]==next,"Stable order at equal beat");
  var fromEqual=(BeatmapAction)Activator.CreateInstance(actionType,new object[]{manager,rendering,song.Map,target.Data,8f,20f});
  fromEqual.Redo(null);fromEqual.Undo(null);
  Check(containers[0]==target&&containers[1]==next,"Undo restores equal-beat order"); equal.Undo(null);
  song.Map.Bookmarks.Remove(target.Data);int oldUpdates=updates;action.Redo(null);Check(target.Data.JsonTime==4&&updates==oldUpdates,"Deleted target remains deleted");song.Map.Bookmarks.Add(target.Data);
  var map=song.Map;song.Map=null;action.Redo(null);Check(target.Data.JsonTime==4&&updates==oldUpdates,"Other difficulty remains untouched");song.Map=map;
  // Exercise the real TMP labels, using the same formatter and target-switch path as production.
  typeof(Options).GetField("instance",BindingFlags.NonPublic|BindingFlags.Static).SetValue(null,new Options());
  var lines=Component<BookmarkLinesController>("Lines");lines.bookmarkContainers=containers;
  foreach(var container in containers) lines.bookmarkTexts.Add(container,(Component<TextMeshProUGUI>("Label"),true));
  lines.SetEditTarget(target);
  Check(lines.bookmarkTexts[target].Item1.text.Contains("#BCEFFF50")&&!lines.bookmarkTexts[target].Item1.text.Contains("[EDIT]"),"Selected 3D label");
  Check(lines.bookmarkTexts[target].Item1.text.Contains("#00FFFF50"),"Original color indicator");
  lines.SetEditTarget(next);
  Check(!lines.bookmarkTexts[target].Item1.text.Contains("#BCEFFF50")&&lines.bookmarkTexts[next].Item1.text.Contains("#BCEFFF50"),"Switch highlight");
  lines.SetEditTarget(null);Check(!lines.bookmarkTexts[next].Item1.text.Contains("#BCEFFF50"),"Clear highlight");
  Check(target.Data.Name==originalName&&target.Data.Color==originalColor,"Highlight leaves data unchanged");
  lines.SetMovePreview(target,12);
  Check(target.Data.JsonTime==4 && lines.bookmarkTexts[target].Item1.transform.localPosition.y==12*EditorScaleController.EditorScale,"Preview follows song beat without editing data");
  var blink=typeof(BookmarkLinesController).GetMethod("UpdateMoveBlink",BindingFlags.Instance|BindingFlags.NonPublic);
  blink.Invoke(lines,new object[]{0.1f});Check(lines.bookmarkTexts[target].Item1.alpha==1,"Blink bright phase");
  blink.Invoke(lines,new object[]{0.6f});Check(lines.bookmarkTexts[target].Item1.alpha==0.25f,"Blink dim phase at stationary cursor");
  lines.SetMovePreview(null,0);
  Check(lines.bookmarkTexts[target].Item1.alpha==1&&lines.bookmarkTexts[target].Item1.transform.localPosition.y==target.Data.SongBpmTime*EditorScaleController.EditorScale,"Cancel restores position and alpha");
  var menu=new ChroMapper_CameraMovement.UserInterface.BookmarkMenuUI();
  var movement=Component<CameraMovementController>("Movement");movement._bookmarkController=controller;
  controller.atsc=manager.Atsc;controller.bookmarkLinesController=lines;
  menu.movementController=movement;menu._cameraMovementBookmarkMenu=new GameObject("Bookmark menu",typeof(RectTransform));
  menu._bookmarkMoveMenu=new GameObject("Move menu");menu._bookmarkMoveMenu.SetActive(false);
  menu.currentBookmarkLabelText=Component<TextMeshProUGUI>("Current");menu.bookmarkMenuInputLabel=Component<TextMeshProUGUI>("Number");
  ChroMapper_CameraMovement.UserInterface.UI._bookmarkMenuUI=menu;
  Options.Instance.cameraMovementEnable=true;Options.Instance.bookmarkEdit=true;
  // Simulate cursor values delivered by the host wheel. The snap increment is not reimplemented.
  Set(manager.Atsc,"currentSongBpmTime",12f);Set(manager.Atsc,"currentJsonTime",16f);
  Set(menu,"moveTarget",target);Set(menu,"moveMap",map);menu._bookmarkMoveMenu.SetActive(true);
  controller.BookMarkUpdate();
  Check(menu.currentBookmarkNo==1&&menu.UpdateMove()==target,"Move target stays fixed when cursor crosses another bookmark");
  Check(lines.bookmarkTexts[target].Item1.transform.localPosition.y==12*EditorScaleController.EditorScale&&target.Data.JsonTime==4,"Session previews cursor across BPM change");
  menu.CancelMove();Check(!menu._bookmarkMoveMenu.activeSelf&&target.Data.JsonTime==4,"Cancel closes small menu without commit");
  controller.BookMarkUpdate();Check(menu.currentBookmarkNo==3,"Normal selection resumes after Cancel");
  Set(menu,"moveTarget",target);Set(menu,"moveMap",map);menu._bookmarkMoveMenu.SetActive(true);
  song.Map=null;Check(menu.UpdateMove()==null&&!menu._bookmarkMoveMenu.activeSelf,"Difficulty change cancels Move");song.Map=map;
  Set(menu,"moveTarget",target);Set(menu,"moveMap",map);menu._bookmarkMoveMenu.SetActive(true);
  menu._cameraMovementBookmarkMenu.SetActive(false);
  Check(menu.UpdateMove()==null&&!menu._bookmarkMoveMenu.activeSelf,"Closing bookmark menu cancels Move");

 }
}
