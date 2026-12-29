using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Numerics;
using System.Xml.Linq;
using System.Collections.Generic;
partial class Deck {
    // Stable ids 1..6 are players, 7 is the root, 8..9 are optional buses.
    sealed class Plan {
        public List<int> order=new List<int>{1,7,2};
        public int[] output={0,7,7,7,7,7,7,0,7,7};
        public Plan Copy(){return new Plan{order=new List<int>(order),output=(int[])output.Clone()};}
        public static Plan Preset(int level){
            var p=new Plan();
            if(level==1)p.order=new List<int>{1,2,7,3};
            if(level==2)p.order=new List<int>{1,2,7,3,4};
            if(level==3){
                p.order=new List<int>{1,2,3,8,7,9,4,5,6};
                for(int j=1;j<=6;j++)p.output[j]=j<=3?8:9;
            }
            return p;
        }
        public bool Valid(){
            if(!order.Contains(7)||!order.Any(n=>n>0&&n<=6)||order.Distinct().Count()!=order.Count||output[7]!=0)return false;
            foreach(int n in order){
                if(n<1||n>9||order.Count(t=>t>=1&&t<=9&&output[t]==n)>6)return false;
                int at=n,depth=n>6?1:0;
                while(at!=7){
                    at=output[at];
                    if(at<7||at>9||!order.Contains(at)||++depth>3)return false;
                }
            }
            return true;
        }
        public bool Feeds(int from,int to){
            if(to==0)return false;
            while(from!=0&&from!=to)from=output[from];
            return from==to;
        }
        public bool Classic {get{return order.Count==3&&order[0]==1&&order[1]==7&&order[2]==2;}}
        public int[] Inputs(int id){return order.Where(n=>output[n]==id).OrderBy(n=>n).ToArray();}
        public XElement Xml(){
            return new XElement("modules",order.Select(n=>new XElement("module",new XAttribute("id",n),
                new XAttribute("out",output[n]),new XAttribute("skin",Rack.skin[n]))));
        }
        public static Plan Read(XElement xml){
            var p=new Plan();if(xml==null)return p;
            p.order.Clear();
            foreach(var e in xml.Elements("module")){
                int id=(int)e.Attribute("id");
                if(id<1||id>9)throw new InvalidDataException();
                p.order.Add(id);p.output[id]=(int)e.Attribute("out");
            }
            if(!p.Valid())throw new InvalidDataException();
            foreach(var e in xml.Elements("module"))Rack.skin[(int)e.Attribute("id")]=(int?)e.Attribute("skin")??0;
            return p;
        }
    }
    sealed class Section {
        public int node,template,left,right,index;
        public float offset;
        public bool visible=true;
        public List<Part> parts=new List<Part>();
        public Bitmap screen;
        public long next;
        public bool dirty=true;
        public int Map {get{return node<7?128+2*(node-1):140+index;}}
        public float Shift {get{return offset-booth.modules[template].offset;}}
        public Section(int n,int a,int b){node=n;left=a;right=b;template=n>=7?1:n%2==1?0:2;}
        public void Attach(int i,int count){
            index=i;offset=(i-(count-1)*.5f)*290;
            foreach(var source in booth.modules[template].parts){
                int ch=node<=6?node:source.ch==5?5:source.ch==1?left:right;
                if(ch==0)continue;
                var p=new Part(source.kind,ch,source.code,source.label,source.group,source.key,source.cx+Shift,
                    source.cy,source.w,source.h,source.defaultValue,source.range,source.feedback);
                p.slot=source.slot;p.inkSlot=source.inkSlot;p.section=this;
                if(node>=7){
                    if(source.ch==5)p.value=Rack.Master(node,p.code);
                    else{
                        Rack.side[ch]=right==0?0:source.ch==1?-1:1;
                        if(ch>7){
                            if(p.code==20)p.value=Rack.fader[ch];
                            if(p.code>=25&&p.code<=29)p.value=Rack.dials[ch,p.code-25]/127f;
                            if(p.code==37)p.lit=Rack.cue[ch];
                        }
                    }
                }
                parts.Add(p);Rack.live.Add(p);
            }
            if(node<=6)Rack.deck[node].bottom=new Vector3(offset,165,24);
            else screen=new Bitmap(800,450);
        }
    }
    static class Rack {
        public static Plan plan=new Plan();
        public static bool Custom {get{return !plan.Classic;}}
        public static int revision;
        public static int[] skin=new int[10],side=new int[10];
        public static float[] gain=new float[10],fade=new float[10],fader=new float[10];
        public static bool[] cue=new bool[10];
        public static int[,] dials=new int[10,5];
        public static List<Section> sections=new List<Section>();
        public static List<Part> live=new List<Part>();
        public static LocalPlayer[] deck=new LocalPlayer[7];
        public static float Extra {get{return Custom?(sections.Count-3)*.145f:0;}}
        public static string Label(int n){return n==0?"Stream":n==7?"Main":n>7?"Mix "+(n-6):"Deck "+(char)(64+n);}
        public static string Tag(int n){return n==0?"–":n<7?((char)(64+n)).ToString():"M"+(n-6);}
        static Rack(){
            for(int n=7;n<=9;n++){gain[n]=fader[n]=1;fade[n]=.5f;for(int j=0;j<5;j++)dials[n,j]=64;}
        }
        public static int Style(int n){
            if(n==1)return settings.skinA;if(n==2)return settings.skinB;if(n==7)return settings.skinMixer;
            if(skin[n]!=0)for(int j=1;j<skins.Count;j++)if(skins[j].id==skin[n]&&skins[j].Supports(n>6?1:0))return j;
            return 0;
        }
        public static float Master(int id,int code){
            if(code==21)return fade[id];
            if(code==30)return gain[id]*64/127;
            if(code==31)return LocalPlayer.cueMix;
            if(code==32)return LocalPlayer.phonesLevel;
            return 0;
        }
        public static void Rebuild(Plan next){
            if(!next.Valid())throw new InvalidDataException("Invalid module routing");
            booth.Cancel();
            if(!Custom){gain[7]=LocalPlayer.mainGain;fade[7]=LocalPlayer.cross;}
            foreach(var s in sections)if(s.screen!=null)s.screen.Dispose();
            sections.Clear();live.Clear();plan=next;revision++;
            if(Custom){
                foreach(int n in plan.order){
                    if(n<7)sections.Add(new Section(n,0,0));
                    else{
                        var input=plan.Inputs(n);
                        for(int k=0;k<Math.Max(1,input.Length);k+=2)
                            sections.Add(new Section(n,k<input.Length?input[k]:0,k+1<input.Length?input[k+1]:0));
                    }
                }
                for(int i=0;i<sections.Count;i++)sections[i].Attach(i,sections.Count);
            }else{
                deck[1].bottom=new Vector3(-290,165,24);deck[2].bottom=new Vector3(290,165,24);
                LocalPlayer.mainGain=gain[7];LocalPlayer.cross=fade[7];
                LocalPlayer.Mixer(30).value=Master(7,30);LocalPlayer.Mixer(21).value=fade[7];
            }
            foreach(int n in new[]{8,9})if(!plan.order.Contains(n)){
                cue[n]=false;gain[n]=fader[n]=1;fade[n]=.5f;for(int i=0;i<5;i++)dials[n,i]=64;
            }
        }
        public static bool BusPart(Part p){return p.section!=null&&p.section.node>=7&&(p.ch>6||p.code==21||p.code>=30&&p.code<=32||p.code==42||p.code==43);}
        public static void Dispatch(Part p,int value){
            if(!BusPart(p)){
                if(!deck[p.ch].enabled){Midi.Send(p.Message(value));return;}
                deck[p.ch].Handle(p,value);return;
            }
            int id=p.section.node;
            if(p.ch>7){
                if(p.code==20)fader[p.ch]=value/127f;
                if(p.code==37&&value!=0)p.lit=cue[p.ch]=!cue[p.ch];
                if(p.code>=25&&p.code<=29)dials[p.ch,p.code-25]=value;
            }else{
                if(p.code==30)gain[id]=value/64f;
                if(p.code==21)fade[id]=value==64?.5f:value/127f;
                if(p.code==31||p.code==32||p.code==42||p.code==43)LocalPlayer.BusCommand(id,p,value);
                foreach(var q in live)if(q!=p&&q.code==p.code&&(q.section.node==id||p.code==31||p.code==32))
                    q.value=Master(id,p.code);
            }
            LocalPlayer.RefreshMix();
        }
        public static float Level(int n,float level,bool monitor=false){
            while(n!=7){
                if(monitor&&cue[n])break;
                int parent=plan.output[n];
                float pos=fade[parent];
                float pan=side[n]==0?1:Math.Min(1,2*(side[n]<0?1-pos:pos));
                level*=gain[parent]*pan;
                n=parent;
                if(n!=7&&!(monitor&&cue[n]))level*=fader[n];
            }
            return level;
        }
        public static bool GroupCue(int n){return cue[8]&&plan.Feeds(n,8)||cue[9]&&plan.Feeds(n,9);}
    }
    partial class LocalPlayer {
        public static bool Busy(){return players.Exists(p=>p.playing||p.loading);}
        public static void BusCommand(int id,Part p,int value){
            if(p.code==31||p.code==32){
                float v=value==64?.5f:value/127f;
                if(p.code==31)cueMix=v;else phonesLevel=v;
                Save();dirty=true;return;
            }
            if(value==0)return;
            var target=current.enabled&&Rack.plan.Feeds(current.channel,id)?current:
                players.Find(t=>t.enabled&&Rack.plan.Feeds(t.channel,id));
            if(target==null)return;
            current=target;target.browsing=true;target.filterPanel=target.preparing=target.typing=target.editingBpm=false;
            target.Move(p.code==42?-1:1);
        }
        public static void Configure(Plan next,XElement doc=null){
            Rack.deck[1]=PlayerA;Rack.deck[2]=PlayerB;
            booth.Cancel();
            var previous=players.ToArray();
            foreach(var p in previous){
                if(!next.order.Contains(p.channel)){
                    if(p.enabled&&p.lamp!=null)p.Detach();
                    p.Close();p.pfl=false;p.ear=0;
                }
            }
            players.Clear();
            foreach(int n in next.order.Where(k=>k<=6)){
                var p=Rack.deck[n];
                if(p==null)Rack.deck[n]=p=new LocalPlayer(n);
                else players.Add(p);
                if(!previous.Contains(p)||n>2)p.enabled=true;
                if(doc!=null&&n>2){
                    p.endpoint=(string)doc.Attribute("output"+p.letter)??"";
                    p.AssignEar((int?)doc.Attribute("ear"+p.letter)??0);
                    p.snap=(bool?)doc.Attribute("snap"+p.letter)??false;
                    p.keyLock=(bool?)doc.Attribute("keyLock"+p.letter)??false;
                    p.roomy=(bool?)doc.Attribute("roomy"+p.letter)??false;
                }
            }
            if(!players.Contains(current))current=players[0];
            Rack.Rebuild(next);
            foreach(var p in players){
                p.Refresh();p.screenDirty=true;
                if(p.enabled){
                    bool pfl=p.pfl,wasBrowsing=p.browsing;
                    p.Activate(true);p.pfl=p.Control(37).lit=pfl;
                    p.browsing=wasBrowsing||p.song==null;
                }
                p.Filter(p.query);
            }
            RefreshMix();Change();
        }
        public static float Rhythm(bool peak){
            float light=0;
            foreach(var p in players)light=Math.Max(light,peak?p.Meter():p.BeatLight());
            return light;
        }
        public static void UpdateAll(long time){
            foreach(var p in players)p.Tick(time);
            TickPreparation(time);
        }
        public static void Events(Valve.VR.EVREventType t){foreach(var p in players)p.KeyEvent(t);}
        public static void CloseAll(){foreach(var p in players)p.Close();}
        public static void SaveRack(){Save();}
        public static void ReleaseAll(int side){foreach(var p in players)p.ReleaseScreen(side);}
        public static bool Held(int side){foreach(var p in players)if(p.ScreenHeld(side))return true;return false;}
        public static bool PointAll(int side,Vector3 origin,Vector3 dir,bool pointing,bool edge,bool click){
            bool hit=false;
            foreach(var p in players)if(p.enabled)hit|=p.Point(side,origin,dir,pointing,edge,click);
            return hit;
        }
    }
}
