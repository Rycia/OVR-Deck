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
        public static Bitmap Print(Section panel=null){
            var b=panel==null?new Bitmap(4096,2048):new Bitmap(2048,1024);
            using(var g=Graphics.FromImage(b)){
                g.Clear(Color.Black);
                g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.TranslateTransform(b.Width/2,b.Height/2);g.ScaleTransform(b.Width/1024,b.Width/1024);
                string left=panel==null?"A":Rack.Tag(panel.left),right=panel==null?"B":Rack.Tag(panel.right);
                foreach(Module m in booth.modules){
                    if(panel!=null&&m!=booth.modules[panel.template])continue;
                    float mid=m.offset;
                    using(var printing=new Pen(Color.FromArgb(138,138,138),.65f)){
                        if(m is MixerModule){
                            foreach(int sign in new[]{-1,1}){
                                g.DrawLine(printing,sign*43,-129,sign*43,88);
                                Label(g,sign*32,80,sign<0?left:right,7);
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
                    Label(g,mid,153,panel==null?m.title:Rack.Label(panel.node).ToUpperInvariant(),15);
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
                            else Label(g,u+(p.ch==1?36:-36),v-32,p.ch==1?left:right,12);
                        }
                        if(p.kind==Motion.Cross){
                            Label(g,u,v+35,left+"      MIX      "+right,10);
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
            PaintPart("disc");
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
        // Develop each of 24 equal cone sectors into a patch in millimetres.
        // Concentric loops follow a spherical cap, then a small rolled lip,
        // then join the four shared boundaries of the sector. No overlay discs.
        void Rim(float u,float v,int tag){
            PaintPart("rim");
            const int count=24;
            int steps=simple?4:8;
            const double mid=72.5,halfRise=6,halfRun=6.5;
            double half=Math.Sqrt(halfRise*halfRise+halfRun*halfRun);
            double pitch=Math.PI*mid/count;
            double slope=halfRun/half,rise=halfRise/half;
            float[] rings=simple?new[]{3.6f,5.9f,6.55f}:new[]{1.55f,3.1f,4.5f,5.4f,5.94f,6.22f,6.53f};
            var origin=new Vector3(u,v,0);
            for(int cell=0;cell<count;cell++){
                double phase=cell*2*Math.PI/count;
                Func<double,Vector3> radial=s=>{
                    // At a seam both cells evaluate exactly the same angle.
                    double angle=s==-pitch?2*Math.PI*(cell-.5)/count:
                        s==pitch?2*Math.PI*((cell+1)%count-.5)/count:phase+s/mid;
                    return new Vector3((float)Math.Cos(angle),(float)Math.Sin(angle),0);
                };
                Func<double,double,Vertex> sample=(s,t)=>{
                    // The dish stops 2.3 mm before either bevel. A quadratic
                    // fillet blends its last .6 mm into the cone with C1 normals.
                    double r=Math.Sqrt(s*s+t*t);
                    const double radius=7.8,edge=6.24,fillet=.40;
                    double root=Math.Sqrt(Math.Max(1,radius*radius-r*r));
                    double raw=root-Math.Sqrt(radius*radius-edge*edge);
                    double blend=Math.Min(1,Math.Max(0,(raw+fillet)/(2*fillet)));
                    double cut=raw>fillet?raw:fillet*blend*blend;
                    var dir=radial(s);
                    Vector3 along=new Vector3(-dir.Y,dir.X,0);
                    Vector3 across=Vector3.UnitZ*(float)rise-dir*(float)slope;
                    Vector3 normal=dir*(float)rise+Vector3.UnitZ*(float)slope;
                    double rho=mid-t*slope-cut*rise;
                    var pos=origin+dir*(float)rho+Vector3.UnitZ*(float)(10+t*rise-cut*slope);
                    var ns=along*(float)(rho/mid)+normal*(float)(blend*s/root);
                    var nt=across+normal*(float)(blend*t/root);
                    var n=Vector3.Normalize(Vector3.Cross(ns,nt));
                    if(Math.Abs(s)<.0001&&Math.Abs(t)<.0001&&Math.Abs(cut-3.12)>.001||
                       (Math.Abs(t)>=half-.001||Math.Abs(s)>=pitch-.001)&&cut>0)
                        throw new InvalidOperationException("Rim pocket outside safe margin");
                    return new Vertex(pos*.001f,18+tag){normal=n};
                };
                Action<Vertex,Vertex,Vertex> tri=(a,b,c)=>{
                    if(Vector3.Dot(Vector3.Cross(b.position-a.position,c.position-a.position),a.normal)<=0)
                        throw new InvalidOperationException("Folded jog rim triangle");
                    geometry.Add(a);geometry.Add(b);geometry.Add(c);
                };
                Vertex center=sample(0,0);
                Vertex[] prev=null;
                for(int side=0;side<4;side++)for(int k=0;k<=steps;k++){
                    if(side!=0&&k==0)continue;
                    double q=2.0*k/steps-1;
                    double s=pitch*(side==0?q:side==1?1:side==2?-q:-1);
                    double t=half*(side==0?-1:side==1?q:side==2?1:-q);
                    double len=Math.Sqrt(s*s+t*t);
                    var loop=new Vertex[rings.Length+1];
                    for(int j=0;j<rings.Length;j++)loop[j]=sample(s*rings[j]/len,t*rings[j]/len);
                    loop[rings.Length]=sample(s,t);
                    if(prev!=null){
                        tri(center,prev[0],loop[0]);
                        for(int j=1;j<loop.Length;j++){
                            tri(prev[j-1],prev[j],loop[j]);tri(prev[j-1],loop[j],loop[j-1]);
                        }
                    }
                    prev=loop;
                }
                // Separate metal lips have their own normals at the two creases.
                for(int k=0;k<steps;k++){
                    double s=pitch*(2.0*k/steps-1),next=pitch*(2.0*(k+1)/steps-1);
                    Vector3 a=radial(s),b=radial(next);
                    var loA=sample(s,-half).position;var loB=sample(next,-half).position;
                    var bottomA=(origin+a*79+Vector3.UnitZ*3)*.001f;
                    var bottomB=(origin+b*79+Vector3.UnitZ*3)*.001f;
                    Add(bottomA,bottomB,loB,19+tag);Add(bottomA,loB,loA,19+tag);
                    var hiA=sample(s,half).position;var hiB=sample(next,half).position;
                    var topA=(origin+a*65+Vector3.UnitZ*16)*.001f;
                    var topB=(origin+b*65+Vector3.UnitZ*16)*.001f;
                    Add(hiA,hiB,topB,19+tag);Add(hiA,topB,topA,19+tag);
                }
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
                        Disc(u,v,65,16,16.8f,19+tag,simple?288:192);
                        Disc(u,v,63,16.8f,18,20,144);
                        Disc(u,v,35,18,18.25f,1,96);
                        Disc(u,v,33.5f,18.25f,18.5f,21,96);
                        Disc(u,v,1.75f,18,18.36f,glow+tag+65536,24);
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
