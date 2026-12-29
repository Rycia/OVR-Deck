using System;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Diagnostics;
using Valve.VR;

partial class Deck {
    [StructLayout(LayoutKind.Explicit, Size=40)]
    struct Input {
        [FieldOffset(0)] public uint type;
        [FieldOffset(8)] public ushort key;
        [FieldOffset(12)] public uint flags;
    }
    [DllImport("user32.dll", SetLastError=true)]
    static extern uint SendInput(uint count, Input[] inputs, int size);
    static void Toggle() {
        Input down = new Input { type=1, key=0xB3, flags=1 };
        Input up = down;
        up.flags |= 2;
        if (SendInput(2,new[]{down,up},Marshal.SizeOf(typeof(Input))) != 2)
            Console.WriteLine("Windows input failed: "+Marshal.GetLastWin32Error());
        else Console.WriteLine(DateTime.Now.ToLongTimeString()+"  Play / pause sent");
    }

    static Vector3 Pos(HmdMatrix34_t m) { return new Vector3(m.m3,m.m7,m.m11); }
    static Vector3 Back(HmdMatrix34_t m) { return new Vector3(m.m2,m.m6,m.m10); }
    static Vector3 Local(Vector3 v){return new Vector3(Vector3.Dot(v,x),Vector3.Dot(v,y),Vector3.Dot(v,z));}
    static Vector3 x,y,z,center;
    static void Place(HmdMatrix34_t head) {
        Vector3 back = Back(head);
        back.Y=0;
        if (back.LengthSquared()<.01f) back=Vector3.UnitZ;
        back=Vector3.Normalize(back);
        x=Vector3.Cross(Vector3.UnitY,back);
        z=Vector3.UnitY;
        y=Vector3.Cross(z,x);
        center=Pos(head)-settings.forward*.01f*back+settings.height*.01f*Vector3.UnitY;
    }
    static CVROverlay overlay;
    static ulong[] layers=new ulong[1];
    const ETrackingUniverseOrigin Space=ETrackingUniverseOrigin.TrackingUniverseStanding;
    static void Check(EVROverlayError err) {
        if((int)err!=0) throw new Exception(err.ToString());
    }
    static Vector3[] eyes={new Vector3(-.032f,0,0),new Vector3(.032f,0,0)};
    const float RailX=.548f,RailHalf=.132f,RailZ=-.0835f;
    static Grab grab=new Grab();
    class Grab {
        readonly int[] latch=new int[2];
        readonly bool[] down={true,true};
        readonly Vector3[] previous=new Vector3[2];
        public int left,right;
        public bool moving;
        public bool Holding(int side){return latch[side]!=0;}
        static int Near(Vector3 palm){
            Vector3 p=palm-center;
            float side=Vector3.Dot(p,x);
            float dx=Math.Abs(side)-RailX,dy=Math.Max(0,Math.Abs(Vector3.Dot(p,y))-RailHalf);
            float dz=Vector3.Dot(p,z)-RailZ;
            return dx*dx+dy*dy+dz*dz<=.063f*.063f?(side<0?-1:1):0;
        }
        public bool Update(Rig[] hands,bool valid){
            left=right=0;
            bool was=moving;
            Vector3 delta=Vector3.Zero;
            for(int i=0;i<2;i++){
                Rig h=hands[i];
                if(!valid || !h.visible){down[i]=true;latch[i]=0;continue;}
                int rail=Near(h.Palm);
                if(!h.gripped)latch[i]=0;
                else if(!down[i])latch[i]=rail;
                else if(!was && rail!=latch[i])latch[i]=0;
                down[i]=h.gripped;
                Vector3 step=h.controller-previous[i];
                previous[i]=h.controller;
                if(was && step.LengthSquared()>.12f*.12f)latch[i]=0;
                delta+=step*.5f;
                if(rail<0)left=1;
                if(rail>0)right=1;
            }
            moving=latch[0]!=0 && latch[1]!=0;
            if(moving && was)center+=y*Vector3.Dot(delta,y)+z*Vector3.Dot(delta,z);
            for(int i=0;i<2;i++){
                if(latch[i]<0)left=moving?3:2;
                if(latch[i]>0)right=moving?3:2;
            }
            return was || moving;
        }
    }
    static void VerifyGrabs(){
        Vector3 start=center;
        foreach(int side in new[]{-1,1}){
            var g=new Grab();
            var pair=new[]{new Rig(0){visible=true},new Rig(1){visible=true}};
            for(int i=0;i<2;i++){
                var h=pair[i];
                h.controller=start+x*RailX*(i==0?-1:side)+y*(i==0?-.08f:.08f)+z*RailZ;
                h.joints[1]=h.joints[7]=h.joints[22]=h.controller;
            }
            g.Update(pair,true);
            pair[0].gripped=true;
            if(g.Update(pair,true)||!g.Holding(0)||g.Holding(1))throw new Exception("Single grip blocked free hand");
            pair[0].controller+=y*.01f;g.Update(pair,true);
            if(g.moving || center!=start)throw new Exception("Single grip moved deck");
            pair[1].gripped=true;g.Update(pair,true);
            if(!g.moving || center!=start)throw new Exception("Grip acquisition failed");
            foreach(var h in pair)h.controller+=x*.02f+y*.03f+z*.04f;
            g.Update(pair,true);
            if(Vector3.Distance(center,start+y*.03f+z*.04f)>.00001f)throw new Exception("Grab translation failed");
            var end=center;
            pair[1].gripped=false;pair[0].controller+=z*.02f;g.Update(pair,true);
            if(g.moving || center!=end)throw new Exception("Release failed");
            center=start;
            g.Update(pair,false);
            pair[1].gripped=true;g.Update(pair,true);
            if(g.moving)throw new Exception("Tracking recovery moved deck");
            foreach(var h in pair){h.gripped=false;h.joints[1]=h.joints[7]=h.joints[22]=center;}
            g.Update(pair,true);
            foreach(var h in pair)h.gripped=true;
            g.Update(pair,true);
            if(g.moving)throw new Exception("Off-rail grab");
        }
        Console.WriteLine("Same-bar and split-bar grabs, release, missed grips and tracking reset passed.");
    }
    class ResetWatcher {
        HmdMatrix34_t baseline;
        bool initialized,away,explicitReset;
        long due=-1;
        public void Event(EVREventType e,long now){
            switch(e){
                case EVREventType.VREvent_SeatedZeroPoseReset:
                case EVREventType.VREvent_StandingZeroPoseReset:
                case EVREventType.VREvent_ChaperoneUniverseHasChanged:
                case EVREventType.VREvent_ChaperoneRoomSetupFinished:
                    explicitReset=true; due=now+350;break;
            }
        }
        public bool Sample(HmdMatrix34_t origin,long now){
            if(Back(origin).LengthSquared()<.9f)return false;
            if(!initialized){baseline=origin;initialized=true;}
            if(!explicitReset){
                float distance=Vector3.Distance(Pos(origin),Pos(baseline));
                float angle=Vector3.Distance(Back(origin),Back(baseline));
                if(distance>.045f || angle>.06f)away=true;
                // A drag changes the raw origin continuously. Recenter only on return.
                if(!away || distance>.008f || angle>.012f)due=-1;
                else if(due<0)due=now+250;
            }
            if(due<0 || now<due)return false;
            baseline=origin;away=explicitReset=false;due=-1;
            return true;
        }
    }
    static void VerifyResets(HmdMatrix34_t origin){
        var w=new ResetWatcher();
        var shifted=origin; shifted.m3=.3f;
        if(w.Sample(origin,0)||w.Sample(shifted,100)||w.Sample(shifted,800)||
           w.Sample(origin,900)||w.Sample(shifted,950)||w.Sample(origin,1400)||
           !w.Sample(origin,1700)||w.Sample(origin,2000))throw new Exception("Space reset test failed");
        w.Event(EVREventType.VREvent_StandingZeroPoseReset,2100);
        if(w.Sample(shifted,2200)||!w.Sample(shifted,2500)||w.Sample(shifted,2900))
            throw new Exception("Standing reset test failed");
        w.Event(EVREventType.VREvent_SeatedZeroPoseReset,3000);
        if(!w.Sample(origin,3400))throw new Exception("Seated reset test failed");
        Console.WriteLine("Space drag, return, standing and seated reset tests passed.");
    }
    static void Calibrate(Rig r,HmdMatrix34_t pose,int side){
        if(settings.shiftX!=0||settings.shiftY!=0||settings.shiftZ!=0){
            var shift=Transform(pose,new Vector3((side==0?-1:1)*settings.shiftX,settings.shiftY,-settings.shiftZ)*.001f)-Pos(pose);
            for(int j=1;j<=25;j++)r.joints[j]+=shift;
        }
        if(settings.hand==100 && settings.pitch==0 && settings.yaw==0 && settings.roll==0)return;
        const float rad=(float)Math.PI/180;
        float mirror=side==0?1:-1;
        Quaternion q=Quaternion.CreateFromAxisAngle(new Vector3(pose.m1,pose.m5,pose.m9),settings.yaw*mirror*rad)*
            Quaternion.CreateFromAxisAngle(new Vector3(pose.m0,pose.m4,pose.m8),settings.pitch*rad)*
            Quaternion.CreateFromAxisAngle(Back(pose),settings.roll*mirror*rad);
        Vector3 wrist=r.joints[1];
        for(int j=2;j<=25;j++)r.joints[j]=wrist+Vector3.Transform(r.joints[j]-wrist,q)*(settings.hand*.01f);
    }
    // Offline only. Synchronize each sample to the GPU event, letting the
    // previous frame timestamp resolve before the next Draw polls it.
    static void TextureBench(){
        int paint=skins.FindIndex(f=>f.name=="Preset"&&f.Supports(3));
        if(paint<1)throw new Exception("Texture benchmark requires the bundled Preset");
        var head=new HmdMatrix34_t{m0=1,m5=1,m10=1};Place(head);
        var view=new Stereo();
        var hands=new Rig[0];
        settings=new Options{adaptive=TextureBit,shadows=2,memory=4};
        using(surface=new Surface(1024,1)){
            Action draw=()=>{view.Render(head,eyes,hands,0,false);};
            draw();int shared=materialBytes;
            settings.skinA=SkinIndex(new[]{3},0);draw();
            if(materialBytes<=shared)throw new Exception("Specialty maps missing");
            settings.skinA=0;draw();
            if(materialBytes!=shared)throw new Exception("Specialty maps retained");
            settings.skinA=paint;draw();int one=materialBytes;
            settings.skinB=paint;draw();int pair=materialBytes;
            settings.skinMixer=paint;draw();int all=materialBytes;
            Console.WriteLine("Material MiB Studio {0:F2}, one deck {1:F2}, both {2:F2}, plus mixer {3:F2}",
                shared/1048576.0,one/1048576.0,pair/1048576.0,all/1048576.0);
            if(one<=shared||pair!=one||all<=pair)throw new Exception("Texture sharing");
            int previous=Int32.MaxValue;
            TexturePressure(1000,257,256,0);
            if(TextureTarget!=1024)throw new Exception("Configured budget pressure");
            textureLimit=2048;
            for(int cap=2048;cap>=256;cap/=2){
                if(cap<2048)TexturePressure(128,0,1024,0);
                draw();
                if(TextureTarget!=cap||materialBytes>=previous)throw new Exception("Texture pressure");
                previous=materialBytes;
                float[] samples=new float[121];
                var clock=Stopwatch.StartNew();
                for(int k=-80;k<samples.Length;k++){
                    while(!surface.Ready()){
                        if(clock.ElapsedMilliseconds>30000)throw new TimeoutException("Texture benchmark");
                        System.Threading.Thread.Yield();
                    }
                    draw();if(k>=0)samples[k]=stats.gpu;
                }
                Array.Sort(samples);
                Console.WriteLine("Texture {0} materials {1:F2} skins {2:F2} MiB median {3:F3} p95 {4:F3} ms draws {5}",
                    cap,materialBytes/1048576.0,skinBytes/1048576.0,samples[60],samples[114],stats.draws);
            }
            for(int cap=512;cap<=2048;cap*=2){
                for(int i=0;i<5;i++)TexturePressure(1024,128,1024,surface.Growth);
                if(TextureTarget!=cap/2)throw new Exception("Texture hysteresis");
                TexturePressure(1024,128,1024,surface.Growth);draw();
                var timer=Stopwatch.StartNew();
                while(surface.Restoring){
                    if(timer.ElapsedMilliseconds>30000)throw new TimeoutException("Map restoration");
                    System.Threading.Thread.Sleep(5);draw();
                }
                if(TextureTarget!=cap||materialBytes<=previous)throw new Exception("Texture recovery");
                previous=materialBytes;
            }
            if(materialBytes!=all)throw new Exception("Incomplete texture restore");
            settings.skinA=settings.skinB=settings.skinMixer=0;draw();
            if(materialBytes!=shared)throw new Exception("Texture eviction");
            settings.adaptive=0;settings.texture=2;TexturePressure(0,600,128,0);draw();
            if(TextureTarget!=1024)throw new Exception("Fixed texture ceiling");
            Console.WriteLine("Sharing, eviction, pressure, restoration and fixed ceiling passed.");
        }
    }
    static void LightingBench(){
        var head=new HmdMatrix34_t{m0=1,m5=1,m10=1};
        Place(head);
        var view=new Stereo();
        settings.adaptive=0;
        var hands=new[]{Fixture(0,center-x*.19f-y*.08f+z*.05f,x,y,.15f),
            Fixture(1,center+x*.19f-y*.08f+z*.05f,x,y,.2f)};
        using(surface=new Surface(1024,1)){
            for(int pass=0;pass<4;pass++){
                int size=pass==0?1024:2048,aa=pass==0?1:4;
                bool moving=pass>=2;
                settings.skinA=settings.skinB=pass==3?SkinIndex(new[]{5},0):0;
                settings.skinMixer=pass==3?SkinIndex(new[]{3},0):0;
                view.lod=pass==0?7:0;
                settings.shadows=pass==0?1:2;
                surface.Resize(size,aa);view.Reanchor();
                float[] samples=new float[121];
                var clock=Stopwatch.StartNew();
                for(int k=-80;k<samples.Length;k++){
                    if(moving)hands[0].joints[10]+=x*((k&1)==0?.004f:-.004f);
                    view.Render(head,eyes,hands,pass==0?1:0,false);
                    if(k>=0)samples[k]=stats.gpu;
                    while(!surface.Ready()){
                        if(clock.ElapsedMilliseconds>30000)throw new TimeoutException("GPU benchmark");
                        System.Threading.Thread.Yield();
                    }
                }
                Array.Sort(samples);
                if(samples[60]<=0)throw new Exception("Missing GPU timestamps");
                Console.WriteLine("Lighting {0} {1}px {2}x median {3:F3} p95 {4:F3} ms draws {5}",pass,size,aa,samples[60],samples[114],stats.draws);
            }
        }
    }
    static void VerifyStereo(){
        var head=new HmdMatrix34_t{m0=1,m5=1,m10=1};
        var check=new Rig(0);
        settings.hand=125;settings.yaw=30;
        for(int i=0;i<2;i++){
            check.joints[10]=-Vector3.UnitZ;
            Calibrate(check,head,i);
            if(Math.Abs(check.joints[10].X-(i==0?-.625f:.625f))>.0001f ||
                Math.Abs(check.joints[10].Length()-1.25f)>.0001f)throw new Exception("Wrist calibration failed");
        }
        settings=new Options{shiftX=10,shiftY=-5,shiftZ=20};
        for(int i=0;i<2;i++){
            var h=new Rig(i);
            Calibrate(h,head,i);
            if(Vector3.Distance(h.joints[10],new Vector3(i==0?-.01f:.01f,-.005f,-.02f))>.00001f||h.joints[1]!=h.joints[10])
                throw new Exception("Hand position calibration");
        }
        settings=new Options();
        Place(head);
        var view=new Stereo();
        VerifyQuality();VerifyBooth(); VerifyGrabs(); VerifyResets(head); view.VerifyAnchor(head,eyes);view.VerifyFit(head,eyes);
        int n=Array.IndexOf(Environment.GetCommandLineArgs(),"--large")>=0?3072:1536;
        if(eco)n=n*3/4;
        int count=0,diff=0,coverage=0,gold=0;
        using(surface=new Surface(n)){
            var rig=new Rig(0){visible=true};
            // A synthetic open hand in front of the button for the GPU check.
            Vector3 wrist=center-x*.17f-y*.07f+z*.045f;
            rig.joints[1]=wrist;
            for(int finger=0;finger<5;finger++){
                int first=finger==0?2:1+5*finger;
                int end=5+5*finger;
                for(int j=first;j<=end;j++){
                    float t=(float)(j-first)/(end-first);
                    float across=finger==0?.027f+.051f*t:(2.5f-finger)*(.018f+.014f*t);
                    float reach=finger==0?.028f+.046f*t:.067f+t*(.115f-.012f*Math.Abs(2-finger));
                    rig.joints[j]=wrist+x*across+y*reach;
                }
            }
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"--render-test")>=0){
                var savedCenter=center;
                center=Pos(head)-z*.55f;
                var empty=new Rig[0];
                foreach(var part in booth.all)if(part.kind==Motion.Dial)part.value=part.ch==1?.32f:.68f;
                view.Reanchor();view.Render(head,eyes,empty,0,false);
                var neutral=surface.Capture();
                surface.RedFixture();
                view.Render(head,eyes,empty,0,false);
                var tinted=surface.Capture();int shifted=0;
                for(int j=0;j<tinted.Length;j++)if(tinted[j]!=neutral[j])shifted++;
                if(shifted<500)throw new Exception("Missing scene tint");
                Console.WriteLine("Synthetic scene tint shifted "+shifted+" pixels");
                surface.SceneTint(false);
                int prior=activeShadows;activeShadows=3;
                var resting=new[]{Fixture(0,center-x*.19f-y*.08f+z*.05f,x,y,.15f)};
                settings.contacts=0;view.Render(head,eyes,resting,0,false);
                var bare=surface.Capture();
                settings.contacts=1;view.Render(head,eyes,resting,0,false);
                var shaded=surface.Capture();int contacts=0;
                for(int j=0;j<bare.Length;j++)if(bare[j]!=shaded[j])contacts++;
                if(contacts<100)throw new Exception("Missing contact shadows");
                Console.WriteLine("Contact shadows changed "+contacts+" pixels");
                activeShadows=prior;
                int[] fixedCaps=null;
                for(int rotate=0;rotate<2;rotate++){
                    settings.rotateText=rotate;
                    view.Reanchor();view.Render(head,eyes,empty,0,false);
                    var caps=surface.Capture();
                    if(rotate==0)fixedCaps=caps;
                    else {
                        int changed=0;
                        for(int k=0;k<caps.Length;k++)if(fixedCaps[k]!=caps[k])changed++;
                        if(changed<100)throw new Exception("Dial labels did not rotate");
                        Console.WriteLine("Dial lettering changed "+changed+" stereo pixels.");
                    }
                    if(Array.IndexOf(Environment.GetCommandLineArgs(),"--dials")>=0)
                        view.BoothPreview(rotate==0?"Fixed.png":"Rotate.png");
                }
                foreach(var part in booth.all)if(part.kind==Motion.Dial)part.value=part.defaultValue;
                center=savedCenter;view.Reanchor();
                view.VerifyCalibration(head);
                view.VerifyCulling(head,rig);
                surface.Resize(n,4);view.Reanchor();
            }
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"--bench")>=0){
                var pair=new[]{rig,rig};
                for(int i=0;i<10;i++)view.Render(head,eyes,pair,0,false);
                surface.Capture();
                var timer=Stopwatch.StartNew();
                for(int i=0;i<100;i++)view.Render(head,eyes,pair,0,false);
                surface.Capture();
                Console.WriteLine("100 stereo frames plus readback (ms): "+timer.ElapsedMilliseconds);
            }
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"--resize-test")>=0){
                foreach(int post in new[]{0,1,2}){
                    int width=post==1?1320:1032,height=post==1?1080:1104;
                    surface.Resize(width,post==2?2:1,post,height);
                    view.Reanchor();view.Render(head,eyes,new[]{rig},0,false);
                    int[] shot=surface.Capture();
                    if(shot.Length!=2*width*height)throw new Exception("Stereo dimensions");
                    int l=0,r=0;
                    for(int j=0;j<shot.Length;j++)if(shot[j]!=0){if(j%(width*2)<width)l++;else r++;}
                    if(l<5000||r<5000)throw new Exception("Rectangular stereo missing");
                }
                Console.WriteLine("Portrait and landscape stereo, post AA and readback passed");
                surface.Resize(0,1);surface.Resize(1024,1);
                view.Render(head,eyes,new[]{rig},0,false);
                surface.Capture();
                if(!surface.Ready())throw new Exception("GPU fence not ready");
                surface.Resize(n,4);
                Console.WriteLine("Pause, low graphics, GPU completion and restore passed.");
            }
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"--perf")>=0){
                var pair=new[]{rig,rig};
                foreach(int level in new[]{0,2,4,0}){
                    int size=level==0?2880:level==2?1920:1024,aa=level==0?8:level==2?2:1;
                    if(surface!=null)surface.Resize(0,1);
                    surface.Resize(size,aa);
                    settings.shadows=level==4?0:1;
                    for(int i=0;i<12;i++)view.Render(head,eyes,pair,0,false);
                    surface.Capture();
                    var watch=Stopwatch.StartNew();
                    for(int i=0;i<100;i++)view.Render(head,eyes,pair,0,false);
                    var capture=surface.Capture();
                    Console.WriteLine(size+" aa "+aa+" 100 frames and readback "+watch.ElapsedMilliseconds+" ms");
                    if(!Array.Exists(capture,v=>v!=0))throw new Exception("Empty resized target");
                }
                settings.shadows=2;surface.Resize(n,4);
            }
            view.Render(head,eyes,new[]{rig},0,false);
            int[] pixels=surface.Capture();
            for(int j=0;j<n;j++)for(int i=0;i<n;i++){
                int k=j*2*n+i;
                int alpha=(int)((uint)pixels[k]>>24);
                if(alpha!=0)count++;
                if(alpha>0 && alpha<255)coverage++;
                if((pixels[k]&255)==255 && (pixels[k]>>8&255)>=190 && (pixels[k]>>16&255)<140)gold++;
                if(pixels[k]!=pixels[k+n])diff++;
            }
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"--capture")>=0)view.Preview();
            booth.anim[62]=new Vector4(.29f-.025f, -.008f, .018f,2);
            view.Render(head,eyes,new[]{rig},0,false);
            var cursorPixels=surface.Capture();
            booth.anim[60]=new Vector4(Local(rig.joints[10]-center),1);
            view.Render(head,eyes,new[]{rig},0,false);
            var beamPixels=surface.Capture();
            int beamChanges=0;
            for(int i=0;i<beamPixels.Length;i++)if(cursorPixels[i]!=beamPixels[i])beamChanges++;
            if(beamChanges<10)throw new Exception("Missing pointer geometry");
            Console.WriteLine("Beam changed "+beamChanges+" stereo pixels.");
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"--beam")>=0){
                var direction=Vector3.Normalize(x*.81f+y*.48f-z*.36f);
                var across=Vector3.Normalize(Vector3.Cross(direction,z));
                var target=center+x*.265f-y*.008f+z*.018f;
                var point=Fixture(0,Vector3.Zero,across,direction,1);
                var open=Fixture(0,Vector3.Zero,across,direction,0);
                for(int j=6;j<=10;j++)point.joints[j]=open.joints[j];
                var delta=target-Vector3.Normalize(point.joints[8]-point.joints[7])*.32f-point.joints[10];
                for(int j=1;j<=25;j++)point.joints[j]+=delta;
                point.PointRay(head);
                var localTip=Local(point.joints[10]-center)*1000;
                booth.Update(0,localTip,0,localTip,point.aim,Vector3.UnitY,false,false,point.pointing);
                if(booth.anim[60].W!=1||booth.anim[62].W!=2)throw new Exception("Point fixture missed jog");
                if(Vector3.Distance(new Vector3(booth.anim[62].X,booth.anim[62].Y,booth.anim[62].Z),Local(target-center))>.0001f)
                    throw new Exception("Beam deviates from extended index");
                view.Render(head,eyes,new[]{point},0,false);
                view.BoothPreview();
                booth.Cancel();
            }
            booth.anim[60]=Vector4.Zero;
            booth.anim[62]=Vector4.Zero;
            if(Array.IndexOf(cursorPixels,unchecked((int)0xffa6ff3b))<0)
                throw new Exception("Aim dot missing");
            booth.all[6].owner=0;booth.all[6].depth=7;
            view.Render(head,eyes,new[]{rig},0,true);
            int[] pressed=surface.Capture();
            booth.all[6].owner=-1;booth.all[6].depth=0;
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"--materials")>=0){
                for(int k=1;k<=3;k++){
                    settings.shadows=k==2?0:k;
                    view.Render(head,eyes,new[]{rig},0,false);
                    int[] other=surface.Capture();
                    int changed=0;
                    for(int j=0;j<other.Length;j++)if(other[j]!=pixels[j])changed++;
                    Console.WriteLine("Shadow comparison "+k+" changed pixels "+changed);
                    if(changed<100)throw new Exception("Shadow did not change");
                }
                settings.shadows=2;
            }
            if(Array.IndexOf(pressed,unchecked((int)0xff34beff))<0)
                throw new Exception("Contact ring missing");
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"--player-test")>=0)PlayerA.VerifyPlayer(view,head);
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"--booth")>=0){
                head.m7=.19f;head.m11=-.18f;
                view.Reanchor();
                view.Render(head,new[]{Vector3.Zero,Vector3.Zero},new Rig[0],0,false);
                view.BoothPreview();
            }
        }
        Console.WriteLine("Antialiased edge pixels: "+coverage+", gold fingertip pixels: "+gold);
        if(count<15000 || diff<500 || coverage<100 || gold<10 || Marshal.SizeOf(typeof(Input))!=40 ||
            Rig.Gesture(false,false,true,false)!=4 || Rig.Gesture(true,false,true,false)!=3 ||
            Rig.Gesture(true,true,true,true)!=1)
            throw new Exception("Stereo or gesture test failed");
        for(int id=0;id<8;id++){
            byte[] msg=new byte[40];
            System.Text.Encoding.ASCII.GetBytes("/avatar/parameters/GestureLeft").CopyTo(msg,0);
            msg[32]=44; msg[33]=105; msg[39]=(byte)id;
            Parse(msg,0,msg.Length);
            if(gestures[0]!=id)throw new Exception("OSC gesture test failed");
        }
        gestures[0]=-1;
        Console.WriteLine("Stereo mesh pixels: "+count+"; distinct eye pixels: "+diff);
    }
    static volatile bool quit;
    static bool probe;

    static bool eco;
    static void Run(CVRSystem vr) {
        overlay=OpenVR.Overlay;
        if(overlay==null) throw new Exception("SteamVR overlay interface unavailable");
        InitHands();
        Check(overlay.CreateOverlay("rycia.ovrdeck.stereo","OVR Deck",ref layers[0]));
        Stereo.Setup();
        if(probe){
            // Check runtime support before any texture is bound or visible.
            Stereo.DashboardHands(true);
            bool enabled=false;
            Check(overlay.GetOverlayFlag(layers[0],VROverlayFlags.VisibleInDashboard,ref enabled));
            if(!enabled)throw new Exception("Dashboard hands flag missing");
            Stereo.DashboardHands(false);
            Check(overlay.GetOverlayFlag(layers[0],VROverlayFlags.VisibleInDashboard,ref enabled));
            if(enabled)throw new Exception("Dashboard hands flag retained");
            Console.WriteLine("Dashboard hand visibility flags passed.");
        }
        ReadHeadset(vr);
        settings=LoadSettings();
        if(!probe)TempoFeed.Start();
        if(probe)Midi.Init(null);
        else Midi.StartProfiles(System.IO.Path.Combine(dataDir,"Profiles.xml"),System.IO.Path.GetFullPath(FileAt(@"..\..\Presets\Midi")));
        if(probe&&Array.IndexOf(Environment.GetCommandLineArgs(),"--startup")<0)settings.adaptive=0;
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--safe")>=0){
            settings.texture=0;settings.cap=probe?0:1;settings.filter=0;settings.glow=settings.reflections=settings.detail=settings.mesh=0;settings.resolution=50;settings.aa=1;settings.shadows=0;settings.adaptive=0;
        }
        if(!probe)LocalPlayer.Start(dataDir);
        OpenPanel();RefreshBudget();
        Stereo view=null;
        for(int i=0;i<2;i++)eyes[i]=Pos(vr.GetEyeToHeadTransform((EVREye)i));
        var rigs=new[]{new Rig(0),new Rig(1)};
        int frames=0;bool probeChanged=false;
        bool steady=Array.IndexOf(Environment.GetCommandLineArgs(),"--steady")>=0;
        var poses=new TrackedDevicePose_t[OpenVR.k_unMaxTrackedDeviceCount];

        var pace=new FrameClock(vr,overlay);
        var clock=Stopwatch.StartNew();
        var reset=new ResetWatcher();
        long nextCheck=0,nextResolution=2000,nextFocus=0;
        bool foreground=false,paused=true,preview=false;
        int lastIdle=-1;
        long nextEye=0,nextHeadset=0;
        
        double nextRender=0;
        int shown=-1;
        bool place=true;
        Console.WriteLine("Waiting for tracking. Open OVR Deck in SteamVR for settings.");
        while(!quit && !stopRequest.WaitOne(0)) {
            if(!paused)pace.Wait();
            if(!probe){PlayerA.Tick(clock.ElapsedMilliseconds);PlayerB.Tick(clock.ElapsedMilliseconds);LocalPlayer.TickPreparation(clock.ElapsedMilliseconds);}
            if(probe && surface!=null && surface.size>0 && frames==12 && !probeChanged && !steady){
                probeChanged=true;
                settings.aa=2;settings.resolution=50;
                RestartGraphics();Upload();
                Console.WriteLine("Probe refreshed both textures.");
            }

            if(probe && clock.ElapsedMilliseconds>3500) {
                if(!overlay.IsDashboardVisible() && (shown<0 || !overlay.IsOverlayVisible(layers[0])))
                    throw new Exception("No visible overlay. Check headset tracking and close the dashboard.");

                Console.WriteLine(pace.Stats());
                Console.WriteLine(monitor.Summary());
                Console.WriteLine("Shortest submit interval "+pace.ShortestMs.ToString("F4")+" ms");
                Console.WriteLine("SteamVR visible, "+frames+" frames. Scene PID: "+OpenVR.Applications.GetCurrentSceneProcessId());
                return;
            }
            VREvent_t ev=new VREvent_t();
            for(int e=0;e<64&&vr.PollNextEvent(ref ev,(uint)Marshal.SizeOf(typeof(VREvent_t)));e++) {
                PlayerA.KeyEvent((EVREventType)ev.eventType);PlayerB.KeyEvent((EVREventType)ev.eventType);
                reset.Event((EVREventType)ev.eventType,clock.ElapsedMilliseconds);
                if(ev.trackedDeviceIndex==0&&ev.eventType>=100&&ev.eventType<=102){
                    if(ev.eventType==(uint)EVREventType.VREvent_TrackedDeviceActivated)connected=false;
                    nextHeadset=0;
                }
                if(ev.eventType==(uint)EVREventType.VREvent_Quit) {
                    vr.AcknowledgeQuit_Exiting(); return;
                }
            }
            if(recover!=null&&recover.WaitOne(0)){
                Click(96);dirty=true;place=true;armedScene=0;nextFocus=0;
                Console.WriteLine("Low graphics requested.");
            }
            if(recenterRequest!=null&&recenterRequest.WaitOne(0)){
                place=true;armedScene=0;nextFocus=0;
                Console.WriteLine("Recenter requested by launcher.");
            }
            if(clock.ElapsedMilliseconds>=nextHeadset){
                nextHeadset=clock.ElapsedMilliseconds+1500;
                if(ReadHeadset(vr)){
                    if(view!=null&&connected){view.Configure(vr);view.Reanchor();}
                    nextEye=0;nextResolution=0;nextRender=0;place=true;
                    if(connected)pace.Resume();
                    if(!paused){
                        overlay.HideOverlay(layers[0]);overlay.ClearOverlayTexture(layers[0]);
                        shown=-1;grab=new Grab();booth.Cancel();CaptureHands(0);monitor.Pause();
                        if(surface!=null)surface.Resize(0,1);
                        paused=true;
                    }
                    foreach(var rig in rigs)rig.ResetAim();
                }
            }
            bool dashboard=overlay.IsDashboardVisible();
            if(dashboard&&paused)pace.RefreshIfDue();
            if(dashboard&&PollPanel()){place=true;armedScene=0;nextFocus=0;}
            if(quit)break;
            long elapsed=clock.ElapsedMilliseconds;
            if(!dashboard&&elapsed>=nextFocus){
                nextFocus=elapsed+120;
                foreground=Focused();
            }
            bool wantPreview=PreviewActive(dashboard,dashboard&&overlay.IsOverlayVisible(panel));
            if(wantPreview!=preview){
                // A single stereo layer is shared. Never expose the previous booth texture
                // in the dashboard, or leave preview hands at the dashboard pose on exit.
                Check(overlay.HideOverlay(layers[0]));
                overlay.ClearOverlayTexture(layers[0]);
                shown=-1;grab=new Grab();booth.Cancel();CaptureHands(0);quality.Pause();monitor.Pause();
                preview=wantPreview;
                Stereo.DashboardHands(preview);
                if(view!=null)view.Reanchor();
                foreach(var rig in rigs)rig.ResetAim();
                nextRender=0;nextEye=0;
                if(!preview)nextFocus=0;
                Console.WriteLine(preview?"Calibration preview on":"Calibration preview off");
            }
            bool idle=!connected||!preview&&(dashboard||!foreground);
            if(!idle){
                vr.GetDeviceToAbsoluteTrackingPose(Space,pace.Prediction(),poses);
                idle=!poses[0].bPoseIsValid;
            }
            int idleReason=preview?(idle?3:4):dashboard?1:!foreground?2:idle?3:0;
            if(lastIdle!=idleReason){
                lastIdle=idleReason;
                Console.WriteLine(idleReason==1?"Paused for dashboard":idleReason==2?"Paused after tab out":idleReason==3?"Waiting for valid headset pose":idleReason==4?"Hands only":"Headset active");
            }
            if(idle){
                if(!paused){
                    Check(overlay.HideOverlay(layers[0]));
                    shown=-1;grab=new Grab();booth.Cancel();CaptureHands(0);quality.Pause();monitor.Pause();
                    overlay.ClearOverlayTexture(layers[0]);
                    if(surface!=null)surface.Resize(0,1);
                    paused=true;dirty=true;

                }
                stopRequest.WaitOne(dashboard?32:120);
                continue;
            }
            if(elapsed>=nextResolution){
                nextResolution=elapsed+2500;RefreshBudget();

            }
            if(paused){
                if(view==null){view=new Stereo();view.Configure(vr);}
                // Initialization can take many display periods. Discard the old poses.
                if(surface==null||surface.size==0)RestartGraphics(preview);
                vr.GetDeviceToAbsoluteTrackingPose(Space,pace.Prediction(),poses);
                if(!poses[0].bPoseIsValid){stopRequest.WaitOne(32);continue;}
                nextEye=0;
                foreach(var rig in rigs)rig.ResetAim();
                view.Reanchor();
                pace.Resume();paused=false;nextRender=0;
                elapsed=clock.ElapsedMilliseconds;
            }

            if(elapsed>=nextEye){
                nextEye=elapsed+1500;
                for(int eye=0;eye<2;eye++)eyes[eye]=Pos(vr.GetEyeToHeadTransform((EVREye)eye));
            }
            long begin=Stopwatch.GetTimestamp();
            if(clock.ElapsedMilliseconds>=nextCheck){
                nextCheck=clock.ElapsedMilliseconds+50;
                if(reset.Sample(vr.GetRawZeroPoseToStandingAbsoluteTrackingPose(),clock.ElapsedMilliseconds)){
                    place=true;
                    Console.WriteLine("Tracking origin reset. Repositioning deck.");
                }
            }
            if(place&&!preview) {
                Place(poses[0].mDeviceToAbsoluteTracking);
                place=false; grab=new Grab();view.Reanchor();
                booth.Cancel();CaptureHands(0);
                Console.WriteLine("Touch with either gold index fingertip. Hold both grips on one or both rails to reposition.");
            }
            bool valid=UpdateInputs();
            long now=clock.ElapsedMilliseconds;
            if(!preview)Midi.Poll();
            for(int i=0;i<2;i++){
                uint id=vr.GetTrackedDeviceIndexForControllerRole(i==0?ETrackedControllerRole.LeftHand:ETrackedControllerRole.RightHand);
                var r=rigs[i];
                id=r.SourceDevice(id,valid);
                if(id>=poses.Length || !poses[id].bPoseIsValid){

                    r.visible=false;r.ResetAim();continue;
                }
                r.Sample(poses[id].mDeviceToAbsoluteTracking,valid,preview);
                Calibrate(r,poses[id].mDeviceToAbsoluteTracking,i);
                if(!preview)r.PointRay(poses[id].mDeviceToAbsoluteTracking);
            }
            if(preview){
                bool fallback=rigs[0].visible&&rigs[0].calibrationOpen||rigs[1].visible&&rigs[1].calibrationOpen;
                if(openPreview!=fallback){openPreview=fallback;dirty=true;}
            }
            if(!preview){
                bool handling=grab.Update(rigs,valid);
                for(int i=0;i<2;i++){
                    if(handling||grab.Holding(i)||!rigs[i].visible){booth.Release(i);continue;}
                    var hand=rigs[i];
                    booth.Update(i,Local(hand.joints[10]-center)*1000,now,
                        Local(hand.controller-center)*1000,hand.aim,hand.controllerUp,hand.clicked,hand.gripped,hand.pointing,Local(hand.rayStart-center)*1000,hand.indexExtended,hand.resetDown,hand.PointsDown());
                }
            }
            CaptureHands(valid&&!preview?HeldMask(booth,grab,rigs,captureMask):0);
            var head=poses[0].mDeviceToAbsoluteTracking;
            if(!view.Visible(head,rigs,preview)){
                if(shown>=0){Check(overlay.HideOverlay(layers[0]));shown=-1;}
                quality.Pause();monitor.Pause();nextRender=0;
                continue;
            }
            if(!preview){
                float distance=Vector3.Distance(Pos(head),center);
                distant=distance>(distant?1.35f:1.65f);
            }
            RestartGraphics(preview);
            double ms=clock.Elapsed.TotalMilliseconds;
            bool due=Target(pace.Hz)>=pace.Hz||ms>=nextRender;
            bool ready=due&&surface.Ready();
            // Measure sustained rendering only. First-frame uploads and probe readback are startup costs.
            if(!preview&&shown>=0)quality.Tick(clock.ElapsedMilliseconds,pace.Hz,ready);
            if(!ready){if(!preview)monitor.Tick(elapsed,pace.Hz,false,due,begin);continue;}
            double step=1000.0/Target(pace.Hz);
            nextRender=Target(pace.Hz)>=pace.Hz?0:nextRender<ms-step?ms+step:nextRender+step;
            if(!preview&&(settings.mesh==0||Reduce(MeshBit)))view.lod|=4;
            long drawWait;
            if(!pace.DrawSlot(out drawWait))continue;
            begin+=drawWait;
            surface.SceneTint(!preview&&settings.world!=0&&settings.reflections!=0&&!Reduce(ReflectionBit));
            var plane=view.Render(head,eyes,rigs,settings.reflections==0||Reduce(ReflectionBit)?1:settings.reflections==2?-1:0,false,preview);
            long waited;
            if(!pace.SubmitSlot(out waited))continue;
            view.Submit(plane);pace.Submitted();
            begin+=waited;
            if(!preview&&shown>=0)monitor.Tick(clock.ElapsedMilliseconds,pace.Hz,true,false,begin);
            view.Reveal(shown<0);
            if(preview){shown=1;continue;}
            if(frames++==0){
                Console.WriteLine("First stereo frame"+" / visibility "+view.mask+" / triangles "+stats.triangles+" / IPD mm "+(Vector3.Distance(eyes[0],eyes[1])*1000).ToString("F1"));
                if(probe){
                    var pixels=surface.Capture();
                    int left=0,right=0;
                    for(int j=0;j<pixels.Length;j++)if(pixels[j]!=0){if(j%(surface.size*2)<surface.size)left++;else right++;}
                    Console.WriteLine("Probe coverage "+left+" / "+right);
                    if((view.mask&15)!=15||left<10000||right<10000)throw new Exception("First frame missing booth");
                }
            }
            if(probe && frames==32)view.ProbeRays(rigs);
            if(!probe && frames==300)Console.WriteLine(pace.Stats());
            shown=1;
        }
    }
    static EventWaitHandle stopRequest,recover,recenterRequest;
    const string RecenterName=@"Local\RyciaOVRDeckRecenter";
    const string RecoveryName=@"Local\RyciaOVRDeckLowGraphics";
    static string StopName(int pid){return @"Local\RyciaOVRDeckStop-"+pid;}
    static bool TakeOwnership(Mutex lifetime){
        using(var gate=new Mutex(false,@"Local\RyciaOVRDeckLaunch")){
            try{if(!gate.WaitOne(12000))return false;}catch(AbandonedMutexException){}
            try{
                var self=Process.GetCurrentProcess();
                var current=new Version(FileVersionInfo.GetVersionInfo(typeof(Deck).Assembly.Location).FileVersion);
                var root=System.IO.Path.GetFullPath(FileAt(@"..\..\\Build"));
                foreach(string processName in new[]{"OVR Deck","OVR Deck 3D"})
                foreach(var other in Process.GetProcessesByName(processName))using(other){
                    if(other.Id==self.Id || other.SessionId!=self.SessionId)continue;
                    try{
                        var file=new System.IO.FileInfo(other.MainModule.FileName);
                        var folder=file.Directory;
                        Version older;
                        if(folder.Parent==null || !string.Equals(folder.Parent.FullName,root,StringComparison.OrdinalIgnoreCase)
                            || !file.Name.Equals(processName+".exe",StringComparison.OrdinalIgnoreCase)
                            || !Version.TryParse(folder.Name,out older) || older>=current
                            || FileVersionInfo.GetVersionInfo(file.FullName).FileVersion!=folder.Name)continue;
                        Console.WriteLine("Replacing build "+older);
                        EventWaitHandle signal;
                        if(EventWaitHandle.TryOpenExisting(StopName(other.Id),out signal)){
                            using(signal)signal.Set();
                        }else other.CloseMainWindow();
                        if(!other.WaitForExit(1500)){
                            other.Kill();
                            if(!other.WaitForExit(3000))return false;
                        }
                    }catch(InvalidOperationException){}
                }
                try{if(!lifetime.WaitOne(0))return false;}catch(AbandonedMutexException){}
                stopRequest=new EventWaitHandle(false,EventResetMode.ManualReset,StopName(self.Id));
                return true;
            }finally{gate.ReleaseMutex();}
        }
    }
    static bool tagReaderReady;
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr LoadLibraryEx(string path,IntPtr file,uint flags);
    [DllImport("kernel32.dll",ExactSpelling=true,CharSet=CharSet.Ansi)]
    static extern IntPtr GetProcAddress(IntPtr module,string name);
    static void NativeLibrary(string path,string export){
        // Keep one reference for the lifetime of the process. Search only
        // beside this DLL and in System32 for its native dependencies.
        var handle=LoadLibraryEx(path,IntPtr.Zero,0x100|0x800);
        if(handle==IntPtr.Zero)throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        if(GetProcAddress(handle,export)==IntPtr.Zero)throw new EntryPointNotFoundException(export);
    }
    static bool Libraries(bool offline){
        string dir=FileAt("Library");
        if(!System.IO.Directory.Exists(dir)&&!System.IO.Directory.Exists(FileAt("Config"))&&
            !System.IO.Directory.Exists(FileAt("Assets"))&&offline)dir=AppDomain.CurrentDomain.BaseDirectory;
        bool fatal=false;
        var failures=new System.Text.StringBuilder();
        foreach(string name in new[]{"openvr_api.dll","DeckRenderer.dll","TagLibSharp.dll"}){
            string path=System.IO.Path.Combine(dir,name);
            bool tags=name=="TagLibSharp.dll";
            try{
                System.IO.File.GetAttributes(path);
                if(tags){
                    var assembly=System.Reflection.Assembly.LoadFrom(path);
                    assembly.GetType("TagLib.File",true);
                    if(assembly.GetName().Name!="TagLibSharp")throw new BadImageFormatException("Wrong metadata library");
                    AppDomain.CurrentDomain.AssemblyResolve+=delegate(object sender,ResolveEventArgs ev){
                        return new System.Reflection.AssemblyName(ev.Name).Name=="TagLibSharp"?assembly:null;
                    };
                    tagReaderReady=true;
                }else NativeLibrary(path,name=="DeckRenderer.dll"?"Start":"VR_IsRuntimeInstalled");
            }catch(Exception ex){
                if(!tags)fatal=true;
                var win=ex as System.ComponentModel.Win32Exception;
                string code=win==null?"HRESULT 0x"+ex.HResult.ToString("X8"):"Win32 "+win.NativeErrorCode;
                Console.Error.WriteLine("DLL load failed ["+code+"] "+path+Environment.NewLine+ex);
                failures.AppendLine(name+" ("+code+")").AppendLine(ex.Message).AppendLine();
            }
        }
        if(failures.Length>0&&!offline){
            string action=fatal?"OVR Deck cannot start.":"OVR Deck can continue with limited metadata. Some tracks may show filenames only.";
            string message=action+"\n\nFailed to load from "+dir+":\n\n"+failures+
                "Check Windows Security > Protection history or your antivirus quarantine. "+
                "Verify the official release ZIP, then use Properties > Unblock if offered and extract a fresh copy.\n\n"+
                "Only for a confirmed false positive, ask your administrator about a file-specific antivirus exclusion for the affected DLL. "+
                "Do not exclude the whole folder or disable protection.\n\nLogs: "+logs;
            System.Windows.Forms.MessageBox.Show(message,"OVR Deck - Library error",
                System.Windows.Forms.MessageBoxButtons.OK,fatal?System.Windows.Forms.MessageBoxIcon.Error:System.Windows.Forms.MessageBoxIcon.Warning);
        }
        return !fatal;
    }
    static int Main(string[] args) {
        eco=Array.IndexOf(args,"--eco")>=0;
        probe=Array.IndexOf(args,"--probe")>=0;
        bool test=Array.IndexOf(args,"--test")>=0;
        bool offline=test || Array.IndexOf(args,"--offline")>=0 || Array.IndexOf(args,"--panel-test")>=0;
        if(!offline){var log=new Log();Console.SetOut(log);Console.SetError(log);}
        try {
            Console.WriteLine("OVR Deck "+FileVersionInfo.GetVersionInfo(typeof(Deck).Assembly.Location).FileVersion);
            DiscoverSkins();DiscoverHands(offline);
            if(!Libraries(offline))return 1;
            int scanTest=Array.IndexOf(args,"--scan-test");
            if(offline&&scanTest>=0){LocalPlayer.ScanTest(args[scanTest+1]);return 0;}
            if(offline&&!tagReaderReady)return 1;
            if(Array.IndexOf(args,"--panel-test")>=0){TestPanel();return 0;}
            if(offline&&Array.IndexOf(args,"--texture-bench")>=0){TextureBench();return 0;}
            if(offline&&Array.IndexOf(args,"--lighting-bench")>=0){LightingBench();return 0;}
            if(offline&&Array.IndexOf(args,"--skin-test")>=0){using(var gpu=new Surface(1024))gpu.TestSkins();return 0;}
            if(offline&&Array.IndexOf(args,"--package-test")>=0){LocalPlayer.PackageTest();return 0;}
            if(offline&&Array.IndexOf(args,"--models")>=0){new Stereo().ExportModels();return 0;}
            if(Array.IndexOf(args,"--offline")>=0){VerifyStereo();if(Array.IndexOf(args,"--hands")>=0)HandPreview();return 0;}
            if(!OpenVR.IsRuntimeInstalled()) throw new Exception("SteamVR installation missing.");
            if(test) {
                VerifyStereo();
                return 0;
            }
            using(var mutex=new Mutex(false,"Local\\RyciaOVRDeckStereo")) {
                if(probe && !mutex.WaitOne(0)){Console.WriteLine("Probe skipped. Deck already active.");return 0;}
                if(!probe&&Array.IndexOf(args,"--safe")>=0){
                    EventWaitHandle running;
                    if(EventWaitHandle.TryOpenExisting(RecoveryName,out running)){
                        using(running)running.Set();
                        return 0;
                    }
                }
                if(!probe && !TakeOwnership(mutex)){
                    EventWaitHandle existing;
                    if(EventWaitHandle.TryOpenExisting(RecenterName,out existing))using(existing)existing.Set();
                    Console.WriteLine("Existing instance retained.");return 0;
                }
                if(!probe)recenterRequest=new EventWaitHandle(false,EventResetMode.AutoReset,RecenterName);

                if(!probe)recover=new EventWaitHandle(false,EventResetMode.AutoReset,RecoveryName);
                if(probe)stopRequest=new EventWaitHandle(false,EventResetMode.ManualReset);
                EVRInitError error=0;
                var vr=OpenVR.Init(ref error,EVRApplicationType.VRApplication_Overlay);
                if(vr==null || error!=0) throw new Exception("Start SteamVR with your headset connected. "+error);
                try { Run(vr); }
                finally {
                    CaptureHands(0);booth.Cancel();PlayerA.Close();PlayerB.Close();Midi.Close(0);Midi.Close(1);
                    if(panel!=0)overlay.DestroyOverlay(panel);
                    foreach(var id in layers) if(id!=0) overlay.DestroyOverlay(id);
                    if(surface!=null)surface.Dispose();else ResetGPU();
                    OpenVR.Shutdown();
                    if(recover!=null)recover.Dispose();
                    if(recenterRequest!=null)recenterRequest.Dispose();
                    stopRequest.Dispose();
                }
            }
            return 0;
        } catch(Exception ex) {
            Console.Error.WriteLine(ex);

            return 1;
        }
    }
}

