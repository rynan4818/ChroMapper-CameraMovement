using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using ChroMapper_CameraMovement.Controller;
using Newtonsoft.Json.Linq;
using Export=ChroMapper_CameraMovement.Controller.PackageExportController;

internal static class PackageExportChecks
{
    public static IEnumerator Run(string[] args)
    {
        int count=0;void Check(bool ok,string why){count++;if(!ok)throw new Exception("Package: "+why);}
        var controller=new Export();string area=Path.Combine(args[0],"owned-package-fixtures");Directory.CreateDirectory(area);
        string script=Path.Combine(area,"source-camera.json");
        const string source="{\"metadata\":{\"old\":1},\"mapId\":\"old\",\"hash\":\"old\",\"songScriptAuthor\":\"old\",\"cameraScriptAuthor\":\"old\",\"cameraScriptAuthorName\":\"old\",\"songName\":\"legacy retained\",\"Movements\":[{\"StartPos\":{\"x\":1},\"Duration\":2.5}],\"custom\":{\"keep\":[1,true,\"x\"]}}";
        File.WriteAllText(script,source);var original=JObject.Parse(source);
        var form=new Export.PackageExportFormData {ScriptPath=script,SourceDirectory=area,OriginalFileName="source-camera.json",MapId="a0f21",Hash="ABC",CameraScriptAuthorName="Camera Author",SongName="Song:Name",SongSubName="Sub",SongAuthorName="Song Author",LevelAuthorName="Map Author",Bpm="120",Duration="88.125",AvatarHeight="170.5",Description="line1\nline2"};
        Check(!controller.TryCreateRequest(null,out _,out var error)&&error.Length>0,"null form rejected");
        Check(controller.TryCreateRequest(form,out var request,out error)&&error==""&&request.Bpm==120&&request.Duration==88.125&&request.AvatarHeight==170.5,"typed metadata request");
        Check(controller.GetRenamePreview(form)=="a0f21_Song_Name_Map Author","default sanitized name");
        var directories=new HashSet<string>();
        foreach(var mode in new[]{Export.PackagingFolderKeepOriginalJson,Export.PackagingFlatRenameJson,Export.PackagingFolderSongScriptJson})
        {
            form.PackagingMode=mode;controller.TryCreateRequest(form,out request,out error);
            string relative=mode==Export.PackagingFlatRenameJson?"a0f21_Song_Name_Map Author.json":"a0f21_Song_Name_Map Author/"+(mode==Export.PackagingFolderSongScriptJson?"SongScript.json":"source-camera.json");
            Check(controller.GetPreviewPath(form)==relative,"preview path "+mode);
            string directory=controller.ExportToDirectory(request,area);directories.Add(directory);
            string output=Path.Combine(directory,relative.Replace('/',Path.DirectorySeparatorChar));
            Check(File.Exists(output)&&Directory.GetFiles(directory,"*",SearchOption.AllDirectories).Length==1,"one JSON at planned path "+mode);
            var bytes=File.ReadAllBytes(output);Check(bytes.Take(3).SequenceEqual(new byte[]{239,187,191}),"UTF8 BOM compatibility "+mode);
            var json=JObject.Parse(File.ReadAllText(output));
            Check(json.Properties().First().Name=="metadata"&&(string)json["metadata"]["cameraScriptAuthorName"]=="Camera Author"&&(double)json["metadata"]["bpm"]==120&&(double)json["metadata"]["duration"]==88.125&&(double)json["metadata"]["avatarHeight"]==170.5,"metadata fields and order "+mode);
            Check(JToken.DeepEquals(json["Movements"],original["Movements"])&&JToken.DeepEquals(json["custom"],original["custom"])&&(string)json["songName"]=="legacy retained","movement and unknown data preserved "+mode);
            Check(json["mapId"]==null&&json["hash"]==null&&json["songScriptAuthor"]==null&&json["cameraScriptAuthor"]==null&&json["cameraScriptAuthorName"]==null&&json["metadata"]["old"]==null,"legacy metadata removed "+mode);
            string zip=Path.Combine(area,mode+".zip");File.WriteAllText(zip,"old output");controller.ExportToZip(request,zip);
            using(var archive=ZipFile.OpenRead(zip))
            {
                Check(archive.Entries.Count==1&&archive.Entries[0].FullName==relative,"zip path "+mode);
                using(var stream=archive.Entries[0].Open())using(var memory=new MemoryStream()){stream.CopyTo(memory);Check(memory.ToArray().SequenceEqual(bytes),"zip JSON bytes equal folder "+mode);}
            }
        }
        Check(directories.Count==3&&File.ReadAllText(script)==source,"distinct output directories and source untouched");
        form.NamingMode="Custom";form.CustomFormat="{MapId}_{SongName}_{Bpm}_{FileName}_{Unknown}";
        Check(controller.GetRenamePreview(form)=="a0f21_Song_Name_120_source-camera.json_{Unknown}","custom tags and unknown tag retained");
        Check(controller.GetDefaultZipFileName(form)=="a0f21_Song_Name_120_source-camera.json_{Unknown}.zip","zip file name");
        form.MapId=" A0F21 ";form.CameraScriptAuthorName=" Camera Author ";form.AvatarHeight="";controller.TryCreateRequest(form,out request,out error);
        Check(request.MapId=="a0f21"&&request.CameraScriptAuthorName=="Camera Author"&&!request.AvatarHeight.HasValue,"request trim normalize optional height");
        Check(controller.GetRenamePreview(form).StartsWith("a0f21_Song_Name_120_"),"preview uses normalized request values");
        form.Bpm="bad";Check(!controller.TryCreateRequest(form,out _,out error)&&error.Contains("BPM"),"invalid BPM rejected");
        form.Bpm="120";form.Duration="bad";Check(!controller.TryCreateRequest(form,out _,out error)&&error.Contains("Duration"),"invalid duration rejected");
        form.Duration="0";form.AvatarHeight="bad";Check(!controller.TryCreateRequest(form,out _,out error)&&error.Contains("AvatarHeight"),"invalid height rejected");
        form.AvatarHeight="";form.Bpm="NaN";Check(!controller.TryCreateRequest(form,out _,out error),"nonfinite BPM rejected");
        form.Bpm="120";form.NamingMode="Custom";form.CustomFormat="..";
        Check(controller.GetRenamePreview(form)=="unnamed","dot-dot folder name replaced");
        string invalid=Path.Combine(area,"invalid.json");File.WriteAllText(invalid,"{");request.ScriptPath=invalid;
        string preserved=Path.Combine(area,"preserved.zip");File.WriteAllText(preserved,"keep me");bool failed=false;
        try{controller.ExportToZip(request,preserved);}catch(Newtonsoft.Json.JsonReaderException){failed=true;}
        Check(failed&&File.ReadAllText(preserved)=="keep me","invalid source fails before touching old output");
        form.ScriptPath=Path.Combine(area,"missing.json");Check(!controller.TryCreateRequest(form,out _,out error),"missing source rejected");
        var plan=PackageExportPlan.Create(request,source);
        string writeFailure=Path.Combine(area,"write-failure.zip");File.WriteAllText(writeFailure,"keep old");failed=false;
        try {PackageExportWriter.WriteZip(plan,writeFailure,stream=>{var b=Encoding.UTF8.GetBytes("partial");stream.Write(b,0,b.Length);throw new IOException("owned writer failure");});}
        catch(IOException){failed=true;}
        Check(failed&&File.ReadAllText(writeFailure)=="keep old","write failure preserves old ZIP");
        string folderFailure=Path.Combine(area,"folder-failure");Directory.CreateDirectory(folderFailure);failed=false;
        try {PackageExportWriter.WriteDirectory(plan,folderFailure,(path,text)=>{File.WriteAllText(path,"partial");throw new IOException("owned writer failure");});}
        catch(IOException){failed=true;}
        Check(failed&&Directory.GetFileSystemEntries(folderFailure).Length==0,"write failure removes partial folder");
        string newZip=Path.Combine(area,"failed-new.zip");failed=false;
        try{PackageExportWriter.WriteZip(plan,newZip,stream=>{stream.WriteByte(1);throw new IOException("owned new-output failure");});}catch(IOException){failed=true;}
        Check(failed&&!File.Exists(newZip),"new failed ZIP is not published");
        using(var locked=new FileStream(writeFailure,FileMode.Open,FileAccess.ReadWrite,FileShare.None))
        {
            failed=false;try{PackageExportWriter.WriteZip(plan,writeFailure);}catch(IOException){failed=true;}
            Check(failed&&locked.Length==8,"locked destination remains intact");
        }
        Check(!Directory.GetFileSystemEntries(area,".cm-*").Any(),"temporary ZIPs are removed after write and commit failures");
        var priorDirectory=Environment.CurrentDirectory;
        try {Environment.CurrentDirectory=area;var relative=PackageExportWriter.WriteDirectory(plan,"relative");Check(!Path.IsPathRooted(relative)&&relative.StartsWith("relative"+Path.DirectorySeparatorChar)&&Directory.Exists(relative),"relative output return contract preserved");}
        finally {Environment.CurrentDirectory=priorDirectory;}
        request.NamingMode=Export.NamingModeCustom;request.CustomFormat="..";plan=PackageExportPlan.Create(request,source);failed=false;
        string safeDirectory=PackageExportWriter.WriteDirectory(plan,folderFailure);
        Check(File.Exists(Path.Combine(safeDirectory,"unnamed","SongScript.json")),"dot-dot export stays within published directory");
        form.ScriptPath=script;form.CustomFormat="valid";form.Bpm="120";form.Duration="0";form.AvatarHeight="";
        foreach(string nonfinite in new[]{"NaN","Infinity","-Infinity"})
        {
            form.Bpm=nonfinite;Check(!controller.TryCreateRequest(form,out _,out error)&&error.Contains("BPM"),"nonfinite BPM: "+nonfinite);form.Bpm="120";
            form.Duration=nonfinite;Check(!controller.TryCreateRequest(form,out _,out error)&&error.Contains("Duration"),"nonfinite duration: "+nonfinite);form.Duration="0";
            form.AvatarHeight=nonfinite;Check(!controller.TryCreateRequest(form,out _,out error)&&error.Contains("AvatarHeight"),"nonfinite height: "+nonfinite);form.AvatarHeight="";
        }
        controller.TryCreateRequest(form,out request,out error);request.Bpm=double.NaN;failed=false;
        try{controller.ExportToZip(request,preserved);}catch(ArgumentException){failed=true;}
        Check(failed&&File.ReadAllText(preserved)=="keep me","direct invalid request preserves output");
        request.Bpm=120;request.ScriptPath=Path.Combine(area,"not-camera.json");File.WriteAllText(request.ScriptPath,"{\"notes\":[]}");failed=false;
        try{controller.ExportToZip(request,preserved);}catch(InvalidDataException){failed=true;}
        Check(failed&&File.ReadAllText(preserved)=="keep me","changed source without Movements cannot be exported");
        form.NamingMode=Export.NamingModeCustom;
        foreach(var pair in new Dictionary<string,string>{{"..","unnamed"},{".","unnamed"},{"CON","_CON"},{"con.json","_con.json"},{"COM1.txt","_COM1.txt"},{"Name. ","Name"},{"A/B","A_B"}})
        {form.CustomFormat=pair.Key;Check(controller.GetRenamePreview(form)==pair.Value,"safe name "+pair.Key);}
        var culture=CultureInfo.CurrentCulture;
        try
        {
            form.CustomFormat="{MapId}_{SongName}_{Bpm}";form.MapId=" A0F21 ";form.SongName=" Song ";form.Bpm="120.00";
            foreach(var locale in new[]{"ja-JP","de-DE","fr-FR"})
            {
                CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo(locale);
                Check(controller.TryCreateRequest(form,out request,out error),"request culture "+locale);
                foreach(var mode in new[]{Export.PackagingFolderKeepOriginalJson,Export.PackagingFlatRenameJson,Export.PackagingFolderSongScriptJson})
                {
                    form.PackagingMode=mode;controller.TryCreateRequest(form,out request,out error);plan=PackageExportPlan.Create(request,source);
                    string planned=plan.FolderName.Length==0?plan.FileName:plan.FolderName+"/"+plan.FileName;
                    Check(controller.GetPreviewPath(form)==planned,"preview matches output "+locale+" "+mode);
                }
            }
        }
        finally{CultureInfo.CurrentCulture=culture;}
        var parseHash=typeof(Export).GetMethod("ExtractHashFromBeatSaverJson",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static);
        foreach(var pair in new Dictionary<string,string>{{"{}",""},{"{\"versions\":[]}",""},{"{\"versions\":[{}, {\"hash\":\" H1 \"}, {\"hash\":\"H2\"}]}"," H1 "},{"{",""},{"{\"versions\":[5, {\"hash\":\"h2\"}]}","h2"}})
            Check((string)parseHash.Invoke(null,new object[]{pair.Key})==pair.Value,"BeatSaver response parse");
        Check(PackageExportNaming.ExtractHexId("AB12 (Song)")=="ab12","leading folder map ID");
        Check(PackageExportNaming.ExtractHexId("Song [ 1A2B ]")=="1a2b","fallback folder map ID");
        Check(PackageExportNaming.NormalizeMapId(" AB12 ")=="ab12","map ID normalization");
        int hashWrites=0,hashStatuses=0,hashErrors=0;
        var fetch=controller.FetchHashCoroutine(" ",_=>hashWrites++,_=>hashStatuses++,_=>hashErrors++);
        Check(!fetch.MoveNext()&&hashWrites==0&&hashStatuses==0&&hashErrors==1,"empty map ID avoids network request");
        Console.WriteLine("PASS package export checks="+count);yield break;
    }
}
