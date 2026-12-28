using System;
using System.IO;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Linq;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Numerics;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using Map=System.Collections.Generic.Dictionary<string,object>;

partial class Deck {
    // IDs 0..10 are the original settings file values. A folder's ID never
    // depends on its position in the menu or its editable display name.
    static readonly string[] styles={"Studio","Clean","Noir","Catscratch","Cyber","Luxury","Sunset","Marine","Edge","Furality Somna","Furality Ultra","Paint"};
    static readonly List<Finish> skins=new List<Finish>();
    static int skinTarget,skinPage;
    const int PageSize=12;
    static Color RGB(int rgb){return Color.FromArgb(255,Color.FromArgb(rgb));}
    sealed class Finish {
        public int id,style,led;
        public string name,description,folder;
        public Bitmap icon;
        public Vector4 tint=new Vector4(-1),pads=new Vector4(-1);
        public int labels=-1;
        public string[,] paths=new string[2,9];
        public int targets;
        public bool[] packed=new bool[2];
        public bool Supports(int target){
            int required=target==3?3:target==1?2:1;
            return (targets&required)==required;
        }
        static int Identity(string key){
            for(int j=1;j<=10;j++)if(String.Equals(key,styles[j],StringComparison.OrdinalIgnoreCase))return j;
            uint n=2166136261;
            foreach(char c in key.ToUpperInvariant())n=unchecked((n^c)*16777619);
            return (int)(n&0x3fffffff)+100;
        }
        static string Field(Map m,string key,int max){
            string value=m[key] as string;
            if(String.IsNullOrWhiteSpace(value)||value.Length>max||value.Any(Char.IsControl))throw new InvalidDataException(key);
            return value;
        }
        static Map ObjectAt(Map m,string key,params string[] keys){
            var obj=m[key] as Map;
            if(obj==null||obj.Keys.Except(keys).Any())throw new InvalidDataException("Invalid fields in "+key);
            return obj;
        }
        static int Hex(string s){
            if(s==null||s.Length!=7||s[0]!='#'||!s.Skip(1).All(Uri.IsHexDigit))throw new InvalidDataException("Expected #RRGGBB");
            return Convert.ToInt32(s.Substring(1),16);
        }
        static int Tint(Map m,string key){return m.ContainsKey(key)?Hex(Field(m,key,7)):-1;}
        static void Regular(string path){
            if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Links are not supported");
        }
        string Asset(Map m,string key){
            string value=Field(m,key,140).Replace('\\','/');
            if(!value.StartsWith("Textures/",StringComparison.OrdinalIgnoreCase)||value.IndexOf('/',9)>=0||
                value.Substring(9).IndexOfAny(Path.GetInvalidFileNameChars())>=0||!(value.EndsWith(".png",StringComparison.OrdinalIgnoreCase)||
                    key!="thumbnail"&&key!="decals"&&value.EndsWith(".dds",StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Expected a supported texture in Textures for "+key);
            return Path.Combine(folder,value);
        }
        // Alpha in a packed map is independent specular data. Drawing through
        // GDI+ would premultiply RGB and destroy the other masks at alpha zero.
        static Bitmap ResizeChannels(Bitmap image,int w,int h){
            int width=image.Width,height=image.Height;
            var result=new Bitmap(w,h,PixelFormat.Format32bppArgb);
            try{
                var src=image.LockBits(new Rectangle(0,0,width,height),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
                try{
                    var dst=result.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
                    try{
                        var row=new byte[width*4];var output=new byte[w*4];var sums=new int[w*4];
                        for(int y=0;y<h;y++){
                            int start=y*height/h,end=(y+1)*height/h;
                            Array.Clear(sums,0,sums.Length);
                            for(int sy=start;sy<end;sy++){
                                Marshal.Copy(IntPtr.Add(src.Scan0,sy*src.Stride),row,0,row.Length);
                                for(int x=0;x<w;x++){
                                    int stop=(x+1)*width/w;
                                    for(int sx=x*width/w;sx<stop;sx++)
                                        for(int c=0;c<4;c++)sums[x*4+c]+=row[sx*4+c];
                                }
                            }
                            for(int x=0;x<w;x++){
                                int n=(end-start)*((x+1)*width/w-x*width/w);
                                for(int c=0;c<4;c++)output[x*4+c]=(byte)((sums[x*4+c]+n/2)/n);
                            }
                            Marshal.Copy(output,0,IntPtr.Add(dst.Scan0,y*dst.Stride),output.Length);
                        }
                    }finally{result.UnlockBits(dst);}
                }finally{image.UnlockBits(src);}
                return result;
            }catch{result.Dispose();throw;}
        }
        public static Bitmap Read(string path,int limit=2048,bool packed=false){
            Regular(Path.GetDirectoryName(path));Regular(path);
            using(var file=File.OpenRead(path)){
                var header=new byte[24];
                if(file.Length>320L*1024*1024||file.Read(header,0,24)!=24||BitConverter.ToUInt64(header,0)!=0x0a1a0a0d474e5089UL)
                    throw new InvalidDataException("Invalid PNG "+path);
                int width=System.Net.IPAddress.NetworkToHostOrder(BitConverter.ToInt32(header,16));
                int height=System.Net.IPAddress.NetworkToHostOrder(BitConverter.ToInt32(header,20));
                // Bound untrusted decoded inputs independently of the GPU texture budget.
                if(width<1||height<1||Math.Max(width,height)>32767||(long)width*height>268435456)
                    throw new InvalidDataException("Invalid PNG dimensions "+path);
                file.Position=0;
                using(var image=Image.FromStream(file,false,true)){
                    double scale=Math.Min(1.0,(double)Math.Min(2048,limit)/Math.Max(width,height));
                    if(packed)return ResizeChannels((Bitmap)image,Math.Max(1,(int)Math.Round(width*scale)),Math.Max(1,(int)Math.Round(height*scale)));
                    if(scale==1)return new Bitmap(image);
                    var result=new Bitmap(Math.Max(1,(int)Math.Round(width*scale)),Math.Max(1,(int)Math.Round(height*scale)));
                    try{
                        using(var g=Graphics.FromImage(result))
                        using(var a=new System.Drawing.Imaging.ImageAttributes()){
                            a.SetWrapMode(WrapMode.TileFlipXY);
                            g.CompositingMode=CompositingMode.SourceCopy;
                            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                            g.PixelOffsetMode=PixelOffsetMode.HighQuality;
                            g.DrawImage(image,new Rectangle(0,0,result.Width,result.Height),0,0,width,height,GraphicsUnit.Pixel,a);
                        }
                        return result;
                    }catch{result.Dispose();throw;}
                }
            }
        }
        public static Finish Load(string dir){
            Regular(dir);
            string key=Path.GetFileName(dir),path=Path.Combine(dir,key+".json");
            Regular(path);
            if(new FileInfo(path).Length>65536)throw new InvalidDataException("Oversized skin JSON");
            var json=new JavaScriptSerializer{MaxJsonLength=65536,RecursionLimit=8};
            var m=json.DeserializeObject(File.ReadAllText(path)) as Map;
            if(m==null||!Object.Equals(m["version"],1)||m.Keys.Except(new[]{"version","name","description","thumbnail","colors","textures","finish","decals"}).Any())
                throw new InvalidDataException("Invalid skin schema");
            var f=new Finish{folder=dir,id=Identity(key),name=Field(m,"name",32),description=Field(m,"description",96),
                style=Array.IndexOf(styles,Field(m,"finish",32))};
            if(f.style<=0||f.name.IndexOfAny(Path.GetInvalidFileNameChars())!=-1||String.Equals(f.name.Trim(),"Studio",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Reserved or invalid finish");
            var colors=ObjectAt(m,"colors","led","panel","trim","jog","controls","pads","labels");
            f.led=Hex(Field(colors,"led",7));f.labels=Tint(colors,"labels");
            f.tint=new Vector4(Tint(colors,"panel"),Tint(colors,"trim"),Tint(colors,"controls"),Tint(colors,"jog"));
            if(colors.ContainsKey("pads")){
                var a=colors["pads"] as object[];
                if(a==null||a.Length!=4)throw new InvalidDataException("Expected four pad colors");
                f.pads=new Vector4(Hex(a[0] as string),Hex(a[1] as string),Hex(a[2] as string),Hex(a[3] as string));
            }
            var maps=ObjectAt(m,"textures","Deck","Mixer");
            for(int j=0;j<2;j++){
                string keyName=j==0?"Deck":"Mixer";
                if(!maps.ContainsKey(keyName))continue;
                f.targets|=1<<j;
                var spec=ObjectAt(maps,keyName,"baseColor","orm","normal","ao","packed","packedExtra","emissive","detailNormal","matcap");
                string[] layers={"packedExtra","emissive","detailNormal","matcap"};
                for(int k=0;k<layers.Length;k++)if(spec.ContainsKey(layers[k]))f.paths[j,5+k]=f.Asset(spec,layers[k]);
                if(spec.ContainsKey("packed")){
                    if(spec.ContainsKey("orm"))throw new InvalidDataException("Choose packed or orm");
                    f.paths[j,1]=f.Asset(spec,"packed");f.packed[j]=true;
                }
                if(spec.ContainsKey("normal"))f.paths[j,3]=f.Asset(spec,"normal");
                if(spec.ContainsKey("ao"))f.paths[j,4]=f.Asset(spec,"ao");
                if(spec.ContainsKey("baseColor"))f.paths[j,0]=f.Asset(spec,"baseColor");
                if(spec.ContainsKey("orm"))f.paths[j,1]=f.Asset(spec,"orm");
                if(m.ContainsKey("decals"))f.paths[j,2]=f.Asset(m,"decals");
                if(f.style==11&&f.paths[j,0]==null)throw new InvalidDataException("Missing baseColor");
                if(f.style>=3&&f.style<=10&&f.paths[j,2]==null)throw new InvalidDataException("Missing decals");
            }
            if(f.targets==0)throw new InvalidDataException("Declare Deck or Mixer in textures");
            // Validate references now. Decode large textures only for selected modules.
            foreach(string file in f.paths)if(file!=null){Regular(Path.GetDirectoryName(file));Regular(file);}
            using(var b=Read(f.Asset(m,"thumbnail"),1024))f.icon=new Bitmap(b,144,144);
            return f;
        }
    }
    static int moduleGeneration,handGeneration;
    static void RefreshPresets(bool hands){
        if(hands){
            int id=handStyles[draft.handSkin].id;
            DiscoverHands(offlineHands);
            draft.handSkin=Math.Max(0,handStyles.FindIndex(h=>h.id==id));
            handPageStart=draft.handSkin/6*6;
            handGeneration++;
        }else{
            int[] ids={skins[draft.skinA].id,skins[draft.skinMixer].id,skins[draft.skinB].id};
            DiscoverSkins();
            draft.skinA=SkinIndex(ids,0);draft.skinMixer=SkinIndex(ids,1,1);draft.skinB=SkinIndex(ids,2,2);
            skinPage=Math.Min(skinPage,SkinPages()-1);
            moduleGeneration++;
        }
        Console.WriteLine("Refreshed "+(hands?handStyles.Count+" hand pairs":skins.Count+" module finishes"));
    }
    static void DiscoverSkins(){
        foreach(var old in skins)if(old.icon!=null)old.icon.Dispose();
        skins.Clear();
        skins.Add(new Finish{name="Studio",description="Graphite & steel",folder="Studio",targets=3});
        string root=FileAt(@"Presets\Skins");
        // A portable install may also have shared, user-authored packs next to Build.
        var shared=Path.GetFullPath(FileAt(@"..\..\Presets\Skins"));
        var roots=new List<string>{root};
        if(String.Equals(new DirectoryInfo(FileAt("..")).Name,"Build",StringComparison.OrdinalIgnoreCase))
            roots.Add(shared);
        var found=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(string location in roots)
        try{
            if(!Directory.Exists(location))continue;
            foreach(string dir in Directory.GetDirectories(location).OrderBy(x=>x,StringComparer.OrdinalIgnoreCase)){
                if(!found.Add(Path.GetFileName(dir))||String.Equals(Path.GetFileName(dir),"Studio",StringComparison.OrdinalIgnoreCase))continue;
                try{
                    var f=Finish.Load(dir);
                    if(skins.Any(q=>q.id==f.id)){f.icon.Dispose();throw new InvalidDataException("Duplicate skin ID");}
                    skins.Add(f);
                }catch(Exception ex){Console.WriteLine("Skin "+dir+" unavailable, using Studio. "+ex.Message);}
            }
            skins.Sort((a,b)=>a.id<=10||b.id<=10?a.id.CompareTo(b.id):StringComparer.OrdinalIgnoreCase.Compare(a.folder,b.folder));
        }catch(Exception ex){Console.WriteLine("Skin directory unavailable. "+ex.Message);}
    }
    static int SkinIndex(int[] a,int j,int target=0){return j<a.Length?Math.Max(0,skins.FindIndex(s=>s.id==a[j]&&s.Supports(target))):0;}
    static int SkinPages(){return (skins.Count(f=>f.Supports(skinTarget))+PageSize-1)/PageSize;}
    partial class Surface {
        readonly int[] applied={-1,-1,-1};
        readonly int[] effective=new int[3];
        // Slots 33–36 hold hand maps. Module normal and AO follow them.
        static int ModuleSlot(int module,int j){return (j<3?24:j<5?28:29)+3*j+module;}
        [DllImport(DLL)] static extern int SkinBC7(byte[] file,int size,int slot);
        static void LoadSkinTexture(string path,int slot,bool packed,bool decal=false){
            if(path.EndsWith(".dds",StringComparison.OrdinalIgnoreCase)){
                if(decal||new FileInfo(path).Length>320L*1024*1024)throw new InvalidDataException("Invalid DDS");
                var bytes=File.ReadAllBytes(path);
                Marshal.ThrowExceptionForHR(SkinBC7(bytes,bytes.Length,slot));return;
            }
            using(var map=Finish.Read(path,decal?792:2048,packed)){
                if(decal&&(map.Width!=336||map.Height!=792))throw new InvalidDataException("Expected a 336 x 792 decal sheet");
                UploadMap(map,slot);
            }
        }
        void ApplyFinish(int module,int index){
            if(!skins[index].Supports(module))index=0;
            if(applied[module]!=index){
                applied[module]=index;
                var f=skins[index];
                int target=module==1?1:0;
                int flags=f.packed[target]?32:0,at=64+module*4;
                try{
                    for(int j=0;j<f.paths.GetLength(1);j++){
                        var path=f.paths[target,j];
                        if(path==null)continue;
                        LoadSkinTexture(path,ModuleSlot(module,j),j==5||j==1&&f.packed[target],j==2);
                        flags|=1<<(j<5?j:j+1);
                    }
                }catch(Exception ex){
                    Console.WriteLine("Skin "+f.name+" failed on module "+module+", using Studio. "+ex.Message);
                    index=0;flags=0;f=skins[0];
                    if(module==0)settings.skinA=draft.skinA=0;
                    if(module==1)settings.skinMixer=draft.skinMixer=0;
                    if(module==2)settings.skinB=draft.skinB=0;
                }
                for(int j=0;j<f.paths.GetLength(1);j++)if((flags&(1<<(j<5?j:j+1)))==0)ClearSkinMap(ModuleSlot(module,j));
                effective[module]=index;
                booth.anim[at]=f.tint;booth.anim[at+1]=new Vector4(flags,f.labels,1,0);booth.anim[at+2]=f.pads;
            }
            var current=skins[effective[module]];
            if(module==0){booth.anim[56].X=current.style;booth.anim[57].X=current.led;}
            if(module==1){booth.anim[56].Y=current.style;booth.anim[57].Y=current.led;}
            if(module==2){booth.anim[56].Z=current.style;booth.anim[57].Z=current.led;}
        }
        public void TestSkins(){
            if(handStyles.Count<2||handStyles[0].id!=0||handStyles[1].id!=1)throw new Exception("Missing stock hands");
            for(int h=0;h<handStyles.Count;h++){
                BindHands(h);
                if(appliedHand!=h)throw new InvalidDataException(handStyles[h].name);
            }
            var buffer=File.ReadAllBytes(handStyles[0].mesh);
            if(SetHandSkin(buffer,buffer.Length-1,0,0)>=0)throw new Exception("Truncated hand mesh accepted");
            BindHands(0);
            if(appliedHand!=0)throw new Exception("Hand recovery failed");
            Console.WriteLine("Hand presets, truncated mesh rejection and recovery passed.");
            for(int i=0;i<skins.Count;i++){
                for(int module=0;module<3;module++){
                    ApplyFinish(module,i);
                    if(effective[module]!=(skins[i].Supports(module)?i:0))throw new InvalidDataException(skins[i].name);
                }
            }
            int custom=skins.FindIndex(f=>f.style==11&&f.Supports(3));
            if(custom<1)throw new Exception("Missing Painter preset");
            var preset=skins[custom];
            string original=preset.paths[0,0];
            try{
                foreach(string broken in new[]{FileAt("AbsentTexture.png"),Path.Combine(preset.folder,"Preset.json")}){
                    ApplyFinish(0,0);preset.paths[0,0]=broken;ApplyFinish(0,custom);
                    if(effective[0]!=0||booth.anim[56].X!=0||booth.anim[65].X!=0)throw new Exception("Studio fallback");
                }
            }finally{preset.paths[0,0]=original;}
            ApplyFinish(0,0);ApplyFinish(0,custom);ApplyFinish(1,0);
            if(effective[0]!=custom||effective[1]!=0||SkinIndex(new[]{-1},0)!=0)throw new Exception("Skin recovery");
            Console.WriteLine("Skin textures, independent assignments, missing and damaged PNG fallback and recovery passed.");
        }
        [System.Runtime.InteropServices.DllImport(DLL)] static extern void ClearSkinMap(int slot);
    }
    static void SkinPanel(Graphics g){
        int pages=SkinPages();
        Button(g,406,1007,121,120,"Refresh");
        if(pages>1){
            Button(g,404,1134,121,49,"<");Button(g,405,1190,121,49,">");
            Text(g,(skinPage+1)+" / "+pages,1156,186,15,mint,true);
        }else Text(g,skins.Count(f=>f.Supports(skinTarget))+" finishes",1137,143,17,mint,true);
        int[] current={draft.skinA,draft.skinMixer,draft.skinB};
        for(int j=0;j<4;j++){
            string label=new[]{"Deck A","Mixer","Deck B","All modules"}[j];
            if(j<3)label+="   /   "+skins[current[j]].name;
            Button(g,400+j,40+j*303,212,292,label,skinTarget==j);
        }
        int selected=skinTarget==3?(current[0]==current[1]&&current[1]==current[2]?current[0]:-1):current[skinTarget];
        int visible=0;
        for(int i=0;i<skins.Count;i++){
            if(!skins[i].Supports(skinTarget))continue;
            int tile=visible++-skinPage*PageSize;
            if(tile<0)continue;
            if(tile>=PageSize)break;
            int x=40+303*(tile%4),y=305+155*(tile/4);
            var area=new Rectangle(x,y,292,140);targets.Add(410+i,area);
            bool active=i==selected;var f=skins[i];
            Tile(g,area,active?Color.FromArgb(24,57,58):card,10,hover==410+i);
            if(f.icon!=null)g.DrawImage(f.icon,x+10,y+29,82,82);
            else using(var p=new Pen(mint,3))g.DrawEllipse(p,x+22,y+42,56,56);
            using(var font=new Font("Segoe UI",21,FontStyle.Bold,GraphicsUnit.Pixel))
            using(var small=new Font("Segoe UI",15,GraphicsUnit.Pixel))
            using(var brush=new SolidBrush(dim))
            using(var format=new StringFormat{Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.LineLimit}){
                g.DrawString(f.name,font,Brushes.White,new RectangleF(x+99,y+19,188,31),format);
                g.DrawString(f.description,small,brush,new RectangleF(x+99,y+56,188,60),format);
            }
            if(active)using(var pen=new Pen(mint,3))g.DrawLine(pen,x+99,y+119,x+274,y+119);
        }
    }
    static string PreviewName(int i){return i==0?"Studio":Path.GetFileName(skins[i].folder);}
    static void SkinGallery(){
        using(var sheet=new Bitmap(1656,18+348*((Math.Min(12,skins.Count)+2)/3)))
        using(var g=Graphics.FromImage(sheet))
        using(var font=Typefaces.Screen(27)){
            g.Clear(RGB(0x10151D));g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            for(int i=0;i<Math.Min(12,skins.Count);i++){
                int x=18+i%3*546,y=18+i/3*348;
                using(var pic=new Bitmap(FileAt(PreviewName(i)+".png"))){
                    g.DrawImage(pic,new Rectangle(x,y,528,260));
                    using(var bar=new SolidBrush(RGB(i==0?0x2CF8CE:skins[i].led)))g.FillRectangle(bar,x,y+279,5,28);
                    g.DrawString(skins[i].name,font,Brushes.White,x+14,y+272);
                }
            }
            sheet.Save(FileAt("SkinGallery.png"),System.Drawing.Imaging.ImageFormat.Png);
        }
    }
}
