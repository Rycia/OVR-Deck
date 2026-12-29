using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;

partial class Deck {
    static partial class Midi {
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct Caps {
            public ushort mid,pid;public uint version;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)]public string name;
            public ushort tech,voices,notes,mask;public uint support;
        }
        delegate void Callback(IntPtr handle,uint msg,UIntPtr instance,UIntPtr data,UIntPtr stamp);
        [DllImport("winmm")]static extern uint midiOutGetNumDevs();
        [DllImport("winmm")]static extern uint midiInGetNumDevs();
        [DllImport("winmm")]static extern uint midiOutGetDevCapsW(UIntPtr i,out Caps caps,uint size);
        [DllImport("winmm")]static extern uint midiInGetDevCapsW(UIntPtr i,out Caps caps,uint size);
        [DllImport("winmm")]static extern uint midiOutOpen(out IntPtr handle,uint id,IntPtr callback,IntPtr instance,uint flags);
        [DllImport("winmm")]static extern uint midiOutClose(IntPtr handle);
        [DllImport("winmm")]static extern uint midiOutShortMsg(IntPtr handle,uint msg);
        [DllImport("winmm")]static extern uint midiInOpen(out IntPtr handle,uint id,Callback callback,UIntPtr instance,uint flags);
        [DllImport("winmm")]static extern uint midiInStart(IntPtr handle);
        [DllImport("winmm")]static extern uint midiInStop(IntPtr handle);
        [DllImport("winmm")]static extern uint midiInClose(IntPtr handle);
        static readonly Callback receive=Receive;
        static readonly int[] lamps=new int[256];
        static readonly string[] choice={"",""};
        static readonly IntPtr[] port=new IntPtr[2];
        static IntPtr[] outputs=new IntPtr[8];
        static string[] choices=new string[8];
        static string lastLabel="";
        public static void Home(){editing=false;copyFrom=-1;}
        static int lastPacket=-1;
        static string info="Select a virtual MIDI port, then connect. No devices open automatically.";
        public static List<string> Ports(bool input){
            var names=new List<string>();
            uint count=input?midiInGetNumDevs():midiOutGetNumDevs();
            for(uint i=0;i<count;i++){
                Caps caps;
                uint result=input?midiInGetDevCapsW((UIntPtr)i,out caps,76):midiOutGetDevCapsW((UIntPtr)i,out caps,84);
                names.Add(result==0?caps.name:"");
            }
            return names;
        }
        static void Receive(IntPtr handle,uint msg,UIntPtr instance,UIntPtr data,UIntPtr stamp){
            if(msg!=0x3c3)return; // MIM_DATA. Never call WinMM or the UI on the driver thread.
            int m=(int)data.ToUInt32(),channel=(m&15)-8;
            if((m&255)==0xbd){TempoFeed.Midi(m);return;}
            if(channel<0||channel>1||((m&240)!=144&&(m&240)!=128))return;
            Interlocked.Exchange(ref lamps[channel*128+((m>>8)&127)],(m&240)==144&&(m>>16&127)>0?1:0);
            Volatile.Write(ref changed,1);
        }
        static int changed;
        public static void Poll(){
            if(port[1]!=IntPtr.Zero&&Interlocked.Exchange(ref changed,0)!=0)ReadLamps();
        }
        public static void Verify(){
            Receive(IntPtr.Zero,0x3c3,UIntPtr.Zero,(UIntPtr)0x7f2498,UIntPtr.Zero);
            ReadLamps();
            if(booth.all.Exists(p=>p.lit))throw new Exception("None accepted LED feedback");
            var saved=routing;
            routing=new[]{0,0,0};
            ReadLamps();
            if(!booth.all.Exists(p=>p.lit&&p.ch==1&&p.code==36)||booth.all.Exists(p=>p.lit&&p.ch==2))
                throw new Exception("Wrong return channel");
            Receive(IntPtr.Zero,0x3c3,UIntPtr.Zero,(UIntPtr)0x002488,UIntPtr.Zero);
            ReadLamps();
            if(booth.all.Exists(p=>p.lit))throw new Exception("Stuck return lamp");
            routing=saved;
        }
        public static void RefreshPlayerLamps(){ReadLamps();}
        static void ReadLamps(){
            foreach(Part p in booth.Live)if(p.ch<=2&&p.feedback!=null&&!IsLocal(p.ch))
                p.lit=Target(p)==0&&Volatile.Read(ref lamps[(DeckNo(p)-1)*128+p.code])!=0;
        }
        static bool firstInput;
        public static void Send(int packet){
            Part p;
            if(!physical.TryGetValue(packet&65535,out p))return;
            if(PlayerA.Handle(p,(packet>>16)&127)||PlayerB.Handle(p,(packet>>16)&127))return;
            int route=Target(p),addr=Map(p);
            if(!firstInput&&!probe){
                firstInput=true;
                Console.WriteLine("Deck input received on "+p.label+(route==None?". MIDI profile is None.":outputs[route]==IntPtr.Zero?". MIDI output is disconnected.":". MIDI output connected."));
            }
            selected=p.slot-1;
            int deck=DeckNo(p);
            if(deck!=p.ch)selected=physical[Address(p,deck)].slot-1;
            lastLabel=Short(route)+"   "+(deck==5?"Main":"D"+deck)+"   "+p.label;
            if(addr<0){lastPacket=-2;return;}
            lastPacket=addr|(packet&0xff0000);
            if(probe||outputs[route]==IntPtr.Zero)return;
            uint rc=midiOutShortMsg(outputs[route],(uint)lastPacket);
            if(rc!=0){Disconnect(route);info="MIDI send failed ("+rc+"). Check the host and reconnect.";Console.WriteLine(info);}
        }
        static void Disconnect(int profile){
            if(outputs[profile]!=IntPtr.Zero)midiOutClose(outputs[profile]);
            outputs[profile]=IntPtr.Zero;
        }
        public static void Close(int side){
            if(side==0){for(int i=0;i<outputs.Length;i++)Disconnect(i);return;}
            if(port[side]!=IntPtr.Zero){
                midiInStop(port[1]);midiInClose(port[1]);
                port[side]=IntPtr.Zero;
            }
            if(side==1){
                TempoFeed.Reset();
                Array.Clear(lamps,0,lamps.Length);
                foreach(Part p in booth.Live)if(p.ch<=2&&!IsLocal(p.ch))p.lit=false;
            }
        }
        public static void ClickPort(int id){
            if(probe)return;
            int side=(id-70)/3,button=(id-70)%3;
            if(Active==None||side==1&&Active!=0)return;
            if(side==0)choice[0]=choices[Active]??"";
            if((side==0?outputs[Active]:port[1])!=IntPtr.Zero){
                booth.Cancel();if(side==0)Disconnect(Active);else Close(side);info="Disconnected.";return;
            }
            var names=Ports(side==1);
            names.RemoveAll(s=>s==""||s=="Microsoft GS Wavetable Synth");
            if(names.Count==0){choice[side]="";info="No DJ ports found. Start a virtual MIDI pair and try again.";return;}
            int i=names.IndexOf(choice[side]);
            if(button<2){
                choice[side]=names[(i<0?0:(i+names.Count+(button==0?-1:1))%names.Count)];
                if(side==0)choices[Active]=choice[0];
                info="Connect only the port assigned to your DJ host.";return;
            }
            var devices=Ports(side==1);
            int index=devices.IndexOf(choice[side]);
            if(i<0||index<0||devices.LastIndexOf(choice[side])!=index){info="Select a unique available port with the arrows.";return;}
            if(side==0)for(int k=0;k<outputs.Length;k++)
                if(outputs[k]!=IntPtr.Zero&&choices[k]==choice[0]){info="Port already used by "+Midi.names[k]+". Choose a separate port.";return;}
            IntPtr h;
            uint rc=side==0?midiOutOpen(out h,(uint)index,IntPtr.Zero,IntPtr.Zero,0):
                            midiInOpen(out h,(uint)index,receive,UIntPtr.Zero,0x30000);
            if(rc==0&&side==1){rc=midiInStart(h);if(rc!=0)midiInClose(h);}
            if(rc==0){if(side==0)outputs[Active]=h;else port[1]=h;}
            info=rc==0?"Connected to "+choice[side]:"Cannot open MIDI port ("+rc+"). Check port permissions and other apps.";
            Console.WriteLine(info);
        }
        public static void PaintPorts(Graphics g){
            if(editing){PaintMap(g);return;}
            for(int k=0;k<3;k++){
                string title=k==2?"Mixer master":k==0?"Deck A":"Deck B";
                Button(g,100+k,50+398*k,145,380,title+"   /   "+(IsLocal(k+1)?"Internal":Short(routing[k])),module==k);
            }
            if(IsLocal(module+1)){
                Text(g,"This deck is using the internal player.",50,284,32,mint,true);
                Text(g,"Switch this deck to MIDI in Library to use its saved profile.",50,356,25,dim);
                return;
            }
            Tile(g,new Rectangle(38,226,1204,94),card,16);
            if(Active==None)Text(g,"Profile",50,256,27,Color.White,true);
            Button(g,103,255,240,70,"<");Button(g,104,900,240,70,">");
            Text(g,Short(Active)+(Active==None?"    /    MIDI off":module==2?"    /    Global controls":"    /    Host deck "+Number(routing,module)),
                 349,253,25,mint,true);
            if(Active==None){
                Text(g,"External MIDI is off for this module.",50,370,29,Color.White,true);
                Text(g,"Use the profile arrows to choose a host or a custom mapping.",50,426,24,dim);
            }else{
                Button(g,105,989,240,237,Custom(Active)?"Edit custom":"View map");
                choice[0]=choices[Active]??"";
                for(int i=0;i<(Active==0?2:1);i++){
                    int row=350+i*100,id=70+i*3;
                    bool open=(i==0?outputs[Active]:port[1])!=IntPtr.Zero;
                    Tile(g,new Rectangle(38,row-12,1204,90),card,16);
                    Text(g,i==0?"Send to host":"LED return",48,row+13,27,Color.White,true);
                    if(!open){Button(g,id,255,row,70,"<");Button(g,id+1,900,row,70,">");}
                    Text(g,choice[i]==""?"Select a port":choice[i],350,row+15,24,open?mint:dim);
                    Button(g,id+2,989,row,237,open?"Disconnect":"Connect",open);
                }
                if(Active!=0)Text(g,"Send only. Channel strips follow their players. Shared profiles use one port.",48,462,24,dim);
                Text(g,Hint(Active),48,540,23,dim);
            }
            if(Active!=None||info.Contains("error")||info.Contains("failed"))Text(g,info,48,586,22,Color.White);
            if(lastPacket!=-1)Text(g,"Last     "+lastLabel+"     "+(lastPacket<0?"Off":Format(lastPacket&65535)+"    Value "+(lastPacket>>16)),48,632,23,mint);
            Button(g,118,50,695,249,"Preset folder");
            Button(g,119,313,695,249,"Reload + close ports");
            if(Active!=None){
                Button(g,120,576,695,249,"Export .ini");
                Button(g,121,50,240,190,"Set None");
            }
            Button(g,76,880,695,345,"Media play / pause");
        }
    }
}
