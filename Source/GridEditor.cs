using System;
using System.Collections.Generic;
using System.Drawing;

partial class Deck {
    partial class LocalPlayer {
        static readonly Dictionary<string,int> meters=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        static int MeterFor(string path){
            int n;return meters.TryGetValue(path,out n)?n:4;
        }
        int BeatsPerBar {get{return manualGrid?MeterFor(song.path):4;}}
        bool gridPage;
        string gridNote="";
        sealed class Revision {
            public double bpm,seconds;
            public int meter;
        }
        static readonly Dictionary<string,Revision> prior=new Dictionary<string,Revision>(StringComparer.OrdinalIgnoreCase);
        void RememberGrid(){
            double bpm,seconds;
            if(!anchors.TryGetValue(song.path,out seconds))seconds=-1;
            tempos.TryGetValue(song.path,out bpm);
            prior[song.path]=new Revision{seconds=seconds,bpm=bpm,meter=BeatsPerBar};
        }
        bool CanEditGrid(){
            foreach(var p in players)if(p.song!=null&&cmp.Equals(song.path,p.song.path)&&(p.playing||p.loading)){
                gridNote="Pause deck "+p.letter+" before saving";return false;
            }
            return true;
        }
        string BarReadout(){
            int meter=BeatsPerBar;
            double count=Math.Floor((frame-grid+.5)/Beat);
            int bar=(int)Math.Floor(count/meter);
            return (bar<0?"PRE":(bar+1).ToString())+"."+((int)count-bar*meter+1);
        }
        bool IsBarBeat(double position){
            if(Looping){
                int span=loopEnd-loopStart;
                position-=Math.Floor((position-loopStart+.5)/span)*span;
            }
            return (int)Math.Round((position-grid)/Beat)%BeatsPerBar==0;
        }
        void DrawGridEditor(Graphics g){
            Fit(g,gridNote==""?"GRID "+letter+"   /   "+BpmLabel(song)+" BPM   /   "+(manualGrid?"MANUAL":"AUTO"):gridNote,12,3,776,50,26,mint);
            Fit(g,"HEAD  "+(frame/(double)song.rate).ToString("0.000")+" s",12,56,361,49,24,Color.White);
            Fit(g,"ANCHOR  "+(grid/(double)song.rate).ToString("0.000")+" s",381,56,405,49,24,Color.Gold);
            Key(g,68,12,111,372,68,"Bar 1 here",false,26);
            Key(g,69,396,111,392,68,"Auto grid",!manualGrid,25);
            Key(g,124,12,190,185,66,"−10 ms",false,24);
            Key(g,125,207,190,185,66,"−1 ms",false,24);
            Key(g,126,402,190,185,66,"+1 ms",false,24);
            Key(g,127,597,190,191,66,"+10 ms",false,24);
            Key(g,128,12,267,375,66,BeatsPerBar+" beats / bar  >",false,25);
            if(prior.ContainsKey(song.path))Key(g,129,399,267,389,66,"Undo last save",false,24);
            else Fit(g,"No edits to undo",399,267,389,66,21,dim);
            Fit(g,"Grid edits save immediately",12,355,470,68,23,dim);
            Key(g,123,489,351,299,80,"Back to BPM",true,24);
        }
        void EditGrid(int id){
            if(id==123){gridPage=false;return;}
            if(!CanEditGrid())return;
            string path=song.path;
            if(id==129){
                Revision old;
                if(!prior.TryGetValue(path,out old))return;
                prior.Remove(path);
                if(old.seconds<0){anchors.Remove(path);meters.Remove(path);}
                else{anchors[path]=old.seconds;meters[path]=old.meter;}
                if(old.bpm>0)tempos[path]=old.bpm;else tempos.Remove(path);
                tempoDraft=BaseTempo();if(tempoDraft<=0)tempoDraft=120;
                taps=0;Refilter();gridNote="Last save undone";
            }else if(id==69){
                if(!manualGrid)return;
                RememberGrid();anchors.Remove(path);meters.Remove(path);
            }else if(id==68||id>=124&&id<=128){
                double seconds=(id==68?Math.Min(frame,song.frames-1):grid)/(double)song.rate;
                if(id>=124&&id<=127)seconds+=new[]{-.010,-.001,.001,.010}[id-124];
                if(seconds<0||Math.Round(seconds*song.rate)>=song.frames){gridNote="Outside track";return;}
                RememberGrid();
                meters[path]=id==128?(BeatsPerBar==7?2:BeatsPerBar+1):BeatsPerBar;
                anchors[path]=seconds;
            }else return;
            UpdateGrid();Save();Change();
        }
        void VerifyGridEditor(){
            int origin=grid,originalCue=cue;
            EditTempo(127);
            if(Math.Abs(grid-origin-song.rate*.010)>1||cue!=originalCue)throw new Exception("Nudge");
            EditTempo(129);
            if(grid!=origin||BarReadout()!="1.1")throw new Exception("Undo grid");
            EditTempo(128);
            var xml=System.Xml.Linq.XElement.Load(config);
            if(BeatsPerBar!=5||!IsBarBeat(grid+5*Beat)||IsBarBeat(grid+4*Beat)||
                !System.Linq.Enumerable.Any(xml.Elements("grid"),e=>e.Value==song.path&&(int)e.Attribute("beats")==5))
                throw new Exception("BeatsPerBar");
            EditTempo(129);
            Seek(0,false);FourLoop();
            if(loopStart!=0)throw new Exception("Loop before anchor");
            FourLoop();Seek(origin,false);
            playing=true;EditTempo(69);playing=false;
            if(!manualGrid)throw new Exception("Playback guard");
            var previous=Other.song;
            bool active=Other.playing;
            try{
                Other.song=song;Other.playing=true;EditTempo(69);
                if(!manualGrid)throw new Exception("Second deck playback guard");
            }finally{Other.song=previous;Other.playing=active;}
            EditTempo(123);EditTempo(120);
            if(tempoDraft!=60)throw new Exception("Half BPM");
            EditTempo(121);EditTempo(122);
            if(tempoDraft!=120)throw new Exception("Double BPM");
            Console.WriteLine("Grid nudges, meter, undo, pre-anchor loop and playback guard passed.");
        }
    }
}
