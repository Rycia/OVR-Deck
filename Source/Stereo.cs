using System;
using System.IO;
using System.Globalization;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using Valve.VR;

partial class Deck {
    partial class Stereo {
        const float Distance=.49f;
        const float Width=1.22f;
        Vertex[] vertices;
        Frame[] frames=new Frame[2];
        // A square eye texture covers the larger of SteamVR's two dimensions.
        public static int Resolution(CVRSystem vr) {
            uint w=0,h=0;
            vr.GetRecommendedRenderTargetSize(ref w,ref h);
            if(w==0 || h==0)return autoSize>0?autoSize:2048;
            int size=Math.Min(4096,Math.Max(1024,(int)Math.Max(w,h)));
            return eco?size*3/4:size;
        }

        List<Vertex> geometry=new List<Vertex>();

        Vector3 right,up,normal,origin;

        bool simple;
        public Stereo(){
            if(Directory.Exists(FileAt("Assets"))&&Array.IndexOf(Environment.GetCommandLineArgs(),"--models")<0){
                ReadModels();return;
            }
            BuildLevel();
            simple=true;
            BuildLevel();
            vertices=geometry.ToArray(); SmoothNormals(); geometry=null;
            if(paintParts.Count==0){
                for(int i=0;i<8;i++){
                    if(i%4==3)continue;
                    string path=FileAt((i%4==1?"Mixer":"Deck")+(i<4?"Full":"Low")+".uv");
                    int first=i==0?0:ends[i-1];
                    byte[] bytes=File.ReadAllBytes(path);
                    if(bytes.Length!=(ends[i]-first)*4)throw new InvalidDataException("Re-export UVs for "+path);
                    for(int v=first;v<ends[i];v++)vertices[v].paint=BitConverter.ToUInt32(bytes,(v-first)*4);
                }
            }
        }
        readonly List<string> paintParts=new List<string>();
        void PaintPart(string shape){
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"--paint-source")>=0)
                paintParts.Add(geometry.Count+" "+shape);
        }
        void BuildLevel(){
            BuildModules();
            Box(.47f,.205f,.023f,-.106f,-.061f,.005f,6,0,0);
            foreach(float sign in new[]{-1f,1f}){
                int first=geometry.Count;
                foreach(float end in new[]{-1f,1f}){
                    Box(.019f,.026f,.009f,.469f,.478f,.002f,8,0,end*(RailHalf+.027f));
                }
                Rail(0);
                // The positive handle swaps X and Z without a sign change.
                if(sign>0)for(int i=first;i<geometry.Count;i+=3){
                    Vertex temp=geometry[i];geometry[i]=geometry[i+1];geometry[i+1]=temp;
                }
                for(int i=first;i<geometry.Count;i++){
                    Vertex v=geometry[i];var a=v.position;
                    v.position=new Vector3(sign*a.Z,a.Y,RailZ+a.X);geometry[i]=v;
                }
            }
            ends[simple?7:3]=geometry.Count;
        }
        void SmoothNormals(){
            // Weld coincident corners only within each material. Keep creases over 32 degrees sharp.
            var groups=new Dictionary<Tuple<int,int,int,int>,List<Vector3>>();
            int level=0;
            Func<Vertex,Tuple<int,int,int,int>> key=v=>Tuple.Create(v.color|level,(int)Math.Round(v.position.X*100000),
                (int)Math.Round(v.position.Y*100000),(int)Math.Round(v.position.Z*100000));
            var faces=new Vector3[vertices.Length];
            for(int i=0;i<vertices.Length;i+=3){
                if(i==ends[3])level=1<<27;
                if(vertices[i].normal!=Vector3.Zero)continue;
                Vector3 a=vertices[i].position,b=vertices[i+1].position,c=vertices[i+2].position;
                Vector3 n=Vector3.Cross(b-a,c-a);
                if(n.LengthSquared()<1e-17f)continue;
                n=Vector3.Normalize(n);
                for(int j=i;j<i+3;j++){
                    faces[j]=n;var id=key(vertices[j]); List<Vector3> list;
                    if(!groups.TryGetValue(id,out list))groups[id]=list=new List<Vector3>();
                    if(!list.Exists(q=>Vector3.Dot(q,n)>.999999f))list.Add(n);
                }
            }
            level=0;
            for(int i=0;i<vertices.Length;i++){
                if(i==ends[3])level=1<<27;
                if(vertices[i].normal!=Vector3.Zero||faces[i]==Vector3.Zero)continue;
                var sum=Vector3.Zero;
                foreach(var n in groups[key(vertices[i])])if(Vector3.Dot(n,faces[i])>.848f)sum+=n;
                vertices[i].normal=Vector3.Normalize(sum);
            }
        }
        // Sweep a round metal tube along two quarter bends and a straight grip.
        void Rail(float cx){
            Vector3[] last=null;
            const float bend=.027f;
            for(int i=0;i<=23;i++){
                bool start=i<=11;
                float angle=(float)(Math.PI*.05*(start?Math.Max(0,i-1):10+Math.Min(10,i-12)));
                float cy=(start?-RailHalf:RailHalf)-bend*(float)Math.Cos(angle);
                float cz=i==0||i==23?.476f:RailX-bend+bend*(float)Math.Sin(angle);
                Vector3 lateral=new Vector3(0,(float)Math.Cos(angle),-(float)Math.Sin(angle));
                var row=new Vector3[32];
                for(int j=0;j<32;j++){
                    float phi=(float)(Math.PI*j/16);
                    row[j]=new Vector3(cx,cy,cz)+.015f*(Vector3.UnitX*(float)Math.Cos(phi)+lateral*(float)Math.Sin(phi));
                }
                if(last!=null)for(int j=0;j<32;j++){
                    int k=(j+1)%32;
                    Add(last[j],last[k],row[k],9);Add(last[j],row[k],row[j],9);
                }
                last=row;
            }
        }
        void Add(Vector3 a,Vector3 b,Vector3 c,int material){
            geometry.Add(new Vertex(a,material));geometry.Add(new Vertex(b,material));geometry.Add(new Vertex(c,material));
        }
        // Four rounded rectangular loops form the bevels and vertical edge.
        void Box(float w,float h,float radius,float bottom,float top,float bevel,int material,float dx,float dy){
            PaintPart("box");
            Vector3[] last=null;
            radius=Math.Min(radius,Math.Min(w,h));bevel=Math.Min(bevel,radius);
            for(int layer=0;layer<4;layer++){
                float inset=layer==0||layer==3?bevel:0;
                float height=new[]{bottom,bottom+bevel,top-bevel,top}[layer];
                int steps=simple?2:8;
                var row=new Vector3[(steps+1)*4];
                for(int j=0;j<row.Length;j++){
                    int corner=j/(steps+1);
                    double angle=(corner+(j%(steps+1))/(double)steps)*Math.PI/2;
                    row[j]=new Vector3(dx+(corner==0||corner==3?1:-1)*(w-radius)+(radius-inset)*(float)Math.Cos(angle),
                        dy+(corner<2?1:-1)*(h-radius)+(radius-inset)*(float)Math.Sin(angle),height);
                }
                for(int j=0;j<row.Length;j++){
                    int k=(j+1)%row.Length;
                    if(last!=null){Add(last[j],last[k],row[k],material);Add(last[j],row[k],row[j],material);}
                    if(layer==0)Add(new Vector3(dx,dy,height),row[k],row[j],material);
                    if(layer==3)Add(new Vector3(dx,dy,height),row[j],row[k],material);
                }
                last=row;
            }
        }
        // Keep the projection surface stationary between placements. SteamVR
        // composites this plane with the latest head orientation. The eye rays
        // remain asymmetric as the viewer turns or leans, without rotating the plane.
        bool anchored,sendPlane;
        Vector3 anchorHead,anchorDeck;
        bool closeView;
        public void Reanchor(){anchored=false;closeView=false;}
        // Estimate the coverage of the full slab, including the two outboard
        // rails. The current plane can clip a near corner even before the
        // usual translation threshold is reached.
        float Coverage(Vector3 eye,Vector3 plane){
            float depth=Vector3.Dot(eye-plane,normal);
            float ox=Vector3.Dot(eye-plane,right),oy=Vector3.Dot(eye-plane,up);
            float extent=0;
            for(int k=0;k<(PlayerB.enabled||PlayerA.enabled?24:8);k++){
                var ray=k<8?center-eye+x*((k&1)==0?-.576f:.576f)+y*((k&2)==0?-.21f:.21f)+z*((k&4)==0?-.115f:.035f):
                    center-eye+x*((k&1)==0?-.43f:-.15f)*(k>=16?-1:1)+y*((k&2)==0?.15f:.27f)+z*((k&4)==0?0:.175f);
                float d=-Vector3.Dot(ray,normal);
                if(d<=.032f)return float.MaxValue;
                extent=Math.Max(extent,Math.Abs(ox+Vector3.Dot(ray,right)*depth/d));
                extent=Math.Max(extent,Math.Abs(oy+Vector3.Dot(ray,up)*depth/d));
            }
            return extent;
        }
        float Coverage(HmdMatrix34_t h,Vector3[] offsets,Vector3 plane){
            return Math.Max(Coverage(Transform(h,offsets[0]),plane),Coverage(Transform(h,offsets[1]),plane));
        }
        void WidePlane(HmdMatrix34_t h){
            // When leaning over the controls some corners can be behind the
            // eyes. Cover the headset frustum instead of chasing those corners.
            normal=Back(h);right=new Vector3(h.m0,h.m4,h.m8);up=new Vector3(h.m1,h.m5,h.m9);
            origin=Pos(h)-normal*(.46f/Math.Max(horizontal,vertical));
            closeView=true;
        }
        public void Project(HmdMatrix34_t head,Vector3[] eyes,float travel,bool preview=false){
            Vector3 viewer=Pos(head);
            float distance=Vector3.Dot(viewer-origin,normal);
            bool overflow=false;
            if(anchored&&!preview&&configured){
                overflow=closeView?
                    Vector3.Dot(Back(head),normal)<.997f||Vector3.DistanceSquared(viewer,anchorHead)>.0016f||
                    Vector3.DistanceSquared(center,anchorDeck)>.0016f:
                    Coverage(head,eyes,origin)>Width*.49f;
            }
            if(!anchored || overflow || distance<.15f || Vector3.Distance(viewer,anchorHead)>.31f ||
                (preview?Vector3.Dot(Back(head),normal)<.95f||Vector3.Distance(viewer,anchorHead)>.12f:
                    Vector3.Distance(center,anchorDeck)>.24f)){
                anchorHead=viewer;anchorDeck=center;
                Vector3 look=preview?Back(head):viewer-(center-z*.055f);
                if(look.LengthSquared()<.01f)look=Back(head);
                normal=Vector3.Normalize(look);
                Vector3 across=Vector3.Cross(Vector3.UnitY,normal);
                if(across.LengthSquared()<.04f){
                    Vector3 axis=preview?new Vector3(head.m0,head.m4,head.m8):x;
                    across=axis-normal*Vector3.Dot(axis,normal);
                }
                right=Vector3.Normalize(across);
                up=Vector3.Cross(normal,right);
                origin=viewer-normal*Distance;
                closeView=false;
                if(configured&&!preview){
                    // Keep maximum angular resolution when possible. Reduce the
                    // plane distance only as far as required by the wider eye.
                    float extent=Coverage(head,eyes,origin);
                    if(extent>Width*.47f){
                        float fit=Distance*(Width*.415f/extent);
                        origin=viewer-normal*fit;
                        if(fit<.235f||Coverage(head,eyes,origin)>Width*.47f)WidePlane(head);
                    }
                }
                sendPlane=anchored=true;
            }
            for(int side=0;side<2;side++){
                Vector3 eye=Transform(head,eyes[side]);
                frames[side]=new Frame{pad=settings.hand*.01f,basePos=center,ax=x,ay=y,az=z,travel=travel,mode=activeShadows<0?settings.shadows:activeShadows,spare=grab.left,reserved=grab.right,eye=eye,right=right,up=up,normal=normal,
                    scale=2*Vector3.Dot(eye-origin,normal)/Width,
                    ox=2*Vector3.Dot(eye-origin,right)/Width,oy=2*Vector3.Dot(eye-origin,up)/Width};
            }
        }
        public void ProbeRays(Rig[] hands){
            int tested=0;float worst=0;
            foreach(var f in frames)foreach(var hand in hands){
                if(!hand.visible)continue;
                var ray=hand.joints[10]-f.eye;
                float d=-Vector3.Dot(ray,f.normal);
                if(d<.032f)continue;
                float u=.5f*(1+Vector3.Dot(ray,f.right)*f.scale/d+f.ox);
                float v=.5f*(1+Vector3.Dot(ray,f.up)*f.scale/d+f.oy);
                if(u<0||v<0||u>1||v>1)continue;
                HmdMatrix34_t transform=new HmdMatrix34_t();
                Check(overlay.GetTransformForOverlayCoordinates(layers[0],Space,new HmdVector2_t{v0=u,v1=v},ref transform));
                var projected=Vector3.Normalize(Pos(transform)-f.eye);
                worst=Math.Max(worst,Vector3.Cross(ray,projected).Length()*1000);
                tested++;
            }
            Console.WriteLine("SteamVR index rays "+tested+" / max deviation "+worst.ToString("F3")+" mm");
        }
        public void VerifyFit(HmdMatrix34_t h,Vector3[] offsets){
            var saved=center;
            configured=true;
            for(int j=0;j<4;j++){
                center=Pos(h)+y*.54f-z*.24f;
                Reanchor();Project(h,offsets,0);
                var move=h;
                move.m11-=.075f*j;
                move.m3+=.055f*j;
                Project(move,offsets,0);
                foreach(var f in frames)for(int k=0;k<8;k++){
                    Vector3 ray=center-f.eye+x*((k&1)==0?-.57f:.57f)+y*((k&2)==0?-.205f:.205f)+z*((k&4)==0?-.11f:.03f);
                    float forward=-Vector3.Dot(ray,Back(move));
                    if(Math.Abs(ray.X)>forward*horizontal||Math.Abs(ray.Y)>forward*vertical)continue;
                    float depth=-Vector3.Dot(ray,f.normal);
                    if(depth<=.032f||Math.Abs(f.ox+Vector3.Dot(ray,f.right)*f.scale/depth)>1||
                        Math.Abs(f.oy+Vector3.Dot(ray,f.up)*f.scale/depth)>1)throw new Exception("Clipped visible corner");
                }
            }
            center=saved;configured=false;Reanchor();
            Console.WriteLine("Stereo slab and rail coverage passed across close and offset views.");
        }
        public void VerifyAnchor(HmdMatrix34_t head,Vector3[] eyes){
            Project(head,eyes,0);
            var oldOrigin=origin;var oldNormal=normal;
            for(int j=-6;j<=6;j++){
                float angle=j*.18f;
                head.m0=head.m10=(float)Math.Cos(angle);
                head.m2=(float)Math.Sin(angle);head.m8=-head.m2;
                Project(head,eyes,0);
                if(origin!=oldOrigin || normal!=oldNormal)throw new Exception("Plane rotated with HMD");
                foreach(Frame frame in frames){
                    Vector3 ray=center-frame.eye;
                    float d=-Vector3.Dot(normal,ray);
                    var hit=origin+Width*.5f*(right*(Vector3.Dot(right,ray)*frame.scale/d+frame.ox)
                        +up*(Vector3.Dot(up,ray)*frame.scale/d+frame.oy));
                    if(Vector3.Cross(hit-frame.eye,Vector3.Normalize(ray)).Length()>.00001f)
                        throw new Exception("Stereo projection error");
                }
            }
            Console.WriteLine("Head-turn projection: 13 orientations, both eyes passed.");
            Reanchor();
        }
        public HmdMatrix34_t Render(HmdMatrix34_t head,Vector3[] eyes,Rig[] rigs,float travel,bool contact,bool handsOnly=false){
            Project(head,eyes,travel,handsOnly);
            Bounds(rigs,handsOnly);
            surface.Render(vertices,handsOnly?0:vertices.Length,rigs,frames,ends,mask,rects,lod);
            return new HmdMatrix34_t{m0=right.X,m1=up.X,m2=normal.X,m3=origin.X,
                m4=right.Y,m5=up.Y,m6=normal.Y,m7=origin.Y,m8=right.Z,m9=up.Z,m10=normal.Z,m11=origin.Z};
        }
        public void BoothPreview(string file="Booth.png"){
            int n=surface.size;
            var pixels=surface.Capture();
            int l=n,t=n,r=0,b=0;
            for(int j=0;j<n;j++)for(int i=0;i<n;i++)if(pixels[j*2*n+i]!=0){
                l=Math.Min(l,i);r=Math.Max(r,i);t=Math.Min(t,j);b=Math.Max(b,j);
            }
            if(l==0||r==n-1||b<t)throw new Exception("Clipped preview");
            int border=n/45;
            using(var image=new System.Drawing.Bitmap(r-l+1+2*border,b-t+1+2*border)){
                using(var g=System.Drawing.Graphics.FromImage(image))g.Clear(System.Drawing.Color.FromArgb(23,29,39));
                for(int j=t;j<=b;j++)for(int i=l;i<=r;i++){
                    int c=pixels[j*2*n+i];
                    if(c!=0)image.SetPixel(i-l+border,j-t+border,System.Drawing.Color.FromArgb(c&255,c>>8&255,c>>16&255));
                }
                image.Save(FileAt(file));
            }
        }
        public void PadPreview(bool jog=false,string file="JogRim.png"){
            int n=surface.size;
            var f=frames[0];
            Vector3 ray=f.basePos-f.eye-f.ax*(jog?.315f:.276f)-f.ay*(jog?.027f:.14f)+f.az*.01f;
            float scale=f.scale/-Vector3.Dot(ray,f.normal);
            int w=jog?n/3:n*5/12,h=jog?n/4:n/5;
            int l=(int)((1+f.ox+scale*Vector3.Dot(ray,f.right))*n/2)-w/2;
            int t=(int)((1-f.oy-scale*Vector3.Dot(ray,f.up))*n/2)-h/2;
            l=Math.Max(0,Math.Min(n-w,l));t=Math.Max(0,Math.Min(n-h,t));
            var pixels=surface.Capture();
            using(var image=new System.Drawing.Bitmap(w,h)){
                for(int j=0;j<h;j++)for(int i=0;i<w;i++){
                    int c=pixels[(j+t)*2*n+i+l];
                    image.SetPixel(i,j,c==0?System.Drawing.Color.FromArgb(23,29,39):System.Drawing.Color.FromArgb(c&255,c>>8&255,c>>16&255));
                }
                image.Save(FileAt(jog?file:"Diffusers.png"));
            }
        }
        public void Preview(){
            int N=surface.size,W=2*N;
            int[] pixels=surface.Capture();
            using(var image=new System.Drawing.Bitmap(W,N)){
                for(int j=0;j<N;j++)for(int i=0;i<W;i++){
                    int c=pixels[j*W+i];
                    image.SetPixel(i,j,c==0?System.Drawing.Color.FromArgb(24,27,34):System.Drawing.Color.FromArgb(c&255,(c>>8)&255,(c>>16)&255));
                }
                image.Save(FileAt("Probe.png"));
            }
        }
        int checkPlane;
        public void Reveal(bool first){
            // SteamVR may report the previous transform for a tick after Show.
            // Check once per rendered frame, never spin or hide indefinitely.
            if(first){
                Check(overlay.SetOverlayAlpha(layers[0],0));
                Check(overlay.ShowOverlay(layers[0]));
                checkPlane=8;
                return;
            }
            if(checkPlane==0)return;
            var actual=new HmdMatrix34_t();
            var err=overlay.GetTransformForOverlayCoordinates(layers[0],Space,new HmdVector2_t{v0=.5f,v1=.5f},ref actual);
            bool aligned=err==0&&Vector3.DistanceSquared(Pos(actual),origin)<.000004f;
            if(!aligned&&--checkPlane>0)return;
            Check(overlay.SetOverlayAlpha(layers[0],1));
            if(!aligned)Console.WriteLine("SteamVR plane confirmation timed out.");
            else if(probe)Console.WriteLine("SteamVR confirmed overlay placement.");
            checkPlane=0;
        }
        public void Submit(HmdMatrix34_t frame){
            if(sendPlane){
                Check(overlay.SetOverlayTransformAbsolute(layers[0],Space,ref frame));
                sendPlane=false;
            }
            surface.Send();
        }
        public static void DashboardHands(bool enabled){
            // Switch only while hidden and detached from the old texture.
            // The hand layer never accepts laser clicks intended for the settings panel.
            Check(overlay.SetOverlayFlag(layers[0],VROverlayFlags.VisibleInDashboard,enabled));
            Check(overlay.SetOverlaySortOrder(layers[0],enabled?100u:0u));
        }
        public static void Setup(){
            Check(overlay.SetOverlayInputMethod(layers[0],VROverlayInputMethod.None));
            Check(overlay.SetOverlayFlag(layers[0],VROverlayFlags.IsPremultiplied,true));
            Check(overlay.SetOverlayWidthInMeters(layers[0],Width));
            Check(overlay.SetOverlayFlag(layers[0],VROverlayFlags.SideBySide_Parallel,true));
        }
    }
}
