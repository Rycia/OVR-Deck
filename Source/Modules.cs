using System;
using System.Collections.Generic;
using System.Numerics;
using System.Xml.Linq;

partial class Deck {
    // Millimetres in the module plane, positive Y away from the performer.
    enum Motion { Key, Dial, Jog, Vertical, Cross }
    class Part {
        public readonly Motion kind;
        public readonly int ch,code;
        public readonly string label,group,key,feedback;
        public readonly float cx,cy,w,h,top,range,defaultValue;
        public Section section;
        public int slot,inkSlot,owner=-1;
        public float value,depth;
        public bool held,lit;
        public long flashUntil;
        public Part(Motion type,int channel,int number,string title,string target,string command,
                    float px,float py,float width,float height,float initial,float span,string lamp){
            kind=type;ch=channel;code=number;label=title;group=target;key=command;feedback=lamp;
            cx=px;cy=py;w=width;h=height;range=span;value=defaultValue=initial;
            top=type==Motion.Key?10:type==Motion.Dial?27:type==Motion.Jog?18:16;
        }
        public float DX {get{return kind==Motion.Cross?(value-.5f)*range:0;}}
        public float DY {get{return kind==Motion.Vertical?(value-.5f)*range:0;}}
        public bool Inside(Vector3 tip){
            float a=tip.X-cx-DX,b=tip.Y-cy-DY;
            if(kind==Motion.Dial||kind==Motion.Jog||code==36||code==41)return a*a+b*b<=(w/2-1)*(w/2-1);
            return Math.Abs(a)<w/2-1 && Math.Abs(b)<h/2-1;
        }
        public int Message(int amount){
            return (kind==Motion.Key?0x90:0xb0)|(ch-1)|(code<<8)|(amount<<16);
        }
        public Vector4 Visual(){
            float a=DX,b=DY;
            if(kind==Motion.Dial||kind==Motion.Jog){
                double angle=kind==Motion.Jog?value:(value-.5)*Math.PI*1.55;
                float radius=kind==Motion.Jog?58f:w*.32f;
                a=radius*(float)Math.Sin(angle);b=radius*(float)Math.Cos(angle);
            }
            return new Vector4(a*.001f,b*.001f,depth*.001f,owner>=0||flashUntil>System.Diagnostics.Stopwatch.GetTimestamp()?2:lit?1:0);
        }
    }
    abstract class Module {
        public readonly float offset;
        public readonly string title;
        public readonly int accent;
        public readonly List<Part> parts=new List<Part>();
        protected Module(string name,float pos,int color){title=name;offset=pos;accent=color;}
        protected static string Channel(int c){return "[Channel"+c+"]";}
        protected void Add(Motion kind,int ch,int note,string label,string key,int px,int py,int w,int h,
                           float initial=0,int span=0,string group=null,string lamp=null){
            parts.Add(new Part(kind,ch,note,label,group??Channel(ch),key,offset+px,py,w,h,initial,span,lamp));
        }
    }
    class PlayerModule:Module {
        public PlayerModule(int ch,string name,int pos,int color):base(name,pos,color){
            Add(Motion.Key,ch,38,"LOAD","LoadSelectedTrack",-88,106,64,34);
            Add(Motion.Key,ch,39,"SYNC","beatsync",-10,106,64,34);
            Add(Motion.Key,ch,40,"4 LOOP","beatloop_4_toggle",76,106,80,34,lamp:"beatloop_4_enabled");
            Add(Motion.Jog,ch,23,"NUDGE","jog",-25,-8,158,158);
            Add(Motion.Vertical,ch,24,"TEMPO","rate",96,-12,43,26,.5f,138);
            Add(Motion.Key,ch,41,"CUE","cue_default",-89,-113,38,38);
            Add(Motion.Key,ch,36,"PLAY","play",-89,-160,38,38,lamp:"play");
            for(int k=0;k<4;k++)
                Add(Motion.Key,ch,48+k,(k+1).ToString(),"hotcue_"+(k+1)+"_activate",
                    -23+k*42,-147,36,52,lamp:"hotcue_"+(k+1)+"_enabled");
        }
    }
    class MixerModule:Module {
        public MixerModule():base("MIXER",0,12){
            for(int c=1;c<=2;c++){
                int col=c==1?-92:92;
                string eq="[EqualizerRack1_"+Channel(c)+"_Effect1]";
                Add(Motion.Dial,c,25,"GAIN","pregain",col,113,30,30,.5f);
                for(int i=0;i<3;i++)
                    Add(Motion.Dial,c,26+i,new[]{"HI","MID","LOW"}[i],"parameter"+(3-i),col,71-42*i,30,30,.5f,0,eq);
                Add(Motion.Dial,c,29,"FILTER","super1",col,-55,30,30,.5f,0,"[QuickEffectRack1_"+Channel(c)+"]");
                Add(Motion.Key,c,37,"PFL","pfl",col,-95,55,30,lamp:"pfl");
                Add(Motion.Vertical,c,20,"LEVEL","volume",col,-146,46,20,0,56);
            }
            Add(Motion.Key,5,42,"UP","MoveUp",-22,112,38,32,group:"[Library]");
            Add(Motion.Key,5,43,"DN","MoveDown",22,112,38,32,group:"[Library]");
            Add(Motion.Dial,5,30,"MAIN","gain",0,58,35,35,.5f,0,"[Master]");
            Add(Motion.Dial,5,31,"CUE / MIX","headMix",0,-6,35,35,.5f,0,"[Master]");
            Add(Motion.Dial,5,32,"PHONES","headGain",0,-70,35,35,.5f,0,"[Master]");
            Add(Motion.Cross,5,21,"A     B","crossfader",0,-151,24,43,.5f,90,"[Master]");
        }
    }
    static readonly float[] jogScales={.25f,.5f,1,2,4,6,8};
    class Booth {
        public readonly Module[] modules={new PlayerModule(1,"DECK   A",-290,10),new MixerModule(),new PlayerModule(2,"DECK   B",290,11)};
        public readonly List<Part> all=new List<Part>();
        public readonly Vector4[] anim=new Vector4[77];
        public Action<int> send;
        class Finger {
            public Part part;
            public bool tracked,armed;
            public Vector3 last,start;
            public long stamp,began,resumeAt;
            public float original,turn,raw,filtered;
            public int capture; // 0 fingertip, 1 trigger, 2 grip
            public bool click,grip,resetDown,rebase,down;
            public Vector3 origin,up;
        }
        Finger[] fingers={new Finger(),new Finger()};
        public Booth(Action<int> output){
            send=output;
            foreach(Module m in modules)foreach(Part p in m.parts){p.slot=all.Count+1;all.Add(p);}
            // Cap transforms share the existing constant buffer. Slots 56-57 hold skins and LED colors, 58 holds meters and glow, 60-63 are pointers.
            int last=all.Count;
            foreach(Part p in all)if(p.kind==Motion.Dial)p.inkSlot=++last;
            if(last>=56)throw new Exception("Control buffer full");
        }
        public void Release(int hand){
            if(this==booth){LocalPlayer.ReleaseAll(hand);}
            Finger f=fingers[hand];Part p=f.part;
            if(p!=null){
                if(p.held)Emit(p,0);
                p.depth=0;p.owner=-1;p.held=false;f.part=null;
            }
            f.armed=false;f.tracked=false;anim[60+hand]=anim[62+hand]=Vector4.Zero;
        }
        public bool Holding(int hand){
            Finger f=fingers[hand];
            return (this==booth&&LocalPlayer.Held(hand))||f.part!=null&&(f.part.kind!=Motion.Key||f.capture!=0);
        }
        public void Cancel(){Release(0);Release(1);}
        static int Method(Part p){
            switch(p.kind){
                case Motion.Key:return settings.buttons;
                case Motion.Dial:return settings.knobs;
                case Motion.Jog:return settings.jogs;
                default:return settings.sliders;
            }
        }
        static bool Plane(Vector3 origin,Vector3 dir,float height,out Vector3 hit){
            hit=Vector3.Zero;
            if(dir.Z>-.001f||origin.Z<=height)return false;
            float dist=(height-origin.Z)/dir.Z;
            if(dist>1800)return false;
            hit=origin+dir*dist;
            return true;
        }
        public List<Part> Live {get{return this==booth&&Rack.Custom?Rack.live:all;}}
        void Emit(Part p,int value){
            if(p.section!=null)Rack.Dispatch(p,value);else send(p.Message(value));
        }
        Part Aim(int hand,Vector3 origin,Vector3 dir,bool pointing){
            Vector3 point;
            bool landed=Plane(origin,dir,0,out point)&&Math.Abs(point.Y)<=190&&
                Math.Abs(point.X)<=430+Rack.Extra*1000;
            if(!landed)landed=Plane(origin,dir,-61,out point)&&Math.Abs(point.X)<=470+Rack.Extra*1000&&Math.Abs(point.Y)<=205;
            Part hit=null;
            foreach(Part p in Live){
                Vector3 face;
                float height=p.top-p.depth;
                if((!landed||height>point.Z)&&Plane(origin,dir,height,out face)&&p.Inside(face)){
                    landed=true;hit=p;point=face;
                }
            }
            bool enabled=hit!=null&&hit.owner<0&&Method(hit)!=0;
            if(landed&&settings.pointer!=0){
                anim[62+hand]=new Vector4(point*.001f,enabled?2:1);
                if(settings.pointer==2&&pointing)anim[60+hand]=new Vector4(origin*.001f,1);
            }
            return enabled?hit:null;
        }
        static float Follow(Finger f,float raw,long dt){
            // Work in full fader strokes (or jog radians) per second, independent of frame rate.
            float ms=Math.Max(1,dt);
            float speed=Math.Abs(raw-f.raw)*1000/ms;
            f.raw=raw;
            float fast=Math.Min(1,speed/2.8f);
            float alpha=settings.smooth==0?1:1-(1-fast)*(float)Math.Exp(-ms/38);
            f.filtered+=alpha*(raw-f.filtered);
            if(Math.Abs(raw-f.filtered)<.0006f)f.filtered=raw;
            return f.filtered;
        }
        public void Update(int hand,Vector3 tip,long now,Vector3 origin=default(Vector3),
                           Vector3 dir=default(Vector3),Vector3 up=default(Vector3),bool click=false,bool grip=false,bool pointing=false,Vector3? rayStart=null,bool indexExtended=false,bool resetDown=false,bool down=true){
            bool closedGrip=grip&&!pointing&&!indexExtended;
            Vector3 ray=rayStart??tip;
            Finger f=fingers[hand];
            long dt=now-f.stamp;
            if(!f.tracked||dt>80||Vector3.DistanceSquared(origin,f.origin)>125*125||
               (f.capture==0&&f.part!=null&&Vector3.DistanceSquared(tip,f.last)>55*55))Release(hand);
            bool continuous=f.tracked;
            bool aimedDown=down||(click&&continuous&&f.down);
            f.down=down;
            bool resetHeld=continuous&&f.part!=null&&resetDown&&!f.resetDown;
            f.resetDown=resetDown;
            int edge=!continuous?0:click&&!f.click?1:grip&&!f.grip?2:0;
            Vector3 prior=f.last,oldUp=f.up;
            f.last=tip;f.stamp=now;f.tracked=true;f.origin=origin;f.up=up;f.click=click;f.grip=grip;
            anim[60+hand]=anim[62+hand]=Vector4.Zero;
            if(f.part==null){
                if(this==booth&&LocalPlayer.PointAll(hand,ray,dir,pointing,edge==1,click)){
                    f.armed=false;return;
                }
                Part candidate=Aim(hand,ray,dir,pointing);
                Vector3 start=origin;
                // Grip is also the normal pointing pose. Only consume a new
                // grip edge when the targeted control is explicitly grip-driven.
                int needed=candidate==null?0:candidate.kind==Motion.Key||Method(candidate)==1?1:2;
                if(edge!=0&&edge==needed&&!(edge==2&&click)&&aimedDown&&origin.Z>candidate.top){
                    f.armed=false;
                    if(edge==1)Plane(ray,dir,candidate.top,out start);
                }else{
                    if(click||closedGrip||!down){f.armed=false;return;}
                    if(tip.Z>23)f.armed=true;
                    if(!continuous||!f.armed||Vector3.DistanceSquared(tip,prior)>55*55)return;
                    candidate=null;start=tip;edge=0;
                    foreach(Part q in Live){
                        if(Method(q)!=0&&!(q.kind==Motion.Key&&settings.buttons==2))continue;
                        if(q.owner!=-1||tip.Z>q.top||prior.Z<=q.top||!q.Inside(tip))continue;
                        // Resolve contact at the crossing, including diagonal strokes.
                        var contact=Vector3.Lerp(prior,tip,(prior.Z-q.top)/(prior.Z-tip.Z));
                        if(!q.Inside(contact))continue;
                        if(!q.Inside(prior)&&Vector2.DistanceSquared(new Vector2(prior.X,prior.Y),new Vector2(contact.X,contact.Y))>36)continue;
                        if(candidate==null||q.top>candidate.top)candidate=q;
                    }
                    if(candidate==null)return;
                }
                f.part=candidate;candidate.owner=hand;f.capture=edge;f.start=start;
                f.rebase=false;f.original=candidate.value;f.turn=0;f.began=now;f.raw=f.filtered=0;
                anim[60+hand]=anim[62+hand]=Vector4.Zero;
                prior=tip;oldUp=up;
            }
            Part p=f.part;
            bool physical=f.capture==0;
            float gap=tip.Z-p.top;
            if(physical?(gap>(p.kind==Motion.Jog?23:13)||gap<-48||click||closedGrip):(f.capture==1?!click:!grip)){
                Release(hand);
                // A normal dial or fader release is a valid sample for a next-frame regrab.
                if(!physical&&p.kind!=Motion.Key)f.tracked=true;
                return;
            }
            if(p.kind==Motion.Key){
                if(physical&&(!down||!p.Inside(tip))){Release(hand);return;}
                p.depth=physical?Math.Max(0,Math.Min(8,-gap)):8;
                if(p.depth<3){f.began=now;return;}
                if(p.held)return;
                if(p.code==38){
                    if(Live.Exists(t=>t.ch==p.ch&&t.code==36&&t.lit)){Release(hand);return;}
                    if(now-f.began<650)return;
                }
                p.flashUntil=System.Diagnostics.Stopwatch.GetTimestamp()+System.Diagnostics.Stopwatch.Frequency/6;
                p.held=true;Emit(p,127);return;
            }
            // Reset only an existing capture. Rebase the drag so the old offset
            // and smoothing history cannot pull the control back next frame.
            if(resetHeld){
                p.value=f.original=p.defaultValue;
                f.raw=f.filtered=f.turn=0;
                f.rebase=true;
                f.resumeAt=now+(p.kind==Motion.Jog?0:settings.resetDelayMs);
                // A jog sends relative steps, never an absolute position.
                if(p.kind!=Motion.Jog)Emit(p,(int)Math.Round(p.value*127));
            }
            Vector3 pos=physical?tip:origin;
            if(f.rebase){
                // Keep sampling the hand, then start at its current pose. A new
                // capture clears rebase immediately, even on the same dial.
                if(now<f.resumeAt)return;
                if(f.capture==1&&(p.kind==Motion.Vertical||p.kind==Motion.Cross)&&
                   !Plane(ray,dir,p.top,out pos))return;
                f.start=pos;f.rebase=false;
                return;
            }
            float raw;
            if(p.kind==Motion.Vertical||p.kind==Motion.Cross){
                if(f.capture==1&&!Plane(ray,dir,p.top,out pos))return;
                raw=(p.kind==Motion.Cross?pos.X-f.start.X:pos.Y-f.start.Y)/p.range;
            }else if(physical&&p.kind==Motion.Jog){
                float a=prior.X-p.cx,b=prior.Y-p.cy,d=tip.X-p.cx,e=tip.Y-p.cy;
                float r=d*d+e*e;
                if(r>96*96){Release(hand);return;}
                if(r<20*20||a*a+b*b<20*20)return;
                raw=f.raw+(float)Math.Atan2(b*d-a*e,a*d+b*e);
            }else if(!physical&&Method(p)!=3){
                var axis=dir;
                var u=oldUp-axis*Vector3.Dot(oldUp,axis);
                var v=up-axis*Vector3.Dot(up,axis);
                if(u.LengthSquared()<.04f||v.LengthSquared()<.04f)return;
                float angle=(float)Math.Atan2(Vector3.Dot(Vector3.Cross(u,v),axis),Vector3.Dot(u,v));
                raw=f.raw+angle*(p.kind==Motion.Jog?1:.4f);
            }else raw=(pos.X-f.start.X)/(p.kind==Motion.Jog?60:115);
            if(p.kind==Motion.Jog){
                float nextAngle=f.original+Follow(f,raw,dt)*jogScales[settings.jogGain];
                float motion=nextAngle-p.value;p.value=nextAngle;
                if(this==booth&&IsLocal(p.ch)){
                    (Rack.Custom?Rack.deck[p.ch]:p.ch==1?PlayerA:PlayerB).Jog(motion,dt);
                    return;
                }
                f.turn+=motion*32;
                int step=Math.Max(-63,Math.Min(63,(int)f.turn));
                if(step!=0){Emit(p,step&127);f.turn-=step;}
                return;
            }
            raw=Math.Min(1-f.original,Math.Max(-f.original,raw));
            float next=f.original+Follow(f,raw,dt);
            if((p.kind!=Motion.Vertical||p.code==24)&&Math.Abs(next-.5f)<.024f)next=.5f;
            int value=(int)Math.Round(next*127);
            if(value!=(int)Math.Round(p.value*127))Emit(p,value);
            p.value=next;
        }

