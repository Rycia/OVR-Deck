using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Numerics;
using System.Linq;
using System.Xml.Linq;

partial class Deck {
    partial class LocalPlayer {
        static readonly List<string> upcoming=new List<string>(),history=new List<string>();
        static readonly Dictionary<string,int> elapsedOnAir=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        static long lastProgramTick;
        bool preparing,showHistory;
        string highlighted;
        int listPage;
        List<string> ListView {get{return showHistory?history:upcoming;}}
        string LoadTarget {get{return browsing&&preparing?highlighted:Selected;}}
        static int FindPath(List<string> list,string path){return list.FindIndex(p=>cmp.Equals(path,p));}
        static void ReadPreparation(XElement doc){
            upcoming.Clear();history.Clear();elapsedOnAir.Clear();lastProgramTick=0;
            foreach(string name in new[]{"queue","history"}){
                var group=doc.Element(name);
                if(group==null)continue;
                var list=name=="queue"?upcoming:history;
                list.AddRange(group.Elements("track").Select(e=>e.Value).Where(AllowedPath).Distinct(cmp));
            }
            foreach(string path in upcoming)elapsedOnAir[path]=0;
        }
        static XElement WriteList(string name,List<string> list){
            return new XElement(name,list.Select(p=>new XElement("track",p)));
        }
        static void Edited(){
            foreach(var deck in players)if(deck.preparing){
                int index=FindPath(deck.ListView,deck.highlighted);
                deck.ReleaseScreen(deck.loadHand);
                if(index<0)deck.highlighted=null;
                deck.listPage=index>=0?index/5:Math.Min(deck.listPage,Math.Max(0,(deck.ListView.Count-1)/5));
                deck.keys.Clear();
            }
            Save();Change();
        }
        void QueueSong(string path,bool first){
            if(path==null)return;
            int index=FindPath(upcoming,path);
            if(index<0){elapsedOnAir[path]=0;upcoming.Insert(first?0:upcoming.Count,path);}
            else if(first){upcoming.RemoveAt(index);upcoming.Insert(0,path);}
            preparing=browsing=true;showHistory=false;highlighted=path;
            listPage=FindPath(upcoming,path)/5;
            Edited();
        }
        static void MarkPlayed(string path){
            if(!elapsedOnAir.Remove(path))return;
            upcoming.RemoveAt(FindPath(upcoming,path));
            int old=FindPath(history,path);
            if(old>=0)history.RemoveAt(old);
            history.Insert(0,path);
            if(history.Count>500)history.RemoveAt(500);
            Edited();
        }
        string OnAir(){
            if(!enabled||!playing||song==null||endpoint!=""||ProgramLevel()<=.01f||
                !Rack.Custom&&Midi.ExternalMaster&&!(PlayerA.enabled&&PlayerB.enabled))return null;
            return song.path;
        }
        static void Accumulate(string path,int ms){
            int total;
            if(path==null||!elapsedOnAir.TryGetValue(path,out total))return;
            total+=ms;
            if(total>=10000)MarkPlayed(path);else elapsedOnAir[path]=total;
        }
        // Sample once per frame across the rack. Never count a duplicated track twice.
        public static void TickPreparation(long ms){
            long delta=ms-lastProgramTick;lastProgramTick=ms;
            if(delta<=0||delta>500||upcoming.Count==0)return;
            for(int i=0;i<players.Count;i++){
                string path=players[i].OnAir();if(path==null)continue;
                int j=0;while(j<i&&!cmp.Equals(players[j].OnAir(),path))j++;
                if(j==i)Accumulate(path,(int)delta);
            }
        }
        void PrepareAction(int id){
            if(id==90){
                Song row;
                if(Selected!=null&&catalog.TryGetValue(Selected,out row)&&row.unavailable==null)QueueSong(Selected,false);
                return;
            }
            if(id==91){preparing=true;showHistory=false;highlighted=null;listPage=0;return;}
            if(id==92){preparing=false;return;}
            if(id==93){showHistory=!showHistory;highlighted=null;listPage=0;return;}
            var list=ListView;
            if(id==94||id==95){
                listPage=Math.Min(Math.Max(0,(list.Count-1)/5),Math.Max(0,listPage+(id==94?-1:1)));
                highlighted=null;return;
            }
            if(id>=110&&id<115){
                int row=listPage*5+id-110;
                if(row<list.Count){highlighted=list[row];scrollStart=now;}
                return;
            }
            int i=FindPath(list,highlighted);
            if(i<0)return;
            if(id==9){
                Song row;
                if(catalog.TryGetValue(highlighted,out row)&&row.unavailable==null)Load(highlighted);
            }else if(id==96){
                list.RemoveAt(i);if(!showHistory)elapsedOnAir.Remove(highlighted);Edited();
            }else if(showHistory){
                if(id==97){list.RemoveAt(i);QueueSong(highlighted,true);}
            }else if(id==98)MarkPlayed(highlighted);
            else if(id==99||id==100||id==101){
                int to=id==101?0:i+(id==99?-1:1);
                if(to>=0&&to<list.Count){list.RemoveAt(i);list.Insert(to,highlighted);Edited();}
            }
        }
        void VerifyPreparation(string path,string missing){
            var other=Other;
            var previous=other.browsing;
            string loaded=song.path;
            QueueSong(path,false);QueueSong(path,false);
            if(upcoming.Count!=1)throw new Exception("Duplicate queue");
            other.QueueSong(missing,false);other.PrepareAction(101);
            if(upcoming[0]!=missing||highlighted!=path)throw new Exception("Shared reorder");
            other.DrawDisplay(other.display);
            if(other.keys.ContainsKey(9))throw new Exception("Offline queue load");
            other.PrepareAction(100);
            ReadPreparation(XElement.Load(config));
            if(upcoming.Count!=2||upcoming[0]!=path)throw new Exception("Queue persistence");
            browsing=true;DrawDisplay(display);
            var ray=bottom+rise*16+Vector3.UnitX*86+front*220;
            Point(0,ray,-front,true,true,true);
            if(!ScreenHeld(0))throw new Exception("Queue hold target missing");
            other.PrepareAction(99);
            if(ScreenHeld(0)||loading)throw new Exception("Queue changed during hold");
            other.PrepareAction(96);
            var oldSong=other.song;
            bool wasPlaying=playing,otherPlaying=other.playing,otherEnabled=other.enabled;
            float previousVolume=volume,secondVolume=other.volume,oldCross=cross,oldMaster=mainGain;
            string route=endpoint,secondRoute=other.endpoint;
            bool oldPfl=pfl;
            try{
                other.song=song;other.enabled=true;
                playing=other.playing=pfl=true;endpoint=other.endpoint="";
                mainGain=1;cross=.5f;volume=other.volume=0;
                elapsedOnAir[loaded]=0;lastProgramTick=100;
                TickPreparation(300);
                if(elapsedOnAir[loaded]!=0)throw new Exception("PFL counted as played");
                volume=other.volume=.2f;TickPreparation(500);
                if(elapsedOnAir[loaded]!=200)throw new Exception("Duplicate program timing");
                endpoint=other.endpoint="external";TickPreparation(700);
                if(elapsedOnAir[loaded]!=200)throw new Exception("External route counted");
                if(!cmp.Equals(path,loaded))elapsedOnAir.Remove(loaded);
                elapsedOnAir[path]=0;
            }finally{
                playing=wasPlaying;other.playing=otherPlaying;other.enabled=otherEnabled;other.song=oldSong;
                volume=previousVolume;other.volume=secondVolume;cross=oldCross;mainGain=oldMaster;
                endpoint=route;other.endpoint=secondRoute;pfl=oldPfl;lastProgramTick=0;
            }
            Accumulate(path,9999);
            if(!upcoming.Contains(path))throw new Exception("Premature history");
            Accumulate(path,1);
            if(history.Count!=1||upcoming.Count!=0||song.path!=loaded)throw new Exception("History threshold");
            PrepareAction(93);PrepareAction(110);PrepareAction(97);
            if(history.Count!=0||upcoming[0]!=path)throw new Exception("History undo");
            DrawDisplay(display);
            Point(0,ray,-front,true,true,true);now+=660;Point(0,ray,-front,true,false,true);
            if(!loading)throw new Exception("Guarded queue load did not fire");
            WaitForPlayer();
            if(!cmp.Equals(song.path,path)||playing||upcoming.Count!=1)throw new Exception("Queue load isolation");
            browsing=preparing=true;
            PrepareAction(98);ReadPreparation(XElement.Load(config));
            if(history.Count!=1||upcoming.Count!=0)throw new Exception("History persistence");
            PrepareAction(93);PrepareAction(110);PrepareAction(96);PrepareAction(92);
            other.preparing=false;other.browsing=previous;
            Console.WriteLine("Shared queue, persistence, offline entries, guarded hold, history and undo passed");
        }
        void DrawPreparation(Graphics g){
            var list=ListView;
            Key(g,92,12,7,150,57,"Browse",false,22);
            Key(g,93,171,7,173,57,showHistory?"Queue":"History",false,22);
            Fit(g,(showHistory?"HISTORY":"QUEUE")+"  /  "+list.Count,365,7,252,57,24,Accent);
            Key(g,94,620,7,79,57,"<");Key(g,95,708,7,80,57,">");
            if(list.Count==0)Fit(g,showHistory?"No played tracks yet":"Select a track in Browse and press + Queue",32,130,750,80,26,dim);
            bool valid=false;
            for(int k=0;k<5;k++){
                int i=listPage*5+k;if(i>=list.Count)break;
                int y=74+k*56;string path=list[i];Song item;
                bool active=cmp.Equals(path,highlighted);
                bool ok=catalog.TryGetValue(path,out item)&&item.unavailable==null;
                if(active)valid=ok;
                string loaded="";
                foreach(var p in players)if(p.song!=null&&cmp.Equals(p.song.path,path))loaded+=p.letter;
                var box=new Rectangle(12,y,776,52);keys[110+k]=box;
                Tile(g,box,active?(ok?Accent:Color.DimGray):panelColor,4);
                Color fg=active&&ok?ink:ok?Color.White:mutedTrack;
                Fit(g,(i+1).ToString("00"),22,y,64,52,21,fg);
                Marquee(g,item==null?Path.GetFileName(path):item.trackName??item.title,88,y,480,52,22,fg);
                Fit(g,!ok?(item==null?"Offline":item.unavailable):loaded==""?Artist(item):"Loaded "+loaded,580,y,198,52,19,fg);
            }
            if(highlighted==null){Fit(g,"Select a row to manage or load it",24,361,760,73,24,dim);return;}
            if(showHistory)Key(g,97,12,361,320,76,"Undo to queue",false,23);
            else{
                Key(g,99,12,361,76,76,"Up",false,21);Key(g,100,94,361,86,76,"Down",false,20);
                Key(g,101,186,361,95,76,"First",false,20);Key(g,98,287,361,135,76,"Mark played",false,19);
            }
            Key(g,96,429,361,117,76,"Remove",false,20);
            if(valid)Key(g,9,552,361,236,76,loading?"Loading...":playing?"Locked":loadHand>=0?"Holding...":"Hold Load "+letter,!playing&&!loading,25);
            else Fit(g,"Unavailable",560,361,222,76,22,dim);
        }
    }
}
