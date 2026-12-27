using System;
using System.IO;
using System.Drawing;
using System.Linq;
using System.Xml.Linq;
using System.Collections.Generic;
using System.Text;

partial class Deck {
    static partial class Midi {

        static readonly string[] tips={
            "Load OVR Deck.midi.xml in Mixxx. LED return is optional.",
            "Live MIDI Map: enable Remote, map Session slots and mixer, save the Set.",
            "Performance mode: MIDI Learn. Check plan and device support. Jog is off.",
            "djay Pro: configure MIDI in Settings. Learn the controls on each deck.",
            "Edit MIDI Shortcuts: assign pads to clips and volume faders to layer opacity.",
            "Select a control in Edit to change its outgoing MIDI message."};
        const int FirstCustom=5;
        const int None=-1;
        public static bool ExternalMaster {get{return routing[2]!=None;}}
        static int[] routing={None,None,None}; // players in physical order, followed by the master
        static int module,selected,copyFrom=-1;
        static bool editing;
        static int Active {get{return routing[module];}}
        static int Number(int[] profiles,int index){
            int n=1;
            for(int j=0;j<index;j++)if(!(profiles==routing&&j==0&&PlayerA.enabled)&&profiles[j]==profiles[index])n++;
            return n;
        }
        // The hardware address is stable. The MIDI address is chosen at dispatch time.
        static readonly Dictionary<int,Part> physical=new Dictionary<int,Part>();
        static Dictionary<int,int>[] maps;
        static int Address(Part p,int deck){
            return (p.Message(0)&0xfff0)|(deck-1);
        }
        static int Factory(int profile,Part p){
            int ch=p.ch,num=p.code;
            bool key=p.kind==Motion.Key;
            switch(profile){
                case 1: // Live. Each track gets a separate channel and four adjacent Session notes.
                    if(ch==5)ch=16;
                    if(num>=48)num-=12;
                    else if(key)num+=24;
                    else num+=16;
                    break;
                case 2: // Leave the jog disabled until the host exposes a compatible action.
                    if(p.kind==Motion.Jog)return -1;
                    if(ch==5)ch=15;
                    num+=key?12:8;
                    break;
                case 3:
                    if(ch==5)ch=14;
                    num+=key?24:32;
                    break;
                case 4: // Separate layer channels and composition channel.
                    ch=ch==5?16:ch+8;
                    num=key?(num>=48?num-48:num-28):num-20;
                    break;
            }
            return (key?0x90:0xb0)|(ch-1)|(num<<8);
        }
        static int Slot(Part p){return p.ch==5?routing.Length-1:p.ch-1;}
        static int DeckNo(Part p){return p.ch==5?5:Number(routing,Slot(p));}
        static int Target(Part p){return routing[Slot(p)];}
        static int Map(Part p){return Target(p)==None?-1:maps[Target(p)][Address(p,DeckNo(p))];}
        static string Name(Part p){
            return (p.ch==5?"Master": "Deck "+p.ch)+"  /  "+(p.code>=48?"Hot cue ":"")+p.label;
        }
        static string Format(int addr){
            return addr<0?"Disabled":"Ch "+((addr&15)+1)+((addr&240)==144?"   Note ":"   CC ")+((addr>>8)&127);
        }
        static string config;
        public static void Init(string path){
            config=path;module=selected=0;editing=false;copyFrom=-1;
            routing=Enumerable.Repeat(None,booth.modules.Count(m=>m is PlayerModule)+1).ToArray();
            physical.Clear();
            names=originalNames;maps=names.Select(x=>new Dictionary<int,int>()).ToArray();
            for(int i=0;i<names.Length;i++){
                maps[i].Clear();
                foreach(var p in booth.all){
                    physical[p.Message(0)]=p;
                    maps[i].Add(p.Message(0),Factory(i,p));
                }
            }
            if(path==null||!File.Exists(path))return;
            try{
                var root=XElement.Load(path);
                int[] set=((string)root.Attribute("routes")).Split(',').Select(int.Parse).ToArray();
                if(set.Length!=routing.Length||set.Any(v=>v<None||v>=names.Length))throw new InvalidDataException();
                foreach(var row in root.Elements("binding")){
                    int id=(int)row.Attribute("profile"),key=(int)row.Attribute("id"),v=(int)row.Attribute("value");
                    if(id<FirstCustom||id>=names.Length||!physical.ContainsKey(key)||
                       (v!=-1&&(v<0||v>32767||((v&240)!=176&&((v&240)!=144||physical[key].kind!=Motion.Key)))))
                        throw new InvalidDataException();
                    maps[id][key]=v;
                }
                routing=set;
            }catch(Exception e){
                Init(null);config=path;info="Invalid MIDI profiles. Using defaults.";Console.WriteLine(e.Message);
            }
        }
        static void Save(){
            if(config==null||probe)return;
            try{
                var root=new XElement("profiles",new XAttribute("routes",String.Join(",",routing.Select(id=>id>=FirstFile?None:id))));
                for(int k=0;k<routing.Length;k++)if(routing[k]>=FirstFile)
                    root.Add(new XElement("file",new XAttribute("slot",k),new XAttribute("name",filenames[routing[k]])));
                for(int i=FirstCustom;i<FirstFile;i++)
                    foreach(var row in maps[i])root.Add(new XElement("binding",new XAttribute("profile",i),
                        new XAttribute("id",row.Key),new XAttribute("value",row.Value)));
                root.Save(config+".tmp");
                if(File.Exists(config))File.Replace(config+".tmp",config,null);
                else File.Move(config+".tmp",config);
            }catch(Exception e){info="Profile save failed. Check Console.";Console.WriteLine(e.Message);}
        }
        static void Change(int next){
            booth.Cancel();
            int old=Active;
            routing[module]=next;
            if(old!=None&&!routing.Contains(old))Disconnect(old);
            if(!routing.Contains(0))Close(1);
            else if(old==0||next==0)ReadLamps();
            lastPacket=-1;copyFrom=-1;
            info="Routing changed. Verify host deck numbers and ports before playing.";
            Save();
        }
        public static void ClickProfile(int id){
            if(id>=100&&id<=102){
                module=id-100;copyFrom=-1;
                info="Shared profiles use one port. Channel strips follow their players.";
                return;
            }
            if(id==121){Change(None);return;}
            if(id==103||id==104){
                int next=Active+(id==103?-1:1);
                Change(next<None?names.Length-1:next>=names.Length?None:next);return;
            }
            if(Active==None)return;
            if(id==105){
                int target=module==2?5:Number(routing,module);
                if(booth.all[selected].ch!=target)selected=booth.all.FindIndex(item=>item.ch==target);
                editing=true;copyFrom=-1;return;
            }
            if(id==106){editing=false;copyFrom=-1;return;}
            if(id==107||id==108){selected=(selected+booth.all.Count+(id==107?-1:1))%booth.all.Count;return;}
            if(!Custom(Active))return;
            if(id==109){copyFrom=(copyFrom+2)%(FirstCustom+1)-1;return;}
            if(id==110&&copyFrom>=0){
                booth.Cancel();maps[Active]=new Dictionary<int,int>(maps[copyFrom]);copyFrom=-1;Save();return;
            }
            Part p=booth.all[selected];
            int key=p.Message(0),a=maps[Active][key];
            if(id==111){
                if(a<0)a=key;
                else if((a&240)==144)a=(a&~240)|176;
                else a=-1;
            }else if(a>=0){
                if(id==112||id==113)a=(a&~15)|((a+(id==112?-1:1))&15);
                if(id>=114&&id<=117)a=(a&255)|((((a>>8)+new[]{-10,-1,1,10}[id-114])&127)<<8);
            }
            booth.Cancel();maps[Active][key]=a;Save();
        }
        static void PaintMap(Graphics g){
            int id=Active;bool custom=Custom(id);
            Text(g,Short(id)+"   /   "+(custom?"Edit bindings":"MIDI Learn guide"),48,151,31,mint,true);
            Button(g,106,993,145,235,"Back to ports");
            Part p=booth.all[selected];int a=maps[id][p.Message(0)];
            Button(g,107,50,240,98,"<");Button(g,108,1130,240,98,">");
            Text(g,(selected+1)+" / "+booth.all.Count+"     "+Name(p),185,252,29,Color.White,true);
            Text(g,Format(a),790,253,27,mint);
            if(!custom){
                Text(g,id>=FirstFile?Key(p):ActionName(id,p),50,340,29,Color.White,true);
                Text(g,Hint(id),50,420,24,dim);
                Text(g,"Numbers on this page refer to host decks. Use a control in the booth to select it here.",50,500,24,dim);
                Text(g,"Choose Custom on the ports page to edit a copy of any preset.",50,570,24,dim);
                return;
            }
            Button(g,111,50,350,220,a<0?"Off":(a&240)==144?"Note":"CC");
            if(a>=0){
                Text(g,"Channel",312,364,25,dim);
                Button(g,112,425,350,72,"-");Button(g,113,503,350,72,"+");
                Text(g,"Number",628,364,25,dim);
                for(int i=0;i<4;i++)Button(g,114+i,755+i*120,350,108,new[]{"-10","-1","+1","+10"}[i]);
            }
            bool duplicate=a>=0&&maps[id].Values.Count(v=>v==a)>1;
            Text(g,duplicate?"Shared address! Both controls send the same message.":p.kind==Motion.Jog?
                "Jog uses relative CC (two's complement).":"Tap the type to change it or disable this control. Changes save immediately.",50,453,24,duplicate?Color.Orange:dim);
            Text(g,"Replace all 42 bindings in "+names[id]+" with a preset",50,555,26,Color.White,true);
            Button(g,109,50,620,460,copyFrom<0?"Choose source >":names[copyFrom]+"   >");
            if(copyFrom>=0)Button(g,110,540,620,420,"Replace "+names[id]+" bindings");
            Text(g,info,50,728,21,dim);
        }

