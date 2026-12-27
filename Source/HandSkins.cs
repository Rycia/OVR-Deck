using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;

partial class Deck {
    sealed class HandStyle {
        public string name,description,mesh,texture;
        public int id,color;
        public static HandStyle Read(string folder){
            string key=Path.GetFileName(folder);
            var skin=new HandStyle();
            string path=Path.Combine(folder,key+".json");
            if((File.GetAttributes(folder)&FileAttributes.ReparsePoint)!=0||
                (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0||new FileInfo(path).Length>8192)
                throw new InvalidDataException("Invalid hand folder or manifest");
            var map=new JavaScriptSerializer{MaxJsonLength=8192,RecursionLimit=5}.DeserializeObject(File.ReadAllText(path)) as Dictionary<string,object>;
            if(map==null||!Object.Equals(map["version"],1)||map.Keys.Except(new[]{"version","name","description","mesh","color","texture"}).Any())
                throw new InvalidDataException("Expected hand preset version 1");
            skin.name=(string)map["name"];skin.description=(string)map["description"];
            if(String.IsNullOrWhiteSpace(skin.name)||skin.name.Length>32||skin.description.Length>76||
                skin.name.Any(Char.IsControl)||skin.description.Any(Char.IsControl))throw new InvalidDataException("Invalid hand label");
            string rgb=(string)map["color"];
            if(rgb.Length!=7||rgb[0]!='#'||!rgb.Skip(1).All(Uri.IsHexDigit))throw new InvalidDataException("Expected #RRGGBB");
            skin.color=Convert.ToInt32(rgb.Substring(1),16);
            Func<string,string,string> local=(field,ext)=>{
                string file=(string)map[field];
                if(String.IsNullOrWhiteSpace(file)||file.IndexOfAny(Path.GetInvalidFileNameChars())>=0||!file.EndsWith(ext,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Invalid hand asset "+field);
                string asset=Path.Combine(folder,file);
                if((File.GetAttributes(asset)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Linked asset");
                return asset;
            };
            skin.mesh=local("mesh",".ovrh");
            if(map.ContainsKey("texture"))skin.texture=local("texture",".png");
            uint hash=2166136261;
            foreach(char c in key.ToUpperInvariant())hash=unchecked((hash^c)*16777619);
            skin.id=(int)(hash&0x3fffffff)+2;
            return skin;
        }
    }
    static readonly List<HandStyle> handStyles=new List<HandStyle>();
    static int handPageStart;
    static void DiscoverHands(bool offline){
        handStyles.Add(new HandStyle{name="Facet",description="Original mechanical hands",id=1});
        string local=FileAt(@"Presets\Hands");
        try{
            var skeleton=HandStyle.Read(Path.Combine(local,"Skeleton"));
            skeleton.id=0;handStyles.Insert(0,skeleton);
        }catch(Exception e){Console.WriteLine("Skeleton unavailable, using Facet. "+e.Message);}
        var roots=new List<string>{local};
        if(!offline||Array.IndexOf(Environment.GetCommandLineArgs(),"--local-hands")>=0)
            roots.Add(Path.GetFullPath(FileAt(@"..\..\Presets\Hands")));
        foreach(string root in roots)try{
            if(!Directory.Exists(root))continue;
            foreach(string dir in Directory.GetDirectories(root).OrderBy(x=>x,StringComparer.OrdinalIgnoreCase)){
                if(String.Equals(Path.GetFileName(dir),"Skeleton",StringComparison.OrdinalIgnoreCase))continue;
                try{
                    var f=HandStyle.Read(dir);
                    if(!handStyles.Any(h=>h.id==f.id))handStyles.Add(f);
                }catch(Exception e){Console.WriteLine("Skipping hand preset "+dir+" / "+e.Message);}
            }
        }catch(Exception e){Console.WriteLine("Hand presets unavailable. "+e.Message);}
    }
    static int HandIndex(int[] a){return a.Length<38?0:Math.Max(0,handStyles.FindIndex(h=>h.id==a[37]));}
    static void HandPicker(Graphics g){
        Text(g,"HAND SKINS",48,210,18,dim,true);
        Text(g,"Choose a pair to preview it here.",48,239,25,mint,true);
        if(handStyles.Count>6){
            Button(g,187,1040,206,86,"<");Button(g,188,1140,206,86,">");
        }
        for(int k=0;k<6&&k+handPageStart<handStyles.Count;k++){
            int index=k+handPageStart,x=40+(k%2)*608,y=290+(k/2)*140;
            var style=handStyles[index];
            var area=new Rectangle(x,y,590,124);
            targets.Add(1000000+index,area);
            Tile(g,area,index==draft.handSkin?Color.FromArgb(24,57,58):card,9,hover==1000000+index);
            using(var brush=new SolidBrush(RGB(style.mesh==null?0x4ACEFF:style.color)))g.FillEllipse(brush,x+20,y+24,23,23);
            Text(g,style.name,x+56,y+13,25,index==draft.handSkin?mint:Color.White,true);
            using(var font=new Font("Segoe UI",18,GraphicsUnit.Pixel))
            using(var brush=new SolidBrush(dim))g.DrawString(style.description,font,brush,new RectangleF(x+22,y+57,548,60));
        }
        Text(g,"Add folders to Presets/Hands and restart to load them.",48,726,21,dim);
    }
    partial class Surface {
        [DllImport(DLL)] static extern int SetHandSkin(byte[] bytes,int size,int color,int textured);
        int appliedHand=-1;
        void BindHands(int index){
            var h=handStyles[index];
            try{
                byte[] bytes=null;
                if(h.mesh!=null){
                    if(new FileInfo(h.mesh).Length>6000000)throw new InvalidDataException("Oversized hand mesh");
                    bytes=File.ReadAllBytes(h.mesh);
                    if(bytes.Length<8)throw new InvalidDataException("Empty mesh");
                }
                if(h.texture!=null)using(var b=Finish.Read(h.texture,2048))UploadMap(b,33);
                else ClearSkinMap(33);
                Marshal.ThrowExceptionForHR(SetHandSkin(bytes,bytes==null?0:bytes.Length,h.color,h.texture==null?0:1));
                appliedHand=index;
            }catch(Exception e){
                Console.WriteLine("Failed to load hand skin "+h.name+" / "+e.Message);
                if(index!=0){settings.handSkin=draft.handSkin=0;BindHands(0);return;}
                SetHandSkin(null,0,0,0);appliedHand=settings.handSkin=draft.handSkin=handStyles.FindIndex(s=>s.id==1);
            }
        }
    }
}