        public void Animate(){
            foreach(Part p in all){
                Vector4 visual=p.Visual();
                if(p.code==36&&p.lit&&IsLocal(p.ch))visual.Y=-.060f;
                anim[p.slot]=visual;
                if(p.kind==Motion.Jog){
                    // Keep rotating printed skins on MIDI-only decks too.
                    anim[p.ch==1?0:59]=new Vector4(0,0,visual.X/.058f,visual.Y/.058f);
                }
                if(p.kind!=Motion.Dial)continue;
                // Reuse the indicator displacement to avoid another sin/cos pair.
                float scale=settings.rotateText==1?1000f/(p.w*.32f):0;
                anim[p.inkSlot]=new Vector4(p.cx*.001f,p.cy*.001f,visual.X*scale,scale==0?1:visual.Y*scale);
            }
        }
        public void Export(string file){
            var controls=new XElement("controls");var outputs=new XElement("outputs");
            foreach(Part p in all){
                string status="0x"+(p.Message(0)&255).ToString("X2"),code="0x"+p.code.ToString("X2");
                var options=new XElement("options",new XElement(p.kind==Motion.Jog?"SelectKnob":"normal"));
                if(p.kind!=Motion.Key&&p.kind!=Motion.Jog)options.Add(new XElement("soft-takeover"));
                controls.Add(new XElement("control",new XElement("group",p.group),new XElement("key",p.key),
                             new XElement("status",status),new XElement("midino",code),options));
                if(p.feedback!=null)outputs.Add(new XElement("output",new XElement("group",p.group),
                    new XElement("key",p.feedback),new XElement("status","0x"+(0x97+p.ch).ToString("X2")),new XElement("midino",code),
                    new XElement("minimum","0.5")));
            }
            new XDocument(new XElement("MixxxControllerPreset",new XAttribute("schemaVersion","1"),
                new XAttribute("mixxxVersion","2.5.0"),new XElement("info",new XElement("name","OVR Deck"),
                new XElement("author","OVR Deck")),new XElement("controller",new XAttribute("id","OVR Deck"),
                new XElement("scriptfiles",new XElement("file",new XAttribute("filename","OVRDeckTiming.js"),
                    new XAttribute("functionprefix","OVRDeckTiming"))),controls,outputs))).Save(file);
        }
    }
    static Booth booth=new Booth(Midi.Send);
}
