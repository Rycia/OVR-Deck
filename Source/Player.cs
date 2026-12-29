using System;
using System.IO;
using System.Numerics;
using System.Xml.Linq;
using System.Linq;
using System.Drawing;
using System.Drawing.Imaging;
using System.Text;
using System.Threading;
using System.Runtime.InteropServices;
using System.Collections.Generic;
partial class Deck {
    partial class LocalPlayer {
        const string dll="DeckRenderer.dll";
        [DllImport(dll,CharSet=CharSet.Unicode,ExactSpelling=true)] static extern int DecodeLocal(string path,out IntPtr clip,[Out]float[] peaks,int count,out int frames,out int rate);
        [DllImport(dll)] static extern int LocalSeek(IntPtr clip,int position,int play,[MarshalAs(UnmanagedType.LPWStr)]string endpoint,int start,int end);
        [DllImport(dll)] static extern float MutedTestLevel(IntPtr clip,int monitor);
        [DllImport(dll)] static extern float LocalSendLevel(IntPtr clip,int monitor,int destIndex);
        [DllImport(dll)] static extern int LocalPosition(IntPtr clip,out int running);
        [DllImport(dll)] static extern void LocalMix(IntPtr clip,float volume,float speed,int keyLock);
        [DllImport(dll)] static extern void LocalClose(IntPtr clip);
        partial class Song:IDisposable {
            public IntPtr clip;
            public string path,title,bpm,artist="",genre="",trackName;
            public double detected;
            public bool analyzed;
            public Bitmap art;
            public int frames,rate;
            public float[] peaks;
            public float[] detail;
            public byte[] rms;
            public int[] body;
            public void Dispose(){
                if(clip!=IntPtr.Zero){LocalClose(clip);clip=IntPtr.Zero;}
                if(art!=null)art.Dispose();
            }
            static int Size(byte[] bytes,int offset,bool syncSafe){
                int n=0;
                for(int i=offset;i<offset+4;i++)n=checked(n*(syncSafe?128:256)+bytes[i]);
                return n;
            }
            static string ReadText(byte[] b){
                Encoding enc=b[0]==0?Encoding.GetEncoding(28591):b[0]==3?Encoding.UTF8:b[0]==2||b.Length>2&&b[1]==254?Encoding.BigEndianUnicode:Encoding.Unicode;
                return enc.GetString(b,1,b.Length-1).Trim('\0','\ufeff',' ');
            }
            static string FirstArtist(string value){
                return value.Split(new[]{"\0",";"," / ",", "," feat. "," ft. "},StringSplitOptions.RemoveEmptyEntries)
                    .FirstOrDefault()??"";
            }
            // Walk bounded RIFF INFO chunks without reading the PCM payload.
            void WaveInfo(BinaryReader rd){
                var file=rd.BaseStream;
                file.Position=12;
                for(int i=0;i<256&&file.Position+8<=file.Length;i++){
                    var code=Encoding.ASCII.GetString(rd.ReadBytes(4));
                    long size=rd.ReadUInt32(),end=file.Position+size;
                    if(end>file.Length)break;
                    if(code=="LIST"&&size>=4&&Encoding.ASCII.GetString(rd.ReadBytes(4))=="INFO"){
                        for(int j=0;j<256&&file.Position+8<=end;j++){
                            var key=Encoding.ASCII.GetString(rd.ReadBytes(4));
                            long n=rd.ReadUInt32(),next=file.Position+n;
                            if(next>end)break;
                            if(n>0&&n<=4096){
                                var bytes=rd.ReadBytes((int)n);
                                var text=Encoding.UTF8.GetString(bytes);
                                if(text.Contains("\ufffd"))text=Encoding.GetEncoding(1252).GetString(bytes);
                                text=text.Trim('\0',' ');
                                if(key=="IART"){artist=FirstArtist(text);credits=text;}
                                if(key=="IGNR")genre=JoinGenres(text);
                                if(key=="INAM"&&text!="")tagTitle=title=text;
                                if(key=="IPRD")album=text;
                                if(key=="IBPM")bpm=text;
                            }
                            file.Position=next+(n&1);
                        }
                    }
                    file.Position=end+(size&1);
                }
                trackName=title;
                if(artist!="")title=artist+"  /  "+title;
            }
            // Read only common ID3v2.3/4 frames. Unknown or malformed tags
            // leave the filename and the standard platter intact.
            public void Tags(bool cover=true){
                using(var rd=new BinaryReader(File.OpenRead(path))){
                    byte[] h=rd.ReadBytes(10);
                    if(h.Length==10&&Encoding.ASCII.GetString(h,0,4)=="RIFF"){WaveInfo(rd);return;}
                    if(h.Length!=10||Encoding.ASCII.GetString(h,0,3)!="ID3"||h[3]<2||h[3]>4)return;
                    bool legacy=h[3]==2;
                    long end=Math.Min(rd.BaseStream.Length,10L+Size(h,6,true));
                    if(end>16*1024*1024)return;
                    if((h[5]&64)!=0){
                        if(legacy||end<14)return;
                        int ext=Size(rd.ReadBytes(4),0,h[3]==4);
                        long start=(h[3]==4?10L:14L)+ext;
                        if(start<14||start>end)return;
                        rd.BaseStream.Position=start;
                    }
                    int frameBudget=4096;
                    while(rd.BaseStream.Position+(legacy?6:10)<=end&&--frameBudget>0){
                        var f=rd.ReadBytes(legacy?6:10);string id=Encoding.ASCII.GetString(f,0,legacy?3:4);
                        int n=legacy?(f[3]<<16)+(f[4]<<8)+f[5]:Size(f,4,h[3]==4);
                        if(legacy){
                            if(id=="TKE")id="TKEY";
                            if(id=="TBP")id="TBPM";
                            if(id=="TAL")id="TALB";
                            if(id=="TXX")id="TXXX";
                            if(id=="TCO")id="TCON";
                            if(id=="TT2")id="TIT2";
                            if(id=="TP1")id="TPE1";
                        }
                        if(n<=0||rd.BaseStream.Position+n>end)break;
                        if((!legacy&&f[9]!=0&&!(h[3]==4&&(f[9]&~3)==0))||!(id=="TALB"||id=="TXXX"||id=="TIT2"||id=="TPE1"||id=="TBPM"||id=="TKEY"||id=="TCON"||cover&&id=="APIC")){rd.BaseStream.Position+=n;continue;}
                        if(id!="APIC"&&n>=1024){rd.BaseStream.Position+=n;continue;}
                        var b=rd.ReadBytes(n);
                        if(!legacy&&h[3]==4&&(f[9]&1)!=0){
                            if(n<=4)continue;
                            n-=4;Buffer.BlockCopy(b,4,b,0,n);Array.Resize(ref b,n);
                        }
                        if(id=="APIC"&&art==null){
                            int pos=Array.IndexOf(b,(byte)0,1)+1;
                            if(pos<=1||pos>=n||b[pos++]!=3)continue;
                            int step=b[0]==1||b[0]==2?2:1;
                            while(pos+step<=n&&(b[pos]!=0||step==2&&b[pos+1]!=0))pos+=step;
                            pos+=step;
                            if(pos>=n)continue;
                            using(var stream=new MemoryStream(b,pos,n-pos))
                            using(var img=Image.FromStream(stream)){
                                int side=Math.Min(img.Width,img.Height);
                                if(side<100||(long)img.Width*img.Height>24000000)continue;
                                art=new Bitmap(384,384);
                                using(var g=Graphics.FromImage(art)){
                                    g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                                    g.DrawImage(img,new Rectangle(0,0,384,384),(img.Width-side)/2,(img.Height-side)/2,side,side,GraphicsUnit.Pixel);
                                }
                            }
                        }else if(n<1024){
                            var s=ReadText(b);
                            if(id=="TIT2"&&s.Length>0)tagTitle=title=s;
                            if(id=="TALB")album=s;
                            if(id=="TPE1")credits+=credits==""?s:"\0"+s;
                            if(id=="TPE1")artist=FirstArtist(s);
                            if(id=="TPE1"&&h[3]==3&&artist!="AC/DC")artist=artist.Split('/')[0].Trim();
                            if(id=="TCON")genre=JoinGenres(genre+","+s);
                            if(id=="TBPM"&&ParseTempo(s)>0)bpm=s;
                            if(id=="TKEY")tagKey=ParseKey(s);
                            if(id=="TXXX"){
                                string[] fields=s.Split('\0');
                                if(fields.Length>=2&&(cmp.Equals(fields[0],"INITIALKEY")||cmp.Equals(fields[0],"KEY")))tagKey=ParseKey(fields[1]);
                                if(fields.Length>=2&&ParseTempo(bpm)==0&&(cmp.Equals(fields[0],"BPM")||cmp.Equals(fields[0],"TEMPO")||cmp.Equals(fields[0],"TBPM")))
                                    bpm=fields[1].Trim('\ufeff',' ');
                            }
                        }
                    }
                    trackName=title;
                    if(!String.IsNullOrEmpty(artist))title=artist+"  /  "+title;
                }
            }
        }
        static Dictionary<string,double> cues=new Dictionary<string,double>(StringComparer.OrdinalIgnoreCase);
        Song song;
        int frame,cue;
        long now,nextPaint,bendEnd;
        float speed=1,bend,volume=.2f;
        bool playing,loading,browsing=true;
        string message="";
        long messageUntil;
        string Title {get{return song==null?"No track loaded":song.title;}}
        Part Control(int code){return booth.Live.Find(p=>p.ch==channel&&p.code==code);}
        Part lamp,level,tempo,jog;
        float savedLevel,savedTempo,savedJog;
        bool pfl,keyLock;
        [DllImport(dll)]static extern void WaveBody(IntPtr clip,[Out]byte[] rms,int bins);
        [DllImport(dll)]static extern float LocalPeak(IntPtr clip);
        public float Meter(){
            if(!enabled||!playing||song==null)return 0;
            float peak=LocalPeak(song.clip);
            return peak<=.001f?0:Math.Max(0,Math.Min(1,1+(float)Math.Log10(peak)*.5f));
        }
        public static float cueMix=.5f;
        public static Part Mixer(int code){return booth.Live.Find(p=>p.ch==5&&p.code==code&&(p.section==null||p.section.node==7));}
        static void SyncPhones(){
            foreach(var part in booth.Live){if(part.code==31)part.value=cueMix;if(part.code==32)part.value=phonesLevel;}
        }
        void Activate(bool relayout=false){
            SyncPhones();Control(37).lit=pfl=false;
            if(!relayout)Detach();
            else{Control(39).lit=synced;Control(40).lit=Looping;}
            for(int i=0;i<strip.Length;i++){
                Part dial=Control(25+i);savedStrip[i]=dial.value;dial.value=strip[i]==64?.5f:strip[i]/127f;
            }
            lamp=Control(36);level=Control(20);tempo=Control(24);jog=Control(23);
            savedLevel=level.value;savedTempo=tempo.value;savedJog=jog.value;
            level.value=volume/.4f;tempo.value=Math.Max(0,Math.Min(1,(speed-1)/.16f+.5f));jog.value=0;
            RefreshPads();lamp.lit=false;typing=false;browsing=song==null;Change();
        }
        void Deactivate(){
            preparing=false;inspection=null;
            Detach();
            for(int i=0;i<strip.Length;i++)Control(25+i).value=savedStrip[i];
            padEdit=0;Control(37).lit=pfl=false;
            for(int k=0;k<4;k++)Control(48+k).lit=false;
            level.value=savedLevel;tempo.value=savedTempo;jog.value=savedJog;lamp.lit=false;Change();
        }
        void Tell(string text){message=notice=text;messageUntil=now+3000;Change();}
        // Both Load and Retry verify the entire stream with the same decoder
        // and size limit. A retry never attaches a voice or replaces a deck.
        static bool DecodeTrack(Song candidate,int bins){
            try{
                var file=new FileInfo(candidate.path);
                if(Skip(candidate.path)){candidate.unavailable="Offline";return false;}
                candidate.bytes=file.Length;candidate.stamp=file.LastWriteTimeUtc.Ticks;
                if(candidate.bytes==0){candidate.unavailable="Empty file";return false;}
                candidate.peaks=new float[bins];
                int result=DecodeLocal(candidate.path,out candidate.clip,candidate.peaks,bins,out candidate.frames,out candidate.rate);
                const int tooLarge=unchecked((int)0x800700df);
                if(result<0&&result!=tooLarge&&decoder!=null)result=Fallback(candidate,false);
                if(result>=0)return true;
                candidate.unavailable=result==tooLarge?"Too large":"Decode error";
                if(result!=tooLarge)candidate.failure="Audio decoder failed (0x"+result.ToString("X8")+"). Check the file and codec.";
            }catch(Exception ex){
                candidate.unavailable=ex is FileNotFoundException||ex is DirectoryNotFoundException?"File missing":"No access";
                candidate.failure=candidate.unavailable=="File missing"?"Windows could not find the file or folder.":ex.Message;
            }
            return false;
        }
        static Song retrying;
        Song inspection;
        Song Problem {
            get{
                Song row;
                if(inspection!=null&&Selected==inspection.path&&catalog.TryGetValue(Selected,out row)&&row==inspection&&row.unavailable!=null)
                    return row;
                inspection=null;return null;
            }
        }
        void Inspect(){
            Song row;
            if(Selected==null||!catalog.TryGetValue(Selected,out row)||row.unavailable==null)return;
            inspection=row;message="";scrollStart=now;Change();
        }
        void RetryTrack(){
            Song original=Problem;
            if(original==null||retrying!=null)return;
            retrying=original;Change();
            ThreadPool.QueueUserWorkItem(delegate{
                var fresh=new Song{path=original.path,title=original.title};
                using(fresh){
                    if(DecodeTrack(fresh,720)){
                        try{
                            fresh.title=Path.GetFileNameWithoutExtension(original.path);
                            fresh.cached=fresh.IndexTags();
                        }
                        catch(Exception ex){Console.WriteLine("Retry metadata: "+fresh.path+" / "+ex.Message);}
                        try{
                            fresh.detected=AnalyzeLocal(fresh.clip,null,out fresh.estimateKey);
                            fresh.keyChecked=fresh.analyzed=true;
                        }catch(Exception ex){Console.WriteLine("Retry analysis: "+ex.Message);}
                    }
                }
                fresh.peaks=null;
                Post(delegate{
                    retrying=null;Change();
                    Song active;
                    if(!catalog.TryGetValue(original.path,out active)||active!=original)return;
                    if(fresh.unavailable!=null){
                        original.unavailable=fresh.unavailable;original.failure=fresh.failure;
                        Console.WriteLine("Retry failed: "+original.path+" / "+original.Reason);
                        scrollStart=now;
                        return;
                    }
                    fresh.sortIndex=original.sortIndex;
                    catalog[original.path]=fresh;
                    foreach(var player in players){
                        if(player.inspection==original)player.inspection=null;
                        if(!player.Unfiltered)player.RefreshResult(fresh,true);
                    }
                    notice="Ready   /   "+fresh.title;
                    if(Selected==original.path)Tell("Track available again.");
                });
            });
        }
        void Load(string requested=null){
            if(loading||!enabled)return;
            if(playing){Tell("Pause Deck "+letter+" before loading.");return;}
            string path=requested??Selected;
            if(path==null){browsing=true;Tell("Choose music in Library.");return;}
            Song record;
            catalog.TryGetValue(path,out record);
            if(record!=null&&record.unavailable!=null){browsing=true;Inspect();return;}
            string cache=config==null?null:Path.ChangeExtension(config,"keys-v1");
            bool cacheResult=record!=null&&!record.keyChecked&&record!=analyzing;
            loading=true;Tell("Loading "+Path.GetFileName(path));
            ThreadPool.QueueUserWorkItem(delegate{
                var next=new Song{path=path,title=Path.GetFileNameWithoutExtension(path)};
                string error=null;
                try{
                    if(!DecodeTrack(next,720*256))error=next.Reason;
                    else {
                        next.detail=next.peaks;next.peaks=new float[720];
                        next.rms=new byte[next.detail.Length];WaveBody(next.clip,next.rms,next.rms.Length);
                        next.body=new int[720];
                        for(int k=0;k<next.detail.Length;k++){
                            next.peaks[k/256]=Math.Max(next.peaks[k/256],next.detail[k]);
                            next.body[k/256]+=next.rms[k];
                        }
                        try{next.IndexTags(true);}catch(Exception){Console.WriteLine("Skipped unreadable tags.");}
                        double estimated=AnalyzeLocal(next.clip,null,out next.estimateKey);next.keyChecked=true;
                        if(cacheResult&&next.tagKey==0)CacheAnalysis(cache,record,next.estimateKey,estimated);
                        if(Tagged(next)==0){next.detected=estimated;next.analyzed=true;}
                    }
                }catch(Exception e){error="Cannot open track. Check file and drive.";Console.WriteLine(e.Message);}
                Post(delegate{
                    loading=false;
                    if(error!=null||playing||!enabled){
                        if(error!=null){
                            Console.WriteLine("Library playback failed: "+path+" / "+error);
                            if(record!=null){
                                record.unavailable=next.unavailable??"Load error";
                                record.failure=error;
                            }
                        }
                        next.Dispose();Tell(error??"Load cancelled.");return;
                    }
                    Detach();if(song!=null)song.Dispose();
                    Song info;
                    if(catalog.TryGetValue(path,out info)){
                        info.unavailable=info.failure=null;
                        if(Tagged(next)>0)info.bpm=next.bpm;
                        if(next.tagKey!=0)info.tagKey=next.tagKey;
                        else next.tagKey=info.tagKey;
                        info.keyChecked=true;info.estimateKey=next.estimateKey;
                        if(next.analyzed){if(next.detected>0)info.detected=next.detected;info.analyzed=true;}
                    }
                    song=next;filterPanel=typing=editingBpm=false;frame=cue=0;speed=1;bend=0;bendEnd=0;
                    Grid();
                    for(int i=0;i<strip.Length;i++)SetDial(i,strip[i]);
                    tempo.value=.5f;jog.value=0;browsing=preparing=false;
                    double seconds;
                    if(cues.TryGetValue(path,out seconds)&&seconds>0&&seconds<song.frames/(double)song.rate)
                        Seek((int)Math.Round(seconds*song.rate),false);
                    cue=frame;padEdit=0;RefreshPads();
                    notice="Ready   /   "+Title;message="";Refilter();
                });
            });
        }
        float ProgramLevel(){
            if(Rack.Custom)return Rack.Level(channel,volume);
            float pan=channel==1?1-cross:cross;
            if(!(PlayerA.enabled&&PlayerB.enabled)&&Midi.ExternalMaster)return volume;
            return volume*Math.Min(1,2*pan)*mainGain;
        }
        void UpdatePhones(){if(song!=null)MonitorMix(ProgramLevel());}
        void Mix(){
            alignDirty=true;
            if(song!=null){
                LocalMix(song.clip,ProgramLevel(),Ratio,keyLock?1:0);
                UpdatePhones();
            }
        }
        void Seek(int target,bool run){
            if(song==null)return;
            bend=0;
            correction=0;
            frame=Math.Max(0,Math.Min(song.frames-1,target));
            if(Looping&&(frame<loopStart||frame>=loopEnd))ClearLoop();
            if(run&&!players.Exists(t=>t.playing))ResolveDefault();
            if(run&&Rack.Custom)RefreshMix();
            monitorActive=run&&MonitorSafe();
            int result=LocalSeek(song.clip,frame,run?1:0,Destination(),loopStart,loopEnd);
            playing=run&&result>=0;
            if(result<0)Tell("Audio unavailable. Check selected output.");
            else if(run&&headphones!=""&&!monitorActive)Tell("Headphones blocked. Check Audio routing.");
            else message="";
            lamp.lit=playing;Mix();Change();
        }
        public void Jog(float radians,long elapsed){
            if(song==null||loading||elapsed<=0)return;
            if(!playing){
                int step=(int)Math.Round(radians*.8*song.rate);
                if(step!=0){
                    // Play starts at frame. No need to flush a paused voice for each hand sample.
                    frame=Math.Max(0,Math.Min(song.frames-1,frame+step));
                    if(Looping&&(frame<loopStart||frame>=loopEnd))ClearLoop();
                    screenDirty=alignDirty=true;
                }
                return;
            }
            // Filter angular velocity in real time, independent of MIDI quantization.
            float target=Math.Max(-.65f,Math.Min(.65f,radians*35/elapsed));
            float next=bend+(target-bend)*(1-(float)Math.Exp(-elapsed/32.0));
            if(Math.Abs(next)<.0005f)next=0;
            if(next!=bend){bend=next;bendEnd=now+85;Mix();}
        }
        void Play(){
            if(song==null){browsing=true;Tell("Load a track first.");return;}
            if(!loading){
                if(!playing&&synced&&Other.playing&&MatchSpeed())frame=MatchedFrame();
                Seek(frame,!playing);
            }
        }
        void Cue(){
            if(song==null||loading)return;
            if(playing){ClearLoop();Seek(cue,false);return;}
            cue=Snap(frame);cues[song.path]=cue/(double)song.rate;
            Save();Tell("Cue saved   "+Time(cue));
        }
        string DisplayTempo(){
            double bpm=BaseTempo();
            if(bpm<=0)return "Tap";
            return (bpm*(Ratio)).ToString("0.0");
        }
        string Time(int pos){
            int seconds=pos/song.rate;
            return (seconds/60).ToString("00")+":"+(seconds%60).ToString("00");
        }
        public void Tick(long ms){
            now=ms;
            if(padEdit!=0&&ms>=padUntil){padEdit=0;screenDirty=true;}
            if(savePhonesAt!=0&&now>=savePhonesAt){savePhonesAt=0;Save();}
            Action action;
            while(pending.TryDequeue(out action))action();
            if(this==players[0])PumpScan();
            BrowserTick();
            if(message!=""&&now>=messageUntil){message="";screenDirty=true;}
            if(bend!=0&&now>=bendEnd){bend=0;Mix();screenDirty=true;}
            if(playing){
                int run;
                frame=LocalPosition(song.clip,out run);
                if(run==0){playing=false;lamp.lit=false;ClearLoop();Change();}
                if(!browsing&&now>=nextPaint){nextPaint=now+200;screenDirty=true;}
            }
            MaintainSync();
        }
        public static float cross=.5f,mainGain=1;
        public static void RefreshMix(){
            foreach(var p in players)if(p.enabled){
                if(p.song!=null){
                    int bus=Rack.plan.output[p.channel],stage=0;
                    while(bus!=7){
                        for(int j=0;j<5;j++)LocalDial(p.song.clip,5+stage*5+j,Rack.dials[bus,j]);
                        stage++;bus=Rack.plan.output[bus];
                    }
                    LocalDial(p.song.clip,15,stage);
                }
                p.Mix();
            }
        }
        public bool Handle(Part p,int value){
            if(!enabled)return false;
            if(p.ch==5&&(p.code==31||p.code==32)){
                float dial=value==64?.5f:value/127f;
                if(p.code==31)cueMix=dial;else phonesLevel=dial;
                foreach(var t in players)t.UpdatePhones();
                dirty=true;savePhonesAt=now+450;
                return true;
            }
            if(p.ch==5&&(PlayerA.enabled&&PlayerB.enabled||!Midi.ExternalMaster)&&(p.code==21||p.code==30)){
                if(p.code==21)cross=value==64?.5f:value/127f;
                else mainGain=value/64f;
                RefreshMix();return true;
            }
            if(p.ch==5&&(p.code==42||p.code==43)&&(current==this||!current.enabled)&&(PlayerA.enabled&&PlayerB.enabled||!Midi.ExternalMaster)){
                if(value!=0){current=this;browsing=true;preparing=typing=editingBpm=false;Move(p.code==42?-1:1);}
                return true;
            }
            if(p.ch!=channel)return false;
            if(p.kind==Motion.Key&&value==0)return true;
            switch(p.code){
                case 37:
                    p.lit=pfl=!pfl;foreach(var t in players)t.UpdatePhones();
                    if(headphones=="")Tell("Choose headphones in Library / Audio");
                    Change();break;
                case 48:case 49:case 50:case 51:Hot(p.code-48);break;
                case 25:case 26:case 27:case 28:case 29:SetDial(p.code-25,value);break;
                case 39:Sync();break;
                case 40:FourLoop();break;
                case 36:Play();break;
                case 38:
                    if(browsing&&preparing)PrepareAction(9);else Load();
                    break;
                case 41:Cue();break;
                case 20:volume=.4f*value/127;Mix();screenDirty=true;break;
                case 24:Unlink();speed=1+.08f*(value-64)/(value<64?64:63);Mix();screenDirty=true;break;
                case 23:Jog((value>63?value-128:value)/32f,16);break;
                default:Tell("Not available in this player yet.");break;
            }
            return true;
        }
        static long savePhonesAt;
        public void Close(){if(savePhonesAt!=0){Save();savePhonesAt=0;}if(song!=null)song.Dispose();song=null;playing=false;enabled=false;}

