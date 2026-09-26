using System;
using System.Collections;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.Controller;
using ChroMapper_CameraMovement.Util;
using UnityEngine;

internal static class OscChecks
{
    private const BindingFlags Flags=BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
    private static bool Closed(Socket socket)
    {
        try {socket.Poll(0,SelectMode.SelectRead);return false;}
        catch(ObjectDisposedException){return true;}
    }
    public static IEnumerator Run(string[] args)
    {
        int count=0;void Check(bool ok,string why){count++;if(!ok)throw new Exception("OSC: "+why);}
        var field=typeof(Options).GetField("instance",Flags);var saved=field.GetValue(null);
        var controller=new OscController();Socket captured=null;
        using(var receiver=new UdpClient(new IPEndPoint(IPAddress.Loopback,0)))
        {
            receiver.Client.ReceiveTimeout=1000;
            int port=((IPEndPoint)receiver.Client.LocalEndPoint).Port;
            string Receive(){IPEndPoint remote=null;return BitConverter.ToString(receiver.Receive(ref remote)).Replace("-","").ToLowerInvariant();}
            bool Send()=>controller.SendState(new Vector3(1,-2,3.5f),new Quaternion(0,.5f,-.25f,1),60,12.5f,6.25f);
            try
            {
                field.SetValue(null,new Options {ocsAddress="127.0.0.1",ocsPort=port});
                Check(!controller.IsConnected&&!Send(),"disconnected does not send");
                controller.Connect();Check(controller.IsConnected,"connect");
                const string expected="2f63616d6572612f696e666f000000002c73666666666666666666660000000043616d65726100003f800000c000000040600000000000003f000000be8000003f800000427000004148000040c80000";
                for(int i=0;i<3;i++){Check(Send(),"send succeeds");Check(Receive()==expected,"80-byte OSC address/tags/target/ten floats");}
                Check(receiver.Available==0,"one datagram per call");
                var old=(OscClient)typeof(OscController).GetField("_client",Flags).GetValue(controller);
                var socket=(Socket)typeof(OscClient).GetField("_socket",Flags).GetValue(old);
                controller.Connect();Check(Closed(socket)&&controller.IsConnected,"reconnect closes old socket");
                Check(Send()&&Receive()==expected,"reconnect data remains compatible");
                controller.Disconnect();controller.Disconnect();
                Check(!controller.IsConnected&&!Send()&&!receiver.Client.Poll(10000,SelectMode.SelectRead),"repeated disconnect stops transmission");
                Options.Instance.ocsAddress="invalid-address";controller.Connect();
                Check(!controller.IsConnected&&!Send(),"invalid address leaves disconnected");
                Options.Instance.ocsAddress="127.0.0.1";Options.Instance.ocsPort=-1;controller.Connect();
                Check(!controller.IsConnected,"invalid port leaves disconnected");
                Options.Instance.ocsPort=port;controller.Connect();
                var transport=(OscClient)typeof(OscController).GetField("_client",Flags).GetValue(controller);transport.Dispose();
                Check(!Send(),"disposed transport is caught by controller");
                controller.Disconnect();controller.Connect();Check(Send()&&Receive()==expected,"recovery after send failure");
                controller.Disconnect();
                using(var direct=new OscClient("127.0.0.1",port))
                {
                    direct.Send("/n");Check(Receive()=="2f6e00002c000000","no arguments");
                    direct.Send("/n",42);Check(Receive()=="2f6e00002c6900000000002a","integer packet");
                    direct.Send("/n",-2f);Check(Receive()=="2f6e00002c660000c0000000","single float packet");
                    direct.Send("/n",1f,2f,3f);Check(Receive()=="2f6e00002c666666000000003f8000004000000040400000","three floats packet");
                    direct.Send("/n","ok");Check(Receive()=="2f6e00002c7300006f6b0000","ASCII text packet");
                }
                bool failed=false;
                try{new OscClient("invalid-address",port,()=>captured=new Socket(AddressFamily.InterNetwork,SocketType.Dgram,ProtocolType.Udp));}
                catch(FormatException){failed=true;}
                Check(failed&&captured!=null&&Closed(captured),"constructor parse failure releases socket");captured.Dispose();captured=null;
                failed=false;
                try{new OscClient("127.0.0.1",-1,()=>captured=new Socket(AddressFamily.InterNetwork,SocketType.Dgram,ProtocolType.Udp));}
                catch(ArgumentOutOfRangeException){failed=true;}
                Check(failed&&captured!=null&&Closed(captured),"constructor port failure releases socket");captured=null;
                failed=false;
                try{new OscClient("::1",port,()=>captured=new Socket(AddressFamily.InterNetwork,SocketType.Dgram,ProtocolType.Udp));}
                catch(SocketException){failed=true;}
                Check(failed&&captured!=null&&Closed(captured),"constructor connect failure releases socket");captured=null;
                Check(receiver.Available==0,"no background transmission");
                Console.WriteLine("PASS OSC checks="+count);yield break;
            }
            finally {captured?.Dispose();controller.Disconnect();field.SetValue(null,saved);}
        }
    }
}
