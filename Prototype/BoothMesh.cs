using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Numerics;

partial class Deck {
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
                    Label(g,mid,158,m.title,24);
                    foreach(Part p in m.parts){
                        float u=p.cx,v=p.cy;
                        // Alternate transport legend in the unused lower atlas margin.
                        if(p.code==36)Label(g,u,v-60,"PAUSE",12);
                        if(p.kind==Motion.Key)Label(g,u,v,p.label,p.w<45?10:12);
                        if(p.kind==Motion.Jog){
                            Label(g,u,v,"OVR",16);Label(g,u,v-16,"NUDGE",7);
                        }
                        if(p.kind==Motion.Vertical){
                            if(p.code==24)Label(g,u,v+95,"TEMPO",10);
                            else Label(g,u+(p.ch==1?36:-36),v-32,p.ch==1?"A":"B",12);
                        }
                        if(p.kind==Motion.Cross)Label(g,u,v+35,"A      MIX      B",10);
                        if(p.kind==Motion.Dial){
                            if(p.ch==5)Label(g,u,v,p.label,p.code==30?8:6);
                            else {
                                Label(g,u+(p.ch==1?33:-33),v,p.label,8);
                                Label(g,u,v,p.label,p.code==29?6:7);
                            }
                        }
                    }
                    if(m is PlayerModule)Label(g,mid+40,-103,"HOT   CUES",10);
                }
            }
            return b;
        }
        static void Label(Graphics g,float u,float v,string name,int size){
            using(var font=new Font("Segoe UI",size,FontStyle.Bold,GraphicsUnit.Pixel))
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
        void BuildModules(){
            int index=simple?4:0;
            foreach(Module m in booth.modules){
                float mid=m.offset;
                Block(mid,0,280,380,-61,-4,8,13);
                Block(mid,0,279,379,-6,-2,1,12);
                Block(mid,0,277,377,-3,0,5,11);
                Block(mid,158,254,46,0,1,13,6);
                foreach(int sign in new[]{-1,1}){
                    Block(mid+sign*94,158,49,2,1,1.5f,m.accent,.8f);
                    foreach(int end in new[]{-1,1})Disc(mid+sign*129,end*179,3,0,1,1,16);
                }
                foreach(Part p in m.parts){
                    float u=p.cx,v=p.cy;
                    int tag=p.slot<<8;
                    int glow=p.ch==1?10:p.ch==2?11:12;
                    if(p.kind==Motion.Key){
                        Block(u,v,p.w+4,p.h+4,0,1,14,5);
                        Block(u,v,p.w,p.h,1,p.top,16+tag,4);
                        Block(u,v-p.h/2+4,p.w*.63f,1.8f,p.top,p.top+.3f,glow+tag,.8f);
                    }else if(p.kind==Motion.Jog){
                        Disc(u,v,82,0,3,14,96);Disc(u,v,79,3,11,1,96);
                        Disc(u,v,75,11,12,glow+tag,96);
                        Disc(u,v,73,12,17,8,96);Disc(u,v,64,17,18,15,96);
                        Disc(u,v,34,18,18.6f,13,64);
                        for(int j=0;j<48;j+=simple?4:1){
                            double a=j*Math.PI/24;
                            Disc(u+69*(float)Math.Cos(a),v+69*(float)Math.Sin(a),j%4==0?1.7f:1,17,17.4f,1,12);
                        }
                        Disc(u,v,3,17.5f,18.5f,glow+tag+65536,24);
                    }else if(p.kind==Motion.Dial){
                        for(int j=-5;j<=5;j++){
                            if(simple&&j!=0&&Math.Abs(j)!=5)continue;
                            double a=j*.485;
                            Disc(u+(p.w/2+4)*(float)Math.Sin(a),v+(p.w/2+4)*(float)Math.Cos(a),
                                 j==0?1.2f:.7f,0,.45f,j==0?glow:1,12);
                        }
                        Disc(u,v,p.w/2+2,0,1.6f,14);
                        Disc(u,v,p.w/2,1,20,8);
                        Disc(u,v,p.w/2,20,22,1);
                        Disc(u,v,p.w/2,22,27,13+(p.inkSlot<<8)+(2<<16));
                        Disc(u,v,2.35f,27,27.4f,glow+tag+65536,24);

                    }else{
                        bool horiz=p.kind==Motion.Cross;
                        Block(u,v,horiz?p.range+10:5,horiz?5:p.range+10,0,1,14);
                        for(int i=-4;i<=4;i++){
                            if(simple&&i%2!=0)continue;
                            float pos=i*p.range/8;
                            Block(u+(horiz?pos:12),v+(horiz?12:pos),horiz?1:8,horiz?8:1,0,.4f,i==0?glow:1,.4f);
                        }
                        Block(u,v,p.w,p.h,1,13,1+tag+65536,3);
                        Block(u,v,p.w-2,p.h-2,13,16,15+tag+65536,2);
                        Block(u,v,horiz?2:p.w-4,horiz?p.h-4:2,16,16.4f,glow+tag+65536,.8f);
                    }
                }
                DisplayMount(mid);
                ends[index++]=geometry.Count;
            }
        }
    }
}