        void WaitForPlayer(){
            for(int i=0;i<800&&(scanning||loading||listing||retrying!=null);i++){Thread.Sleep(10);Tick(now+10);}
            if(scanning||loading||listing||retrying!=null)throw new Exception("Player timeout");
        }
        static void VerifyEstimates(){
            string path=FileAt("BpmTest.wav");
            foreach(int target in new[]{93,120,128,155,0}){
                using(var b=new BinaryWriter(File.Create(path))){
                    int length=16000*14;
                    b.Write(Encoding.ASCII.GetBytes("RIFF"));b.Write(36+length*2);
                    b.Write(Encoding.ASCII.GetBytes("WAVEfmt "));b.Write(16);b.Write((short)1);b.Write((short)1);
                    b.Write(16000);b.Write(32000);b.Write((short)2);b.Write((short)16);
                    b.Write(Encoding.ASCII.GetBytes("data"));b.Write(length*2);
                    for(int i=0;i<length;i++){
                        double age=((i-2192)*target%960000)/Math.Max(1,target);
                        b.Write((short)(target==0||i<2192?0:18000*Math.Exp(-age/250)*Math.Sin(.032*age)));
                    }
                }
                IntPtr clip;int frames,rate;
                if(DecodeLocal(path,out clip,new float[720],720,out frames,out rate)<0)throw new Exception("Pulse decode");
                double actual;
                try{
                    int key;actual=AnalyzeLocal(clip,null,out key);
                    if(target==0&&key!=0)throw new Exception("Silence key");
                    int origin=BeatPhase(clip,actual);
                    Console.WriteLine("Beat grid offset in frames "+origin);
                    if(target>0?Math.Abs(origin-rate*.137)>rate*.015:origin>=0)throw new Exception("Beat phase "+target);
                }finally{LocalClose(clip);}
                Console.WriteLine("Pulse BPM "+target+" -> "+actual);
                if(Math.Abs(actual-target)>1)throw new Exception("Tempo estimate "+target+" -> "+actual);
            }
        }
        public void VerifyPlayer(Stereo view,Valve.VR.HmdMatrix34_t head){
            Midi.Init(null);
            var dir=FileAt("PlayerTests");
            var sub=Path.Combine(dir,"Tracks");
            Directory.CreateDirectory(sub);
            var wav=Path.Combine(sub,"Level check.wav");
            using(var b=new BinaryWriter(File.Create(wav))){
                int length=44100*4;
                b.Write(Encoding.ASCII.GetBytes("RIFF"));b.Write(36+length*2);
                b.Write(Encoding.ASCII.GetBytes("WAVEfmt "));b.Write(16);b.Write((short)1);b.Write((short)1);
                b.Write(44100);b.Write(88200);b.Write((short)2);b.Write((short)16);
                b.Write(Encoding.ASCII.GetBytes("data"));b.Write(length*2);
                for(int i=0;i<length;i++)b.Write((short)(15000*Math.Sin(i*.04)*(1+.82*Math.Sin(i*.0004))));
                b.Write(Encoding.ASCII.GetBytes("LIST"));long start=b.BaseStream.Position;
                b.Write(0);b.Write(Encoding.ASCII.GetBytes("INFO"));
                foreach(string tag in new[]{"IARTSignal Lab; Test Artist","IGNRTest, Progressive Metal","INAMLevel check"}){
                    b.Write(Encoding.ASCII.GetBytes(tag.Substring(0,4)));
                    b.Write(tag.Length-4);b.Write(Encoding.ASCII.GetBytes(tag.Substring(4)));
                    if(tag.Length%2!=0)b.Write((byte)0);
                }
                long end=b.BaseStream.Position;b.BaseStream.Position=start;b.Write((int)(end-start-4));
                b.BaseStream.Position=4;b.Write((int)end-8);
            }
            VerifyEstimates();VerifyMerges();VerifyKeys();
            var tagFile=FileAt("ExtendedBpm.test");
            using(var writer=new BinaryWriter(File.Create(tagFile))){
                byte[] field=Encoding.UTF8.GetBytes("\u0003BPM\0"+"128,5 BPM");
                writer.Write(new byte[]{73,68,51,4,0,64,0,0,0,(byte)(29+field.Length+19)});
                writer.Write(new byte[]{0,0,0,6,1,0,84,88,88,88,0,0,0,(byte)field.Length,0,0});
                writer.Write(field);
                writer.Write(new byte[]{84,75,69,89,0,0,0,3,0,0,3,65,109});
                writer.Write(new byte[]{84,67,79,78,0,0,0,9,0,0,3,65,0,66,44,67,59,68,0});
            }
            var tagged=new Song{path=tagFile};tagged.Tags(false);
            if(tagged.tagKey!=8||Tagged(tagged)!=128.5||tagged.genre!="A, B, C, D")throw new Exception("Extended BPM");
            config=Path.Combine(dir,"test.xml");enabled=true;Activate();volume=0;
            AddRoot(dir);AddRoot(sub);WaitForPlayer();
            tab=DashboardTab.Library;LibraryClick(336);Folders(sub);WaitForPlayer();FolderAction(322);WaitForPlayer();
            if(catalog.ContainsKey(wav)||!XElement.Load(config).Elements("exclude").Any())throw new Exception("Subtree exclusion");
            using(var screen=Paint())screen.Save(FileAt("Exclusions.png"),ImageFormat.Png);
            LibraryClick(305);LibraryClick(336);WaitForPlayer();
            if(!catalog.ContainsKey(wav)||excluded.Count!=0)throw new Exception("Exclusion restore");
            Console.WriteLine("Merge quality, duration boundaries, exclusion and restore passed.");
            Filter("level check");
            if(matches.Count!=1||Selected!=wav)throw new Exception("Library deduplication");
            if(catalog[wav].genre!="Test, Progressive Metal"||catalog[wav].artist!="Signal Lab")throw new Exception("Wave metadata");
            genreIndex=Array.IndexOf(genres,"Progressive Metal")+1;
            Filter("genre:test, genre:prog, genre:metal, artist:test artist");
            if(genreIndex==0||matches.Count!=1||Selected!=wav)throw new Exception("Multi-genre scan and second artist");
            genreIndex=Array.IndexOf(genres,"Test")+1;Filter("Signal Lab");
            if(matches.Count!=1||Selected!=wav)throw new Exception("Genre and artist filters");
            genreIndex=0;Filter("level check");
            Load();WaitForPlayer();
            if(song==null||song.frames!=176400||song.peaks.Max()<.5)throw new Exception("WAV "+notice);
            Seek(44100,false);Cue();Seek(88200,false);
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"--audio-test")>=0){
                Midi.Send(lamp.Message(127));Midi.Send(lamp.Message(0));Thread.Sleep(300);Tick(now+300);
                if(!playing||frame<=88200)throw new Exception("Output failed "+notice);
                Load();if(loading)throw new Exception("Live load");
                Midi.Send(Control(41).Message(127));Midi.Send(Control(41).Message(0));if(playing||frame!=44100)throw new Exception("Cue return");
                Play();Thread.Sleep(300);Tick(now+300);Play();
                if(playing||frame<45000||frame>82000)throw new Exception("Pause "+frame);
                Console.WriteLine("Muted XAudio2 playback clock, live load lock, cue, resume and pause passed.");
            }
            Load();WaitForPlayer();
            if(frame!=44100)throw new Exception("Cue restore");
            if(File.Exists(Path.Combine(sub,"Pulse.mp3"))){
                Filter("Pulse.mp3");Load();WaitForPlayer();
                if(song.art==null||song.bpm!="124"||song.title!="Signal Lab  /  Pulse Test"||song.frames<40000)throw new Exception("MP3 metadata "+notice+" "+song.bpm);
                Console.WriteLine("MP3 decode, artist/title, BPM and embedded artwork passed.");
            }
            var loaded=song;
            VerifySearch();Filter("level check");
            string missing=Path.Combine(FileAt("Retry-"+Guid.NewGuid()),"Missing file.wav");
            catalog[missing]=new Song{path=missing,title="Missing file"};
            matches=new List<string>{missing,wav};selection=0;
            Load();WaitForPlayer();
            if(song!=loaded||catalog[missing].unavailable==null)throw new Exception("Failed load did not isolate missing file");
            browsing=true;message="";DrawDisplay(display);
            if(keys.ContainsKey(9))throw new Exception("Unavailable track has a load target");
            display.Save(FileAt("Unavailable.png"),ImageFormat.Png);
            using(var screen=Paint()){
                if(targets.ContainsKey(312))throw new Exception("Unavailable dashboard load target");
            }
            int version=scanVersion;
            var neighbor=catalog[wav];
            Press(70,0);DrawDisplay(display);
            if(Problem==null||!keys.ContainsKey(76))throw new Exception("Missing retry action");
            display.Save(FileAt("Retry.png"),ImageFormat.Png);
            Press(76,0);WaitForPlayer();
            if(Problem==null||Problem.unavailable!="File missing")throw new Exception("Missing retry unexpectedly succeeded");
            Press(75,0);
            using(var screen=Paint())if(Hit(400,535)!=313)throw new Exception("Dashboard details target");
            LibraryClick(313);
            using(var screen=Paint())if(!targets.ContainsKey(329))throw new Exception("Dashboard retry missing");
            string retryDir=Path.GetDirectoryName(missing);
            Directory.CreateDirectory(retryDir);
            try{
                File.Copy(wav,missing);
                LibraryClick(329);WaitForPlayer();
                if(catalog[missing].unavailable!=null||catalog[missing].artist!="Signal Lab"||Problem!=null||
                   catalog[wav]!=neighbor||scanVersion!=version||song!=loaded)
                    throw new Exception("Single-file retry or playback isolation");
                Console.WriteLine("Deck and dashboard retry, metadata refresh, playback and scan isolation passed.");
            }finally{File.Delete(missing);Directory.Delete(retryDir);}

