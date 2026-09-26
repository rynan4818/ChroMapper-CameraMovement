using System;
using System.Collections;
using System.Collections.Generic;

internal static class WindowChecks
{
    internal sealed class FakeApi : WindowController.IWindowApi
    {
        public IntPtr Window=new IntPtr(41);
        public WindowController.RECT Rect=new WindowController.RECT {left=-100,top=80,right=1100,bottom=880};
        public int Style=unchecked((int)0xF0CF0000);
        public int Writes,Positions,Flags,Width,Height,X,Y,After;
        public bool Read=true,Move=true;
        public string Title;
        public IntPtr FindWindow(string c,string n) => n=="missing"?IntPtr.Zero:Window;
        public bool GetWindowRect(IntPtr w,out WindowController.RECT r){r=Rect;return Read;}
        public bool SetWindowText(IntPtr w,string t){Title=t;Writes++;return true;}
        public int GetWindowLongPtr(IntPtr w,int i)=>Style;
        public int SetWindowLongPtr(IntPtr w,int i,int s){int old=Style;Style=s;Writes++;return old;}
        public bool SetWindowPos(IntPtr w,int a,int x,int y,int width,int height,int flags){Positions++;After=a;X=x;Y=y;Width=width;Height=height;Flags=flags;return Move;}
        public IntPtr GetForegroundWindow()=>Window;
    }
    public static IEnumerator Run(string[] args)
    {
        int count=0;void Check(bool ok,string why){count++;if(!ok)throw new Exception("Window: "+why);}
        var saved=WindowController.Api;var sizes=WindowController.windowSizes;
        var api=new FakeApi();WindowController.Api=api;WindowController.windowSizes=new Dictionary<IntPtr,(int,int)>();
        try
        {
            var state=WindowController.windowReplace("source","renamed",50,60,.5,true,null);
            Check(state.Item1&&state.Item2==api.Window&&state.Item3==1200&&state.Item4==800&&state.Item5=="renamed","return tuple contract");
            Check(api.Title=="renamed"&&api.Width==600&&api.Height==400&&api.X==50&&api.Y==60,"rename and scaled dimensions");
            Check((api.Style&WindowController.WS_CAPTION)==0&&api.Flags==WindowController.SWP_NOZORDER,"hidden caption and preserved order");
            Check(WindowController.windowSizes[api.Window]==(600,400),"cached target size");
            state=WindowController.windowReplace(api.Window,null,-200,100,300,200,false,1);
            Check((api.Style&WindowController.WS_CAPTION)==WindowController.WS_CAPTION&&api.After==1&&api.Flags==0,"restored caption and order");
            int positions=api.Positions;WindowController.windowReplace(api.Window,"title",0,0,0,0,null,null);
            Check(api.Positions==positions&&api.Title=="title"&&WindowController.windowSizes[api.Window]==(1200,800),"title-only preserves original rectangle");
            WindowController.windowReplace(api.Window,null,0,0,0,0,false,null);
            Check(api.Flags==(WindowController.SWP_NOMOVE|WindowController.SWP_NOSIZE|WindowController.SWP_NOZORDER),"zero sentinel flags");
            var rectangle=WindowController.getWindowPosSize("source");
            Check(rectangle==(-100,80,1200,800),"negative monitor coordinate");
            Check(WindowController.getForegroundWindowHandle()==api.Window,"foreground boundary");
            WindowController.windowSizes[api.Window]=(1200,800);positions=api.Positions;WindowController.windowAspectResize(state);
            Check(api.Positions==positions,"unchanged dimensions do not write");
            api.Rect.right=1400;WindowController.windowAspectResize(state);
            Check(api.Width==1500&&api.Height==1000&&api.Flags==(WindowController.SWP_NOMOVE|WindowController.SWP_NOZORDER),"aspect ratio from original dimensions");
            Check(WindowController.windowSizes[api.Window]==(1500,1000),"aspect cache");
            WindowController.windowReplace(api.Window,null,0,150,300,200,false);
            Check((api.Flags&WindowController.SWP_NOMOVE)==0&&api.X==0&&api.Y==150,"single-zero position is applied");
            int writes=api.Writes;positions=api.Positions;Check(!WindowController.windowReplace("missing",null,5,5,300,200,false).Item1&&api.Writes==writes&&api.Positions==positions,"missing window fails without writes");
            api.Move=false;Check(!WindowController.windowReplace(api.Window,null,5,5,700,500,false).Item1,"failed move reports failure");
                        Check(WindowController.windowSizes[api.Window]==(1500,800),"failed move keeps measured size");
            writes=api.Writes;positions=api.Positions;api.Read=false;
            Check(!WindowController.windowReplace(api.Window,"ignored",10,20,300,200,false).Item1&&api.Writes==writes&&api.Positions==positions,"failed rectangle read has no side effects");
            Check(WindowController.getWindowPosSize(api.Window)==(0,0,0,0),"failed query returns zero rectangle");
            api.Read=true;api.Move=true;
            WindowController.windowReplace(api.Window,null,5,0,300,200,false);
            Check((api.Flags&WindowController.SWP_NOMOVE)==0&&api.Y==0,"zero Y is allowed");
            WindowController.windowReplace(api.Window,null,65536,65536,65536,65536,false);
            Check(api.Flags==0,"large dimensions and positions do not overflow flags");
            WindowController.windowReplace(api.Window,null,0,0,0,0,false,null);
            Check(WindowController.windowSizes[api.Window]==(1500,800),"no-size caches actual size");
            WindowController.windowSizes.Clear();positions=api.Positions;
            WindowController.windowAspectResize((true,api.Window,0,800,"invalid"));
            WindowController.windowAspectResize((false,IntPtr.Zero,1200,800,"missing"));
            Check(api.Positions==positions,"invalid aspect state does not write");
            WindowController.windowAspectResize((true,api.Window,1200,800,"valid"));
            Check(api.Positions==positions+1&&api.Height==1000,"aspect works without prior cache entry");
            Console.WriteLine("PASS window checks="+count);
            yield break;
        }
        finally {WindowController.Api=saved;WindowController.windowSizes=sizes;}
    }
}
