using System;
using System.Numerics;
using System.Collections.Generic;
partial class Deck {
    static void VerifyPointer(){
        var old=settings;
        settings=new Options{buttons=2};
        var b=new Booth(delegate(int v){});
        Part p=b.all.Find(q=>q.ch==1&&q.code==36);
        var tip=new Vector3(p.cx,p.cy,250);
        var remote=tip+Vector3.UnitX*105;
        for(int k=0;k<3;k++){
            settings.pointer=k;
            b.Update(0,tip,20,remote,-Vector3.UnitZ,Vector3.UnitY,false,false,true);
            if((b.anim[60].W>0)!=(k==2)||(b.anim[62].W>0)!=(k!=0))throw new Exception("Pointer modes");
            if(k>0&&Math.Abs(b.anim[62].X*1000-p.cx)>.001f)throw new Exception("Fingertip offset");
            b.Update(0,tip,30,remote,-Vector3.UnitZ,Vector3.UnitY,true,false,true);
            if(p.owner!=0)throw new Exception("Ray and button mismatch");
            b.Cancel();
        }
        b.Update(0,tip,100,remote,-Vector3.UnitZ,Vector3.UnitY);
        if(b.anim[60].W!=0||b.anim[62].W==0)throw new Exception("Gesture gate");
        var pose=new Valve.VR.HmdMatrix34_t{m0=1,m5=1,m10=1};
        var hand=Fixture(0,Vector3.Zero,Vector3.UnitX,Vector3.UnitY,0);
        hand.PointRay(pose);
        if(hand.pointing)throw new Exception("Open hand beam");
        hand.joints[25]=hand.joints[24]-Vector3.UnitY*.02f;
        hand.joints[20]=hand.joints[19]-Vector3.UnitY*.02f;
        hand.PointRay(pose);
        if(!hand.pointing)throw new Exception("Peace beam");
        hand.joints[15]=hand.joints[14]-Vector3.UnitY*.02f;
        hand.PointRay(pose);
        if(!hand.pointing)throw new Exception("Point beam");
        var palmAxis=Local(Vector3.Normalize(hand.joints[10]-hand.joints[7]));
        if(Vector3.Distance(hand.aim,palmAxis)>.0001f||hand.rayStart!=hand.joints[10])throw new Exception("Palm ray");
        var fullTip=hand.joints[10];
        hand.ResetAim();
        hand.joints[10]-=Vector3.UnitY*.004f+Vector3.UnitX*.005f;
        hand.PointRay(pose);
        hand.joints[10]=fullTip;
        hand.PointRay(pose);
        if(Vector3.Distance(hand.aim,palmAxis)>.0001f)throw new Exception("Palm locked before full extension");
        // Bend gradually before the trigger fires, curl fully, then unfold.
        // Carry the whole ray with a translated controller throughout.
        var shifted=pose;shifted.m3=.035f;
        for(int frame=0;frame<=20;frame++){
            float bend=(10-Math.Abs(frame-10))*.1f;
            hand.joints[10]=fullTip-bend*(Vector3.UnitY*.024f+Vector3.UnitX*.016f);
            hand.clicked=frame>=8&&frame<=12;
            hand.PointRay(pose);
            if(Vector3.Distance(hand.rayStart,fullTip)>.00001f||Vector3.Distance(hand.aim,palmAxis)>.0001f)
                throw new Exception("Curl moved Palm ray at frame "+frame);
            if(frame==10){
                hand.PointRay(shifted);
                if(Vector3.Distance(hand.rayStart,fullTip+Vector3.UnitX*.035f)>.00001f)
                    throw new Exception("Palm ray did not follow controller");
            }
        }
        Console.WriteLine("Palm origin and direction held through gradual curl, trigger and extension.");
        hand.joints[8]+=Vector3.UnitX*.007f;
        hand.PointRay(pose);
        if(Vector3.Distance(hand.aim,palmAxis)>.0001f)throw new Exception("Palm anchor drift");
        settings.anchor=1;
        hand.PointRay(pose);
        if(Vector3.Distance(hand.aim,palmAxis)<.05f||hand.rayStart!=hand.joints[10])throw new Exception("Index ray");
        var axis=hand.aim;
        hand.joints[10]=hand.joints[9]-Vector3.UnitY*.02f;
        hand.PointRay(pose);
        if(hand.pointing||Vector3.Distance(axis,hand.aim)>.0001f)throw new Exception("Curl changed pointing axis");
        int previous=gestures[0];gestures[0]=1;
        hand.Sample(pose,false,true);
        if(Vector3.Distance(hand.joints[7],hand.joints[10])<.08f)throw new Exception("Dashboard fist fallback");
        gestures[0]=previous;
        settings=old;
        Console.WriteLine("Fingertip hits, pointer modes, curl, gesture gates and calibration fallback passed.");
    }
    static void VerifyPointGrip(){
        var old=settings;
        var log=new List<int>();
        var b=new Booth(log.Add);
        var key=b.all.Find(q=>q.code==36&&q.ch==1);
        var pose=new Valve.VR.HmdMatrix34_t{m0=1,m5=1,m10=1};
        var h=new Rig(0){visible=true,gripped=true};
        var target=new Vector3(key.cx,key.cy,key.top);
        for(int mode=0;mode<=2;mode++){
            settings=new Options{buttons=mode};
            for(int anchor=0;anchor<2;anchor++)for(int method=0;method<2;method++)for(int side=0;side<2;side++){
                settings.anchor=anchor;
                log.Clear();b.Cancel();h.ResetAim();key.flashUntil=0;
                for(int step=0;step<5;step++){
                    bool pull=method==1&&step>=2&&step<=3;
                    float height=method==1?150:step<2?20:step==4?25:-4;
                    var tip=center+(x*key.cx+y*key.cy+z*(key.top+height))*.001f;
                    h.joints[1]=tip+z*.16f;h.joints[7]=tip+z*.08f;h.joints[8]=tip+z*.04f;
                    h.joints[9]=tip+z*.02f;h.joints[10]=pull?tip+x*.065f:tip;
                    // The second hand keeps its ring finger extended, hiding only the beam.
                    h.joints[12]=h.joints[17]=tip+z*.08f;
                    h.joints[18]=side==0?h.joints[17]:tip+z*.04f;
                    h.joints[19]=tip+z*.02f;h.joints[20]=tip;
                    h.clicked=pull;h.PointRay(pose);
                    b.Update(side,Local(h.joints[10]-center)*1000,step*12,target+Vector3.UnitZ*180,
                        h.aim,Vector3.UnitY,h.clicked,h.gripped,h.pointing,Local(h.rayStart-center)*1000,h.indexExtended);
                }
                bool allowed=mode==2||mode==method;
                if(allowed!=(key.flashUntil>0))throw new Exception("Press feedback");
                if(allowed?(log.Count!=2||log[0]!=key.Message(127)||log[1]!=key.Message(0)):log.Count!=0)
                    throw new Exception("Pointing grip mode "+mode+" method "+method);
            }
        }
        settings=old;
        Console.WriteLine("Palm and Index anchors, grip-held point, trigger curl, contact, release and method isolation passed.");
    }
    static void VerifyMethods(){
        VerifyPointGrip();
        VerifyPointer();
        var log=new List<int>();
        for(int method=1;method<=3;method++){
            settings=new Options{buttons=2,sliders=Math.Min(2,method),knobs=method,jogs=method};
            var b=new Booth(log.Add);
            foreach(Part p in b.all){
                log.Clear();
                Vector3 o=new Vector3(p.cx+p.DX,p.cy+p.DY,300);
                Vector3 tip=o,dir=-Vector3.UnitZ,up=Vector3.UnitY;
                bool trigger=p.kind==Motion.Key||method==1;
                b.Update(0,tip,0,o,dir,up);
                b.Update(0,tip,10,o,dir,up,trigger,!trigger);
                if(p.owner!=0)throw new Exception("Aim "+p.label);
                for(int i=2;i<=70;i++){
                    var move=new Vector3(20,20,0);
                    b.Update(0,new Vector3(-379,-160,1),i*10,o+move,dir,Vector3.Normalize(up+Vector3.UnitX*.4f),trigger,!trigger,false,o+move);
                }
                if(log.Count==0||log.Exists(m=>(m&65535)!=p.Message(0)))throw new Exception("Capture "+p.label);
                var moved=o+new Vector3(20,20,0);
                var rotated=Vector3.Normalize(up+Vector3.UnitX*.4f);
                log.Clear();
                b.Update(1,tip,710,o,dir,up,resetDown:true);
                if(log.Count!=0||p.owner!=0)throw new Exception("Wrong hand reset");
                for(int i=71;i<=74;i++)
                    b.Update(0,tip,i*10,moved,dir,rotated,trigger,!trigger,rayStart:moved,resetDown:i<=73);
                if(p.owner!=0||p.value!=p.defaultValue)throw new Exception("Reset drift "+p.label);
                if(p.kind==Motion.Key||p.kind==Motion.Jog){
                    if(log.Count!=0||p.kind==Motion.Key&&!p.held)throw new Exception("Unexpected reset message "+p.label);
                }else if(log.Count!=1||log[0]!=p.Message(p.code==20?0:64))throw new Exception("Reset MIDI "+p.label);
                b.Update(0,tip,750,o,dir,up);
                if(p.owner!=-1)throw new Exception("Control did not release");
            }
        }
        settings.resetDelayMs=0;
        var pair=new Booth(log.Add);
        var levels=pair.all.FindAll(p=>p.label=="LEVEL");
        log.Clear();
        for(int frame=0;frame<6;frame++)for(int side=0;side<2;side++){
            var level=levels[side];
            var start=new Vector3(level.cx,level.cy-level.range*.5f,250);
            var pos=start+Vector3.UnitY*(frame<2?0:frame==5?40:28);
            pair.Update(side,pos,frame*12,pos,-Vector3.UnitZ,Vector3.UnitY,grip:frame>0,
                        resetDown:side==0||frame>=3);
            if(frame==4&&level.value!=(side==0?.5f:0))throw new Exception("Simultaneous hand reset isolation");
            if(frame==5&&side==1&&level.value<=0)throw new Exception("Drag after reset");
        }
        pair.Cancel();
        Console.WriteLine("Same-hand resets, defaults, MIDI, release and button exclusion passed.");
        var desk=new Booth(log.Add);
        var cap=desk.all.Find(p=>p.kind==Motion.Cross);
        Vector3 rail=new Vector3(cap.cx+35,cap.cy,200);
        for(int i=0;i<4;i++){
            Vector3 o=i<2?rail:rail-Vector3.UnitX*35;
            desk.Update(0,o,i*10,o,-Vector3.UnitZ,Vector3.UnitY,false,i!=0);
            if(cap.owner!=-1)throw new Exception("Rail or held grip acquired fader");
        }
        cap.value=.43f;
        for(int i=0;i<3;i++){
            settings.smooth=i==1?0:1;
            var o=new Vector3(cap.DX,cap.cy,200);
            desk.Update(0,o,50+i*50,o,-Vector3.UnitZ,Vector3.UnitY);
            desk.Update(0,o,60+i*50,o,-Vector3.UnitZ,Vector3.UnitY,false,true);
            float start=cap.value,delta=i==2?.3f:.02f;
            desk.Update(0,o,70+i*50,o+Vector3.UnitX*(90*delta),-Vector3.UnitZ,Vector3.UnitY,false,true);
            if(i==0?cap.value>=start+delta-.001f:Math.Abs(cap.value-start-delta)>.001f)
                throw new Exception("Adaptive response");
            desk.Cancel();
        }
        Console.WriteLine("Aim, grip, roll, drag, missed grips, hand isolation and adaptive smoothing passed.");
    }