            catalog.Remove(missing);VerifyPreparation(wav,missing);browsing=false;
            Console.WriteLine("Unavailable track dimmed and previous song retained.");
            Filter("");selection=Math.Max(0,matches.IndexOf(song.path));message="";notice="Ready   /   "+Title;volume=.2f;Save();
            Seek(song.frames/3,false);cue=frame/2;
            if(XElement.Load(config).Elements("folder").Count()!=2)throw new Exception("Roots not saved");
            tab=DashboardTab.Library;
            using(var dashboard=Paint())dashboard.Save(FileAt("Library.png"),ImageFormat.Png);
            if(Hit(735,149)!=320||Hit(935,149)!=301)throw new Exception("Library tab");
            Folders(dir);WaitForPlayer();
            if(!entries.Contains(sub))throw new Exception("Folder picker missing subdirectory");
            FolderAction(330+Array.IndexOf(entries,sub));WaitForPlayer();
            if(parentDir!=sub)throw new Exception("Folder navigation failed");
            FolderAction(323);WaitForPlayer();FolderAction(321);
            if(choosing||roots.Count!=2)throw new Exception("Folder cancellation");
            RefreshOutputs();
            var other=PlayerB;other.enabled=true;other.Activate();other.Filter("level check");
            other.Load();other.WaitForPlayer();
            if(other.song==null||other.song==song)throw new Exception("Independent player load");
            int savedFrame=frame;
            other.Seek(other.song.rate*2,false);
            other.OpenTempo();other.now=10000;other.EditTempo(64);other.now+=500;other.EditTempo(64);other.EditTempo(67);
            other.Handle(other.tempo,127);
            if(other.DisplayTempo()!=129.6.ToString("0.0")||other.BaseTempo()!=120)throw new Exception("Adjusted BPM");
            other.Handle(other.tempo,64);
            other.Jog(.25f,10);
            if(Math.Abs(other.frame-other.song.rate*2.2)>1)throw new Exception("Jog seek");
            other.Seek(other.song.rate*2,false);
            if(other.BaseTempo()!=120||frame!=savedFrame||!XElement.Load(config).Elements("tempo").Any())throw new Exception("Tempo recall");
            if(other.BeatLight()!=0||BeatEnvelope(1)!=1||BeatEnvelope(.5)>.1f||
                BeatEnvelope(-.25)!=BeatEnvelope(.75))throw new Exception("Beat response");
            VerifyControls(other);
            if(ids.Count>1){
                other.SwitchOutput(1);
                if(endpoint!=""||XElement.Load(config).Attribute("outputB").Value!=ids[1])throw new Exception("Output routing");
                other.SwitchOutput(-1);
            }
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"--audio-test")>=0){
                volume=other.volume=0;Play();other.Play();Thread.Sleep(220);Tick(now+220);other.Tick(now);
                if(!playing||!other.playing||frame<=savedFrame||other.frame<=other.song.rate*2)throw new Exception("Dual playback");
                Seek(savedFrame,false);other.Seek(other.song.rate*2,false);
            }
            Console.WriteLine("Independent playback state, BPM save and routing passed. Windows outputs "+(ids.Count-1));
            var args=Environment.GetCommandLineArgs();
            int test=Array.IndexOf(args,"--monitor-test");
            if(test>0&&Array.IndexOf(args,"--audio-test")>=0){
                int output=labels.FindIndex(x=>x.Contains(args[test+1]));
                int listen=labels.FindIndex(x=>x.Contains(args[test+2]));
                if(output<=0||listen<=0)throw new Exception("No test endpoints");
                stream=ids[output];headphones=ids[listen];split=true;phonesLevel=0;
                other.Press(19,0);other.Handle(other.tempo,127);
                other.Seek(other.song.rate/4,false);other.FourLoop();
                other.Seek(other.loopEnd-other.song.rate/10,false);
                Play();other.Play();Thread.Sleep(360);Tick(now+360);other.Tick(now);
                int monitor=MonitorPosition(other.song.clip);
                if(!other.playing||!other.Looping||other.frame<other.loopStart||other.frame>=other.loopStart+other.song.rate||
                   monitor<other.loopStart||monitor>=other.loopStart+other.song.rate)throw new Exception("Loop wrap failed");
                if(MutedTestLevel(other.song.clip,0)!=0||MutedTestLevel(other.song.clip,1)!=0)throw new Exception("Pitch test mute");
                other.CheckVoicePitch(281);
                if(other.Meter()<.5f)throw new Exception("Missing pre-fader peak on muted program");
                Console.WriteLine("Post-EQ pre-fader meter passed.");
                other.Press(19,0);other.CheckVoicePitch(303);
                other.Tick(now+800);other.FourLoop();other.Handle(other.tempo,64);
                Console.WriteLine("Muted four-beat loop wrapped on both outputs.");
                Thread.Sleep(100);
                foreach(var deck in new[]{this,other}){
                    var clip=deck.song.clip;
                    int ear=deck.channel-1;
                    if(!deck.playing||!deck.monitorActive||LocalSendLevel(clip,1,ear)!=1||LocalSendLevel(clip,1,1-ear)!=0)
                        throw new Exception("Headphone isolation "+deck.letter+" "+deck.message);
                    float left=LocalSendLevel(clip,0,0),right=LocalSendLevel(clip,0,1);
                    if(left<=0||right<=0)throw new Exception("Missing program channel");
                    AudioClick(345);Thread.Sleep(60);
                    if(LocalSendLevel(clip,1,1-ear)!=1||LocalSendLevel(clip,0,0)!=left||LocalSendLevel(clip,0,1)!=right)
                        throw new Exception("Monitor changed program");
                    AudioClick(346);Thread.Sleep(60);
                }
                other.Press(80,0);other.Press(82,0);Thread.Sleep(60);
                if(!split||LocalSendLevel(song.clip,1,1)!=0||LocalSendLevel(other.song.clip,1,0)!=0)
                    throw new Exception("Direct stereo to right changed the left deck");
                Press(82,0);Thread.Sleep(60);
                if(other.ear!=0||LocalSendLevel(song.clip,1,0)!=0||LocalSendLevel(other.song.clip,1,0)!=1)
                    throw new Exception("Right handover");
                other.Press(81,0);Press(81,0);Thread.Sleep(60);
                if(other.ear!=0||LocalSendLevel(song.clip,1,1)!=0||LocalSendLevel(other.song.clip,1,1)!=1)
                    throw new Exception("Left handover");
                other.AssignEar(2);
                foreach(var deck in new[]{this,other})
                    if(MutedTestLevel(deck.song.clip,0)!=0||MutedTestLevel(deck.song.clip,1)!=0)throw new Exception("Output mute failed");
                Thread.Sleep(60);
                Midi.Send(other.Control(37).Message(127));Midi.Send(other.Control(37).Message(0));
                Midi.Send(Mixer(31).Message(0));Midi.Send(Mixer(32).Message(64));Thread.Sleep(60);
                if(!other.pfl||!other.Control(37).lit||MutedTestLevel(other.song.clip,0)!=0||
                   Math.Abs(MutedTestLevel(other.song.clip,1)-.2f)>.001||MutedTestLevel(song.clip,1)!=0)
                    throw new Exception("Private cue isolation");
                Midi.Send(Mixer(31).Message(127));Thread.Sleep(60);
                if(MutedTestLevel(other.song.clip,1)!=0)throw new Exception("Cue mix failed");
                Midi.Send(Mixer(31).Message(0));Midi.Send(Mixer(32).Message(0));Thread.Sleep(60);
                if(MutedTestLevel(other.song.clip,1)!=0)throw new Exception("Phones mute failed");
                Midi.Send(other.Control(37).Message(127));Midi.Send(other.Control(37).Message(0));
                Midi.Send(Mixer(31).Message(64));
                Console.WriteLine("Muted masters verified private PFL, Cue / Mix and Phones.");
                Seek(savedFrame,false);other.Seek(other.song.rate*2,false);phonesLevel=.25f;SyncPhones();
                Console.WriteLine("Muted master and headphone channel isolation passed.");
            }
            AudioClick(339);
            using(var panelImage=Paint())panelImage.Save(FileAt("Audio.png"),ImageFormat.Png);
            if(Hit(800,421)!=346||Hit(1180,335)!=344)throw new Exception("Audio controls");
            if(defaultId!=""){
                stream=headphones=defaultId;
                if(MonitorSafe())throw new Exception("Monitor collision");
                stream=headphones="";
            }
            AudioClick(346);
            if(!split||!(bool)XElement.Load(config).Attribute("split"))throw new Exception("Split state");
            AudioClick(345);AudioClick(339);
            if(song.bpm=="124"){
                CycleFilter(false);
                if(matches.Count!=1||Selected!=wav)throw new Exception("BPM range");
                CycleFilter(false);
                if(!matches.Contains(song.path))throw new Exception("BPM expansion");
                rangeIndex=0;Filter("");selection=matches.IndexOf(song.path);
            }
            var meta=catalog[Selected];var title=meta.trackName;
            meta.trackName="A very long track title for verifying the horizontal scrolling text in the browser";
            browsing=true;DrawDisplay(display);
            if(!scrolling)throw new Exception("Long track title did not scroll");
            meta.trackName=title;browsing=false;Change();
            Console.WriteLine("Tag, artist, genre, BPM range, adjusted tempo, marquee and jog checks passed.");
            other.snap=true;
            other.Seek(other.song.rate*2+100,false);other.Hot(2);
            if(other.HotFrame(2)!=other.song.rate*2)throw new Exception("Hot cue snap");
            other.Seek(other.song.rate,false);other.Hot(0);
            other.Seek(other.song.rate*3,false);other.Hot(1);
            other.Seek(other.song.rate*7/2,false);other.Hot(3);
            ReadHot(XElement.Load(config));
            other.Adjacent(false);
            if(other.frame!=other.song.rate*3)throw new Exception("Previous cue");
            other.Adjacent(true);
            if(other.frame!=other.song.rate*7/2)throw new Exception("Next cue");
            other.padEdit=2;other.Hot(3);
            if(other.HotFrame(3)>=0)throw new Exception("Hot cue clear");
            other.Hot(3);other.Hot(2);other.message="";
            if(other.frame!=other.song.rate*2||!other.Control(50).lit)throw new Exception("Hot cue recall");
            // Exercise the three glass hit targets, including repeated selection.
            split=true;
            other.browsing=other.typing=other.editingBpm=false;
            foreach(int side in new[]{0,2,2,0,1,0,2}){
                other.DrawDisplay(other.display);
                var ray=other.bottom+rise*(144-36*.32f)+Vector3.UnitX*((328+86*side)*.32f-128)+front*220;
                if(!other.Point(0,ray,-front,true,true)||other.ear!=side||ear!=(side==1?0:1))
                    throw new Exception("S/L/R routing failed on "+side);
                if(side==1)AssignEar(1);
            }
            Console.WriteLine("Direct S/L/R screen hits, repeat selection and ear handover passed.");
            if((int)XElement.Load(config).Attribute("earB")!=2)throw new Exception("Headphone persistence");
            Console.WriteLine("Numbered cue persistence, beat snap, previous/next, pad recall and ear selection passed.");
            head.m7=.16f;head.m11=-.12f;
            view.Reanchor();
            var rigs=new Rig[0];var offsets=new[]{Vector3.Zero,Vector3.Zero};
            for(int n=0;n<3;n++){
                browsing=n!=0;typing=n==2;now+=500;Change();
                view.Render(head,offsets,rigs,0,false);
                view.BoothPreview(new[]{"Player.png","Browser.png","Qwerty.png"}[n]);
                display.Save(FileAt("Screen"+n+".png"),ImageFormat.Png);
            }
            typing=browsing=false;
            playing=lamp.lit=true;now+=500;Change();view.Render(head,offsets,rigs,0,false);
            if(booth.anim[lamp.slot].Y>=0||booth.anim[other.lamp.slot].Y!=0)throw new Exception("Transport legends");
            view.BoothPreview("Cues.png");
            other.display.Save(FileAt("HotCues.png"),ImageFormat.Png);
            playing=lamp.lit=false;Change();
            other.browsing=false;other.Press(19,0);other.Sync();other.FourLoop();other.message="";
            now+=500;other.now+=500;Change();
            view.Render(head,offsets,rigs,0,false);view.BoothPreview("Transport.png");
            other.display.Save(FileAt("KeyLock.png"),ImageFormat.Png);
            other.Press(19,0);other.ClearLoop();other.Handle(other.tempo,64);
            Handle(tempo,127);DrawDisplay(display);display.Save(FileAt("LiveBPM.png"),ImageFormat.Png);
            Handle(tempo,64);
            if(song.art!=null){
                now+=500;Change();view.Render(head,offsets,rigs,0,false);
                var initial=surface.Capture();jog.value=.9f;view.Render(head,offsets,rigs,0,false);
                var turned=surface.Capture();int differences=0;
                for(int i=0;i<initial.Length;i++)if(initial[i]!=turned[i])differences++;
                if(differences<500)throw new Exception("Jog art did not turn");
                jog.value=0;Console.WriteLine("Rotating artwork changed "+differences+" stereo pixels.");
            }
            foreach(string angle in new[]{"Side","Above","Rear"}){
                var h=head;
                if(angle=="Side"){h.m3=-.65f;h.m7=.01f;h.m11=.18f;}
                if(angle=="Above"){h.m7=.28f;h.m11=-.50f;}
                if(angle=="Rear"){h.m7=.05f;h.m11=-1.3f;}
                view.Reanchor();now+=500;Change();
                view.Render(h,offsets,rigs,0,false);
                view.BoothPreview("Mount"+angle+".png");
            }
            typing=false;browsing=true;DrawDisplay(display);
            var loadRay=bottom+rise*16+Vector3.UnitX*86+front*220;
            Point(0,loadRay,-front,true,true,true);now+=640;
            Point(0,loadRay,-front,true,false,true);
            if(loading||!ScreenHeld(0))throw new Exception("Load hold missing");
            Point(0,loadRay,-front,true,false,false);
            if(loading||ScreenHeld(0))throw new Exception("Early load");
            Point(0,loadRay,-front,true,true,true);now+=655;
            Point(0,loadRay,-front,true,false,true);
            if(!loading)throw new Exception("Held load failed");
            WaitForPlayer();
            browsing=typing=true;DrawDisplay(display);
            var target=bottom+rise*108-Vector3.UnitX*112;
            if(!Point(0,target+front*220,-front,true,true)||draftQuery!="q")throw new Exception("Keyboard hit failed");
            if(Point(0,target-front*220,front,true,true))throw new Exception("Rear display interaction");
            typing=false;
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"--render-test")>=0)view.VerifyCulling(head,new Rig(0));
            LibraryClick(300);
            if(enabled||!other.enabled||other.song==null)throw new Exception("MIDI switch failed");
            now+=500;view.Render(head,offsets,rigs,0,false);
            view.BoothPreview("MidiA.png");
            LibraryClick(300);
            if(!enabled)throw new Exception("Internal switch failed");
            other.LibraryClick(300);
            if(other.enabled||!enabled)throw new Exception("B MIDI switch failed");
            now+=500;view.Render(head,offsets,rigs,0,false);
            view.BoothPreview("MidiB.png");
            if(Array.IndexOf(args,"--rack-test")>=0)VerifyRack(view,head,wav);
            int albumTest=Array.IndexOf(args,"--key-test");
            if(albumTest>=0){
                VerifyKeyLibrary(args[albumTest+1]);
                if(Array.IndexOf(args,"--studio")>=0){
                    other.LibraryClick(300);other.Filter("");other.selection=4;
                    other.Load();other.WaitForPlayer();
                    if(other.song==null)throw new Exception("Studio fixture load");
                    browsing=other.browsing=false;message=other.message="";
                    Seek(song.frames/3,false);other.Seek(other.song.frames/2,false);
                    for(int j=0;j<4;j++){
                        Hot(j);other.Hot(j);
                        Seek(frame+song.rate*8,false);other.Seek(other.frame+other.song.rate*12,false);
                    }
                    other.FourLoop();other.message=message="";
                    level.value=.78f;other.level.value=.65f;
                    if(Array.IndexOf(args,"--audio-test")>=0){
                        headphones="";volume=other.volume=0;
                        Play();other.Play();Thread.Sleep(200);Tick(now+200);other.Tick(now);
                        if(MutedTestLevel(song.clip,0)!=0||MutedTestLevel(other.song.clip,0)!=0)throw new Exception("Studio mute");
                    }
                    head.m3=0;head.m7=.26f;head.m11=-.12f;
                    now+=900;other.now+=900;Change();view.Reanchor();
                    settings.adaptive&=~GlowBit;settings.glow=0;
                    view.Render(head,offsets,rigs,0,false);view.BoothPreview("GlowOff.png");
                    settings.glow=1;
                    view.Render(head,offsets,rigs,0,false);view.BoothPreview("Studio.png");
                    view.Render(head,offsets,rigs,-1,false);view.BoothPreview("Club.png");
                    if(Array.IndexOf(args,"--skins")>=0){
                        for(int k=1;k<=skins.Count;k++){
                            bool mixed=k==skins.Count;
                            settings.skinA=mixed?Math.Min(3,skins.Count-1):k;settings.skinMixer=mixed?Math.Min(5,skins.Count-1):k;settings.skinB=mixed?Math.Min(7,skins.Count-1):k;
                            view.Render(head,offsets,rigs,0,false);
                            view.BoothPreview((mixed?"Mixed":PreviewName(k))+".png");
                        }
                        SkinGallery();
                        settings.skinA=settings.skinMixer=settings.skinB=0;
                        settings.adaptive|=GlowBit;quality.level=4;
                        view.Render(head,offsets,rigs,1,false);view.BoothPreview("ReducedGlow.png");
                        settings.adaptive&=~GlowBit;
                    }
                    view.lod=4;activeShadows=0;settings.glow=0;
                    view.Render(head,offsets,rigs,1,false);view.BoothPreview("StudioLow.png");
                    view.lod=0;activeShadows=-1;settings.glow=1;
                    head.m3=-.42f;head.m7=.04f;head.m11=-.21f;view.Reanchor();
                    view.Render(head,offsets,rigs,0,false);view.BoothPreview("StudioSide.png");
                    view.Render(head,offsets,rigs,-1,false);view.BoothPreview("ClubSide.png");
                    // Inspect the left deck at close range, using the real stereo shader.
                    var pos=center-x*.38f-y*.29f+z*.24f;
                    head.m3=pos.X;head.m7=pos.Y;head.m11=pos.Z;
                    view.Reanchor();view.Render(head,offsets,rigs,0,false);
                    view.PadPreview();
                    if(Array.IndexOf(args,"--skins")>=0){
                        view.PadPreview(true);
                        settings.skinA=SkinIndex(new[]{3},0);view.Render(head,offsets,rigs,0,false);view.PadPreview(true,"CatscratchRim.png");
                        settings.skinA=0;
                    }
                }
            }
            other.Close();Close();
            Console.WriteLine("Local folders, search, WAV decode, peaks, cue recall and mounted display input passed.");
        }
    }
}
