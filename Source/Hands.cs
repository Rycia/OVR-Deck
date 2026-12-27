using System;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Valve.VR;

partial class Deck {
    static string FileAt(string name){return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,name);}
    static Vector3 Transform(HmdMatrix34_t m, Vector3 v) {
        return Pos(m)+new Vector3(m.m0,m.m4,m.m8)*v.X+new Vector3(m.m1,m.m5,m.m9)*v.Y+Back(m)*v.Z;
    }
    static VRActiveActionSet_t[] sets=new VRActiveActionSet_t[1];
    static CVRInput input;
    static readonly uint setSize=(uint)Marshal.SizeOf(typeof(VRActiveActionSet_t));
    static readonly VRActiveActionSet_t[] handSets=new VRActiveActionSet_t[2];
    static int captureMask;
    static bool canOverride;
    static void SetPriorities(VRActiveActionSet_t[] hands,int mask){
        for(int i=0;i<2;i++)
            hands[i].nPriority=(mask&(1<<i))!=0?OpenVR.k_nActionSetOverlayGlobalPriorityMin:0;
    }
    static bool SubmitInputs(int mask){
        if(input==null)return false;
        if(!canOverride)mask=0;
        if(mask!=0)SetPriorities(handSets,mask);
        var error=input.UpdateActionState(mask==0?sets:handSets,setSize);
        if(error!=0&&mask!=0){
            Console.WriteLine("SteamVR hand override failed: "+error+". Returning to normal input.");
            canOverride=false;mask=0;
            error=input.UpdateActionState(sets,setSize);
        }
        if(error==0)captureMask=mask;
        return error==0;
    }
    static void CaptureHands(int mask){
        if(mask!=captureMask&&(canOverride||captureMask!=0))SubmitInputs(mask);
    }
    static int HeldMask(Booth desk,Grab rails,Rig[] hands,int previous){
        int mask=0;
        for(int i=0;i<2;i++){
            int bit=1<<i;
            if(hands[i].visible&&(rails.Holding(i)||desk.Holding(i)||
                ((previous&bit)!=0&&hands[i].resetDown)))mask|=bit;
        }
        return mask;
    }
    static UdpClient osc;
    static int[] gestures={-1,-1};
    static void InitHands() {
        if(!probe) try {
            osc=new UdpClient(new IPEndPoint(IPAddress.Loopback,9001));
            Console.WriteLine("Listening for VRChat gestures on localhost:9001.");
        } catch(SocketException) { Console.WriteLine("OSC port in use. Using SteamVR hands."); }
        input=OpenVR.Input;
        if(input==null)return;
        var err=input.SetActionManifestPath(FileAt(@"Config\actions.json"));
        if(err==0)err=input.GetActionSetHandle("/actions/deck",ref sets[0].ulActionSet);
        if(err!=0){Console.WriteLine("Input: "+err);input=null;return;}
        if(probe)return;
        EVRSettingsError settingError=0;
        canOverride=OpenVR.Settings!=null&&OpenVR.Settings.GetBool(OpenVR.k_pch_SteamVR_Section,
            OpenVR.k_pch_SteamVR_AllowGlobalActionSetPriority,ref settingError)&&settingError==0;
        for(int i=0;i<2&&canOverride;i++){
            handSets[i].ulActionSet=sets[0].ulActionSet;
            canOverride=input.GetInputSourceHandle(i==0?"/user/hand/left":"/user/hand/right",
                ref handSets[i].ulRestrictedToDevice)==0&&handSets[i].ulRestrictedToDevice!=0;
        }
        Console.WriteLine(canOverride?"Per-hand SteamVR input overrides available.":"Hand overrides unavailable. Check Experimental overlay input overrides in SteamVR Developer settings.");
    }
    static void Parse(byte[] b,int start,int end) {
        if(end-start<8)return;
        if(b[start]==35) {
            for(int i=start+16;i+4<=end;){
                int n=IPAddress.NetworkToHostOrder(BitConverter.ToInt32(b,i));i+=4;
                if(n<8 || n>end-i || b[i]==35)return;
                Parse(b,i,i+n);i+=n;
            }
            return;
        }
        int stop=Array.IndexOf(b,(byte)0,start,end-start);
        if(stop<0)return;
        string path=Encoding.ASCII.GetString(b,start,stop-start);
        if(path=="/avatar/change"){gestures[0]=gestures[1]=-1;return;}
        int side=path=="/avatar/parameters/GestureLeft"?0:path=="/avatar/parameters/GestureRight"?1:-1;
        int t=start+((stop-start+4)&~3);
        if(side<0 || t+8>end || b[t]!=44 || b[t+1]!=105)return;
        int value=IPAddress.NetworkToHostOrder(BitConverter.ToInt32(b,t+4));
        if(value>=0 && value<=7)gestures[side]=value;
    }
    static bool UpdateInputs(){
        if(osc!=null)try {
            IPEndPoint ep=null;
            for(int i=0;i<128 && osc.Available>0;i++){
                byte[] data=osc.Receive(ref ep);Parse(data,0,data.Length);
            }
        }catch(SocketException){osc.Close();osc=null;}
        return SubmitInputs(captureMask);
    }
    static bool forceGestures;
    class Rig {
        public Vector3[] joints=new Vector3[26];
        public bool visible,gripped,clicked,resetDown;
        public Vector3 controller,aim,controllerUp;
        public Vector3 Palm {get{return Vector3.Lerp(joints[1],(joints[7]+joints[22])*.5f,.63f);}}
        
        int side;
        string source;
        ulong bones,grip,thumb,index,pull,reset;
        VRBoneTransform_t[] live=new VRBoneTransform_t[31],open=new VRBoneTransform_t[31],closed=new VRBoneTransform_t[31];
        bool references;
        static Vector3 V(VRBoneTransform_t b){return new Vector3(b.position.v0,b.position.v1,b.position.v2);}
        public Rig(int id) {
            side=id;
            if(input==null)return;
            string p="/actions/deck/in/"+(id==0?"left":"right");
            input.GetActionHandle(p+"bones",ref bones);
            input.GetActionHandle(p+"grip",ref grip);
            input.GetActionHandle(p+"thumb",ref thumb);
            input.GetActionHandle(p+"index",ref index);
            input.GetActionHandle(p+"pull",ref pull);
            input.GetActionHandle(p+"reset",ref reset);
        }
        bool Down(ulong h){
            var d=new InputDigitalActionData_t();
            return input.GetDigitalActionData(h,ref d,(uint)Marshal.SizeOf(d),0)==0 && d.bActive && d.bState;
        }
        static int[] masks={0,0,31,2,6,18,3,1};
        public static int Gesture(bool g,bool i,bool t,bool click) {
            if(g)return i?(t?(click?1:0):7):(t?3:6);
            return i?(t?0:5):(t?4:2);
        }
        InputSkeletalActionData_t action;
        uint originIndex=uint.MaxValue;
        ulong cachedOrigin;
        public uint SourceDevice(uint fallback,bool valid){
            action=new InputSkeletalActionData_t();
            if(!valid||input.GetSkeletalActionData(bones,ref action,(uint)Marshal.SizeOf(typeof(InputSkeletalActionData_t)))!=0||
               !action.bActive||action.activeOrigin==0){
                cachedOrigin=0;return fallback;
            }
            if(action.activeOrigin!=cachedOrigin){
                var info=new InputOriginInfo_t();
                if(input.GetOriginTrackedDeviceInfo(action.activeOrigin,ref info,(uint)Marshal.SizeOf(typeof(InputOriginInfo_t)))!=0||
                   info.trackedDeviceIndex==0||info.trackedDeviceIndex>=OpenVR.k_unMaxTrackedDeviceCount)return fallback;
                originIndex=info.trackedDeviceIndex;cachedOrigin=action.activeOrigin;
                references=false;straight=Vector3.Zero;
                Console.WriteLine((side==0?"Left":"Right")+" skeleton device "+originIndex+" / role "+fallback);
            }
            return originIndex;
        }
        public bool pointing,indexExtended;
        public bool PointsDown(){
            // Use the live skeleton, independent of the cached laser. Both
            // the whole index and the final segment must face the surface.
            return Vector3.Dot(joints[10]-joints[7],z)<0&&Vector3.Dot(joints[10]-joints[9],z)<0;
        }
        public bool calibrationOpen;
        bool sampledInactive,movingBones;
        Vector3 priorIndex,priorMiddle;
        static bool Extended(Vector3[] p,int root){
            var a=p[root+1]-p[root];
            var b=p[root+3]-p[root+2];
            return a.LengthSquared()>1e-6f&&b.LengthSquared()>1e-6f&&
                Vector3.Dot(a,b)>.56f*(float)Math.Sqrt(a.LengthSquared()*b.LengthSquared())&&
                Vector3.Dot(a,p[root]-p[1])>0;
        }
        static Vector3 ToDevice(HmdMatrix34_t m,Vector3 v){
            return new Vector3(Vector3.Dot(v,new Vector3(m.m0,m.m4,m.m8)),
                Vector3.Dot(v,new Vector3(m.m1,m.m5,m.m9)),Vector3.Dot(v,Back(m)));
        }
        Vector3 straight,straightTip;
        bool hadTrigger,reportedTrigger,palmPose;
        public Vector3 rayStart;
        public void ResetAim(){straight=Vector3.Zero;}
        public void PointRay(HmdMatrix34_t pose){
            // Align Palm to the index knuckle on the palm, not the wrist
            // centerline. Carry that bearing with the hand during a point.
            bool extended=indexExtended=Extended(joints,7);
            bool pointPose=!Extended(joints,17)&&!Extended(joints,22);
            pointing=extended&&pointPose;
            bool usePalm=settings.anchor==0;
            Vector3 axis=usePalm?joints[10]-joints[7]:joints[8]-joints[7];
            rayStart=joints[10];
            // Store origin and direction together. A partial curl can still
            // count as extended and precede the trigger click by several frames.
            bool cached=straight.LengthSquared()>1e-6f;
            bool holding=pointPose||gripped;
            bool holdPalm=usePalm&&cached&&(
                axis.LengthSquared()<straight.LengthSquared()*.996f||
                holding&&palmPose&&axis.LengthSquared()<=straight.LengthSquared()*1.004f);
            palmPose=holding;
            if(cached&&(holdPalm||clicked||!extended)){
                axis=Transform(pose,straight)-Pos(pose);
                rayStart=Transform(pose,straightTip);
            }else if(extended&&!clicked){
                straight=ToDevice(pose,axis);
                straightTip=ToDevice(pose,rayStart-Pos(pose));
            }else if(!extended)axis=joints[7]-joints[1];
            if(axis.LengthSquared()>1e-6f)aim=Local(Vector3.Normalize(axis));
            if(clicked&&!hadTrigger&&!probe&&!reportedTrigger){
                reportedTrigger=true;
                Console.WriteLine((side==0?"Left":"Right")+" trigger received.");
            }
            hadTrigger=clicked;
        }
        public void Sample(HmdMatrix34_t m,bool valid,bool preview=false) {
            aim=Local(-Back(m));controllerUp=Local(new Vector3(m.m1,m.m5,m.m9));
            visible=true; controller=Pos(m); gripped=valid && Down(grip);clicked=valid&&Down(pull);
            resetDown=valid&&reset!=0&&Down(reset);

            EVRSkeletalTrackingLevel level=0;
            var space=EVRSkeletalTransformSpace.Model;
            // SteamVR may suppress the scene action while the dashboard owns input.
            // Try bone data directly, otherwise use a neutral calibration pose.
            bool active=input!=null&&bones!=0&&(preview||valid&&action.bActive)&&
                input.GetSkeletalBoneData(bones,space,EVRSkeletalMotionRange.WithoutController,live)==0 &&
                Vector3.Distance(V(live[1]),V(live[10]))>.025f;
            if(active)input.GetSkeletalTrackingLevel(bones,ref level);
            if(active||preview&&input!=null&&bones!=0&&!calibrationOpen){
                if(!references) references=input.GetSkeletalReferenceTransforms(bones,space,EVRSkeletalReferencePose.OpenHand,open)==0 &&
                    input.GetSkeletalReferenceTransforms(bones,space,EVRSkeletalReferencePose.Fist,closed)==0;
            }
            if(preview&&active&&!action.bActive){
                // An inactive action can still return the last cached fist. Only
                // trust direct reads after observing motion in model space.
                var a=V(live[10]);var b=V(live[15]);
                if(!sampledInactive){
                    priorIndex=a;priorMiddle=b;sampledInactive=true;
                }else if(Vector3.DistanceSquared(a,priorIndex)+Vector3.DistanceSquared(b,priorMiddle)>.000004f)
                    movingBones=true;
            }else sampledInactive=movingBones=false;
            calibrationOpen=preview&&(!active||!action.bActive&&!movingBones);
            bool tracked=active&&!calibrationOpen&&(preview||(int)level>0&&!forceGestures);
            int gesture=calibrationOpen?2:gestures[side];
            string mode=tracked?(level==EVRSkeletalTrackingLevel.VRSkeletalTracking_Full?"Full tracking":"Partial tracking"):gesture>=0?"VRChat OSC":"Touch estimate";
            if(gesture<0)gesture=valid?Gesture(gripped,Down(index)||Down(pull),Down(thumb),Down(pull)):2;
            if(calibrationOpen)mode="Open calibration pose";
            else if(!active)mode+=" / approximate wrist";
            if(mode!=source){straight=Vector3.Zero;booth.Release(side);source=mode;Console.WriteLine((side==0?"Left: ":"Right: ")+source);}
            if(active && !calibrationOpen && (tracked || gesture==0 || !references)){
                for(int j=1;j<=25;j++)joints[j]=Transform(m,V(live[j]));
                return;
            }
            int sign=side==0?1:-1;
            joints[1]=Transform(m,references?V(open[1]):new Vector3(0,-.045f,.065f));
            for(int f=0;f<5;f++){
                bool extended=(masks[gesture]&(1<<f))!=0;
                int first=f==0?2:1+5*f,last=5+5*f;
                for(int j=first;j<=last;j++){
                    float u=(float)(j-first)/(last-first);
                    Vector3 v;
                    if(references)v=V(extended?open[j]:closed[j]);
                    else {
                        float bend=extended?0:u*u;
                        v=new Vector3(sign*(f==0?.035f+.04f*u:(2.5f-f)*(.019f+.008f*u)),
                            -.01f+.024f*u-.064f*bend,.025f-.135f*u+.11f*bend);
                    }
                    if(gesture==4 && (f==1 || f==2))v.X+=sign*(f==1?1:-1)*.012f*u;
                    joints[j]=Transform(m,v);
                }
            }
        }
    }
}

