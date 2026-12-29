using System;
using System.Runtime.InteropServices;
using System.Numerics;
using Valve.VR;

partial class Deck {
    [StructLayout(LayoutKind.Sequential)]
    struct Vertex {
        public Vector3 position;
        public int color; public Vector3 normal; public uint paint;
        public Vertex(Vector3 p,int c){position=p;color=c;normal=Vector3.Zero;paint=0;}
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Frame {
        public Vector3 eye; public float scale;
        public Vector3 right; public float ox;
        public Vector3 up; public float oy;
        public Vector3 normal; public float pad;
        public Vector3 basePos; public float travel;
        public Vector3 ax; public float mode;
        public Vector3 ay; public float spare;
        public Vector3 az; public float reserved;
    }
    partial class Surface : IDisposable {
        const string DLL="DeckRenderer.dll";
        [DllImport(DLL)] static extern int Start(int n,int height,int aa,int filter,out IntPtr texture);
        [DllImport(DLL)] static extern int Wood(IntPtr pixels,int width,int height,int stride,int slot);
        // One set of emitter footprints for both eye views and both mesh LODs.
        // Dimensions are millimetres, like the source control geometry.
        [DllImport(DLL)] static extern int Lamps([In] Vector4[] lamps,int count,[In] Vector4[] lenses);
        enum Lamp { Fixed, Button, Moving, Pad, Meter, Screen, Active }
        static void InitLamps(){
            var lamps=new System.Collections.Generic.List<Vector4>();
            // Normalized coordinates in the unpressed cap or LED lens. Negative
            // width selects a circular diffuser. The second bank holds strips.
            var lenses=new Vector4[128];
            foreach(Part p in booth.all){
                float w=p.w,h=p.h,x=p.cx,y=p.cy;
                bool round=p.code==36||p.code==41;
                if(p.kind==Motion.Key){
                    if(p.code>=48){w-=3;h-=3;}
                    lenses[p.slot]=new Vector4(x,y,round?-1/17.5f:2/w,round?1/17.5f:2/h);
                    if(round){w=-37;h=37;}
                    else {y-=h/2-4;w*=.48f;h=1.6f;}
                }else if(p.kind==Motion.Vertical){w-=4;h=1.6f;}
                else if(p.kind==Motion.Cross){w=2;h-=4;}
                else if(p.kind==Motion.Jog){w=-160;h=160;}
                else continue;
                lenses[p.slot+64]=new Vector4(x,y,2/w,2/h);
            }
            var aqua=new Vector3(.01f,.88f,.67f);
            var gold=new Vector3(1,.40f,.045f);
            var ice=new Vector3(.28f,.52f,1);
            var padColors=new[]{new Vector3(.08f,1,.58f),new Vector3(1,.33f,.025f),
                new Vector3(.08f,.50f,1),new Vector3(1,.12f,.45f)};
            Action<float,float,float,float,float,Vector3,Lamp,int> add=(u,v,w,h,reach,color,type,slot)=>{
                // Negative half-width denotes a ring. Boxes have softened corners.
                lamps.Add(new Vector4(u,v,w,h));
                lamps.Add(new Vector4(color,reach));
                lamps.Add(new Vector4((float)type,slot,0,0));
            };
            foreach(var m in booth.modules){
                var accent=m.accent==10?aqua:m.accent==11?gold:ice;
                foreach(int sign in new[]{-1,1})
                    add(m.offset+sign*94,158,24,1,13,accent*.36f,Lamp.Fixed,0);
                add(m.offset,162,17,1,22,accent*.55f,Lamp.Screen,m.offset<0?0:m.offset>0?59:58);
                foreach(var p in m.parts){
                    float u=p.cx,v=p.cy;
                    var led=p.ch==1?aqua:p.ch==2?gold:ice;
                    if(p.kind==Motion.Dial){
                        add(u,v,-p.w/2-1,0,13,gold*.68f,Lamp.Fixed,0);
                        add(u,v,-p.w/2,0,6,led*.21f,Lamp.Fixed,0);
                        add(u,v+p.w/2+4,1,1,6,led*.55f,Lamp.Fixed,0);
                        add(u,v,1,2,8,new Vector3(.32f,.30f,.24f),Lamp.Moving,p.slot);
                    }else if(p.kind==Motion.Jog){
                        add(u,v,-80,0,16,led*.58f,Lamp.Button,p.slot);
                        add(u,v,-62,0,10,new Vector3(.02f,.19f,.54f),Lamp.Fixed,0);
                        add(u,v,2,2,9,led*.64f,Lamp.Moving,p.slot);
                    }else if(p.kind==Motion.Key){
                        if(p.code==36||p.code==41)
                            add(u,v,-19,0,14,(p.code==36?aqua:gold)*.85f,Lamp.Button,p.slot);
                        else if(p.code>=48)
                            {
                                add(u,v,p.w/2-2,p.h/2-2,12,padColors[p.code-48],Lamp.Pad,p.slot);
                                lamps[lamps.Count-1]=new Vector4((float)Lamp.Pad,p.slot,p.code-48,0);
                            }
                        else{
                            add(u,v-p.h/2+4,p.w*.24f,1,12,led*.62f,Lamp.Button,p.slot);
                            add(u,v,p.w/2-2,p.h/2-2,14,(u>0?gold:aqua)*.58f,Lamp.Active,p.slot);
                        }
                    }else{
                        bool cross=p.kind==Motion.Cross;
                        add(u,v,cross?1:p.w/2-2,cross?p.h/2-2:1,18,led*.67f,Lamp.Moving,p.slot);
                        add(u+(cross?0:12),v+(cross?12:0),cross?1:4,cross?4:1,8,led*.33f,Lamp.Fixed,0);
                    }
                }
            }
            foreach(int side in new[]{0,1})for(int k=0;k<17;k++)
                add(side==0?-32:32,(k-8)*8,3,2,10,(k==16?new Vector3(1,.02f,.01f):k>=13?gold:aqua)*.55f,Lamp.Meter,side*17+k);
            Marshal.ThrowExceptionForHR(Lamps(lamps.ToArray(),lamps.Count/3,lenses));
        }
        bool loaded;
        [DllImport(DLL)] static extern int Draw([In] Vertex[] button,int count,
            [In] Vector3[] left,[In] Vector3[] right,[In] Frame[] frames,[In] Vector4[] controls,[In] int[] ends,int mask,[In] int[] rects,int lod,out Stats report,[In] Vector4[] rack,int sections);
        [DllImport(DLL)] static extern int ReadPixels([Out] int[] pixels);
        [DllImport(DLL)] static extern void Stop();
        [DllImport(DLL)] static extern int ResizeEyes(int n,int height,int aa,int filter,out IntPtr texture);
        public int size,height,samples,filter;
        public void Resize(int n,int aa,int post=0,int rows=0){
            int h=rows>0?rows:n;
            filter=post;
            IntPtr handle;
            Marshal.ThrowExceptionForHR(ResizeEyes(n,h,aa,filter,out handle));
            size=n;height=h;samples=aa;texture.handle=handle;
        }
        Texture_t texture;
        public Surface(int n,int aa=4,int post=0,int rows=0){
            height=rows>0?rows:n;
            filter=post;
            size=n;samples=aa;
            IntPtr handle;
            Marshal.ThrowExceptionForHR(Start(n,height,aa,filter,out handle));
            SetCap();
            bool packaged=System.IO.Directory.Exists(FileAt("Assets"));
            string table=packaged?@"Assets\Table\":"";
            materialRoot=FileAt(packaged?@"Assets\Materials\":"");
            LoadSkinTexture(FileAt(table+"WoodDiffuse.jpg"),0,false);
            LoadSkinTexture(FileAt(table+"WoodRough.jpg"),1,false);
            using(var labels=Stereo.LabelMap())UploadMap(labels,2);
            LoadSkinTexture(materialRoot+"Metal009.pbr",13,false);
            LoadSkinTexture(materialRoot+"Metal032.pbr",14,false);
            LoadSkinTexture(materialRoot+"Plastic001.pbr",15,false);
            CountMaps();
            InitLamps();
            PlayerA.Refresh();PlayerB.Refresh();LocalPlayer.RefreshAlignment();
            texture=new Texture_t{handle=handle,eType=ETextureType.DirectX,eColorSpace=EColorSpace.Gamma};
        }
        public static void UploadMap(System.Drawing.Bitmap b,int slot){
            int longest=Math.Max(b.Width,b.Height);
            if(longest>2048){
                using(var scaled=new System.Drawing.Bitmap(b,Math.Max(1,b.Width*2048/longest),Math.Max(1,b.Height*2048/longest)))
                    UploadMap(scaled,slot);
                return;
            }
            var bits=b.LockBits(new System.Drawing.Rectangle(0,0,b.Width,b.Height),System.Drawing.Imaging.ImageLockMode.ReadOnly,System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            try{Marshal.ThrowExceptionForHR(Wood(bits.Scan0,b.Width,b.Height,bits.Stride,slot));}
            finally{b.UnlockBits(bits);}
        }
        [DllImport(DLL)] static extern int EnvironmentBC6(byte[] bytes,int length);
        [DllImport(DLL)] static extern IntPtr ProbeDevice();
        [DllImport(DLL)] static extern int SampleWorld(IntPtr view);
        [DllImport(DLL)] static extern int TestWorld();
        long nextProbe;
        bool tinted,reported;
        public void SceneTint(bool active){
            if(!active){tinted=false;nextProbe=0;return;}
            long now=handClock.ElapsedMilliseconds;
            if(now<nextProbe)return;
            IntPtr mirror=IntPtr.Zero;
            try{
                var result=OpenVR.Compositor.GetMirrorTextureD3D11(EVREye.Eye_Left,ProbeDevice(),ref mirror);
                if((int)result!=0||mirror==IntPtr.Zero)throw new Exception(result.ToString());
                Marshal.ThrowExceptionForHR(SampleWorld(mirror));
                tinted=true;reported=false;
            }catch(Exception e){
                tinted=false;
                if(!reported)Console.WriteLine("Scene tint unavailable. "+e.Message);
                reported=true;
            }finally{
                if(mirror!=IntPtr.Zero)OpenVR.Compositor.ReleaseMirrorTextureD3D11(mirror);
                nextProbe=now+(tinted?200:5000);
            }
        }
        public void RedFixture(){Marshal.ThrowExceptionForHR(TestWorld());tinted=true;}
        int environment=-1,envMips;
        static readonly Vector3[] tints={Vector3.One,new Vector3(1.25f,.84f,.60f),new Vector3(.34f,.48f,.84f),new Vector3(.87f,1.03f,1.15f),Vector3.One};
        void Lighting(Frame frame){
            int choice=settings.environment;
            if(environment!=choice||moduleRevision!=moduleGeneration){
                if(envMips>0)EnvironmentBC6(null,0);
                environment=choice;envMips=cubeBytes=cubeSide=0;mapsChanged=true;
                if(choice==4)try{
                    string path=FileAt(@"Presets\Studio.dds");
                    if(new System.IO.FileInfo(path).Length>34000000)throw new Exception("Oversized cubemap");
                    byte[] file=System.IO.File.ReadAllBytes(path);
                    Marshal.ThrowExceptionForHR(EnvironmentBC6(file,file.Length));Marshal.ThrowExceptionForHR(LimitMap(60,mapLimit,out cubeBytes,out cubeSide));
                    envMips=Math.Min(BitConverter.ToInt32(file,28),1+(int)Math.Log(mapLimit,2));
                }catch(Exception ex){Console.WriteLine("Custom environment unavailable, using Studio. "+ex.Message);}
            }
            var tone=tints[choice]*(float)Math.Pow(2,(settings.exposure-4)*.25);
            bool layers=settings.advanced!=0&&!Reduce(ReflectionBit);
            booth.anim[75]=new Vector4(tone,envMips>0&&frame.travel<=0?(layers?envMips:-envMips):layers?1:0);
            booth.anim[58].W=settings.contacts;
        }
        int handRevision,moduleRevision;
        public double? fixtureTime;
        static readonly System.Diagnostics.Stopwatch handClock=System.Diagnostics.Stopwatch.StartNew();
        public void Render(Vertex[] button,int count,Rig[] rigs,Frame[] frames,int[] ends,int mask,int[] rects,int lod) {
            if(count!=0&&!Rack.Custom){
                booth.Animate();
                PlayerA.UploadPlayer(booth.anim);
                PlayerB.UploadPlayer(booth.anim);
                if((mask&2)!=0){
                    LocalPlayer.Alignment();
                    booth.anim[58]=new Vector4(PlayerA.Meter(),PlayerB.Meter(),0,0);
                }
            }
            SetCap();Lighting(frames[0]);
            if(handRevision!=handGeneration){appliedHand=-1;handRevision=handGeneration;}
            if(moduleRevision!=moduleGeneration){
                for(int j=0;j<applied.Length;j++)applied[j]=-1;
                moduleRevision=moduleGeneration;
            }
            if(appliedHand!=settings.handSkin)BindHands(settings.handSkin);
            // The fourth vector of the first module block is reserved for hands.
            booth.anim[67]=handStyles[appliedHand].Material(fixtureTime??handClock.Elapsed.TotalSeconds);
            booth.anim[67].W=tinted?1:0;
            booth.anim[57].W=count==0||settings.rhythm==0?0:LocalPlayer.Rhythm(settings.rhythm==1);
            bool rebuilt=rackVersion!=Rack.revision;
            if(rebuilt){
                ResetRack();rackVersion=Rack.revision;
                foreach(var section in Rack.sections)using(var map=Stereo.Print(section))UploadMap(map,116+section.index);
                LocalPlayer.ResetDisplays();
            }
            bool changed=rebuilt;
            for(int i=0;i<9;i++){
                int id=bankIds[i],index=Rack.plan.order.Contains(id)?Rack.Style(id):0;
                if(applied[i]!=index)changed=true;
                ApplyFinish(i,index);
            }
            if(changed)SpecialtyMaps();
            MaintainMaps();
            booth.anim[58].Z=count!=0&&(mask&7)!=0?GlowMode():0;
            booth.anim[76]=new Vector4(Rack.Extra,0,0,0);
            if(Rack.Custom){
                if(count!=0&&(mask&8)!=0)BuildPackets();
                booth.anim[58].Z=0;
            }
            Marshal.ThrowExceptionForHR(Draw(loaded?null:button,count,
                (mask&16)!=0?rigs[0].joints:null,
                (mask&32)!=0?rigs[1].joints:null,frames,booth.anim,ends,mask,rects,lod,out stats,packets,Rack.sections.Count));
            if(count!=0)loaded=true;
        }
        public int[] Capture(){
            int[] pixels=new int[2*size*height];
            Marshal.ThrowExceptionForHR(ReadPixels(pixels));
            return pixels;
        }
        [DllImport(DLL)] static extern int FrameReady();
        public bool Ready(){
            int result=FrameReady();
            Marshal.ThrowExceptionForHR(result);
            return result==0;
        }
        public void Send(){Check(overlay.SetOverlayTexture(layers[0],ref texture));}
        public void Dispose(){ReleaseMaps();Stop();}
    }
    static Surface surface;
}