        static string ActionName(int id,Part p){
            int n=p.code;
            if(id==0)return p.group+"   "+p.key;
            if(id==2&&n==23)return "Unassigned. Check jog support first.";
            if(n>=48)return (id==1?"Session slot ":id==4?"Layer clip ":"Hot cue ")+(n-47);
            int[] keys={20,21,23,24,25,26,27,28,29,30,31,32,36,37,38,39,40,41,42,43};
            string[] actions=id==1?new[]{"Track volume","Crossfader","Relative rack macro","Send A","Rack gain","High EQ","Mid EQ","Low EQ","Filter cutoff","Main volume","Return A level","Cue volume","Launch selected clip","Track cue","Launch slot 5","Track activator","Launch slot 6","Stop track clips","Previous scene","Next scene"}:
                id==4?new[]{"Layer opacity","Crossfader","Relative effect parameter","Layer speed","Effect opacity","Red","Green","Blue","Effect parameter","Composition opacity","Composition FX mix","Audio level","Layer clip 5","Layer bypass","Layer clip 6","Layer solo","Layer clip 7","Layer clip 8","Column 1","Column 2"}:
                new[]{"Channel volume","Crossfader","Jog nudge","Tempo","Gain","High EQ","Mid EQ","Low EQ","Filter","Master level","Cue blend","Headphones","Play / Pause","Headphone cue","Load selected","Sync","4 beat loop","Cue","Library up","Library down"};
            int i=Array.IndexOf(keys,n);return i<0?p.label:actions[i];
        }
        public static void Guide(){
            Init(null);
            File.WriteAllText(FileAt("Template.ini.txt"),Template(0));
            for(int i=0;i<FirstCustom;i++)File.WriteAllText(FileAt(originalNames[i]+".ini"),FactoryText(i));
            var doc=new StringBuilder();
            doc.AppendLine("OVR Deck MIDI profiles");
            doc.AppendLine("All modules default to None. Assign Deck A, Deck B and Mixer master in SteamVR > OVR Deck > MIDI.");
            doc.AppendLine("Use a separate virtual port per profile. Configure the host to listen only to its peer port.");
            doc.AppendLine("Deck numbers below count players with the same profile from left to right.");
            doc.AppendLine("Channel strips follow the player. The crossfader and global controls follow Mixer master.");
            doc.AppendLine("Only Mixxx has a bundled host import file. Other rows suggest targets to teach in the host.");
            doc.AppendLine("Buttons send 127 then 0. Faders and knobs are absolute. Jogs send relative two's complement CC.");
            doc.AppendLine("Skip unavailable actions. Physical labels remain unchanged when remapped.");
            doc.AppendLine("For Custom, open Edit custom. Choose source then Replace to copy a preset into the slot.");
            doc.AppendLine("Touch a control in the booth before opening the editor to jump to its binding.");
            doc.AppendLine("Profile choices and edits persist. Ports start closed. LED return is Mixxx only.");
            string[] urls={"https://manual.mixxx.org/2.5/en/chapters/controlling_mixxx",
                "https://www.ableton.com/en/live-manual/12/midi-and-key-remote-control/",
                "https://cdn.rekordbox.com/files/20241203210623/rekordbox7.0.5_midi_learn_operation_guide_EN.pdf",
                "https://help.algoriddim.com/user-manual/djay-pro-windows/hardware/midi-mapping/mapping",
                "https://resolume.com/support/en/midi-shortcuts"};
            for(int i=0;i<FirstCustom;i++){
                doc.AppendLine();doc.AppendLine(names[i]);doc.AppendLine(tips[i]);doc.AppendLine(urls[i]);
                foreach(Part part in booth.all)doc.AppendLine(Name(part).PadRight(29)+Format(Factory(i,part)).PadRight(24)+ActionName(i,part));
            }
            File.WriteAllText(FileAt("MIDI guide.txt"),doc.ToString());
        }
        public static void TestProfiles(){
            string path=FileAt("test-profiles.xml");
            if(File.Exists(path))File.Delete(path);
            Init(path);
            if(Number(new[]{1,1,3},2)!=1||Number(new[]{1,1,3},1)!=2||Number(new[]{1,3,1},2)!=2)
                throw new Exception("Deck numbering");
            for(int i=0;i<FirstCustom;i++){
                int[] codes=maps[i].Values.Where(v=>v>=0).ToArray();
                if(codes.Distinct().Count()!=codes.Length)throw new Exception("Preset collision "+names[i]);
            }
            Part a=booth.all.First(p=>p.ch==1&&p.code==36),b=booth.all.First(p=>p.ch==2&&p.code==36);
            if(routing.Any(id=>id!=None)||booth.all.Any(p=>Map(p)!=-1))throw new Exception("MIDI enabled by default");
            Send(a.Message(127));if(lastPacket!=-2)throw new Exception("None sent MIDI");
            ClickProfile(104);if(Active!=0)throw new Exception("First profile");
            ClickProfile(121);Init(path);
            if(routing.Any(id=>id!=None))throw new Exception("None persistence");
            Change(1);module=1;Change(3);
            if(Map(b)!=Factory(3,a)||Map(a)!=Factory(1,a))throw new Exception("Split app");
            Change(1);if(Map(b)!=Factory(1,b))throw new Exception("Paired app");
            Change(5);ClickProfile(109);ClickProfile(109);ClickProfile(110);
            selected=booth.all.IndexOf(a);ClickProfile(113);ClickProfile(116);
            int wanted=Factory(1,a)+257;
            Init(path);
            if(Map(b)!=wanted||Map(a)!=Factory(1,a))throw new Exception("Custom mapping persistence");
            Send(b.Message(127));if(lastPacket!=wanted+(127<<16))throw new Exception("Packet translation");
            Send(b.Message(0));if(lastPacket!=wanted)throw new Exception("Packet release");
            module=1;ClickProfile(105);
            using(var image=Paint())image.Save(FileAt("Custom.png"),System.Drawing.Imaging.ImageFormat.Png);
            ClickProfile(111);ClickProfile(111);if(Map(b)!=-1)throw new Exception("Disable");
            File.Delete(path);Init(null);lastPacket=-1;
            VerifyFiles(path);
            Console.WriteLine("Five preset maps, custom persistence, split / paired host routing and MIDI remapping passed.");
        }
    }
}


