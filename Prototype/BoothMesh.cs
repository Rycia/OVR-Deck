using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Numerics;

partial class Deck {
    // Keep private GDI+ collections alive for the lifetime of their glyphs.
    // These fonts never have to be installed on the user's machine.
    static class Typefaces {
        static readonly System.Drawing.Text.PrivateFontCollection fonts=new System.Drawing.Text.PrivateFontCollection();
        public static readonly FontFamily Labels=Read("IBMPlexMono");
        public static readonly FontFamily Displays=Read("JetBrainsMono");
        static FontFamily Read(string name){
            string folder=System.IO.Directory.Exists(FileAt("Assets"))?@"Assets\Fonts\":"";
            string path=FileAt(folder+name+"-Bold.ttf");
            if(!System.IO.File.Exists(path))return FontFamily.GenericMonospace;
            fonts.AddFontFile(path);
            foreach(var family in fonts.Families)
                if(family.Name.Replace(" ","")==name&&family.IsStyleAvailable(FontStyle.Bold))return family;
            return FontFamily.GenericMonospace;
        }
        public static Font Screen(int size,bool dashboard=false){
            return dashboard?new Font("Segoe UI",size,FontStyle.Bold,GraphicsUnit.Pixel):
                new Font(Displays,size,FontStyle.Bold,GraphicsUnit.Pixel);
        }
    }
    partial class Stereo {
        // A single mipmapped silk-screen atlas. All module geometry stays resident on the GPU.
        public static Bitmap Print(){
            var b=new Bitmap(4096,2048);
            using(var g=Graphics.FromImage(b)){
                g.Clear(Color.Black);
                g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.TranslateTransform(2048,1024);g.ScaleTransform(4,4);
                foreach(Module m in booth.modules){
                    float mid=m.offset;
                    using(var printing=new Pen(Color.FromArgb(138,138,138),.65f)){
                        if(m is MixerModule){
                            foreach(int sign in new[]{-1,1}){
                                g.DrawLine(printing,sign*43,-129,sign*43,88);
                                Label(g,sign*32,80,sign<0?"A":"B",7);
                                Label(g,sign*32,-78,"dB",5);
                            }
                            Label(g,0,87,"BROWSE",6);
                            Label(g,0,-101,"M O N I T O R",5);
                        }else{
                            g.DrawLine(printing,mid-42,104,mid-1,104);
                            g.DrawLine(printing,mid+81,104,mid+120,104);
                            g.DrawArc(printing,mid-111,-78,172,172,49,262);
                            using(var triangle=new SolidBrush(Color.FromArgb(192,192,192)))
                                g.FillPolygon(triangle,new[]{new PointF(mid-126,154),new PointF(mid-126,166),new PointF(mid-119,160)});
                            g.DrawLine(printing,mid-125,109,mid-125,117);
                            g.FillPolygon(Brushes.LightGray,new[]{new PointF(mid-123,113),new PointF(mid-117,109),new PointF(mid-117,117)});
                            g.DrawLine(printing,mid-116,154,mid-116,166);
                            g.DrawLine(printing,mid-113,154,mid-113,166);
                        }
                    }
                    Label(g,mid,153,m.title,15);
                    Label(g,mid,169,m is PlayerModule?"O V R    /    P L A Y E R":"O V R    /    M A S T E R",5);
                    foreach(Part p in m.parts){
                        float u=p.cx,v=p.cy;
                        // Alternate transport legend in the unused lower atlas margin.
                        if(p.code==36)Label(g,u,v-60,"PAUSE",8);
                        if(p.kind==Motion.Key)Label(g,u,v,p.label,p.code==36||p.code==41?8:p.code>=48?13:p.w<45?9:10);
                        if(p.kind==Motion.Jog){
                            Label(g,u,v+3,"OVR",15);Label(g,u,v-10,"D E C K",6);
                        }
                        if(p.kind==Motion.Vertical){
                            using(var tick=new Pen(Color.FromArgb(195,195,195),.8f)){
                                for(int j=-8;j<=8;j++){
                                    float y=-v+j*p.range/16f;
                                    g.DrawLine(tick,u-5,y,u-(j%2==0?17:10),y);
                                    g.DrawLine(tick,u+5,y,u+(j%2==0?17:10),y);
                                }
                            }
                            if(p.code==24){
                                Label(g,u,v+92,"TEMPO",8);
                                Label(g,u+25,v+69,"+",8);Label(g,u+25,v-69,"−",8);
                                Label(g,u+25,v,"0",7);
                            }
                            else Label(g,u+(p.ch==1?36:-36),v-32,p.ch==1?"A":"B",12);
                        }
                        if(p.kind==Motion.Cross){
                            Label(g,u,v+35,"A      MIX      B",10);
                            using(var pen=new Pen(Color.FromArgb(195,195,195),.85f)){
                                for(int k=-8;k<=8;k++){
                                    float x=u+k*p.range/16;
                                    g.DrawLine(pen,x,-v+6,x,-v+(k%2==0?14:10));
                                    g.DrawLine(pen,x,-v-6,x,-v-(k%2==0?14:10));
                                }
                            }
                        }
                        if(p.kind==Motion.Dial){
                            float rad=p.w/2+3;
                            using(var pen=new Pen(Color.FromArgb(182,182,182),.8f)){
                                g.DrawArc(pen,u-rad,-v-rad,2*rad,2*rad,130,280);
                                for(int j=-5;j<=5;j++){
                                    double a=j*.485;
                                    float x=(float)Math.Sin(a),y=(float)Math.Cos(a);
                                    g.DrawLine(pen,u+x*rad,-v-y*rad,u+x*(rad+2.5f),-v-y*(rad+2.5f));
                                }
                            }
                            if(p.ch==5)Label(g,u,v,p.label,p.code==30?8:p.code==31?5:6);
                            else {
                                Label(g,u+(p.ch==1?33:-33),v,p.label,8);
                                Label(g,u,v,p.label,p.code==29?6:7);
                            }
                        }
                    }
                    if(m is PlayerModule)Label(g,mid+40,-104,"H O T    C U E S",7);
                }
            }
            return b;
        }
        static void Label(Graphics g,float u,float v,string name,int size){
            using(var font=new Font(Typefaces.Labels,size,FontStyle.Bold,GraphicsUnit.Pixel))
            using(var style=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center})
                g.DrawString(name,font,Brushes.White,u,-v,style);
        }
        void Block(float u,float v,float width,float height,float low,float high,int material,float radius=2){
            Box(width*.0005f,height*.0005f,radius*.001f,low*.001f,high*.001f,
                Math.Min(Math.Min(radius*.5f,(high-low)*.28f),1.1f)*.001f,material,u*.001f,v*.001f);
        }
        void Disc(float u,float v,float radius,float lo,float hi,int material,int sides=48){
            if(simple)sides=Math.Max(6,sides/3);
            float bevel=Math.Min((hi-lo)*.32f,1.4f);
            var origin=new Vector3(u,v,hi)*.001f;
            Vector3 prevLow=default(Vector3),prevSide=prevLow,prevTop=prevLow;
            for(int j=0;j<=sides;j++){
                double a=Math.PI*2*j/sides;
                var d=new Vector3((float)Math.Cos(a),(float)Math.Sin(a),0)*.001f;
                var top=origin+d*(radius-bevel);
                var side=origin+d*radius-Vector3.UnitZ*(bevel*.001f);
                var low=origin+d*radius-Vector3.UnitZ*((hi-lo)*.001f);
                if(j!=0){
                    Add(new Vector3(origin.X,origin.Y,low.Z),low,prevLow,material);
                    Add(prevLow,low,side,material);Add(prevLow,side,prevSide,material);
                    Add(prevSide,side,top,material);Add(prevSide,top,prevTop,material);
                    Add(prevTop,top,origin,material);
                }
                prevLow=low;prevSide=side;prevTop=top;
            }
        }
        // A tapered machined rim with recessed finger grips, closed by the platter.
        void Rim(float u,float v,int tag){
            int flutes=24,n=flutes*(simple?4:10);
            Vector3[] prev=null;
            float[] height={3,4,5,7,10,13,14,15,16};
            float[] radius={78,79,79,78,76,74,74,73,63};
            float[] dent={0,0,0,2.1f,3.6f,2.3f,0,0,0};
            for(int layer=0;layer<height.Length;layer++){
                if(simple&&(layer==3||layer==5))continue;
                var ring=new Vector3[n];
                for(int j=0;j<n;j++){
                    double a=j*2*Math.PI/n;
                    float d=(float)Math.Max(0,(Math.Cos(flutes*a)+.6)/1.6);
                    float rad=radius[layer]-dent[layer]*d;
                    ring[j]=new Vector3(u+rad*(float)Math.Cos(a),v+rad*(float)Math.Sin(a),height[layer])*.001f;
                }
                if(prev!=null)for(int j=0;j<n;j++){
                    int k=(j+1)%n;
                    int mat=(layer==1||layer==7?19:18)+tag;
                    Add(prev[j],prev[k],ring[k],mat);Add(prev[j],ring[k],ring[j],mat);
                }
                prev=ring;
            }
        }
        void BuildModules(){
            int index=simple?4:0;
            foreach(Module m in booth.modules){
                float mid=m.offset;
                Block(mid,0,280,380,-61,-4,simple?8:24,13);
                if(m is MixerModule){
                    foreach(float pos in new[]{-32f,32f}){
                        Block(pos,0,12,146,0,.8f,14,3);
                        Block(pos,0,7,136,.8f,1.1f,23,1);
                    }
                }
                Block(mid,0,279,379,-6,-2,1,12);
                Block(mid,0,277,377,-3,0,5,11);
                Block(mid,158,254,41,0,1,13,5);
                foreach(int sign in new[]{-1,1}){
                    Block(mid+sign*94,158,49,2,1,1.5f,m.accent,.8f);
                    foreach(int end in new[]{-1,1}){
                        Disc(mid+sign*129,end*179,3.2f,0,.6f,1,18);
                        Disc(mid+sign*129,end*179,1.7f,.6f,.7f,14,6);
                    }
                }
                foreach(Part p in m.parts){
                    float u=p.cx,v=p.cy;
                    int tag=p.slot<<8;
                    int glow=p.ch==1?10:p.ch==2?11:12;
                    if(p.kind==Motion.Key){
                        if(p.code==36||p.code==41){
                            Disc(u,v,22,0,1,14);
                            Disc(u,v,20.5f,1,2,1);
                            Disc(u,v,19.5f,1,p.top-1.4f,22+tag);
                            Disc(u,v,19.5f,p.top-1.4f,p.top-.45f,(p.code==36?10:11)+tag);
                            Disc(u,v,17.5f,p.top-.5f,p.top,16+tag);
                        }else{
                            Block(u,v,p.w+4,p.h+4,0,1,14,5);
                            if(p.code>=48){
                                Block(u,v,p.w,p.h,1,p.top-1.2f,22+tag,4);
                                Block(u,v,p.w,p.h,p.top-1.2f,p.top-.5f,25+p.code-48+tag,4);
                                Block(u,v,p.w-3,p.h-3,p.top-.55f,p.top,29+p.code-48+tag,3);
                            }else{
                                Block(u,v,p.w,p.h,1,p.top,16+tag,4);
                                Block(u,v-p.h/2+4,p.w*.48f,1.6f,p.top,p.top+.3f,glow+tag,.8f);
                            }
                        }
                    }else if(p.kind==Motion.Jog){
                        Disc(u,v,82,0,2,14,120);
                        Disc(u,v,80,2,3,glow+tag,120);
                        Rim(u,v,tag);
                        Disc(u,v,65,15,16.8f,19+tag,120);
                        Disc(u,v,63,16.8f,18,20,144);
                        Disc(u,v,35,18,18.25f,1,96);
                        Disc(u,v,33.5f,18.25f,18.5f,21,96);
                        Disc(u,v,2.3f,15.1f,16.2f,glow+tag+65536,24);
                    }else if(p.kind==Motion.Dial){
                        Disc(u,v+p.w/2+4,1.2f,0,.45f,glow,12);
                        Disc(u,v,p.w/2+2,0,1.6f,14);
                        Disc(u,v,p.w/2+1.3f,1.6f,2.3f,34);
                        Disc(u,v,p.w/2,2.3f,20,22);
                        if(!simple)for(int j=0;j<16;j++){
                            double a=j*Math.PI/8;
                            Disc(u+(p.w/2-.4f)*(float)Math.Cos(a),v+(p.w/2-.4f)*(float)Math.Sin(a),1.05f,3,19,22,6);
                        }
                        Disc(u,v,p.w/2,20,21.25f,1);
                        Disc(u,v,p.w/2,21.25f,22,glow);
                        Disc(u,v,p.w/2,22,27,13+(p.inkSlot<<8)+(2<<16));
                        Block(u,v+p.w*.335f,2.7f,p.w*.19f,27,27.4f,33+tag,1);

                    }else{
                        bool horiz=p.kind==Motion.Cross;
                        Block(u,v,horiz?p.range+10:5,horiz?5:p.range+10,0,1,14);
                        for(int i=-4;i<=4;i++){
                            if((!horiz&&i!=0)||(simple&&i%2!=0))continue;
                            float pos=i*p.range/8;
                            Block(u+(horiz?pos:12),v+(horiz?12:pos),horiz?1:8,horiz?8:1,0,.4f,i==0?glow:1,.4f);
                        }
                        Block(u,v,p.w,p.h,1,13,1+tag+65536,3);
                        Block(u,v,p.w-2,p.h-2,13,16,15+tag+65536,2);
                        if(!simple)foreach(int j in new[]{-2,-1,1,2})
                            Block(u+(horiz?j*3:0),v+(horiz?0:j*3),horiz?1:p.w-7,horiz?p.h-7:1,16,16.4f,22+tag+65536,.4f);
                        Block(u,v,horiz?2:p.w-4,horiz?p.h-4:2,16,16.4f,glow+tag+65536,.8f);
                    }
                }
                DisplayMount(mid);
                ends[index++]=geometry.Count;
            }
        }
    }
}
