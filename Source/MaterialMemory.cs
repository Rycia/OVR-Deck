using System;
using System.IO;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

partial class Deck {
    const int TextureBit=256;
    static int TextureCeiling {get{return 256<<settings.texture;}}
    static int TextureTarget {get{
        // At 128 MiB only 34 MiB remain for materials and both eyes.
        if(!Dynamic(TextureBit))return TextureCeiling;
        return Budget==128?256:Math.Min(textureLimit,TextureCeiling);
    }}
    static int textureLimit=2048,quietSamples;
    static int materialBytes,skinBytes;
    static void TexturePressure(int available,int estimate,int allowance,int growth){
        int current=TextureTarget;
        if(allowance==128){quietSamples=0;return;}
        textureLimit=current;
        if(!Dynamic(TextureBit)){quietSamples=0;return;}
        if(available<192||estimate>allowance){
            textureLimit=Math.Max(256,current/2);quietSamples=0;
        }else if(current<TextureCeiling&&available>384+growth&&estimate+growth<=allowance){
            if(++quietSamples>=6){textureLimit=current*2;quietSamples=0;}
        }else quietSamples=0;
    }
    partial class Surface {
        [DllImport(DLL)] static extern void TextureCap(int cap);
        [DllImport(DLL)] static extern void AliasMap(int dest,int src);
        [DllImport(DLL)] static extern int LimitMap(int slot,int limit,out int bytes,out int side);
        [DllImport(DLL,EntryPoint="ClearSkinMap")] static extern void Unbind(int slot);
        sealed class MapSource {
            public string path;
            public bool packed,decal;
            public int revision,bytes,side,loadedAt;
            public bool trimmed;
        }
        // One descriptor per active image. Each shader slot is a reference.
        readonly MapSource[] bindings=new MapSource[116];
        int mapLimit,cubeBytes,cubeSide;
        bool mapsChanged;
        string materialRoot;
        void ClearSkinMap(int slot){
            if(bindings[slot]!=null){bindings[slot]=null;mapsChanged=true;}
            Unbind(slot);
        }
        sealed class Decoded : IDisposable {
            public byte[] data;
            public Bitmap image;
            public void Dispose(){if(image!=null)image.Dispose();}
        }
        static Decoded Decode(MapSource src,int limit){
            string path=src.path;
            if(path.EndsWith(".dds",StringComparison.OrdinalIgnoreCase)){
                if(src.decal||new FileInfo(path).Length>320L*1024*1024)throw new InvalidDataException("Invalid DDS");
                return new Decoded{data=File.ReadAllBytes(path)};
            }
            if(path.EndsWith(".pbr",StringComparison.OrdinalIgnoreCase)){
                var raw=File.ReadAllBytes(path);
                if(raw.Length!=512*512*4)throw new InvalidDataException(path);
                return new Decoded{data=raw};
            }
            if(path.EndsWith(".jpg",StringComparison.OrdinalIgnoreCase)){
                using(var original=new Bitmap(path)){
                    int w=original.Width,h=original.Height,n=Math.Max(limit,Math.Max(w,h));
                    return new Decoded{image=new Bitmap(original,Math.Max(1,w*limit/n),Math.Max(1,h*limit/n))};
                }
            }
            var map=Finish.Read(path,src.decal?792:limit,src.packed);
            if(src.decal&&(map.Width!=336||map.Height!=792)){map.Dispose();throw new InvalidDataException("Expected a 336 x 792 decal sheet");}
            return new Decoded{image=map};
        }
        void MeasureMap(int slot,MapSource src){
            Marshal.ThrowExceptionForHR(LimitMap(slot,mapLimit,out src.bytes,out src.side));
            src.loadedAt=mapLimit;mapsChanged=true;
            for(int i=0;i<bindings.Length;i++)if(i!=slot&&bindings[i]==src)AliasMap(i,slot);
        }
        void UploadSource(int slot,MapSource src,Decoded decoded){
            if(decoded.image!=null){
                UploadMap(decoded.image,slot);
                if(slot==HandSlot(3))HandLight(decoded.image);
            }else if(src.path.EndsWith(".pbr",StringComparison.OrdinalIgnoreCase)){
                var pin=GCHandle.Alloc(decoded.data,GCHandleType.Pinned);
                try{Marshal.ThrowExceptionForHR(Wood(pin.AddrOfPinnedObject(),512,512,2048,slot));}
                finally{pin.Free();}
            }else Marshal.ThrowExceptionForHR(SkinBC7(decoded.data,decoded.data.Length,slot));
            MeasureMap(slot,src);src.trimmed=false;
        }
        void LoadSkinTexture(string path,int slot,bool packed,bool decal=false){
            int rev=slot<24?0:(slot>=33&&slot<=36||slot==43||slot>=56&&slot<=58?handGeneration:moduleGeneration);
            for(int i=0;i<bindings.Length;i++){
                var match=bindings[i];
                if(i==slot||match==null||match.revision!=rev||match.packed!=packed||match.decal!=decal||
                    (i>=40&&i<=43||i==1||i>=62&&(i-62)%9==4)!=(slot>=40&&slot<=43||slot==1||slot>=62&&(slot-62)%9==4)||slot==HandSlot(3)||
                    !string.Equals(match.path,path,StringComparison.OrdinalIgnoreCase))continue;
                bindings[slot]=match;AliasMap(slot,i);mapsChanged=true;return;
            }
            var src=new MapSource{path=path,packed=packed,decal=decal,revision=rev};
            using(var decoded=Decode(src,mapLimit))UploadSource(slot,src,decoded);
            bindings[slot]=src;
        }
        void Special(int slot,string file,bool active){
            if(active&&bindings[slot]==null){
                try{LoadSkinTexture(materialRoot+file,slot,false);}
                catch(Exception e){Console.WriteLine("Missing specialty material "+file+" "+e.Message);}
            }
            if(!active&&bindings[slot]!=null)ClearSkinMap(slot);
        }
        bool Uses(int style){foreach(int index in effective)if(skins[index].style==style)return true;return false;}
        void SpecialtyMaps(){
            Special(19,"Cardboard001.pbr",Uses(3));Special(22,"Cardboard.jpg",Uses(3));
            Special(20,"Metal048A.pbr",Uses(5));Special(23,"Gold.jpg",Uses(5));
            Special(21,"PaintedMetal001.pbr",Uses(4)||Uses(8));
        }
        int projectedGrowth;
        public int Growth {get{return Restoring?int.MaxValue/2:projectedGrowth;}}
        void CountMaps(){
            int total=cubeBytes,skin=0;long grow=cubeSide>=mapLimit?cubeBytes*3:0;
            for(int i=0;i<bindings.Length;i++){
                var src=bindings[i];
                if(src==null||Array.IndexOf(bindings,src)!=i)continue;
                total+=src.bytes;if(i>=19)skin+=src.bytes;
                if(src.trimmed||src.side>=mapLimit)grow+=src.bytes*3;
            }
            projectedGrowth=(int)((grow+1048575)>>20);
            materialBytes=total;skinBytes=skin;mapsChanged=false;
        }
        Task<Decoded> loadingMap;
        public bool Restoring {get{return loadingMap!=null;}}
        MapSource restoring;
        int requested;
        void SetCap(){
            if(mapLimit==TextureTarget)return;
            mapLimit=TextureTarget;TextureCap(mapLimit);mapsChanged=true;
            if(envMips>0)environment=-1;
            for(int i=0;i<bindings.Length;i++){
                var src=bindings[i];if(src==null)continue;
                if(src.side>mapLimit){MeasureMap(i,src);src.trimmed=true;}
            }
        }
        // Read only one missing higher resolution image at a time. All
        // D3D work stays on the render thread. Discard stale completions.
        void MaintainMaps(){
            if(!mapsChanged&&loadingMap==null)return;
            if(loadingMap!=null&&loadingMap.IsCompleted){
                int slot=Array.IndexOf(bindings,restoring);
                try{
                    using(var decoded=loadingMap.Result)
                        if(slot>=0&&requested==mapLimit)UploadSource(slot,restoring,decoded);
                }catch(Exception ex){
                    restoring.loadedAt=requested;
                    Console.WriteLine("Texture restore failed "+restoring.path+" "+ex.GetBaseException().Message);
                }
                loadingMap=null;restoring=null;mapsChanged=true;
            }
            if(mapsChanged)CountMaps();
            if(loadingMap!=null)return;
            for(int i=0;i<bindings.Length;i++){
                var src=bindings[i];
                if(src==null||src.loadedAt>=mapLimit||!src.trimmed&&src.side<src.loadedAt)continue;
                restoring=src;requested=mapLimit;int limit=mapLimit;
                loadingMap=Task.Run(()=>Decode(src,limit));break;
            }
        }
        void ReleaseMaps(){
            if(loadingMap!=null)loadingMap.ContinueWith(t=>{
                if(t.Status==TaskStatus.RanToCompletion)t.Result.Dispose();
                else if(t.IsFaulted)Console.WriteLine(t.Exception.GetBaseException().Message);
            });
            skinBytes=materialBytes=0;
        }
    }
}
