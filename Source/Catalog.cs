using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Threading;
using System.Linq;
using System.Runtime.InteropServices;
partial class Deck {
    partial class LocalPlayer {
        [DllImport(dll,CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern double AnalyzeLocal(IntPtr clip,string path,out int key);
        static Dictionary<string,Song> catalog=new Dictionary<string,Song>(StringComparer.OrdinalIgnoreCase);
        static string[] genres=new string[0];
        static int[] ranges={0,2,4,6,8,10,15,20};
        int genreIndex,rangeIndex;
        double reference;
        static string Genre(Song t){return String.IsNullOrWhiteSpace(t.genre)?"Unspecified":t.genre;}
        static string Artist(Song t){return String.IsNullOrWhiteSpace(t.artist)?"Unknown artist":t.artist;}
        static double ParseTempo(string tag){
            double bpm;
            if(String.IsNullOrWhiteSpace(tag))return 0;
            tag=tag.Trim('\0',' ','\ufeff','\t').Replace(',','.');
            if(tag.EndsWith("bpm",StringComparison.OrdinalIgnoreCase))tag=tag.Substring(0,tag.Length-3).Trim();
            return double.TryParse(tag,NumberStyles.Float,CultureInfo.InvariantCulture,out bpm)&&bpm>=20&&bpm<=480?bpm:0;
        }
        static double Tagged(Song t){return ParseTempo(t.bpm);}
        static double Tempo(Song t){
            if(t==null)return 0;
            double b;
            if(tempos.TryGetValue(t.path,out b)&&b>=20&&b<=480)return b;
            b=Tagged(t);
            if(b>0)return b;
            Song entry;
            if(catalog.TryGetValue(t.path,out entry)){
                b=Tagged(entry);
                if(b>0)return b;
                if(entry.detected>0)return entry.detected;
            }
            return t.detected;
        }
        static string BpmLabel(Song t){
            double b=Tempo(t);
            if(b==0)return t==analyzing?"...":t.analyzed?"Tap":"—";
            return (Tagged(t)==0&&!tempos.ContainsKey(t.path)?"~":"")+b.ToString("0.0");
        }
        string GenreLabel(){return genreIndex==0?"All genres":genres[genreIndex-1];}
        string RangeLabel(){return rangeIndex==0?"All BPM":"±"+ranges[rangeIndex]+"%   "+reference.ToString("0.0");}
        void CycleFilter(bool genre){
            if(genre)genreIndex=(genreIndex+1)%(genres.Length+1);
            else{
                if(rangeIndex==0){
                    reference=TempoReference();
                    if(reference<=0){Tell("Select a track with BPM first");return;}
                }
                rangeIndex=(rangeIndex+1)%ranges.Length;
            }
            Filter(query);
        }
        bool Matches(Song t){
            if(keyMode==1&&!Compatible(keyReference,KeyOf(t))||keyMode==2&&keyReference!=KeyOf(t))return false;
            if(genreIndex>0&&!Styles(t).Contains(GenreLabel(),cmp))return false;
            if(rangeIndex>0&&Math.Abs(Tempo(t)-reference)>reference*ranges[rangeIndex]/100+.00001)return false;
            return search.Accept(t);
        }
        static void Refilter(){
            foreach(var p in players)if(p.rangeIndex!=0||p.keyMode!=0||p.search.dynamicFields)p.Filter(p.query);
            Change();
        }
        static Song analyzing;
        string lastPath;
        bool scrolling,panelScroll;
        long analyzeAfter,scrollStart,nextScroll,nextPanel;
        void BrowserTick(){
            if(!enabled)return;
            if(scrolling&&now>=nextScroll){nextScroll=now+90;screenDirty=true;}
            if(panelScroll&&current==this&&tab==DashboardTab.Library&&now>=nextPanel){nextPanel=now+160;dirty=true;}
            if(lastPath!=Selected){lastPath=Selected;analyzeAfter=now+400;scrollStart=now;}
            if(retrying!=null||analyzing!=null||PlayerA.loading||PlayerB.loading)return;
            Song selected=NextAnalysis();
            if(selected==null)return;
            string cache=config==null?null:System.IO.Path.ChangeExtension(config,"keys-v1");
            analyzing=selected;
            if(selected.path==lastPath)Change();
            ThreadPool.QueueUserWorkItem(delegate{
                double bpm=-1;int code=0;string issue="Offline",reason=null;
                try{
                    if(!Skip(selected.path)){
                        issue="Decode error";
                        bpm=AnalyzeLocal(IntPtr.Zero,selected.path,out code);
                        if(bpm<0&&decoder!=null)using(var sample=new Song{path=selected.path,peaks=new float[1]})
                            if(Fallback(sample,true)>=0)bpm=AnalyzeLocal(sample.clip,null,out code);
                        if(bpm>=0)CacheAnalysis(cache,selected,code,bpm);
                    }
                }catch(Exception ex){issue="No access";reason=ex.Message;}
                Post(delegate{
                    analyzing=null;
                    Song active;
                    if(!catalog.TryGetValue(selected.path,out active)||active!=selected)return;
                    if(bpm<0&&!selected.keyChecked&&!players.Exists(p=>p.song!=null&&cmp.Equals(p.song.path,selected.path))){
                        selected.unavailable=issue;selected.failure=reason;
                        Console.WriteLine("Library preview: "+issue+" / "+selected.path);
                    }
                    selected.analyzed=selected.keyChecked=true;
                    if(bpm>0)selected.detected=bpm;
                    if(code>0)selected.estimateKey=code;
                    foreach(var p in players){
                        p.RefreshResult(selected);
                        if(p.browsing)p.screenDirty=true;
                    }
                    if(tab==DashboardTab.Library)dirty=true;
                });
            });
        }
        void Marquee(Graphics g,string text,int x,int y,int width,int height,int size,Color color,bool panel=false){
            using(var font=Typefaces.Screen(size,panel))
            using(var brush=new SolidBrush(color))
            using(var format=new StringFormat{FormatFlags=StringFormatFlags.NoWrap,LineAlignment=StringAlignment.Center}){
                float length=g.MeasureString(text,font,PointF.Empty,format).Width;
                float offset=0;
                if(length>width){
                    if(panel)panelScroll=true;else scrolling=true;
                    float distance=length-width+6;
                    double phase=Math.Max(0,now-scrollStart)%(2200+distance*1000/54);
                    offset=(float)Math.Min(distance,Math.Max(0,phase-1200)*.054);
                }
                var state=g.Save();
                g.SetClip(new Rectangle(x,y,width,height));
                g.DrawString(text,font,brush,new RectangleF(x-offset,y,Math.Max(length+15,width),height),format);
                g.Restore(state);
            }
        }
        static readonly Color mutedTrack=Color.FromArgb(162,166,172);
        bool filterPanel,roomy;
        int Rows {get{return roomy?4:5;}}
        int PageStart {get{return selection/Rows*Rows;}}
        void Browser(Graphics g){
            var problem=Problem;
            if(problem!=null){
                Fit(g,"TRACK   /   "+problem.unavailable.ToUpperInvariant(),26,15,755,55,28,Color.Orange);
                Marquee(g,System.IO.Path.GetFileName(problem.path),26,76,747,60,26,Color.White);
                Marquee(g,problem.Reason,26,153,747,64,23,Color.White);
                Fit(g,"Fix the file at its original path, then retry.",26,239,746,50,22,dim);
                Fit(g,"Retry checks this file without loading it.",26,288,746,45,21,dim);
                Key(g,75,22,354,275,73,"Back",false,26);
                if(retrying==null)Key(g,76,316,354,460,73,"Retry track",true,26);
                else Fit(g,retrying==problem?"Checking track...":"Retry busy",316,354,460,73,24,mint);
                return;
            }
            Tile(g,new Rectangle(12,9,47,48),Accent,4);
            Fit(g,letter,24,9,36,48,28,ink);
            Fit(g,playing?"PLAYING":song==null?"EMPTY":"PAUSED",71,5,133,56,24,Accent);
            Fit(g,pfl?"PFL ON":"PFL OFF",203,5,108,56,20,pfl?Color.Gold:dim);
            Key(g,1,318,5,147,56,"Player",false,22);
            Key(g,130,472,5,141,56,"Browse",true,22);
            Key(g,91,620,5,168,56,"Queue "+upcoming.Count,false,21);
            if(filterPanel){
                Key(g,15,12,78,380,75,GenreLabel(),genreIndex!=0,24);
                Key(g,16,401,78,387,75,RangeLabel(),rangeIndex!=0,23);
                Key(g,4,12,165,380,75,KeyLabel(),keyMode!=0,24);
                Key(g,131,401,165,387,75,Rows+" rows",false,24);
                Fit(g,"Search tags    artist:   genre:   bpm:   key:",22,255,768,84,24,dim);
                Key(g,3,12,362,327,75,"Clear all",false,25);
                Key(g,132,351,362,437,75,"Show "+matches.Count+" tracks",true,24);
                return;
            }
            Key(g,2,12,68,496,56,"",false);
            Fit(g,query==""?"Search tracks or tags...":query,29,68,465,56,23,query==""?dim:Color.White);
            int count=(genreIndex>0?1:0)+(keyMode>0?1:0)+(rangeIndex>0?1:0);
            Key(g,132,515,68,166,56,count==0?"Filters":"Filters "+count,count>0,21);
            Key(g,3,688,68,100,56,"Clear",false,20);
            int step=roomy?51:41;
            for(int i=0;i<Rows;i++){
                int n=PageStart+i;
                if(n>=matches.Count)break;
                int y=131+i*step,h=step-3;
                Song t=catalog[matches[n]];
                bool active=n==selection,ok=t.unavailable==null;
                var box=new Rectangle(12,y,776,h);keys[70+i]=box;
                Tile(g,box,active?(ok?(channel==1?Color.FromArgb(16,54,51):Color.FromArgb(62,43,23)):Color.FromArgb(53,57,61)):panelColor,4);
                if(active)Tile(g,new Rectangle(12,y,6,h),ok?Accent:mutedTrack,2);
                string title=t.trackName??t.title;
                int width=ok?551:450,size=roomy?24:21;
                if(active)Marquee(g,title,26,y,width,h,size,ok?Color.White:mutedTrack);
                else Fit(g,title,26,y,width,h,size,ok?Color.White:mutedTrack);
                if(!ok){Fit(g,t.unavailable,480,y,292,h,21,mutedTrack);continue;}
                Fit(g,KeyText(t),590,y,83,h,size,Color.Gold);
                Fit(g,BpmLabel(t),683,y,101,h,size,Accent);
            }
            if(matches.Count==0)Fit(g,search.error??(scanning?"Scanning...":roots.Count==0?"Add a folder in Settings  /  Library":"No matches. Try fewer filters."),24,185,744,100,26,Color.White);
            if(Selected!=null){
                var picked=catalog[Selected];
                Marquee(g,Artist(picked)+"  /  "+Genre(picked),16,335,search.relative?415:565,34,20,dim);
                Fit(g,(selection+1)+" / "+matches.Count,596,335,194,34,19,dim);
            }
            if(search.relative&&search.basis>0)Fit(g,"REF "+search.basis.ToString("0.0"),438,335,156,34,19,Accent);
            Key(g,7,12,372,115,69,"<");Key(g,8,135,372,115,69,">");
            if(Selected!=null&&catalog[Selected].unavailable==null)
                Key(g,90,258,372,286,69,elapsedOnAir.ContainsKey(Selected)?"Queued":"+ Queue",false,23);
            if(Selected==null)return;
            Song item;
            if(Selected!=null&&catalog.TryGetValue(Selected,out item)&&item.unavailable!=null){
                Key(g,77,552,372,236,69,"Details",false,24);
                return;
            }
            Key(g,9,552,372,236,69,loading?"Loading...":playing?"Locked":loadHand>=0?"Holding...":"Hold Load "+letter,!playing&&!loading,26);
        }
    }
}
