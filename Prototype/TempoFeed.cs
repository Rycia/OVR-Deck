using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Globalization;
using System.Threading;
using System.Text;
using System.Security.AccessControl;
using System.Security.Principal;

partial class Deck {
    static class TempoFeed {
        static readonly object gate=new object();
        static int raw,stage,source;
        static long stamp,count;
        static double rate;
        public const string Name="Rycia.OVRDeck.Tempo.v1";
        public static void Reset(){lock(gate){source=stage=0;stamp=count=0;rate=0;}}
        public static void Midi(int m){
            if((m&255)!=0xbd)return;
            int cc=(m>>8)&127,v=(m>>16)&127;
            lock(gate){
                if(cc==102){raw=v;stage=1;}
                else if(cc==103&&stage==1){raw=raw*128+v;stage=2;}
                else if(cc==104&&stage==2){raw=raw*128+v;stage=3;}
                else if(cc==105){
                    if(v==0){Reset();return;}
                    bool valid=stage==3 && v<=2 && raw>=2000 && raw<=50000;
                    stage=0;
                    if(!valid)return;
                    long now=Stopwatch.GetTimestamp();
                    double elapsed=(now-stamp)/(double)Stopwatch.Frequency;
                    if(rate==0||elapsed>96/rate)count=0;
                    else if(elapsed*rate/60>=0.5)count++;
                    stamp=now;source=v;rate=raw/100.0;
                }
            }
        }
        public static string Snapshot(){
            long t,n;double bpm;int deck;
            lock(gate){t=stamp;n=count;bpm=rate;deck=source;}
            long now=Stopwatch.GetTimestamp();
            double age=(now-t)/(double)Stopwatch.Frequency;
            if(bpm==0||age>96/bpm)return "{\"version\":1,\"playing\":false,\"bpm\":0}";
            double beat=n+age*bpm/60;
            return string.Format(CultureInfo.InvariantCulture,
                "{{\"version\":1,\"playing\":true,\"deck\":{0},\"bpm\":{1},\"beat\":{2:R},\"beatPhase\":{3:R},\"barPhase\":{4:R},\"ticks\":{5},\"frequency\":{6},\"lastBeatTicks\":{7}}}",
                deck,bpm,beat,beat%1,(beat%4)/4,now,Stopwatch.Frequency,t);
        }
        public static void Start(){
            var thread=new Thread(Serve){IsBackground=true,Name="OVR Deck tempo feed"};
            thread.Start();
        }
        static void Serve(){
            try{
                var acl=new PipeSecurity();
                acl.SetAccessRuleProtection(true,false);
                acl.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User,PipeAccessRights.FullControl,AccessControlType.Allow));
                acl.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid,null),PipeAccessRights.FullControl,AccessControlType.Deny));
                for(;;){
                    using(var pipe=new NamedPipeServerStream(Name,PipeDirection.Out,1,PipeTransmissionMode.Byte,PipeOptions.None,0,4096,acl)){
                        pipe.WaitForConnection();
                        try{
                            byte[] bytes=Encoding.UTF8.GetBytes(Snapshot()+"\n");
                            pipe.Write(bytes,0,bytes.Length);
                        }catch(IOException){}
                    }
                }
            }catch(Exception e){Console.WriteLine("Tempo feed unavailable: "+e.Message);}
        }
    }
}
