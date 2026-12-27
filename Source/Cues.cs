using System;
using System.Collections.Generic;
using System.Drawing;
using System.Xml.Linq;

partial class Deck {
    partial class LocalPlayer {
        static readonly Dictionary<string,double[]> hot=new Dictionary<string,double[]>(StringComparer.OrdinalIgnoreCase);
        static readonly Color[] flags={Color.FromArgb(82,255,194),Color.FromArgb(255,167,65),Color.FromArgb(120,204,255),Color.FromArgb(255,130,204)};
        bool snap;
        int padEdit;
        long padUntil;
        static double[] Slots(string path){
            double[] times;
            if(!hot.TryGetValue(path,out times))hot[path]=times=new double[]{-1,-1,-1,-1};
            return times;
        }
        static void ReadHot(XElement doc){
            hot.Clear();
            foreach(var entry in doc.Elements("hot")){
                int id=(int?)entry.Attribute("pad")??0;
                double seconds=(double?)entry.Attribute("seconds")??-1;
                if(id>=1&&id<=4&&seconds>=0&&seconds<86400)Slots(entry.Value)[id-1]=seconds;
            }
        }
        static IEnumerable<XElement> WriteHot(){
            foreach(var pair in hot)for(int i=0;i<4;i++)
                if(pair.Value[i]>=0)yield return new XElement("hot",new XAttribute("pad",i+1),new XAttribute("seconds",pair.Value[i]),pair.Key);
        }
        int HotFrame(int k){
            double[] times;
            if(song==null||!hot.TryGetValue(song.path,out times)||times[k]<0)return -1;
            double pos=Math.Round(times[k]*song.rate);
            return pos<song.frames?(int)pos:-1;
        }
        int Snap(int pos){
            pos=Math.Max(0,Math.Min(song.frames-1,pos));
            double bpm=BaseTempo();
            if(!snap||bpm<=0)return pos;
            double beat=60*song.rate/bpm;
            double n=Math.Round((pos-grid)/beat);
            n=Math.Max(Math.Ceiling(-grid/beat),Math.Min(Math.Floor((song.frames-1-grid)/beat),n));
            return (int)Math.Round(grid+n*beat);
        }
        void RefreshPads(){
            for(int i=0;i<4;i++)Control(48+i).lit=HotFrame(i)>=0;
        }
        void Hot(int k){
            if(song==null||loading){Tell("Load a track first");return;}
            int target=HotFrame(k);
            if(padEdit==0&&target>=0){Seek(target,playing);return;}
            bool clear=padEdit==2;
            padEdit=0;
            Slots(song.path)[k]=clear?-1:Snap(frame)/(double)song.rate;
            foreach(var p in players)if(p.enabled)p.RefreshPads();
            Save();Tell("Hot cue "+(k+1)+(clear?" cleared":" saved"));
        }
        void Adjacent(bool next){
            int best=-1;
            for(int i=0;i<4;i++){
                int pos=HotFrame(i);
                if(pos<0||(next?pos<=frame:pos>=frame))continue;
                if(best<0||(next?pos<best:pos>best))best=pos;
            }
            if(best>=0)Seek(best,playing);
            else Tell(next?"No later hot cue":"No earlier hot cue");
        }
        static void Marker(Graphics g,float x,int top,int bottom,Color color,int width){
            using(var border=new Pen(Color.FromArgb(6,12,22),width+5))
            using(var line=new Pen(color,width))
            using(var fill=new SolidBrush(color)){
                g.DrawLine(border,x,top,x,bottom);g.DrawLine(line,x,top,x,bottom);
                var points=new[]{new PointF(x-9,top),new PointF(x+9,top),new PointF(x,top+11)};
                g.DrawPolygon(border,points);g.FillPolygon(fill,points);
            }
        }
        static void Badge(Graphics g,int k,float x,int y){
            int left=(int)Math.Max(3,Math.Min(762,x-17));
            Tile(g,new Rectangle(left-2,y-2,38,34),Color.Black,5);
            Tile(g,new Rectangle(left,y,34,30),flags[k],4);
            Fit(g,(k+1).ToString(),left+7,y-2,26,34,22,Color.Black);
        }
        int Row(int k,double scale){
            int mask=0;
            for(int j=0;j<k;j++){
                int previous=HotFrame(j);
                if(previous>=0&&Math.Abs(previous-HotFrame(k))*scale<40)mask|=1<<Row(j,scale);
            }
            int row=0;while((mask&(1<<row))!=0)row++;
            return row;
        }
        void MarkOverview(Graphics g,float scale){
            ShowLoop(g,scale);
            float x=40+frame*scale;
            for(int k=0;k<4;k++){
                int pos=HotFrame(k);
                if(pos>=0)Marker(g,40+pos*scale,163,286,flags[k],3);
            }
            Marker(g,40+cue*scale,160,294,Color.Gold,4);
            Marker(g,x,160,294,Color.White,5);
            using(var outline=new Pen(Color.Black,4)){
                var pointer=new[]{new PointF(x-12,294),new PointF(x+12,294),new PointF(x,279)};
                g.DrawPolygon(outline,pointer);g.FillPolygon(Brushes.White,pointer);
            }
            for(int k=0;k<4;k++){
                int pos=HotFrame(k);
                if(pos>=0)Badge(g,k,40+pos*scale,158+Row(k,scale)*32);
            }
        }
    }
}
