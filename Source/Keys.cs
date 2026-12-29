using System;
using System.IO;
using System.Linq;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;
partial class Deck {
    partial class LocalPlayer {
        // 1..12 minor (A), 13..24 major (B), 0 unknown.
        static readonly string[] notes={"Abm","Ebm","Bbm","Fm","Cm","Gm","Dm","Am","Em","Bm","F#m","C#m",
            "B","F#","Db","Ab","Eb","Bb","F","C","G","D","A","E"};
        static int ParseKey(string raw){
            if(String.IsNullOrWhiteSpace(raw))return 0;
            string s=raw.Trim('\0',' ','\ufeff').Replace(" ","").Replace('♯','#').Replace('♭','b');
            if(s.Length<1)return 0;
            int number;
            if(s.Length<=3&&Int32.TryParse(s.Substring(0,s.Length-1),out number)&&number>=1&&number<=12){
                char last=Char.ToUpperInvariant(s[s.Length-1]);
                if(last=='A'||last=='B')return number+(last=='B'?12:0);
            }
            int root="C D EF G A B".IndexOf(Char.ToUpperInvariant(s[0]));
            if(root<0)return 0;
            s=s.Substring(1);
            if(s.StartsWith("#")||s.StartsWith("b")||s.StartsWith("B")){
                root+=s[0]=='#'?1:-1;s=s.Substring(1);
            }
            bool minor=s=="m"||cmp.Equals(s,"min")||cmp.Equals(s,"minor");
            if(!minor&&s!=""&&s!="M"&&!cmp.Equals(s,"maj")&&!cmp.Equals(s,"major"))return 0;
            return 1+(minor?0:12)+(7*(root+12+(minor?3:0))+7)%12;
        }
        static int KeyOf(Song t){return t==null?0:t.tagKey!=0?t.tagKey:t.estimateKey;}
        static string Camelot(int code){return code==0?"—":((code-1)%12+1)+(code<=12?"A":"B");}
        static string KeyText(Song t,bool full=false){
            int code=KeyOf(t);
            if(code==0)return analyzing==t?"...":"—";
            return (t.tagKey==0?"~":"")+Camelot(code)+(full?"  "+notes[code-1]:"");
        }
        static bool Compatible(int a,int b){
            if(a==0||b==0)return false;
            int gap=Math.Abs(a-b);
            return gap==0||gap==12||(gap==1||gap==11)&&(a<=12)==(b<=12);
        }
        int keyMode,keyReference;
        string KeyLabel(){return keyMode==0?"All keys":(keyMode==1?"Mix ":"Only ")+Camelot(keyReference);}
        void CycleKey(){
            if(keyMode==0){
                keyReference=Other.enabled?KeyOf(Other.song):0;
                if(keyReference==0)keyReference=KeyOf(song);
                Song item;
                if(keyReference==0&&Selected!=null&&catalog.TryGetValue(Selected,out item))keyReference=KeyOf(item);
                if(keyReference==0){Tell("Select a track with a known key");return;}
            }
            keyMode=(keyMode+1)%3;
            Filter(query);
        }
        static bool NeedsAnalysis(Song t){
            return t.unavailable==null&&(t.tagKey==0&&!t.keyChecked||!t.analyzed&&Tempo(t)<=0);
        }
        static int backgroundIndex;
        static long nextBackground;
        Song NextAnalysis(){
            Song t;
            if(lastPath!=null&&now>=analyzeAfter&&catalog.TryGetValue(lastPath,out t)&&NeedsAnalysis(t))return t;
            if(scanning||typing||now<analyzeAfter+600)return null;
            if(browsing){
                int first=PageStart;
                for(int i=first;i<first+Rows&&i<matches.Count;i++)
                    if(catalog.TryGetValue(matches[i],out t)&&NeedsAnalysis(t))return t;
            }
            if(now<nextBackground||backgroundIndex>=tracks.Count)return null;
            nextBackground=now+500;
            int end=Math.Min(tracks.Count,backgroundIndex+256);
            while(backgroundIndex<end){
                t=catalog[tracks[backgroundIndex++]];
                if(NeedsAnalysis(t))return t;
            }
            return null;
        }
        void RefreshResult(Song t,bool metadataChanged=false){
            if(!metadataChanged&&keyMode==0&&rangeIndex==0&&!search.dynamicFields)return;
            if(scanning){Filter(query);return;}
            // Keep sorted filtered results without walking the whole catalog per decode.
            int lo=0,hi=matches.Count;
            while(lo<hi){
                int mid=(lo+hi)/2;
                if(catalog[matches[mid]].sortIndex<t.sortIndex)lo=mid+1;else hi=mid;
            }
            bool present=lo<matches.Count&&cmp.Equals(matches[lo],t.path);
            if(Matches(t)){
                if(!present){
                    if(matches.Count>0&&lo<=selection)selection++;
                    matches.Insert(lo,t.path);
                }
            }else if(present){
                matches.RemoveAt(lo);
                if(lo<selection||selection>=matches.Count)selection=Math.Max(0,selection-1);
            }
        }
        static readonly object keyFileGate=new object();
        static void CacheAnalysis(string file,Song t,int code,double bpm){
            if(file==null||t.bytes<=0)return;
            try{
                lock(keyFileGate)using(var w=new BinaryWriter(File.Open(file,FileMode.Append,FileAccess.Write,FileShare.Read))){
                    w.Write(t.path);w.Write(t.bytes);w.Write(t.stamp);w.Write(code);w.Write(bpm);
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        [DllImport(dll)]static extern int TestKey(int root,int major);
        void VerifyKeyLibrary(string album){
            current=this;tab=DashboardTab.Library;
            config=FileAt("KeyLibraryTest.xml");
            roots.Clear();roots.Add(Path.GetFullPath(album));
            keyMode=genreIndex=rangeIndex=0;Filter("");browsing=true;typing=false;
            Scan();WaitForPlayer();
            if(tracks.Count!=6)throw new Exception("Expected bundled album");
            for(int i=0;i<1500&&catalog.Values.Any(t=>!t.keyChecked);i++){Thread.Sleep(10);Tick(now+50);}
            foreach(var t in catalog.Values)Console.WriteLine(t.title+"   "+KeyText(t,true));
            if(catalog.Values.Any(t=>!t.keyChecked))throw new Exception("Key queue did not finish");
            Scan();WaitForPlayer();
            if(catalog.Values.Any(t=>!t.keyChecked))throw new Exception("Key cache restore");
            selection=matches.FindIndex(path=>KeyOf(catalog[path])!=0);
            if(selection<0)throw new Exception("No album keys");
            Load();WaitForPlayer();message="";
            if(KeyOf(song)!=KeyOf(catalog[Selected]))throw new Exception("Key recall");
            DrawDisplay(display);display.Save(FileAt("KeyDeck.png"),ImageFormat.Png);
            OpenTempo();DrawDisplay(display);display.Save(FileAt("TempoEditor.png"),ImageFormat.Png);
            EditTempo(122);Seek(song.rate*2,false);EditTempo(68);DrawDisplay(display);display.Save(FileAt("GridEditor.png"),ImageFormat.Png);
            EditTempo(123);EditTempo(65);DrawDisplay(display);display.Save(FileAt("BarPlayer.png"),ImageFormat.Png);
            OpenTempo();EditTempo(122);EditTempo(129);EditTempo(123);EditTempo(65);Seek(0,false);
            browsing=true;scrollStart=now;DrawDisplay(display);display.Save(FileAt("KeyBrowser.png"),ImageFormat.Png);
            VerifyMountedSearch();
            foreach(var path in matches.Take(5))QueueSong(path,false);
            PrepareAction(111);DrawDisplay(display);display.Save(FileAt("Queue.png"),ImageFormat.Png);
            PrepareAction(98);PrepareAction(93);PrepareAction(110);DrawDisplay(display);display.Save(FileAt("History.png"),ImageFormat.Png);
            PrepareAction(92);ReadPreparation(new System.Xml.Linq.XElement("library"));Save();
            Press(4,0);
            if(keyMode!=1||matches.Count==0||matches.Any(path=>!Compatible(keyReference,KeyOf(catalog[path]))))
                throw new Exception("Key filter");
            using(var panel=Paint())panel.Save(FileAt("KeyDashboard.png"),ImageFormat.Png);
            if(Hit(935,465)!=351)throw new Exception("Dashboard key hit");
            LibraryClick(351);CycleFilter(false);CycleFilter(true);
            if(keyMode!=2||matches.Count==0||matches.Any(path=>keyReference!=KeyOf(catalog[path])))
                throw new Exception("Combined filters");
            LibraryClick(309);
            if(!Unfiltered||matches.Count!=6)throw new Exception("Clear all filters");
            Console.WriteLine("Background keys, cache, deck, dashboard and combined filters passed.");
        }
        static void VerifyKeys(){
            for(int code=1;code<=24;code++){
                if(ParseKey(notes[code-1])!=code||ParseKey(Camelot(code))!=code)throw new Exception("Key notation "+code);
                int root=((code-8)*7+(code<=12?9:0)+120)%12;
                int actual=TestKey(root,code>12?1:0);
                if(actual!=code)throw new Exception("Detected "+Camelot(actual)+" for "+notes[code-1]);
                int count=0;
                for(int b=0;b<=24;b++)if(Compatible(code,b))count++;
                if(count!=4)throw new Exception("Key neighbors");
            }
            if(!Compatible(1,12)||!Compatible(24,13)||Compatible(12,13)||!Compatible(8,20)||ParseKey("D♭ major")!=15||
                ParseKey("G#min")!=1||ParseKey("unknown")!=0)throw new Exception("Camelot mapping");
            Console.WriteLine("All 24 major/minor chord tests, notation and Camelot compatibility passed.");
        }
    }
}
