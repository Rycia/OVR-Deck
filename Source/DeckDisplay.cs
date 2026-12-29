using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Numerics;
using System.Collections.Generic;

partial class Deck {
    partial class LocalPlayer {
        // mm in Deck A's module plane. Tilt the glass back 30 degrees.
        public Vector3 bottom;
        public static readonly Vector3 rise=new Vector3(0,.5f,.8660254f);
        public static readonly Vector3 front=new Vector3(0,-.8660254f,.5f);
        Dictionary<int,Rectangle> keys=new Dictionary<int,Rectangle>();
        bool typing,shift,symbols;
        string draftQuery="";
        const string letters="qwertyuiopasdfghjklzxcvbnm";
        Color Accent {get{return channel%2==1?mint:amber;}}
        static readonly Color amber=Color.FromArgb(255,174,72);
        static readonly Color glassBlack=Color.FromArgb(6,9,13);
        static void Scope(Graphics g,int left,int top,int width,int height,Color color){
            using(var fill=new SolidBrush(Color.FromArgb(12,17,24)))
            using(var grid=new Pen(Color.FromArgb(33,46,57),1))
            using(var trace=new Pen(Color.FromArgb(105,color),2)){
                g.FillRectangle(fill,left,top,width,height);
                for(int j=0;j<=16;j++){
                    int x=left+j*width/16;
                    g.DrawLine(grid,x,top,x,top+height);
                    g.DrawLine(trace,x,top,x,top+(j%4==0?9:4));
                    g.DrawLine(trace,x,top+height,x,top+height-(j%4==0?9:4));
                }
                for(int j=0;j<=4;j++){
                    int y=top+j*height/4;
                    g.DrawLine(grid,left,y,left+width,y);
                }
                g.DrawLine(trace,left,top+height/2,left+width,top+height/2);
            }
        }
        void Key(Graphics g,int id,int x,int y,int w,int h,string label,bool active=false,int size=30){
            var box=new Rectangle(x,y,w,h);keys[id]=box;
            Color accent=Accent;
            Tile(g,box,active?accent:Color.FromArgb(56,68,79),5);
            if(!active)Tile(g,Rectangle.Inflate(box,-2,-2),Color.FromArgb(22,29,37),4);
            if((id!=2&&id!=15&&id<30)||id>=80)label=label.ToUpperInvariant();
            if(label.Length>0)size=Math.Min(size,Math.Max(16,(int)((w-13)/(.62*label.Length))));
            using(var f=Typefaces.Screen(size))
            using(var pen=new SolidBrush(active?ink:Color.White))
            using(var align=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center,Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap})
                g.DrawString(label,f,pen,box,align);
        }
        static readonly string[] tagKeys={"title:","artist:","genre:","album:","path:","bpm:","bpmr:","key:","mix:", "."};
        void DrawKeyboard(Graphics g){
            string shown=draftQuery.Length>38?"…"+draftQuery.Substring(draftQuery.Length-37):draftQuery;
            Fit(g,shown==""?"Type words or tags...":shown+"|",18,0,635,76,25,mint);
            Key(g,20,659,8,129,60,"Cancel",false,25);
            if(symbols){
                for(int i=0;i<10;i++)Key(g,140+i,10+i*78,80,72,82,((i+1)%10).ToString());
                for(int i=0;i<tagKeys.Length;i++)Key(g,150+i,10+i%5*156,169+i/5*89,150,82,tagKeys[i],false,23);
            }else{
            int k=0;
            string[] rows={"qwertyuiop","asdfghjkl","zxcvbnm"};
            for(int j=0;j<3;j++){
                string row=rows[j];
                int x=400-(row.Length*78)/2;
                foreach(char c in row){
                    Key(g,30+k++,x,80+j*89,72,82,(shift?Char.ToUpperInvariant(c):c).ToString());x+=78;
                }
            }
            Key(g,21,10,258,110,82,"Shift",shift,26);Key(g,22,678,258,110,82,"Del");
            }
            Key(g,26,10,351,104,86,symbols?"ABC":"123",symbols,25);
            Key(g,27,121,351,75,86,":");Key(g,28,203,351,75,86,",");
            Key(g,24,285,351,190,86,"Space");
            if(symbols)Key(g,160,482,351,125,86,"ext:",false,23);
            else Key(g,23,482,351,125,86,"Clear",false,23);
            Key(g,25,614,351,174,86,"Enter",true);

        }
        public void DrawDisplay(Bitmap image){
            keys.Clear();scrolling=false;
            using(var g=Graphics.FromImage(image)){
                g.Clear(glassBlack);g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                if(editingBpm){DrawBpm(g);return;}
                if(typing){DrawKeyboard(g);return;}
                if(browsing&&preparing)DrawPreparation(g);
                else if(browsing)Browser(g);
                else{
                    Tile(g,new Rectangle(14,8,55,57),Accent,4);
                    Fit(g,letter,29,7,38,58,35,glassBlack);
                    Fit(g,playing?"PLAYING":"PAUSED",78,5,147,63,29,Accent);
                    if(pfl)Fit(g,"PFL",229,3,62,66,22,Color.Orange);
                    Key(g,80,289,8,79,57,"S",ear==0,26);
                    Key(g,81,375,8,79,57,"L",ear==1,26);
                    Key(g,82,461,8,79,57,"R",ear==2,26);
                    Key(g,1,549,8,239,57,"Browse",false,26);
                    Marquee(g,song==null?Title:song.trackName??song.title,17,68,292,46,23,Color.White);
                    if(song!=null){
                        Fit(g,KeyText(song,true),316,68,129,46,20,Color.Gold);
                        Fit(g,DisplayTempo(),450,67,119,49,31,Accent);
                        Fit(g,"BPM",562,70,49,44,20,dim);
                        Marquee(g,Artist(song)+"   /   "+Genre(song),17,111,370,39,21,dim);
                        Fit(g,(synced?"SYNC "+Other.letter+"  ":"")+(Looping?"4 LOOP":manualGrid&&BaseTempo()>0?"BAR "+BarReadout():manualGrid?"GRID":foundGrid?"AUTO":"GRID ?"),400,111,206,39,21,Looping?Color.Orange:Accent);
                        Key(g,14,611,76,177,64,"Tap BPM",false,25);
                    }
                    Scope(g,16,154,768,144,Accent);
                    if(song!=null){
                        float scale=720f/song.frames;
                        using(var body=new Pen(Color.FromArgb(209,229,255),1))
                        using(var heard=new Pen(Accent,1))using(var ahead=new Pen(channel%2==1?Color.FromArgb(45,132,183):Color.FromArgb(189,99,60),1)){
                            for(int j=0;j<720;j++){
                                int h=1+(int)(48*song.peaks[j]);g.DrawLine(j<frame*scale?heard:ahead,40+j,226-h,40+j,226+h);
                                int inner=Math.Min(h-1,song.body[j]/900);
                                if(inner>0)g.DrawLine(body,40+j,226-inner,40+j,226+inner);
                            }
                        }
                        MarkOverview(g,scale);
                        keys[10]=new Rectangle(16,154,768,145);
                        Fit(g,Time(frame),14,298,113,62,32,Color.White);
                        Fit(g,"/ "+Time(song.frames),125,299,103,62,22,dim);
                        Fit(g,"CUE "+Time(cue),235,299,132,62,21,dim);
                        Fit(g,"BASE "+BpmLabel(song),373,299,142,62,19,dim);
                        Fit(g,((speed-1)*100).ToString("+0.0;-0.0;0.0")+"%",511,299,103,62,23,Accent);
                        Key(g,19,614,306,170,51,keyLock?"Key Lock ✓":"Key Lock",keyLock,23);
                    }else Fit(g,"Browse to select a local track",70,185,650,80,34,dim);
                    Key(g,11,12,366,150,71,"Prev cue",false,23);
                    Key(g,12,169,366,149,71,"Next cue",false,23);
                    Key(g,13,325,366,205,71,snap?"Snap to beat ✓":"Snap to beat",snap,21);
                    Key(g,18,537,366,251,71,padEdit==0?"Edit hot cues":padEdit==1?"Replace pad":"Clear pad",padEdit!=0,22);
                }
                if(message!=""){
                    Tile(g,new Rectangle(9,3,480,75),panelColor,7);
                    Fit(g,message,17,4,463,72,23,mint);
                }
            }
        }
        readonly Color panelColor=Color.FromArgb(19,26,34);
        void Press(int id,int px){
            current=this;
            if(editingBpm)EditTempo(id);
            else if(browsing&&!typing&&(preparing||id==90||id==91)){filterPanel=false;PrepareAction(id);}
            else if(id>=80&&id<=82){
                int requested=id-80;
                if(requested!=ear){AssignEar(requested);Save();}
            }
            else if(id==14&&song!=null)OpenTempo();
            else if(typing){
                if(id==20)typing=false;
                if(id==21)shift=!shift;
                if(id==22&&draftQuery.Length>0)draftQuery=draftQuery.Substring(0,draftQuery.Length-1);
                if(id==23)draftQuery="";
                if(id==24&&draftQuery.Length<128)draftQuery+=" ";
                if(id==160&&draftQuery.Length<=124){draftQuery+="ext:";symbols=false;}
                if(id==25){Filter(draftQuery,true);typing=false;}
                if(id==26)symbols=!symbols;
                if((id==27||id==28)&&draftQuery.Length<128)draftQuery+=id==27?":":",";
                if(id>=140&&id<150&&draftQuery.Length<128)draftQuery+=((id-139)%10).ToString();
                if(id>=150&&id<150+tagKeys.Length){
                    string tag=tagKeys[id-150];
                    if(draftQuery.Length+tag.Length<=128)draftQuery+=tag;
                    if(id<155)symbols=false;
                }
                if(id>=30&&id<30+letters.Length&&draftQuery.Length<128){char c=letters[id-30];draftQuery+=shift?Char.ToUpperInvariant(c):c;shift=false;}
            }else if(id==1){padEdit=0;filterPanel=false;browsing=!browsing;}
            else if(browsing){
                if(id==75)inspection=null;
                if(id==76)RetryTrack();
                if(id==77)Inspect();
                if(id==2){typing=true;draftQuery=query;symbols=shift=false;}
                if(id==130)filterPanel=false;
                if(id==131){roomy=!roomy;Save();}
                if(id==132)filterPanel=!filterPanel;
                if(id==4)CycleKey();
                if(id==3){genreIndex=rangeIndex=keyMode=0;Filter("");}
                if(id==15||id==16)CycleFilter(id==15);
                if(id>=70&&id<=74){restoreSelection=null;selection=Math.Min(matches.Count-1,PageStart+id-70);Inspect();}
                if(id==7||id==8)Move(id==7?-Rows:Rows);
                if(id==9)Load();
            }else if(song!=null&&!loading){
                if(id==19){keyLock=!keyLock;Mix();Save();}
                if(id==10&&!playing)Seek(Snap((int)((px-40)/720.0*song.frames)),false);
                if(id==11||id==12)Adjacent(id==12);
                if(id==13){snap=!snap;Save();if(snap&&BaseTempo()<=0)Tell("Tap BPM to activate snap");}
                if(id==18){padEdit=(padEdit+1)%3;padUntil=now+6000;
                    Tell(padEdit==0?"Edit cancelled":padEdit==1?"Press pad to replace • Edit again to clear":"Press pad to clear • Edit again to cancel");}
            }
            keys.Clear();Change();
        }
        int loadHand=-1;
        long loadStart;
        string loadPath;
        public bool ScreenHeld(int side){return loadHand==side;}
        public void ReleaseScreen(int side){
            if(side!=loadHand)return;
            loadHand=-1;loadPath=null;screenDirty=true;
        }
        public bool Point(int side,Vector3 ray,Vector3 dir,bool pointing,bool edge,bool click=false){
            if(!click)ReleaseScreen(side);
            float dot=Vector3.Dot(dir,front);
            if(dot>=-.001f){ReleaseScreen(side);return false;}
            float distance=Vector3.Dot(bottom-ray,front)/dot;
            if(distance<0||distance>1800){ReleaseScreen(side);return false;}
            var hit=ray+dir*distance;
            float u=hit.X-bottom.X,v=Vector3.Dot(hit-bottom,rise);
            if(Math.Abs(u)>136||v< -8||v>152){ReleaseScreen(side);return false;}
            int px=(int)((u+128)*800/256),py=(int)((144-v)*450/144);
            int id=-1;
            foreach(var button in keys)if(button.Value.Contains(px,py)){id=button.Key;break;}
            if(settings.pointer!=0){
                booth.anim[62+side]=new Vector4(hit*.001f,id<0?1:2);
                if(pointing&&settings.pointer==2)booth.anim[60+side]=new Vector4(ray*.001f,1);
            }
            if(id!=9||playing||loading||loadHand==side&&loadPath!=LoadTarget)ReleaseScreen(side);
            if(id==9&&!playing&&!loading){
                if(edge&&loadHand<0&&LoadTarget!=null){
                    loadStart=now;loadHand=side;loadPath=LoadTarget;screenDirty=true;
                }
                if(loadHand==side&&now-loadStart>=650){ReleaseScreen(side);Press(id,px);}
            }else if(edge&&id>=0)Press(id,px);
            return true;
        }
        Bitmap display=new Bitmap(800,450);
        Song uploaded;
        public void Refresh(){uploaded=null;screenDirty=true;}
        long lastUpload;
        public void UploadPlayer(Vector4[] anim,int map=-1,int start=0){
            if(map<0)map=channel==1?8:10;
            if(!enabled)return;
            if(screenDirty&&(now-lastUpload>=33||lastUpload==0)){
                DrawDisplay(display);Surface.UploadMap(display,map);lastUpload=now;screenDirty=false;
            }
            if(song!=null&&song.art!=null&&uploaded!=song){Surface.UploadMap(song.art,map+1);uploaded=song;}
            int slot=start+(channel%2==1?0:59);
            anim[slot].X=1;anim[slot].Y=song!=null&&song.art!=null?1:0;
        }
    }
    partial class Stereo {
        void DisplayMount(float mountX){
            var mount=new Vector3(mountX,165,24);
            // Two feet bolted through the rear header, short risers and a
            // machined enclosure. All dimensions share the player's transform.
            int first=geometry.Count;
            foreach(float u in new float[]{mount.X-99,mount.X+99}){
                Block(u,172,39,29,0,4,8,5);
                Block(u,177,18,10,3,30,1,3);
                foreach(float dx in new float[]{-14,14})Disc(u+dx,172,2.3f,4,5,1,12);
            }
            int pivot=geometry.Count;
            Block(0,72,273,161,-16,-3,1,7);
            Block(0,72,271,159,-4,0,8,6);
            Block(0,72,259,147,0,.3f,14,2);
            Block(0,-4,35,1.5f,0,1,mountX==0?12:mountX>0?11:10,.5f);
            for(int i=pivot;i<geometry.Count;i++){
                var vertex=geometry[i];var a=vertex.position;
                vertex.position=mount*.001f+Vector3.UnitX*a.X+LocalPlayer.rise*a.Y+LocalPlayer.front*a.Z;
                geometry[i]=vertex;
            }
            var bl=(mount-Vector3.UnitX*128+LocalPlayer.front*.5f)*.001f;
            var br=bl+Vector3.UnitX*.256f;
            var tl=bl+LocalPlayer.rise*.144f;var tr=br+LocalPlayer.rise*.144f;
            PaintPart("screen");Add(bl,br,tr,17);Add(bl,tr,tl,17);
            for(int i=first;i<geometry.Count;i++){var q=geometry[i];q.color|=3<<16;geometry[i]=q;}
        }
    }
}
