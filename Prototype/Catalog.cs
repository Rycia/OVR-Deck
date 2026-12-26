using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Threading;
using System.Runtime.InteropServices;
partial class Deck {
    partial class LocalPlayer {
        [DllImport(dll,CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern double EstimateLocal(IntPtr clip,string path);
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
            if(genreIndex>0&&!cmp.Equals(Genre(t),GenreLabel()))return false;
            if(rangeIndex>0&&Math.Abs(Tempo(t)-reference)>reference*ranges[rangeIndex]/100+.00001)return false;
            foreach(var w in words)if(t.path.IndexOf(w,StringComparison.OrdinalIgnoreCase)<0&&
                t.title.IndexOf(w,StringComparison.OrdinalIgnoreCase)<0&&Genre(t).IndexOf(w,StringComparison.OrdinalIgnoreCase)<0)return false;
            return true;
        }
        static void Refilter(){
            if(PlayerA.rangeIndex!=0)PlayerA.Filter(PlayerA.query);
            if(PlayerB.rangeIndex!=0)PlayerB.Filter(PlayerB.query);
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
            if(analyzing!=null||loading||now<analyzeAfter||lastPath==null)return;
            Song selected;
            if(!catalog.TryGetValue(lastPath,out selected))return;
            if(selected.analyzed||Tempo(selected)>0){
                if(scanning||!browsing||typing||now<analyzeAfter+600)return;
                // Only fill the visible page, one bounded background decode at a time.
                int first=selection/5*5;
                selected=null;
                for(int i=first;i<first+5&&i<matches.Count;i++){
                    Song item;
                    if(catalog.TryGetValue(matches[i],out item)&&!item.analyzed&&Tempo(item)<=0){selected=item;break;}
                }
                if(selected==null){analyzeAfter=now+400;return;}
            }
            analyzing=selected;Change();
            ThreadPool.QueueUserWorkItem(delegate{
                double bpm=0;
                try{
                    if(!Skip(selected.path)){
                        bpm=EstimateLocal(IntPtr.Zero,selected.path);
                        if(bpm<0&&decoder!=null)using(var sample=new Song{path=selected.path,peaks=new float[1]})
                            if(Fallback(sample,true)>=0)bpm=EstimateLocal(sample.clip,null);
                    }
                }catch(Exception){}
                Post(delegate{
                    selected.analyzed=true;if(bpm>0)selected.detected=bpm;analyzing=null;
                    Refilter();
                });
            });
        }
        void Marquee(Graphics g,string text,int x,int y,int width,int height,int size,Color color,bool panel=false){
            using(var font=new Font("Segoe UI",size,FontStyle.Bold,GraphicsUnit.Pixel))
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
        void Browser(Graphics g){
            Key(g,2,12,6,294,58,query==""?"Search":query,false,23);
            Key(g,15,314,6,182,58,GenreLabel(),genreIndex!=0,21);
            Key(g,16,504,6,183,58,RangeLabel(),rangeIndex!=0,21);
            Key(g,3,695,6,94,58,"Clear",false,21);
            Fit(g,"TITLE",21,66,354,34,18,dim);
            Fit(g,"ARTIST",372,66,158,34,18,dim);
            Fit(g,"GENRE",543,66,135,34,18,dim);
            Fit(g,"BPM",693,66,95,34,18,mint);
            for(int i=0;i<5;i++){
                int n=selection/5*5+i;
                if(n>=matches.Count)break;
                int y=101+i*52;
                Song t=catalog[matches[n]];
                bool active=n==selection;
                var box=new Rectangle(12,y,777,49);keys[70+i]=box;
                Tile(g,box,active?mint:panelColor,6);
                Color fg=active?ink:Color.White;
                Marquee(g,t.trackName??t.title,20,y,341,49,23,fg);
                Fit(g,Artist(t),372,y,163,49,22,fg);
                Fit(g,Genre(t),543,y,140,49,21,fg);
                Fit(g,BpmLabel(t),693,y,94,49,23,active?ink:mint);
            }
            if(matches.Count==0)Fit(g,scanning?"Scanning...":roots.Count==0?"Add a folder in Settings  /  Library":"No matches. Clear filters to show all tracks.",24,185,744,100,26,Color.White);
            Key(g,7,14,367,95,70,"<");Key(g,8,117,367,95,70,">");
            Fit(g,letter+"   "+(matches.Count==0?0:selection+1)+" / "+matches.Count,223,362,198,78,22,dim);
            Key(g,1,419,367,123,70,"Player",false,23);
            Key(g,9,552,367,235,70,loading?"Loading...":playing?"Locked":loadHand>=0?"Holding...":"Hold Load "+letter,!playing&&!loading,26);
        }
    }
}
