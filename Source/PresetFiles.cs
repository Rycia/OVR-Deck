using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Xml.Linq;

partial class Deck {
    static partial class Midi {
        const int FirstFile=8;
        static string folder;
        static readonly string[] originalNames={"Mixxx","Ableton Live","rekordbox","djay Pro","Resolume","Custom","Custom 2","Custom 3"};
        static string[] names=originalNames;
        static string[] filenames=new string[FirstFile];
        static string Short(int id){return id==None?"None":names[id].Length>16?names[id].Substring(0,15)+"…":names[id];}
        static bool Custom(int id){return id>=FirstCustom&&id<FirstFile;}
        static string Hint(int id){
            return id<FirstFile?tips[Math.Min(id,FirstCustom)]:"File: "+filenames[id].Substring(0,Math.Min(62,filenames[id].Length));
        }
        static string Key(Part p){
            return (p.ch==5?"Master.":"Deck"+p.ch+".")+
                (p.code>=48?"HotCue"+(p.code-47):p.code==21?"Crossfader":p.label.Replace(" ","").Replace("/",""));
        }
        static string Template(int id){
            var s=new StringBuilder();
            s.AppendLine("# OVR Deck MIDI preset. Save as a new UTF-8 .ini file in Presets/Midi.");
            s.AppendLine("# The filename is the profile name. Choose MIDI > Reload files, then select the profile.");
            s.AppendLine("# Format: control = Note/CC, channel (1-16), number (0-127) or Off.");
            s.AppendLine("# Notes are for buttons only. Jog CC uses signed 7-bit relative values.");
            s.AppendLine("# Base must come first. Options: Off, Mixxx, Ableton Live, rekordbox, djay Pro, Resolume.");
            s.AppendLine("# Omit bindings to inherit the base. Deck numbers count players using this file.");
            s.AppendLine("# MIDI Learn in the host is still needed. File presets do not read LEDs.");
            s.AppendLine("Base = Off");
            foreach(var p in booth.all.OrderBy(t=>t.ch).ThenBy(t=>t.code)){
                int v=maps[id][p.Message(0)];
                s.AppendLine(Key(p)+" = "+(v<0?"Off":((v&240)==144?"Note":"CC")+", "+((v&15)+1)+", "+(v>>8)));
            }
            return s.ToString();
        }
        static Dictionary<int,int> ParseFile(string file,bool factory=false){
            if(new FileInfo(file).Length>65536)throw new FormatException("Limit 64 KiB");
            var keys=booth.all.ToDictionary(Key,StringComparer.OrdinalIgnoreCase);
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<int,int> result=null;
            int line=0;
            foreach(string text in File.ReadLines(file,new UTF8Encoding(false,true))){
                line++;
                string row=text.Split('#',';')[0].Trim();
                if(row=="")continue;
                var pair=row.Split('=');
                string key=pair[0].Trim();
                if(pair.Length!=2||!seen.Add(key))throw new FormatException("Invalid or duplicate key at line "+line);
                string val=pair[1].Trim();
                if(result==null){
                    if(!key.Equals("Base",StringComparison.OrdinalIgnoreCase))throw new FormatException("Start with Base = Off or a factory preset");
                    int id=Array.FindIndex(originalNames,n=>n.Equals(val,StringComparison.OrdinalIgnoreCase));
                    if(val.Equals("Off",StringComparison.OrdinalIgnoreCase))result=keys.Values.ToDictionary(p=>p.Message(0),p=>-1);
                    else if(factory)throw new FormatException("Built-in presets require Base = Off");
                    else if(id>=0&&id<FirstCustom)result=new Dictionary<int,int>(maps[id]);
                    else throw new FormatException("Unknown base at line "+line);
                    continue;
                }
                Part part;
                if(!keys.TryGetValue(key,out part))throw new FormatException("Unknown control at line "+line);
                int address=-1;
                if(!val.Equals("Off",StringComparison.OrdinalIgnoreCase)){
                    var pieces=val.ToUpperInvariant().Split(',').Select(t=>t.Trim()).ToArray();
                    int ch,num;
                    if(pieces.Length!=3||!(pieces[0]=="CC"||pieces[0]=="NOTE"&&part.kind==Motion.Key)||
                        !int.TryParse(pieces[1],out ch)||ch<1||ch>16||!int.TryParse(pieces[2],out num)||num<0||num>127)
                        throw new FormatException("Invalid type, channel or number at line "+line);
                    address=(pieces[0]=="CC"?176:144)|(ch-1)|(num<<8);
                }
                result[part.Message(0)]=address;
            }
            if(result==null)throw new FormatException("Missing Base");
            return result;
        }
        static string FactoryText(int id){
            string header="# "+originalNames[id]+" - OVR Deck built-in MIDI output. Keep Base = Off.\n"+
                "# Edit the entries below, then use Reload + close ports in the MIDI tab.\n"+
                "# Remove this file to restore the default mapping on the next reload.\n"+
                (id==0?"# The bundled Mixxx XML expects default addresses. LED returns stay fixed.\n":"");
            string text=Template(id);
            return header.Replace("\n",Environment.NewLine)+text.Substring(text.IndexOf("# Format:",StringComparison.Ordinal))
                .Replace("Base must come first. Options: Off, Mixxx, Ableton Live, rekordbox, djay Pro, Resolume.","Missing controls are disabled.")
                .Replace("Omit bindings to inherit the base. ","")
                .Replace(" MIDI Learn in the host is still needed. File presets do not read LEDs."," These addresses must match the host mapping.");
        }
        static void LoadFiles(XElement root){
            var list=originalNames.ToList();
            var files=new List<string>(new string[FirstFile]);
            var bindings=maps.Take(FirstFile).ToList();
            int errors=0;
            try{
                Directory.CreateDirectory(folder);
                string example=Path.Combine(folder,"Template.ini.txt");
                if(!File.Exists(example))File.WriteAllText(example,Template(0));
                // Keep stable built-in slots for saved assignments and Mixxx return routing.
                // Read these before user files so Base inherits the current on-disk bindings.
                for(int i=0;i<FirstCustom;i++){
                    string path=Path.Combine(folder,originalNames[i]+".ini");
                    try{
                        if(!File.Exists(path)){
                            using(var writer=new StreamWriter(new FileStream(path,FileMode.CreateNew),new UTF8Encoding(false)))
                                writer.Write(FactoryText(i));
                        }
                        maps[i]=bindings[i]=ParseFile(path,true);
                    }catch(Exception e){
                        maps[i]=bindings[i]=physical.Keys.ToDictionary(k=>k,k=>-1);
                        errors++;Console.WriteLine(originalNames[i]+".ini disabled: "+e.Message);
                    }
                }
                foreach(string file in Directory.GetFiles(folder,"*.ini").OrderBy(x=>x,StringComparer.OrdinalIgnoreCase)){
                    if(!Path.GetExtension(file).Equals(".ini",StringComparison.OrdinalIgnoreCase))continue;
                    try{
                        string name=Path.GetFileNameWithoutExtension(file);
                        if(originalNames.Take(FirstCustom).Contains(name,StringComparer.OrdinalIgnoreCase))continue;
                        if(list.Contains(name,StringComparer.OrdinalIgnoreCase))throw new FormatException("Reserved profile name");
                        var map=ParseFile(file);
                        files.Add(Path.GetFileName(file));list.Add(name);bindings.Add(map);
                    }catch(Exception e){errors++;Console.WriteLine(Path.GetFileName(file)+": "+e.Message);}
                }
            }catch(Exception e){errors++;Console.WriteLine(e.Message);}
            int count=list.Count-FirstFile;
            if(root!=null)foreach(var route in root.Elements("file")){
                int slot=(int)route.Attribute("slot");
                string name=(string)route.Attribute("name");
                if(slot<0||slot>=routing.Length||String.IsNullOrWhiteSpace(name))continue;
                int index=files.FindIndex(x=>String.Equals(x,name,StringComparison.OrdinalIgnoreCase));
                if(index<0){
                    index=list.Count;files.Add(name);list.Add("Missing: "+name);
                    bindings.Add(physical.Keys.ToDictionary(k=>k,k=>-1));
                    errors++;Console.WriteLine("Disabled missing or invalid preset "+name);
                }
                routing[slot]=index;
            }
            names=list.ToArray();filenames=files.ToArray();maps=bindings.ToArray();
            outputs=new IntPtr[names.Length];choices=new string[names.Length];
            info=(count+FirstCustom)+" file preset(s). "+(errors==0?"Select and connect a port.":errors+" errors. Check Console.");
        }
        public static void StartProfiles(string path,string dir){
            Init(path);folder=dir;
            XElement root=null;
            if(File.Exists(path))try{root=XElement.Load(path);}catch(Exception e){Console.WriteLine(e.Message);}
            LoadFiles(root);
        }
        public static void FileAction(int id){
            if(probe||folder==null||(id==120&&Active==None))return;
            try{
                Directory.CreateDirectory(folder);
                if(id==118){Process.Start("explorer.exe","\""+folder+"\"");return;}
                if(id==119){
                    int old=module;
                    booth.Cancel();Close(0);Close(1);lastPacket=-1;
                    StartProfiles(config,folder);module=old;
                    info="Ports closed. "+info;return;
                }
                string file=Path.Combine(folder,"Copy "+DateTime.Now.ToString("MMdd-HHmmss")+".ini");
                using(var stream=new StreamWriter(new FileStream(file,FileMode.CreateNew),new UTF8Encoding(false)))stream.Write(Template(Active));
                info="Saved "+Path.GetFileName(file)+". Rename and reload to use it.";
            }catch(Exception e){info="File operation failed. Check Console.";Console.WriteLine(e.Message);}
        }
        static void VerifyFiles(string path){
            string dir=Path.Combine(Path.GetDirectoryName(path),Guid.NewGuid().ToString());
            Directory.CreateDirectory(dir);
            string example=Path.Combine(dir,"Show.ini"),other=Path.Combine(dir,"Alternate.ini");
            File.WriteAllText(example,"Base = Ableton Live\nDeck1.PLAY = Note, 7, 109\nDeck2.PLAY = Off");
            StartProfiles(path,dir);Change(FirstFile);module=1;Change(FirstFile);
            if(names.Length!=FirstFile+1)throw new Exception("Duplicate factory presets");
            string live=Path.Combine(dir,"Ableton Live.ini");
            File.WriteAllText(live,"Base = Off\nDeck1.CUE = Note, 4, 117");
            File.WriteAllText(other,Template(0));
            StartProfiles(path,dir);
            if(maps[1][0x2990]!=0x7593||maps[Active][0x2990]!=0x7593||maps[1][0x2490]!=-1)
                throw new Exception("Built-in edit or inherited binding lost");
            if(Active!=FirstFile+1||Map(physical[0x2490])!=0x6d96||Map(physical[0x2491])!=-1||
                maps[FirstFile].Any(t=>maps[0][t.Key]!=t.Value))throw new Exception("File routing failed");
            File.WriteAllText(example,"Base = Off\nDeck1.PLAY = CC,17,200");
            StartProfiles(path,dir);
            if(Map(physical[0x2490])!=-1||!names[Active].StartsWith("Missing"))throw new Exception("Invalid profile fallback");
            foreach(string name in originalNames.Take(FirstCustom))File.Delete(Path.Combine(dir,name+".ini"));
            File.Delete(example);File.Delete(other);File.Delete(Path.Combine(dir,"Template.ini.txt"));Directory.Delete(dir);
            File.Delete(path);Init(null);folder=null;
            Console.WriteLine("File import, full template roundtrip, reorder and invalid profile checks passed.");
        }
    }
}
