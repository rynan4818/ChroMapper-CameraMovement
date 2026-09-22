using System;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

static class PreviewRenderingChecks
{
    // Independent RGB reference and varying camera alpha: this fails with the normal RawImage shader.
    public static void Run(Action<bool, string> check, Material display)
    {
        var input = new Texture2D(2, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        var opaque = new Texture2D(2, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        var colors = new[] { new Color(.85f,.15f,.35f,0), new Color(.1f,.7f,.45f,.25f), new Color(.25f,.45f,.95f,.7f), new Color(.68f,.6f,.2f,1) };
        input.SetPixels(colors); input.Apply();
        for (int i=0;i<colors.Length;i++) colors[i].a=1;
        opaque.SetPixels(colors); opaque.Apply();
        var target = new RenderTexture(64, 64, 24); target.Create();
        var camera = new GameObject("Display test camera").AddComponent<Camera>();
        camera.enabled=false; camera.targetTexture=target; camera.cullingMask=1<<5;
        camera.clearFlags=CameraClearFlags.SolidColor; camera.backgroundColor=new Color(.2f,.2f,.2f,1);
        var canvas = new GameObject("Display test canvas",typeof(RectTransform),typeof(Canvas),typeof(CanvasGroup)).GetComponent<Canvas>();
        canvas.gameObject.layer=5; canvas.renderMode=RenderMode.ScreenSpaceCamera; canvas.worldCamera=camera; canvas.planeDistance=1;
        var mask = new GameObject("Display test mask",typeof(RectTransform),typeof(RectMask2D));
        mask.layer=5; mask.transform.SetParent(canvas.transform,false); Stretch((RectTransform)mask.transform);
        mask.GetComponent<RectMask2D>().enabled=false;
        var image = new GameObject("Display test image",typeof(RectTransform),typeof(RawImage)).GetComponent<RawImage>();
        image.gameObject.layer=5; image.transform.SetParent(mask.transform,false); Stretch((RectTransform)image.transform);
        try {
            var reference=Draw(image,opaque,null,camera);
            var broken=Draw(image,input,null,camera);
            check(MaxDifference(reference,broken)>30,"alpha fixture did not reproduce a visible RGB loss");
            var corrected=Draw(image,input,display,camera);
            check(MaxDifference(reference,corrected)<=2,"preview RGB still depends on camera alpha");
            var group=canvas.GetComponent<CanvasGroup>(); group.alpha=.5f;
            var fadedReference=Draw(image,opaque,null,camera);
            var faded=Draw(image,input,display,camera);
            check(MaxDifference(fadedReference,faded)<=2,"opaque preview disabled CanvasGroup fading");
            check(MaxDifference(corrected,faded)>10,"UI fade test was ineffective");
            group.alpha=1;
            ((RectTransform)mask.transform).sizeDelta=new Vector2(-32,0);
            ((RectTransform)image.transform).sizeDelta=new Vector2(32,0);
            mask.GetComponent<RectMask2D>().enabled=true;
            var clippedReference=Draw(image,opaque,null,camera);
            var clipped=Draw(image,input,display,camera);
            check(MaxDifference(clippedReference,clipped)<=2,"opaque preview escaped RectMask2D clipping");
            check(MaxDifference(corrected,clipped)>10,"clipping test did not hide pixels");
        } finally {
            Object.DestroyImmediate(canvas.gameObject); camera.targetTexture=null; Object.DestroyImmediate(camera.gameObject);
            target.Release(); Object.DestroyImmediate(target); Object.DestroyImmediate(input); Object.DestroyImmediate(opaque);
        }
    }
    static void Stretch(RectTransform rect) { rect.anchorMin=Vector2.zero; rect.anchorMax=Vector2.one; rect.offsetMin=rect.offsetMax=Vector2.zero; }
    static Color32[] Draw(RawImage image, Texture texture, Material material, Camera camera) {
        image.texture=texture; image.material=material; Canvas.ForceUpdateCanvases(); camera.Render();
        var saved=RenderTexture.active; RenderTexture.active=camera.targetTexture;
        var pixels=new Texture2D(64,64,TextureFormat.RGB24,false); pixels.ReadPixels(new Rect(0,0,64,64),0,0); pixels.Apply();
        var result=pixels.GetPixels32(); Object.DestroyImmediate(pixels); RenderTexture.active=saved; return result;
    }
    static int MaxDifference(Color32[] a, Color32[] b) {
        int result=0;
        for(int i=0;i<a.Length;i++) result=Math.Max(result,Math.Max(Math.Abs(a[i].r-b[i].r),Math.Max(Math.Abs(a[i].g-b[i].g),Math.Abs(a[i].b-b[i].b))));
        return result;
    }
}