    static void VerifyFaderPause(){
        var saved=settings;
        foreach(int delay in new[]{0,50,250,1000})foreach(int mode in new[]{1,2}){
            settings=new Options{sliders=mode,resetDelayMs=delay};
            var messages=new List<int>();
            var b=new Booth(messages.Add);
            foreach(var p in b.all){
                if(p.kind!=Motion.Cross&&p.kind!=Motion.Vertical)continue;
                var o=new Vector3(p.cx+p.DX,p.cy+p.DY,200);
                var axis=p.kind==Motion.Cross?Vector3.UnitX:Vector3.UnitY;
                Action<int,float,bool,bool> sample=(ms,move,held,reset)=>{
                    var pos=o+axis*move;
                    b.Update(0,pos,ms,pos,-Vector3.UnitZ,Vector3.UnitY,held&&mode==1,held&&mode==2,resetDown:reset);
                };
                sample(0,0,false,false);sample(10,0,true,false);sample(20,12,true,false);
                messages.Clear();
                sample(30,12,true,true);
                for(int t=50;t<=delay;t+=50)sample(30+t,t==delay?0:18,true,false);
                sample(40+delay,delay==0?12:0,true,false);
                if(p.value!=p.defaultValue||messages.Count!=1||messages[0]!=p.Message(p.code==20?0:64))
                    throw new Exception("Reset pause drift "+p.label);
                sample(50+delay,delay==0?24:12,true,false);
                if(p.value==p.defaultValue)throw new Exception("Fader did not resume "+p.label);
                sample(60+delay,0,true,true);sample(70+delay,0,false,false);
                sample(80+delay,0,true,false);sample(90+delay,12,true,false);
                if(p.owner!=0||p.value==p.defaultValue)throw new Exception("Fader regrab blocked "+p.label);
                b.Cancel();
            }
        }
        settings=saved;
        Console.WriteLine("Tempo, level and crossfader delay, Off and immediate regrab passed.");
    }
    static void VerifyDialPause(){
        var saved=settings;
        foreach(int mode in new[]{1,2,3}){
            settings=new Options{knobs=mode};
            var messages=new List<int>();
            var b=new Booth(messages.Add);
            var dial=b.all.Find(p=>p.kind==Motion.Dial);
            var o=new Vector3(dial.cx,dial.cy,200);
            Action<int,float,bool,bool> sample=(ms,move,held,reset)=>{
                var pos=o+Vector3.UnitX*move;
                var up=Vector3.Normalize(Vector3.UnitY+Vector3.UnitX*(move*.02f));
                b.Update(0,pos,ms,pos,-Vector3.UnitZ,up,held&&mode==1,held&&mode!=1,resetDown:reset);
            };
            sample(0,0,false,false);sample(10,0,true,false);sample(20,20,true,false);
            messages.Clear();
            sample(30,20,true,true);
            foreach(int ms in new[]{80,130,180,230,279,280,290})sample(ms,ms<230?-20:0,true,false);
            if(dial.value!=dial.defaultValue||messages.Count!=1||messages[0]!=dial.Message(64))
                throw new Exception("Dial drift during reset pause");
            sample(300,20,true,false);
            if(dial.value==dial.defaultValue)throw new Exception("Dial did not resume");
            sample(310,20,true,true);sample(320,0,false,false);
            sample(330,0,true,false);sample(340,20,true,false);
            if(dial.value==dial.defaultValue||dial.owner!=0)throw new Exception("Regrab inherited reset pause");
        }
        settings=saved;
        Console.WriteLine("250 ms dial pause, no catch-up and immediate regrab passed.");
    }
    static void VerifyHandGuards(){
        var prior=settings;
        settings=new Options{buttons=2};
        var log=new List<int>();
        var desk=new Booth(log.Add);
        var hands=new[]{new Rig(0){visible=true},new Rig(1){visible=true}};
        var rails=new Grab();
        var key=desk.all.Find(p=>p.ch==1&&p.code==36);
        var face=new Vector3(key.cx,key.cy,key.top);
        foreach(float tilt in new[]{.3f,0,-.01f}){
            var h=hands[0];
            h.joints[7]=center;h.joints[9]=center+(x+z*tilt)*.06f;
            h.joints[10]=center+(x+z*tilt)*.08f;
            desk.Update(0,face+Vector3.UnitZ*20,0,down:h.PointsDown());
            desk.Update(0,face-Vector3.UnitZ*5,10,down:h.PointsDown());
            if((log.Count==1)!=(tilt<0))throw new Exception("Physical press direction");
            desk.Cancel();log.Clear();
        }
        desk.Update(0,face-Vector3.UnitZ*6,0);
        desk.Update(0,face+Vector3.UnitZ*6,10);
        if(log.Count!=0)throw new Exception("Underside press");
        desk.Cancel();
        var setsTest=new Valve.VR.VRActiveActionSet_t[2];
        for(int mask=0;mask<4;mask++){
            SetPriorities(setsTest,mask);
            for(int i=0;i<2;i++){
                if((setsTest[i].nPriority==Valve.VR.OpenVR.k_nActionSetOverlayGlobalPriorityMin)!=((mask&(1<<i))!=0))
                    throw new Exception("Input priority leaked to other hand");
                var dial=desk.all.Find(p=>p.ch==i+1&&p.code==25);
                var origin=new Vector3(dial.cx,dial.cy,180);
                desk.Update(i,origin,0,origin,-Vector3.UnitZ);
                desk.Update(i,origin,10,origin,-Vector3.UnitZ,grip:(mask&(1<<i))!=0);
            }
            if(HeldMask(desk,rails,hands,0)!=mask)throw new Exception("Wrong controller captured");
            desk.Cancel();
            hands[0].resetDown=true;
            if(HeldMask(desk,rails,hands,mask)!=(mask&1))throw new Exception("Reset hand released early");
            hands[0].resetDown=false;
            if(HeldMask(desk,rails,hands,mask)!=0)throw new Exception("Input remained captured");
        }
        settings=prior;
        Console.WriteLine("Downward touch, underside rejection, per-hand priority and reset release passed.");
    }
    static void VerifyBooth(){
        VerifyFaderPause();
        VerifyDialPause();
        VerifyHandGuards();
        VerifyMethods();
        settings=new Options{knobs=0,jogs=0,sliders=0};
        Midi.Verify();
        var log=new List<int>();
        var b=new Booth(log.Add);
        var codes=new HashSet<int>();
        if(b.modules.Length!=3||b.all.Count!=42)throw new Exception("Default modules missing");
        foreach(Part p in b.all){
            if(!codes.Add(p.Message(0)))throw new Exception("Duplicate MIDI address");
            log.Clear();
            Vector3 start=new Vector3(p.cx+p.DX,p.cy+p.DY,p.top);
            if(p.kind==Motion.Jog)start.Y+=55;
            b.Update(0,start+Vector3.UnitZ*19,0);
            b.Update(0,start-Vector3.UnitZ*7,12);
            if(p.owner!=0)throw new Exception("No contact "+p.label);
            b.Update(1,start+Vector3.UnitZ*19,15);
            b.Update(1,start-Vector3.UnitZ*7,25);
            if(p.owner!=0||b.all.Exists(q=>q.owner==1))throw new Exception("Stolen control");
            if(p.kind==Motion.Key){
                if(p.code==38&&log.Count!=0)throw new Exception("Early load");
                for(int i=2;i<=65;i++)b.Update(0,start-Vector3.UnitZ*7,i*12);
                b.Cancel();
                if(log.Count!=2||log[0]!=p.Message(127)||log[1]!=p.Message(0))throw new Exception("Button "+p.label);
            }else{
                b.Update(0,start+(p.kind==Motion.Vertical?Vector3.UnitY:Vector3.UnitX)*18,24);
                b.Cancel();
                if(log.Count!=1||(log[0]&65535)!=p.Message(0))throw new Exception("Motion "+p.label);
            }
        }
        Part a=b.all.Find(p=>p.ch==1&&p.code==36),d=b.all.Find(p=>p.ch==2&&p.code==36);
        Vector3 left=new Vector3(a.cx,a.cy,a.top),right=new Vector3(d.cx,d.cy,d.top);
        log.Clear();
        b.Update(0,left+Vector3.UnitZ*22,0);b.Update(0,left-Vector3.UnitZ*7,121);
        b.Update(0,left+Vector3.UnitZ*65,140);b.Update(0,left-Vector3.UnitZ*7,150);
        b.Update(0,left+Vector3.UnitZ*20+Vector3.UnitX*40,170);b.Update(0,left-Vector3.UnitZ*7,183);
        if(log.Count!=0)throw new Exception("Stale, jump or edge press");
        b.Update(0,left+Vector3.UnitZ*20,200);b.Update(1,right+Vector3.UnitZ*20,200);
        b.Update(0,left-Vector3.UnitZ*7,210);b.Update(1,right-Vector3.UnitZ*7,210);
        b.Cancel();
        if(log.Count!=4||log[0]!=a.Message(127)||log[1]!=d.Message(127))throw new Exception("Independent decks");
        log.Clear();
        a.lit=true;
        Part load=b.all.Find(p=>p.ch==1&&p.code==38);
        Vector3 target=new Vector3(load.cx,load.cy,load.top);
        b.Update(0,target+Vector3.UnitZ*20,0);
        for(int i=1;i<=70;i++)b.Update(0,target-Vector3.UnitZ*7,12*i);
        if(log.Count!=0)throw new Exception("Loaded playing deck");
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--mapping")>=0){booth.Export(FileAt("OVR Deck.midi.xml"));Midi.Guide();}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--ports")>=0){
            Console.WriteLine("MIDI out: "+String.Join(", ",Midi.Ports(false)));
            Console.WriteLine("MIDI in: "+String.Join(", ",Midi.Ports(true)));
        }
        settings=new Options();
        Console.WriteLine("Three modules, "+codes.Count+" controls, independent hands, guarded load, release and contact checks passed.");
    }
}

