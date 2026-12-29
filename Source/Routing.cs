using System;
using System.Collections.Generic;
using System.Drawing;
using System.Numerics;
using System.Globalization;
using System.Runtime.InteropServices;

partial class Deck {
    static readonly LocalPlayer PlayerA=new LocalPlayer(1),PlayerB=new LocalPlayer(2);
    static LocalPlayer current=PlayerA;
    static bool IsLocal(int channel){return channel==1?PlayerA.enabled:channel==2?PlayerB.enabled:channel>=3&&channel<=6&&Rack.Custom&&Rack.plan.order.Contains(channel);}
    partial class LocalPlayer {
        public readonly int channel;
        public readonly string letter;
        public LocalPlayer(int number){
            players.Add(this);
            channel=number;letter=((char)(64+number)).ToString();
            bottom=new Vector3(number==1?-290:290,165,24);
        }
        string endpoint="";
        delegate void Report([MarshalAs(UnmanagedType.LPWStr)]string id,[MarshalAs(UnmanagedType.LPWStr)]string name);
        [DllImport(dll)]static extern int LocalOutputs(Report report);
        static List<string> ids=new List<string>{""},labels=new List<string>{"Windows default"};
        static void RefreshOutputs(){
            if(!players.Exists(t=>t.playing))ResolveDefault();
            ids.Clear();labels.Clear();ids.Add("");labels.Add("Windows default");
            int result=LocalOutputs(delegate(string id,string name){ids.Add(id);labels.Add(name);});
            if(result<0)notice="Cannot enumerate Windows audio outputs.";
            Change();
        }
        string OutputLabel(){
            if(endpoint=="")return "Stream   /   "+DeviceName(stream,"Windows default");
            int n=ids.IndexOf(endpoint);
            return n<0?"Unavailable  /  Choose an output":labels[n];
        }
        void SwitchOutput(int step){
            if(!enabled||playing||loading||(headphones!=""&&(players.Exists(t=>t.playing)))){notice="Pause playback before changing outputs.";return;}
            int i=ids.IndexOf(endpoint);
            endpoint=ids[i<0?0:(i+step+ids.Count)%ids.Count];
            notice="Deck "+letter+"   /   "+OutputLabel();
            Save();Change();
        }
        static readonly Dictionary<string,double> tempos=new Dictionary<string,double>(StringComparer.OrdinalIgnoreCase);
        bool editingBpm;
        long firstTap,lastTap;
        int taps;
        double tempoDraft;
        double BaseTempo(){return Tempo(song);}
        void OpenTempo(){
            tempoDraft=BaseTempo();if(tempoDraft<=0)tempoDraft=120;
            editingBpm=true;gridPage=false;taps=0;gridNote="";
        }
        void DrawBpm(Graphics g){
            if(gridPage){DrawGridEditor(g);return;}
            Fit(g,gridNote==""?"Deck "+letter+"   /   Original BPM":gridNote,20,4,760,51,28,mint);
            Key(g,120,15,55,166,55,"Half",false,23);
            Key(g,121,192,55,166,55,"Double",false,23);
            Key(g,122,370,55,413,55,"Beat grid  /  "+BeatsPerBar+" beats per bar",false,22);
            Key(g,60,15,121,117,78,"−1");Key(g,61,143,121,123,78,"−0.1");
            Fit(g,tempoDraft.ToString("0.0"),322,110,196,96,48,Color.White);
            Key(g,62,532,121,123,78,"+0.1");Key(g,63,666,121,117,78,"+1");
            Key(g,64,15,217,768,101,"Tap to the beat   /   "+taps+" taps",true);
            Key(g,65,15,342,201,89,"Cancel");Key(g,66,230,342,256,89,"Clear saved",false,26);
            Key(g,67,500,342,283,89,"Save BPM",true);
        }
        void EditTempo(int id){
            gridNote="";
            if(id==122){gridPage=true;return;}
            if(gridPage){EditGrid(id);return;}
            if(id==120||id==121){
                double next=tempoDraft*(id==120?.5:2);
                if(next<20||next>480){gridNote="Outside 20–480 BPM";return;}
                tempoDraft=next;taps=0;return;
            }
            if(id>=60&&id<=63){
                tempoDraft+=new[]{-1,-.1,.1,1}[id-60];taps=0;
            }
            if(id==64){
                if(taps==0||now-lastTap>3000){firstTap=lastTap=now;taps=1;return;}
                if(now-lastTap<125)return;
                lastTap=now;taps++;
                tempoDraft=60000.0*(taps-1)/(now-firstTap)/(playing?Ratio:1);
            }
            tempoDraft=Math.Round(Math.Max(20,Math.Min(480,tempoDraft)),1);
            if(id==65||id==66||id==67){
                if(id==65){editingBpm=false;return;}
                if(!CanEditGrid())return;
                RememberGrid();
                editingBpm=false;
                if(id==66)tempos.Remove(song.path);else tempos[song.path]=tempoDraft;
                UpdateGrid();Refilter();
                Save();Change();
            }
        }
    }
}
partial class Deck {
    partial class LocalPlayer {
        static readonly Bitmap alignMap=new Bitmap(800,450);
        static long lastAlign=-1000;
        static bool alignDirty=true;
        public static void RefreshAlignment(){alignDirty=true;}
        public static void Alignment(){
            if(!PlayerA.enabled&&!PlayerB.enabled)return;
            long ms=PlayerA.now;
            if(ms-lastAlign<50||(!alignDirty&&!players.Exists(t=>t.playing)))return;
            using(var g=Graphics.FromImage(alignMap)){
                g.Clear(glassBlack);g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                Scope(g,25,59,750,128,mint);
                Scope(g,25,255,750,128,amber);
                PlayerA.Lane(g,123,mint);
                PlayerB.Lane(g,319,amber);
                Marker(g,400,57,387,Color.White,5);
                PlayerA.LaneBadges(g,123);PlayerB.LaneBadges(g,319);
                Fit(g,"BEAT GRID    /    4 SEC",20,394,365,50,25,dim);
                var a=PlayerA.LiveBpm();var b=PlayerB.LiveBpm();
                Fit(g,a*b>0?"B − A    "+(b-a).ToString("+0.0;-0.0;0.0")+" BPM":"TRACK ALIGNMENT",436,394,353,50,26,Color.White);
            }
            Surface.UploadMap(alignMap,12);lastAlign=ms;alignDirty=false;
        }
        double LiveBpm(){return enabled&&song!=null?BaseTempo()*(Ratio):0;}
        void Lane(Graphics g,int y,Color color){
            double bpm=LiveBpm();
            string status=!enabled?"MIDI ONLY":song==null?"LOAD TRACK":bpm>0?bpm.ToString("0.0")+" BPM":"SET BPM";
            if(bpm>0&&manualGrid)status+="  "+BarReadout();
            Fit(g,letter+"  /  "+status,20,y-122,392,52,manualGrid?23:31,color);
            if(!enabled||song==null)return;
            Fit(g,Title,422,y-122,357,52,25,Color.White);
            double perPixel=4.0*song.rate*(Ratio)/750;
            double scale=song.detail.Length/(double)song.frames;
            using(var body=new Pen(Color.FromArgb(220,239,255),1))
            using(var pen=new Pen(color,1)){
                for(int x=25;x<775;x++){
                    double source=frame+(x-400)*perPixel;
                    if(Looping){
                        int span=loopEnd-loopStart;
                        source-=Math.Floor((source-loopStart)/span)*span;
                    }
                    double from=source*scale;
                    int start=(int)Math.Floor(from);
                    if(start<0||start>=song.detail.Length)continue;
                    int end=Math.Min(song.detail.Length,(int)Math.Ceiling(from+perPixel*scale));
                    float peak=0;int rms=0;
                    for(int j=start;j<end;j++){peak=Math.Max(peak,song.detail[j]);rms=Math.Max(rms,(int)song.rms[j]);}
                    int h=1+(int)(peak*59);g.DrawLine(pen,x,y-h,x,y+h);
                    int inner=Math.Min(h-1,rms*63/255);
                    if(inner>0)g.DrawLine(body,x,y-inner,x,y+inner);
                }
            }
            if(bpm>0&&bpm<1200){
                double step=750*60/(4*bpm),origin=400+(grid-frame)/perPixel;
                for(double x=origin+Math.Ceiling((25-origin)/step)*step;x<=775;x+=step){
                    double pos=frame+(x-400)*perPixel;
                    if(Looping||pos>=-.01&&pos<song.frames)
                        Marker(g,(float)x,y-64,y+64,IsBarBeat(pos)?Color.Gold:Color.White,3);
                }
            }
        }
        void LaneBadges(Graphics g,int y){
            if(!enabled||song==null)return;
            double perPixel=4.0*song.rate*(Ratio)/750;
            for(int k=0;k<4;k++){
                int point=HotFrame(k);
                double x=400+(point-frame)/perPixel;
                if(point>=0&&x>=25&&x<=775)Badge(g,k,(float)x,y-62+32*Row(k,1/perPixel));
            }
        }
    }
}
partial class Deck {
    partial class LocalPlayer {
        [DllImport(dll,CharSet=CharSet.Unicode,ExactSpelling=true)]static extern int DefaultOutput(System.Text.StringBuilder id,int capacity);
        [DllImport(dll)]static extern int LocalMonitor(IntPtr player,[MarshalAs(UnmanagedType.LPWStr)]string id,int side,float volume,float ratio);
        static string stream="",headphones="",defaultId="",audioNotice="";
        static bool audioPage;
        static readonly List<LocalPlayer> players=new List<LocalPlayer>();
        int ear;
        static bool split{
            get{return PlayerA.ear==1&&PlayerB.ear==2;}
            set{
                foreach(var p in players)p.ear=0;
                if(value){PlayerA.ear=1;PlayerB.ear=2;}
            }
        }
        void AssignEar(int requested){
            if(requested<0||requested>2)requested=0;
            if(requested!=0)foreach(var other in players)
                if(other!=this&&other.ear==requested){
                    other.ear=0;other.UpdatePhones();
                }
            ear=requested;UpdatePhones();Change();
        }
        public static float phonesLevel=.25f;
        bool monitorActive;
        static void ResolveDefault(){
            var id=new System.Text.StringBuilder(1024);
            defaultId=DefaultOutput(id,id.Capacity)<0?"":id.ToString();
        }
        string Destination(){
            string id=endpoint==""?stream:endpoint;
            return id==""?defaultId:id;
        }
        static bool MonitorSafe(){
            if(headphones=="")return false;
            foreach(var p in players)
                if(p.Destination()==""||cmp.Equals(headphones,p.Destination()))return false;
            return !cmp.Equals(headphones,stream==""?defaultId:stream);
        }
        float MonitorLevel(float program){
            bool selected=players.Exists(p=>p.pfl)||Rack.cue[8]||Rack.cue[9];
            if(!selected)return phonesLevel*(ear!=0?.4f:program);
            float pre=pfl?.4f:Rack.Custom&&Rack.GroupCue(channel)?Rack.Level(channel,volume,true):0;
            return phonesLevel*(pre*(1-cueMix)+program*cueMix);
        }
        void MonitorMix(float program){
            if(!monitorActive||!playing)return;
            float level=MonitorLevel(program);
            int hr=LocalMonitor(song.clip,headphones,ear,level,Ratio);
            if(hr<0){
                Console.WriteLine("Monitor failed "+hr.ToString("X8"));
                monitorActive=false;
                audioNotice=hr==unchecked((int)0x8889000A)?"Headphones in use. Choose a different output.":"Check the headphones device. Stream playback continues.";
                Tell(audioNotice);
            }
        }
        static string DeviceName(string id,string fallback){
            if(id=="")return fallback;
            int i=ids.IndexOf(id);
            return i<0?"Device unavailable":labels[i];
        }
        static void AudioRow(Graphics g,int code,int y,string label,string value){
            Fit(g,label,44,y,300,66,24,mint);
            Button(g,code,344,y,88,"<");Button(g,code+1,1146,y,88,">");
            Fit(g,value,455,y,677,66,22,Color.White);
        }
        static void AudioPaint(Graphics g){
            Fit(g,"Audio routing",43,115,500,66,32,Color.White);
            Button(g,340,766,115,211,"Refresh");
            Button(g,339,992,115,243,"Back to library");
            AudioRow(g,341,211,"Stream / master",DeviceName(stream,"Windows default"));
            AudioRow(g,343,299,"DJ headphones",DeviceName(headphones,"Off"));
            Fit(g,"Headphone mix",44,395,300,66,24,mint);
            Button(g,345,344,395,351,"All stereo",!players.Exists(p=>p.ear!=0));
            Button(g,346,713,395,521,"Split   /   A left   •   B right",split);
            Fit(g,"Headphone level",44,482,300,66,24,mint);
            Button(g,347,344,482,88,"−");Button(g,348,674,482,88,"+");
            Fit(g,(phonesLevel*100).ToString("0")+"%",515,482,150,66,26,Color.White);
            Fit(g,"PFL selects pre-fader audio. Turn CUE / MIX left for cue or right for master. PHONES sets volume.",44,563,1192,66,23,Color.White);
            Fit(g,"Deck outputs follow Stream unless overridden in Library. Pause all decks to change devices.",44,626,1192,60,23,dim);
            Fit(g,headphones!=""&&!MonitorSafe()?"Monitoring blocked. Choose headphones separate from stream and deck outputs.":audioNotice,44,700,1192,65,23,mint);
        }
        static void AudioClick(int id){
            audioNotice="";
            if(id==339){audioPage=!audioPage;if(audioPage)RefreshOutputs();}
            if(id==340)RefreshOutputs();
            if(id>=341&&id<=344){
                if(players.Exists(t=>t.playing)){audioNotice="Pause all decks before changing devices.";Change();return;}
                int i=ids.IndexOf(id<=342?stream:headphones);
                string next=ids[i<0?0:(i+(id%2==0?1:-1)+ids.Count)%ids.Count];
                if(id<=342)stream=next;else headphones=next;
            }
            if(id==345||id==346)split=id==346;
            if(id==347||id==348)phonesLevel=Math.Max(0,Math.Min(1,phonesLevel+(id==347?-.05f:.05f)));
            if(id>=345){SyncPhones();foreach(var p in players)p.UpdatePhones();}
            if(id>=341)Save();
            Change();
        }
    }
}
