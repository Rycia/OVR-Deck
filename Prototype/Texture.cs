using System;
using System.Runtime.InteropServices;
using System.Numerics;
using Valve.VR;

partial class Deck {
    [StructLayout(LayoutKind.Sequential)]
    struct Vertex {
        public Vector3 position;
        public int color; public Vector3 normal;
        public Vertex(Vector3 p,int c){position=p;color=c;normal=Vector3.Zero;}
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
    class Surface : IDisposable {
        const string DLL="DeckRenderer.dll";
        [DllImport(DLL)] static extern int Start(int n,int aa,int filter,out IntPtr texture);
        [DllImport(DLL)] static extern int Wood(IntPtr pixels,int width,int height,int stride,int slot);
        bool loaded;
        [DllImport(DLL)] static extern int Draw([In] Vertex[] button,int count,
            [In] Vector3[] left,[In] Vector3[] right,[In] Frame[] frames,[In] Vector4[] controls,[In] int[] ends,int mask,[In] int[] rects,int lod,out Stats report);
        [DllImport(DLL)] static extern int ReadPixels([Out] int[] pixels);
        [DllImport(DLL)] static extern void Stop();
        [DllImport(DLL)] static extern int ResizeEyes(int n,int aa,int filter,out IntPtr texture);
        public int size,samples,filter;
        public void Resize(int n,int aa,int post=0){
            filter=post;
            IntPtr handle;
            Marshal.ThrowExceptionForHR(ResizeEyes(n,aa,filter,out handle));
            size=n;samples=aa;texture.handle=handle;
        }
        Texture_t texture;
        public Surface(int n,int aa=4,int post=0){
            filter=post;
            size=n;samples=aa;
            IntPtr handle;
            Marshal.ThrowExceptionForHR(Start(n,aa,filter,out handle));
            for(int i=0;i<3;i++)using(var b=i==2?Stereo.LabelMap():new System.Drawing.Bitmap(FileAt((System.IO.Directory.Exists(FileAt("Assets"))?@"Assets\Table\":"")+(i==0?"WoodDiffuse.jpg":"WoodRough.jpg")))){
                var bits=b.LockBits(new System.Drawing.Rectangle(0,0,b.Width,b.Height),System.Drawing.Imaging.ImageLockMode.ReadOnly,System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                try { Marshal.ThrowExceptionForHR(Wood(bits.Scan0,b.Width,b.Height,bits.Stride,i)); }
                finally { b.UnlockBits(bits); }
            }
            // Shared mip chains for both players and the mixer. BGRA8, no per-frame uploads.
            string root=System.IO.Directory.Exists(FileAt("Assets"))?@"Assets\Materials\":"";
            int slot=13;
            foreach(string name in new[]{"Metal009","Metal032","Plastic001"}){
                byte[] data=System.IO.File.ReadAllBytes(FileAt(root+name+".pbr"));
                if(data.Length!=512*512*4)throw new System.IO.InvalidDataException(name);
                var pin=GCHandle.Alloc(data,GCHandleType.Pinned);
                try{Marshal.ThrowExceptionForHR(Wood(pin.AddrOfPinnedObject(),512,512,2048,slot++));}
                finally{pin.Free();}
            }
            PlayerA.Refresh();PlayerB.Refresh();LocalPlayer.RefreshAlignment();
            texture=new Texture_t{handle=handle,eType=ETextureType.DirectX,eColorSpace=EColorSpace.Gamma};
        }
        public static void UploadMap(System.Drawing.Bitmap b,int slot){
            var bits=b.LockBits(new System.Drawing.Rectangle(0,0,b.Width,b.Height),System.Drawing.Imaging.ImageLockMode.ReadOnly,System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            try{Marshal.ThrowExceptionForHR(Wood(bits.Scan0,b.Width,b.Height,bits.Stride,slot));}
            finally{b.UnlockBits(bits);}
        }
        public void Render(Vertex[] button,int count,Rig[] rigs,Frame[] frames,int[] ends,int mask,int[] rects,int lod) {
            if(count!=0){
                booth.Animate();
                PlayerA.UploadPlayer(booth.anim);
                PlayerB.UploadPlayer(booth.anim);
                if((mask&2)!=0){
                    LocalPlayer.Alignment();
                    booth.anim[58]=new Vector4(PlayerA.Meter(),PlayerB.Meter(),0,0);
                }
            }
            Marshal.ThrowExceptionForHR(Draw(loaded?null:button,count,
                (mask&16)!=0?rigs[0].joints:null,
                (mask&32)!=0?rigs[1].joints:null,frames,booth.anim,ends,mask,rects,lod,out stats));
            if(count!=0)loaded=true;
        }
        public int[] Capture(){
            int[] pixels=new int[2*size*size];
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
        public void Dispose(){Stop();}
    }
    static Surface surface;
}
