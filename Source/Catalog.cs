using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Threading;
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
                    var other=this==PlayerA?PlayerB:PlayerA;
                    reference=other.LiveBpm();
                    if(reference<=0)reference=LiveBpm();
                    if(reference<=0&&Selected!=null)reference=Tempo(catalog[Selected]);
                    if(reference<=0){Tell("Select a track with BPM first");return;}
                }
                rangeIndex=(rangeIndex+1)%ranges.Length;
            }
            Filter(query);
        }
        bool Matches(Song t,string[] words){
            if(keyMode==1&&!Compatible(keyReference,KeyOf(t))||keyMode==2&&keyReference!=KeyOf(t))return false;
            if(genreIndex>0&&!cmp.Equals(Genre(t),GenreLabel()))return false;
            if(rangeIndex>0&&Math.Abs(Tempo(t)-reference)>reference*ranges[rangeIndex]/100+.00001)return false;
            foreach(var w in words)if(t.path.IndexOf(w,StringComparison.OrdinalIgnoreCase)<0&&
                t.title.IndexOf(w,StringComparison.OrdinalIgnoreCase)<0&&Genre(t).IndexOf(w,StringComparison.OrdinalIgnoreCase)<0)return false;
            return true;
        }
        static void Refilter(){
            if(PlayerA.rangeIndex!=0||PlayerA.keyMode!=0)PlayerA.Filter(PlayerA.query);
            if(PlayerB.rangeIndex!=0||PlayerB.keyMode!=0)PlayerB.Filter(PlayerB.query);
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
            Key(g,2,12,6,201,58,query==""?"Search":query,false,23);
            Key(g,15,220,6,163,58,GenreLabel(),genreIndex!=0,21);
            Key(g,16,390,6,163,58,RangeLabel(),rangeIndex!=0,21);
            Key(g,4,560,6,128,58,KeyLabel(),keyMode!=0,21);
            Key(g,3,695,6,94,58,"Clear",false,21);
            Fit(g,"TITLE   "+(matches.Count==0?0:selection+1)+" / "+matches.Count,21,66,296,34,18,dim);
            Fit(g,"ARTIST",323,66,151,34,18,dim);
            Fit(g,"GENRE",473,66,129,34,18,dim);
            Fit(g,"KEY",610,66,78,34,18,mint);
            Fit(g,"BPM",693,66,95,34,18,mint);
            for(int i=0;i<5;i++){
                int n=selection/5*5+i;
                if(n>=matches.Count)break;
                int y=101+i*52;
                Song t=catalog[matches[n]];
                bool active=n==selection;
                var box=new Rectangle(12,y,777,49);keys[70+i]=box;
                if(t.unavailable!=null){
                    Tile(g,box,active?Color.FromArgb(56,58,62):Color.FromArgb(24,26,29),3);
                    Marquee(g,t.trackName??t.title,20,y,442,49,22,mutedTrack);
                    Fit(g,t.unavailable,480,y,292,49,21,mutedTrack);
                    continue;
                }
                Tile(g,box,active?Accent:panelColor,3);
                Color fg=active?ink:Color.White;
                Marquee(g,t.trackName??t.title,20,y,288,49,22,fg);
                Fit(g,Artist(t),323,y,144,49,21,fg);
                Fit(g,String.IsNullOrWhiteSpace(t.genre)?"—":t.genre,473,y,132,49,19,fg);
                Fit(g,KeyText(t),610,y,78,49,22,active?ink:Color.Gold);
                Fit(g,BpmLabel(t),693,y,94,49,23,active?ink:Accent);
            }
            if(matches.Count==0)Fit(g,scanning?"Scanning...":roots.Count==0?"Add a folder in Settings  /  Library":"No matches. Clear filters to show all tracks.",24,185,744,100,26,Color.White);
            Key(g,7,12,367,67,70,"<");Key(g,8,84,367,67,70,">");
            if(Selected!=null&&catalog[Selected].unavailable==null)
                Key(g,90,157,367,130,70,elapsedOnAir.ContainsKey(Selected)?"Queued":"+ Queue",false,21);
            Key(g,91,293,367,129,70,"Queue "+upcoming.Count,false,20);
            Key(g,1,428,367,118,70,"Player",false,22);
            Song item;
            if(Selected!=null&&catalog.TryGetValue(Selected,out item)&&item.unavailable!=null){
                Key(g,77,552,367,235,70,"Details",false,24);
                return;
            }
            Key(g,9,552,367,235,70,loading?"Loading...":playing?"Locked":loadHand>=0?"Holding...":"Hold Load "+letter,!playing&&!loading,26);
        }
    }
}
