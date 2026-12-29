using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Collections.Generic;
using System.Drawing;
using System.Xml.Linq;
using Forms=System.Windows.Forms;
using Valve.VR;
partial class Deck {
    partial class LocalPlayer {
        static string config;
        static List<string> roots=new List<string>();
        static List<string> excluded=new List<string>();
        static bool exclusions;
        static List<string> FolderList {get{return exclusions?excluded:roots;}}
        static List<string> tracks=new List<string>();
        List<string> matches=new List<string>();
        string query="";
        static string notice="Add a folder to start.";
        int selection;
        static readonly string bundled=Path.GetFullPath(FileAt("Music"));
        static bool useMusic=true;
        static int rootPage;
        static bool scanning;
        bool screenDirty=true;
        static volatile bool picking;
        static readonly System.Collections.Concurrent.ConcurrentQueue<Action> pending=new System.Collections.Concurrent.ConcurrentQueue<Action>();
        public bool enabled;
        string Selected {get{return selection>=0&&selection<matches.Count?matches[selection]:null;}}
        static void Change(){alignDirty=dirty=true;foreach(var p in players)p.screenDirty=true;}
        static void Post(Action work){pending.Enqueue(work);}
        static readonly StringComparer cmp=StringComparer.OrdinalIgnoreCase;
        static int scanVersion;
        public static void Start(string directory){
            config=Path.Combine(directory,"Library.xml");
            PlayerA.enabled=PlayerB.enabled=true;
            XElement saved=null;Plan layout=new Plan();
            RefreshOutputs();
            try{
                if(File.Exists(config)){
                    var doc=saved=XElement.Load(config);
                    try{layout=Plan.Read(doc.Element("modules"));}catch(Exception){Console.WriteLine("Invalid modules. Using Beginner.");}
                    PlayerA.enabled=doc.Attribute("internalB")==null||((bool?)doc.Attribute("internal")??true);
                    PlayerB.enabled=(bool?)doc.Attribute("internalB")??true;
                    stream=(string)doc.Attribute("stream")??"";
                    headphones=(string)doc.Attribute("phones")??"";
                    split=(bool?)doc.Attribute("split")??false;
                    foreach(var p in players){
                        p.AssignEar((int?)doc.Attribute("ear"+p.letter)??p.ear);
                        p.keyLock=(bool?)doc.Attribute("keyLock"+p.letter)??false;
                        p.roomy=(bool?)doc.Attribute("roomy"+p.letter)??false;
                        p.snap=(bool?)doc.Attribute("snap"+p.letter)??false;
                    }
                    ReadHot(doc);ReadPreparation(doc);
                    foreach(var e in doc.Elements("grid")){
                        anchors[e.Value]=(double)e.Attribute("seconds");
                        int meter;
                        if(int.TryParse((string)e.Attribute("beats"),out meter)&&meter>=2&&meter<=7)meters[e.Value]=meter;
                    }
                    float blend=(float?)doc.Attribute("cueMix")??.5f;
                    cueMix=blend>=0&&blend<=1?blend:.5f;
                    float level=(float?)doc.Attribute("monitorLevel")??.25f;
                    phonesLevel=level>=0&&level<=1?level:.25f;
                    PlayerA.endpoint=(string)doc.Attribute("outputA")??"";
                    PlayerB.endpoint=(string)doc.Attribute("outputB")??"";
                    foreach(var e in doc.Elements("tempo"))tempos[e.Value]=(double)e.Attribute("bpm");
                    useMusic=(bool?)doc.Attribute("music")??true;
                    roots=ReadFolders(doc,"folder");
                    excluded=ReadFolders(doc,"exclude");
                    foreach(var e in doc.Elements("cue"))cues[e.Value]=(double)e.Attribute("seconds");
                }
            }catch(Exception ex){notice="Could not read Library.xml";Console.WriteLine(ex.Message);config=null;}
            if(useMusic&&Directory.Exists(bundled)&&!roots.Contains(bundled,cmp))roots.Insert(0,bundled);
            try{Configure(layout,saved);}
            catch(FormatException ex){Console.WriteLine("Invalid deck preferences. "+ex.Message);Configure(layout);}
            if(roots.Count>0)Scan();
        }
        static bool AllowedPath(string path){
            return !String.IsNullOrWhiteSpace(path)&&path.Length>=3&&Char.IsLetter(path[0])&&path[1]==':'&&path[2]=='\\';
        }
        static void Save(){
            if(config==null)return;
            try{
                var doc=new XElement("library",new XAttribute("music",useMusic),new XAttribute("internal",PlayerA.enabled),new XAttribute("internalB",PlayerB.enabled),
                    new XAttribute("stream",stream),new XAttribute("phones",headphones),
                    new XAttribute("split",split),new XAttribute("monitorLevel",phonesLevel),new XAttribute("cueMix",cueMix),
                    players.Select(p=>new XAttribute("output"+p.letter,p.endpoint)),Rack.plan.Xml(),
                    players.Select(p=>new XAttribute("ear"+p.letter,p.ear)),
                    players.Select(p=>new XAttribute("keyLock"+p.letter,p.keyLock)),
                    players.Select(p=>new XAttribute("roomy"+p.letter,p.roomy)),
                    players.Select(p=>new XAttribute("snap"+p.letter,p.snap)),
                    WriteHot(),WriteList("queue",upcoming),WriteList("history",history),
                    anchors.Select(t=>new XElement("grid",new XAttribute("seconds",t.Value),new XAttribute("beats",MeterFor(t.Key)),t.Key)),
                    tempos.Select(t=>new XElement("tempo",new XAttribute("bpm",t.Value),t.Key)),
                    excluded.Select(r=>new XElement("exclude",r)),roots.Where(r=>!cmp.Equals(r,bundled)).Select(r=>new XElement("folder",r)),cues.Select(c=>new XElement("cue",new XAttribute("seconds",c.Value),c.Key)));
                doc.Save(config+".tmp");
                if(File.Exists(config))File.Replace(config+".tmp",config,null);else File.Move(config+".tmp",config);
            }catch(Exception ex){Console.WriteLine(ex.Message);notice="Library settings could not be saved.";}
        }
        static string NormalFolder(string path){
            string full=Path.GetFullPath(path);
            return full.Length>3?full.TrimEnd('\\'):full;
        }
        static List<string> ReadFolders(XElement doc,string key){
            return doc.Elements(key).Select(e=>e.Value).Where(AllowedPath).Select(NormalFolder).Distinct(cmp).ToList();
        }
        static void AddRoot(string path){
            try{
                path=NormalFolder(path);
                if(!AllowedPath(path)||new DriveInfo(Path.GetPathRoot(path)).DriveType==DriveType.Network){
                    notice="Choose a local drive folder.";Change();return;
                }
            }catch(Exception){notice="Drive unavailable.";Change();return;}
            var folders=FolderList;
            if(!exclusions&&cmp.Equals(path,bundled))useMusic=true;
            if(!folders.Contains(path,cmp)){folders.Add(path);Save();}
            rootPage=folders.FindIndex(p=>cmp.Equals(path,p))/2;
            Scan();
        }
        static bool Skip(string path){
            return ((int)File.GetAttributes(path)&(0x400|0x1000|0x40000|0x400000))!=0;
        }
        void Filter(string text,bool submit=false){
            var keep=Selected;
            if(text!=query)restoreSelection=null;
            string previousQuery=query;query=text.Trim();
            if(submit||query!=previousQuery||search.error!=null)
                search=new TrackQuery(query,TempoReference());
            matches=Unfiltered?tracks:tracks.Where(p=>Matches(catalog[p])).ToList();
            selection=Math.Max(0,matches.IndexOf(keep));Change();
        }
        void Move(int delta){restoreSelection=null;selection=Math.Max(0,Math.Min(matches.Count-1,selection+delta));Change();}
        void Desktop(bool folder){
            if(picking)return;
            picking=true;
            var initial=query;
            var t=new Thread(delegate(){
                try{
                    if(folder){
                        using(var dlg=new Forms.FolderBrowserDialog{Description=exclusions?"Exclude a folder and its subfolders":"Choose a local music folder for OVR Deck",ShowNewFolderButton=false}){
                            if(dlg.ShowDialog()==Forms.DialogResult.OK){string result=dlg.SelectedPath;Post(()=>AddRoot(result));}
                        }
                    }else{
                        using(var form=new Forms.Form{Text="OVR Deck   /   Search",ClientSize=new Size(500,95),StartPosition=Forms.FormStartPosition.CenterScreen}){
                            var field=new Forms.TextBox{Text=initial,Left=15,Top=15,Width=465,MaxLength=128};
                            var ok=new Forms.Button{Text="Search",Top=50,Left=375,Width=105,DialogResult=Forms.DialogResult.OK};
                            form.Controls.Add(field);form.Controls.Add(ok);form.AcceptButton=ok;
                            if(form.ShowDialog()==Forms.DialogResult.OK){var result=field.Text;Post(()=>Filter(result,true));}
                        }
                    }
                }catch(Exception ex){Post(()=>notice="Desktop dialog failed. "+ex.Message);}
                finally{Post(delegate{picking=false;Change();});}
            });
            t.IsBackground=true;t.SetApartmentState(ApartmentState.STA);t.Start();Change();
        }
        bool keyboard;
        public void KeyEvent(EVREventType ev){
            if(!keyboard)return;
            if(ev==EVREventType.VREvent_KeyboardDone){
                var buf=new System.Text.StringBuilder(1024);
                overlay.GetKeyboardText(buf,1024);Filter(buf.ToString(),true);keyboard=false;
            }
            if(ev==EVREventType.VREvent_KeyboardClosed)keyboard=false;
        }
        static bool choosing,listing;
        static int listVersion,firstFolder;
        static string parentDir;
        static string[] entries=new string[0];
        static string pickerMessage="";
        static void Folders(string folder){
            choosing=true;listing=true;firstFolder=0;
            int version=Interlocked.Increment(ref listVersion);
            entries=new string[0];parentDir=folder;pickerMessage="Opening...";
            Change();
            ThreadPool.QueueUserWorkItem(delegate{
                string[] options=new string[0];
                string state="";
                try{
                    var list=new List<string>();
                    if(folder==null){
                        foreach(var d in DriveInfo.GetDrives())
                            if(d.DriveType==DriveType.Fixed||d.DriveType==DriveType.Removable)list.Add(d.Name);
                    }else{
                        foreach(string s in Directory.EnumerateDirectories(folder)){
                            if(version!=Volatile.Read(ref listVersion))return;
                            try{
                                if(!Skip(s)&&(File.GetAttributes(s)&(FileAttributes.Hidden|FileAttributes.System))==0)list.Add(s);
                            }catch(IOException){}catch(UnauthorizedAccessException){}
                        }
                    }
                    options=list.OrderBy(s=>s,cmp).ToArray();
                    state=options.Length==0?"No subfolders":options.Length+" folders";
                }catch(Exception){state="Cannot open folder. Check access or drive.";}
                Post(delegate{
                    if(version!=listVersion)return;
                    entries=options;pickerMessage=state;listing=false;Change();
                });
            });
        }
        static void FolderAction(int id){
            if(id==321||id==322&&parentDir!=null&&!listing){
                choosing=false;Interlocked.Increment(ref listVersion);
                if(id==322)AddRoot(parentDir);
                Change();return;
            }
            if(id==323&&parentDir!=null){
                var up=Directory.GetParent(parentDir);Folders(up==null?null:up.FullName);
            }
            if(id==324)firstFolder=Math.Max(0,firstFolder-6);
            if(id==325&&firstFolder+6<entries.Length)firstFolder+=6;
            int index=firstFolder+id-330;
            if(id>=330&&index<entries.Length)Folders(entries[index]);
            Change();
        }
        static void FolderPaint(Graphics g){
            Fit(g,parentDir??"This PC   /   Local drives",42,112,955,68,25,Color.White);
            if(parentDir!=null)Button(g,323,1027,114,207,"Up one level");
            for(int i=0;i<6&&firstFolder+i<entries.Length;i++){
                string path=entries[firstFolder+i];
                Button(g,330+i,43,195+73*i,1190,parentDir==null?path:Path.GetFileName(path));
            }
            Button(g,324,44,642,110,"<");Button(g,325,167,642,110,">");
            Fit(g,pickerMessage,302,641,426,65,21,dim);
            Button(g,321,736,642,173,"Cancel");
            if(parentDir!=null&&!listing)Button(g,322,923,642,310,exclusions?"Exclude this folder":"Select this folder",true);
            Text(g,exclusions?"Exclude this folder and all subfolders from every scan. Files stay on disk.":"Select a folder to include its subfolders. Music files stay where they are.",44,734,22,dim);
        }
        public void LibraryClick(int id){
            if(picking)return;
            if(id==313||id==337){Inspect();return;}
            if(id==328){inspection=null;Change();return;}
            if(id==329){RetryTrack();return;}
            if(id==336){exclusions=!exclusions;rootPage=0;Change();return;}
            if(id==351){CycleKey();return;}
            if(id==349||id==350){CycleFilter(id==349);return;}
            if(id>=339&&id<=348){AudioClick(id);return;}
            if(choosing){FolderAction(id);return;}
            if(id==317||id==318||id>=352&&id<=355){current=Rack.Custom?Rack.deck[id<=318?id-316:id-349]:id==317?PlayerA:PlayerB;Change();return;}
            if(id==319){RefreshOutputs();return;}
            if(id==326||id==327){SwitchOutput(id==326?-1:1);return;}
            if(id==320){Folders(null);return;}
            if(id==300){
                if(channel>2)return;
                if(playing||loading){notice="Pause Deck "+letter+" and wait for loading to finish.";return;}
                booth.Cancel();enabled=!enabled;
                if(enabled)Activate();else Deactivate();
                RefreshMix();Midi.RefreshPlayerLamps();
                Save();
            }
            if(id==301)Desktop(true);
            if(id==302&&!scanning)Scan();
            var folders=FolderList;
            if(id==303)rootPage=Math.Max(0,rootPage-1);
            if(id==304&&2*rootPage+2<folders.Count)rootPage++;
            if(id==305||id==306){
                int k=2*rootPage+id-305;
                if(k<folders.Count){if(!exclusions&&cmp.Equals(folders[k],bundled))useMusic=false;folders.RemoveAt(k);rootPage=Math.Min(rootPage,Math.Max(0,(folders.Count-1)/2));Save();Scan();}
            }
            if(id==307){
                keyboard=overlay!=null&&overlay.ShowKeyboardForOverlay(panel,0,0,0,"Search local tracks",128,query,0)==0;
                if(!keyboard)notice="SteamVR keyboard unavailable. Use PC search.";
            }
            if(id==308)Desktop(false);
            if(id==309){genreIndex=rangeIndex=keyMode=0;Filter("");}
            if(id==310)Move(-1);
            if(id==311)Move(1);
            if(id==312&&enabled)Load();

            if(id==314&&enabled)Cue();
            if(id==315)Move(-10);
            if(id==316)Move(10);
            Change();
        }
        public static void Fit(Graphics g,string s,int x,int y,int w,int h,int size,Color tint){
            using(var font=Typefaces.Screen(size,g.VisibleClipBounds.Width>801))
            using(var brush=new SolidBrush(tint))
            using(var f=new StringFormat{LineAlignment=StringAlignment.Center,Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap})
                g.DrawString(s,font,brush,new Rectangle(x,y,w,h),f);
        }
        public void LibraryPaint(Graphics g){
            panelScroll=false;
            if(audioPage){AudioPaint(g);return;}
            if(choosing){FolderPaint(g);return;}
            if(Rack.Custom){
                for(int i=0;i<players.Count;i++){var t=players[i];Button(g,t.channel<=2?316+t.channel:349+t.channel,41+63*i,115,57,t.letter,t==this);}
            }else{Button(g,317,41,115,100,"A",channel==1);Button(g,318,150,115,100,"B",channel==2);}
            if(channel>2)Text(g,"Internal",461,130,23,mint,true);
            else Button(g,300,Rack.Custom?426:265,115,Rack.Custom?184:345,Rack.Custom?(enabled?"Internal":"MIDI"):"Deck "+letter+(enabled?"   /   Internal":"   /   MIDI"),enabled);
            Button(g,339,1046,713,190,"Audio");
            if(!enabled){
                Text(g,"MIDI controller only",50,260,35,mint,true);
                Text(g,"Choose a profile and port in MIDI. This deck sends no local audio.",50,332,25,Color.White);
                Text(g,"Select Deck "+letter+" / MIDI above to switch back to the internal player.",50,395,23,dim);
                return;
            }
            var problem=Problem;
            if(problem!=null){
                Fit(g,"TRACK   /   "+problem.unavailable.ToUpperInvariant(),48,213,1170,62,29,Color.Orange);
                Marquee(g,problem.path,48,296,1170,66,24,Color.White,true);
                Marquee(g,problem.Reason,48,388,1170,68,24,Color.White,true);
                Fit(g,"Restore access or repair the file. Retry checks just this track and leaves playback alone.",48,483,1170,66,23,dim);
                Button(g,328,48,613,275,"Back");
                if(retrying==null)Button(g,329,366,613,392,"Retry track",true);
                else Fit(g,retrying==problem?"Checking track...":"Retry busy",366,613,392,66,24,mint);
                return;
            }
            var folders=FolderList;
            Button(g,320,625,115,202,exclusions?"+ Exclude":"+ Add folder",true);
            Button(g,301,840,115,211,"PC browser");
            Button(g,302,1063,115,174,scanning?"Scanning...":"Rescan");
            for(int i=0;i<2;i++){
                int k=rootPage*2+i,y=194+73*i;
                Tile(g,new Rectangle(40,y,1196,68),card,9);
                if(k>=folders.Count){if(k==0)Text(g,exclusions?"Choose + Exclude or PC browser to skip a folder and all subfolders.":"Add a music folder here or browse on your desktop.",58,y+17,23,dim);continue;}
                Fit(g,folders[k],56,y,970,64,23,Color.White);
                Button(g,305+i,1038,y+1,195,exclusions?"Restore":"Remove");
            }
            Button(g,303,41,345,94,"<");Button(g,304,148,345,94,">");
            Button(g,336,254,345,242,exclusions?"Exclusions ✓":"Exclusions",exclusions);
            Fit(g,picking?"Complete the dialog on your Windows desktop.":(exclusions?"Excluded":"Folders")+"  "+(rootPage+1)+" / "+Math.Max(1,(folders.Count+1)/2)+"    ·    "+notice,514,345,718,66,21,mint);
            Button(g,307,41,429,181,"VR search");Button(g,308,234,429,181,"PC search");
            Button(g,349,427,429,205,GenreLabel(),genreIndex!=0);
            Button(g,350,644,429,210,RangeLabel(),rangeIndex!=0);
            Button(g,351,866,429,200,KeyLabel(),keyMode!=0);
            Button(g,309,1078,429,158,"Clear");
            Button(g,315,41,514,100,"−10");Button(g,310,154,514,96,"<");
            Button(g,311,1027,514,96,">");Button(g,316,1136,514,100,"+10");
            Song selected=Selected!=null&&catalog.ContainsKey(Selected)?catalog[Selected]:null;
            bool blocked=selected!=null&&selected.unavailable!=null;
            if(blocked){
                Marquee(g,(selection+1)+" / "+matches.Count+"    "+(selected.trackName??selected.title),265,504,740,46,22,mutedTrack,true);
                Fit(g,selected.unavailable+"  /  Click for details",265,548,740,36,20,mutedTrack);
                targets[313]=new Rectangle(265,504,740,80);
            }else if(selected!=null){
                Marquee(g,(selection+1)+" / "+matches.Count+"    "+(selected.trackName??selected.title),265,504,592,46,22,Color.White,true);
                Fit(g,BpmLabel(selected)+" BPM",870,504,151,46,21,mint);
                Fit(g,Artist(selected)+"   /   "+Genre(selected),265,548,555,36,19,dim);
                Fit(g,"Key  "+KeyText(selected,true),831,548,184,36,20,Color.Gold);
            }else Fit(g,search.error??"No matching tracks",265,514,748,66,24,Color.White);
            Marquee(g,(query==""?"":"Search   "+query+"    /    ")+(Selected??(roots.Count==0?"Choose a local music folder.":"No matching tracks")),44,580,1190,45,19,dim,true);
            {
                if(blocked)Button(g,337,41,639,279,"Details");
                else Button(g,312,41,639,279,loading?"Loading...":"Load "+letter);
                Fit(g,playing?"Playing":"Paused",356,639,184,66,24,playing?mint:dim);
                Button(g,314,550,639,160,"Cue");
                Marquee(g,Title,726,637,375,68,21,mint,true);
                if(song!=null)Fit(g,DisplayTempo()+" BPM",1110,637,132,68,20,Color.White);
            }
            if(enabled){
                Fit(g,"Output "+letter,44,713,147,66,23,mint);
                Button(g,326,195,713,93,"<");Button(g,327,941,713,93,">");
                Fit(g,OutputLabel(),302,713,624,66,21,Color.White);

            }else Text(g,"Controller only. Choose a profile and a MIDI port on the MIDI tab.",45,736,21,dim);
        }
    }
}
