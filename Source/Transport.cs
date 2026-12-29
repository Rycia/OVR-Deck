using System;
using System.Drawing;
using System.Collections.Generic;
using System.Runtime.InteropServices;

partial class Deck {
    partial class LocalPlayer {
        [DllImport(dll)]static extern void LocalDial(IntPtr clip,int index,int value);
        [DllImport(dll)]static extern int BeatPhase(IntPtr clip,double bpm);
        readonly int[] strip={64,64,64,64,64};
        readonly float[] savedStrip=new float[5];
        static readonly Dictionary<string,double> anchors=new Dictionary<string,double>(StringComparer.OrdinalIgnoreCase);
        int grid,loopStart,loopEnd;
        bool manualGrid,foundGrid,synced;
        long nextSync;
        float correction;
        bool Looping {get{return loopEnd>loopStart;}}
        LocalPlayer leader;
        LocalPlayer Other {get{
            if(!Rack.Custom)return this==PlayerA?PlayerB:PlayerA;
            if(leader!=null)return leader;
            LocalPlayer best=null;int score=-1;
            foreach(var p in players)if(p!=this&&p.enabled){
                int rank=(p.playing?8:0)+(p.song!=null?4:0)+(Rack.plan.output[channel]==Rack.plan.output[p.channel]?2:0)+(p.synced?0:1);
                if(rank>score){score=rank;best=p;}
            }
            return best??(this==PlayerA?PlayerB:PlayerA);
        }}
        float Ratio {get{return Math.Max(.25f,Math.Min(2f,speed+bend+correction));}}
        public float BeatLight(){
            if(!enabled||!playing||song==null||!foundGrid||BaseTempo()<=0)return 0;
            return BeatEnvelope((frame-grid)/Beat);
        }
        static float BeatEnvelope(double phase){
            return (float)Math.Exp(-5*(phase-Math.Floor(phase)));
        }
        double Beat {get{return 60.0*song.rate/BaseTempo();}}
        void SetDial(int index,int value){
            strip[index]=value;
            if(song!=null)LocalDial(song.clip,index,value);
        }
        void Grid(){
            double offset;
            manualGrid=anchors.TryGetValue(song.path,out offset)&&offset>=0&&offset<song.frames/(double)song.rate;
            int origin=manualGrid?(int)Math.Round(offset*song.rate):BeatPhase(song.clip,BaseTempo());
            foundGrid=origin>=0;
            grid=Math.Max(0,origin);
            alignDirty=screenDirty=true;
        }
        void UpdateGrid(){
            foreach(var p in players)if(p.song!=null&&cmp.Equals(song.path,p.song.path)){
                p.Grid();
                if(p.enabled&&p.Looping){p.ClearLoop();p.Seek(p.frame,p.playing);}
            }
        }
        void ClearLoop(){
            loopStart=loopEnd=0;Control(40).lit=false;screenDirty=alignDirty=true;
        }
        void FourLoop(){
            if(song==null||loading){Tell("Load a track first");return;}
            if(Looping){ClearLoop();Seek(frame,playing);return;}
            if(BaseTempo()<=0){Tell("Set BPM before looping");return;}
            double beat=Beat;
            int length=(int)Math.Round(beat*4);
            if(length>song.frames){Tell("Track shorter than four beats");return;}
            double index=Math.Max(Math.Ceiling(-grid/beat),Math.Floor((frame-grid)/beat+.00001));
            index=Math.Min(index,Math.Floor((song.frames-length-grid)/beat));
            loopStart=Math.Max(0,(int)Math.Round(grid+index*beat));
            loopEnd=loopStart+length;
            Control(40).lit=true;
            Seek(frame<loopStart||frame>=loopEnd?loopStart:frame,playing);
        }
        void Unlink(){
            leader=null;synced=false;Control(39).lit=false;correction=0;
            screenDirty=alignDirty=true;
        }
        void Detach(){
            ClearLoop();Unlink();
            foreach(var p in players)if(p.synced&&p.leader==this){p.Unlink();p.Mix();}
        }
        bool MatchSpeed(){
            var lead=Other;
            if(song==null||!lead.enabled||lead.song==null||loading||lead.loading||BaseTempo()<=0||lead.BaseTempo()<=0){
                Tell("Load both decks and check BPM");return false;
            }
            double ratio=lead.BaseTempo()*lead.speed/BaseTempo();
            if(ratio<.5||ratio>2){Tell("BPM ratio outside 0.5× to 2×");return false;}
            if(speed!=(float)ratio){
                speed=(float)ratio;
                tempo.value=Math.Max(0,Math.Min(1,.5f+(speed-1)/.16f));
                screenDirty=true;
            }
            return true;
        }
        double PhaseDelta(){
            var lead=Other;
            int run;
            int reference=lead.playing?LocalPosition(lead.song.clip,out run):lead.frame;
            double gap=(reference-lead.grid)/lead.Beat-(frame-grid)/Beat;
            return gap-Math.Round(gap);
        }
        int MatchedFrame(){
            double beat=Beat;
            int pos=frame+(int)Math.Round(PhaseDelta()*beat);
            int start=Looping?loopStart:0,end=Looping?loopEnd:song.frames;
            if(pos<start)pos+=(int)Math.Round(beat);
            if(pos>=end)pos-=(int)Math.Round(beat);
            return Math.Max(start,Math.Min(end-1,pos));
        }
        void Sync(){
            if(synced){Unlink();Mix();return;}
            if(!MatchSpeed())return;
            foreach(var p in players)if(p.synced&&p.leader==this){p.Unlink();p.Mix();}
            leader=Other;
            if(leader.synced){leader.Unlink();leader.Mix();}
            Control(39).lit=synced=true;
            int target=Other.playing||!playing?MatchedFrame():frame;
            Seek(target,playing);
            nextSync=now+250;
        }
        void MaintainSync(){
            if(!synced||now<nextSync)return;
            nextSync=now+120;
            float prior=speed,old=correction;
            if(!MatchSpeed()){Unlink();Mix();return;}
            correction=0;
            if(playing&&Other.playing&&bend==0){
                double seconds=PhaseDelta()*Beat/song.rate;
                if(Math.Abs(seconds)>.009)correction=(float)Math.Max(-.035,Math.Min(.035,seconds*.65));
            }
            if(prior!=speed||old!=correction)Mix();
        }
        [DllImport(dll)]static extern double TestTone(int dial,int value,int hz);
        [DllImport(dll)]static extern int MonitorPosition(IntPtr clip);
        [DllImport(dll)]static extern int ProbePitch(IntPtr clip,int monitor,int start);
        void CheckVoicePitch(int expected){
            for(int i=0;i<2;i++)ProbePitch(song.clip,i,1);
            for(int n=0;n<100&&(ProbePitch(song.clip,0,0)<0||ProbePitch(song.clip,1,0)<0);n++)
                System.Threading.Thread.Sleep(10);
            for(int i=0;i<2;i++){
                int hz=ProbePitch(song.clip,i,0);
                Console.WriteLine("Voice "+i+" measured "+hz+" Hz, expected "+expected);
                if(Math.Abs(hz-expected)>6)throw new Exception("Voice pitch mismatch");
            }
        }
        [DllImport(dll)]static extern double TestPitch(float ratio,int rate);
        void VerifyControls(LocalPlayer b){
            foreach(float factor in new[]{.5f,.92f,1f,1.08f,1.25f,2f}){
                double pitch=TestPitch(factor,48000);
                Console.WriteLine("Key Lock at "+factor+"x -> "+pitch+" Hz");
                if(Math.Abs(pitch-440)>2)throw new Exception("Key Lock pitch");
            }
            b.browsing=false;b.Press(19,0);
            if(!b.keyLock||keyLock||!(bool)System.Xml.Linq.XElement.Load(config).Attribute("keyLockB"))
                throw new Exception("Key Lock independence");
            if(Math.Abs(TestTone(0,64,900)-1)>.001||TestTone(0,0,900)>.001||
               TestTone(1,127,8000)<1.8||TestTone(2,127,900)<1.8||TestTone(3,127,60)<1.8||
               TestTone(4,0,8000)>.01||TestTone(4,127,60)>.01)throw new Exception("Channel EQ response");
            for(int i=0;i<5;i++){
                Midi.Send(b.Control(25+i).Message(0));
                if(b.strip[i]!=0)throw new Exception("Strip routing");
                Midi.Send(b.Control(25+i).Message(64));
            }
            int before=b.frame;
            b.OpenTempo();b.EditTempo(122);b.EditTempo(68);
            if(!b.manualGrid||b.grid!=before)throw new Exception("Beat override");
            b.VerifyGridEditor();b.EditTempo(69);b.EditTempo(123);b.EditTempo(65);
            if(b.manualGrid)throw new Exception("Grid restore");
            Midi.Send(b.Control(39).Message(127));Midi.Send(b.Control(39).Message(0));
            if(!b.synced||!b.Control(39).lit||Math.Abs(b.PhaseDelta())>.001)throw new Exception("Sync phase");
            Handle(tempo,127);b.Tick(b.now+400);
            if(Math.Abs(b.LiveBpm()-LiveBpm())>.01)throw new Exception("Sync tempo");
            Handle(tempo,64);b.Handle(b.tempo,64);
            Midi.Send(b.Control(40).Message(127));Midi.Send(b.Control(40).Message(0));
            if(b.synced||!b.Control(40).lit||b.loopEnd-b.loopStart!=2*b.song.rate)throw new Exception("Four beat loop");
            b.FourLoop();b.Seek(before,false);b.Press(19,0);
            if(b.Looping||b.Control(40).lit)throw new Exception("Loop release");
            Console.WriteLine("Channel EQ, filter, gain, grid override, SYNC and 4 LOOP passed.");
        }
        void ShowLoop(Graphics g,float scale){
            if(!Looping)return;
            float from=40+scale*loopStart,to=40+scale*loopEnd;
            using(var fill=new SolidBrush(Color.FromArgb(83,Color.Orange)))
            using(var pen=new Pen(Color.Orange,3)){
                g.FillRectangle(fill,from,155,Math.Max(2,to-from),140);
                g.DrawRectangle(pen,from,155,Math.Max(2,to-from),140);
            }
        }
    }
}
