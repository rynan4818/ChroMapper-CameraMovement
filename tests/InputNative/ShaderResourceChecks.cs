using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ChroMapper_CameraMovement.Util;
using UnityEngine;

internal static class ShaderResourceChecks
{
    public static IEnumerator Run(string[] args)
    {
        int count=0;void Check(bool ok,string message){count++;if(!ok)throw new Exception("Shader resource: "+message);}
        var original=new Dictionary<string,Shader>(AddVRMShaders.Shaders);
        var bundles=new HashSet<int>(AssetBundle.GetAllLoadedAssetBundles().Select(x=>x.GetInstanceID()));
        try
        {
            AddVRMShaders.Initialize("ChroMapper_CameraMovement.Resources.vrmavatar.shaders","UniGLTF/UniUnlit");
            Check(AddVRMShaders.Shaders.ContainsKey("UniGLTF/UniUnlit"),"embedded UniUnlit loaded");
            var shader=AddVRMShaders.Shaders["UniGLTF/UniUnlit"];
            Check(shader!=null,"Shader retained");
            Check(AssetBundle.GetAllLoadedAssetBundles().All(x=>bundles.Contains(x.GetInstanceID())),"temporary shader bundle released");
            int before=AddVRMShaders.Shaders.Count;
            AddVRMShaders.Initialize("ChroMapper_CameraMovement.Resources.vrmavatar.shaders","UniGLTF/UniUnlit");
            Check(AddVRMShaders.Shaders.Count==before&&AddVRMShaders.Shaders["UniGLTF/UniUnlit"]==shader,"repeat initialization retains shader");
            var patch=typeof(AddVRMShaders).Assembly.GetType("ChroMapper_CameraMovement.HarmonyPatches.Shader_FindPatch");
            var prefix=patch.GetMethod("Prefix",BindingFlags.Static|BindingFlags.NonPublic);
            object[] values={null,"UniGLTF/UniUnlit"};
            Check(!(bool)prefix.Invoke(null,values)&&(Shader)values[0]==shader,"shader patch resolves owned shader");
            values=new object[]{shader,"CameraMovement/Test/MissingShader"};
            Check((bool)prefix.Invoke(null,values)&&(Shader)values[0]==shader,"unknown shader falls through");
            bool duplicate=false;
            try{AddVRMShaders.Initialize("ChroMapper_CameraMovement.Resources.vrmavatar.shaders","CameraMovement/Test/ForceLoad");}
            catch(ArgumentException){duplicate=true;}
            Check(duplicate,"duplicate dictionary entry retains existing failure contract");
            Check(AssetBundle.GetAllLoadedAssetBundles().All(x=>bundles.Contains(x.GetInstanceID())),"bundle released after registration failure");
            yield return null;
            Check(shader!=null,"shader survives bundle release and a frame");
            Console.WriteLine("PASS shader resource checks="+count);
        }
        finally
        {
            foreach(var bundle in AssetBundle.GetAllLoadedAssetBundles().ToArray())
                if(!bundles.Contains(bundle.GetInstanceID()))bundle.Unload(false);
            AddVRMShaders.Shaders.Clear();foreach(var item in original)AddVRMShaders.Shaders.Add(item.Key,item.Value);
        }
    }
}

