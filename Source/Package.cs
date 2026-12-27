using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

partial class Deck {
    partial class Stereo {
        static readonly string[] names={"Deck A","Mixer","Deck B","Table"};
        static string Mesh(string folder,int index){
            return FileAt(Path.Combine(folder,names[index%4],index<4?"Full.mesh":"Low.mesh"));
        }
        public static Bitmap LabelMap(){
            return Directory.Exists(FileAt("Assets"))?new Bitmap(FileAt(@"Assets\Interface\Labels.png")):Print();
        }
        public void ExportModels(){
            // Same vertex stream and two LODs as the renderer. No per-frame disk access.
            var handle=GCHandle.Alloc(vertices,GCHandleType.Pinned);
            try{
                int stride=Marshal.SizeOf(typeof(Vertex));
                for(int i=0;i<8;i++){
                    string path=Mesh("Models",i);
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    int start=i==0?0:ends[i-1];
                    byte[] bytes=new byte[(ends[i]-start)*stride];
                    Marshal.Copy(IntPtr.Add(handle.AddrOfPinnedObject(),start*stride),bytes,0,bytes.Length);
                    File.WriteAllBytes(path,bytes);
                }
            }finally{handle.Free();}
            Directory.CreateDirectory(FileAt(@"Models\Interface"));
            using(var skins=DrawSkins())skins.Save(FileAt(@"Models\Interface\Skins.png"),ImageFormat.Png);
            using(var map=Print())map.Save(FileAt(@"Models\Interface\Labels.png"),ImageFormat.Png);
        }
        void ReadModels(){
            int stride=Marshal.SizeOf(typeof(Vertex)),count=0;
            for(int i=0;i<8;i++){
                long len=new FileInfo(Mesh("Assets",i)).Length;
                if(len<=0||len>32000000||len%(stride*3)!=0)throw new InvalidDataException("Invalid model size");
                count+=(int)len/stride;ends[i]=count;
            }
            vertices=new Vertex[count];geometry=null;simple=true;
            var handle=GCHandle.Alloc(vertices,GCHandleType.Pinned);
            try{
                for(int i=0;i<8;i++){
                    var bytes=File.ReadAllBytes(Mesh("Assets",i));
                    int first=i==0?0:ends[i-1];
                    if(bytes.Length!=(ends[i]-first)*stride)throw new InvalidDataException("Invalid model");
                    Marshal.Copy(bytes,0,IntPtr.Add(handle.AddrOfPinnedObject(),first*stride),bytes.Length);
                }
            }finally{handle.Free();}
        }
    }
    partial class LocalPlayer {
        public static void PackageTest(){
            if(!File.Exists(FileAt(@"Config\actions.json"))||!File.Exists(FileAt(@"Assets\Interface\Deck.png")))
                throw new IOException("Config or icon missing");
            Valve.VR.OpenVR.IsRuntimeInstalled();
            if(typeof(TagLib.File).Assembly==null)throw new IOException("Tags");
            if(Typefaces.Labels.Name!="IBM Plex Mono"||Typefaces.Displays.Name!="JetBrains Mono")throw new IOException("Packaged hardware fonts");
            new Stereo();
            using(var gpu=new Surface(1024)){}
            int n=0;
            foreach(var path in Directory.EnumerateFiles(bundled,"*.mp3",SearchOption.AllDirectories)){
                using(var t=new Song{path=path,peaks=new float[720]}){
                    t.Tags();
                    if(String.IsNullOrEmpty(t.album)||String.IsNullOrEmpty(t.artist)||String.IsNullOrEmpty(t.tagTitle)||
                        DecodeLocal(path,out t.clip,t.peaks,t.peaks.Length,out t.frames,out t.rate)<0||t.peaks.Max()<.05f)
                        throw new Exception("Album import failed "+path);
                    if(Tagged(t)<=0)throw new Exception("Missing album BPM "+path);
                    Console.WriteLine(t.title+"   "+t.frames/t.rate+"s   "+Tagged(t)+" BPM");n++;
                }
            }
            Console.WriteLine("Release paths, OpenVR, renderer, models and "+n+" tracks passed.");
        }
    }
}
