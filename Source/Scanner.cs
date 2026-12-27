using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
partial class Deck {
    partial class LocalPlayer {
        string[] words=new string[0];
        bool Unfiltered {get{return words.Length==0&&genreIndex==0&&rangeIndex==0&&keyMode==0;}}
        static readonly HashSet<string> extensions=new HashSet<string>(
            ".mp3 .wav .wave .flac .aif .aiff .aifc .m4a .m4b .aac .alac .mp4 .ogg .oga .opus .wma .asf .ape .wv .mpc .mp2 .mpa .ac3 .eac3 .dts .amr .au .snd .caf .mka .webm .mkv .mov .tta .spx .tak .w64 .dsf .dff .3gp .3g2 .m4v .avi .m4r .ofr .shn .a52 .ra .rm .flv .mpg .mpeg .m2ts .weba .adts".Split(' '),StringComparer.OrdinalIgnoreCase);
        static BlockingCollection<Action> updates;
        static long repaint;
        static void PumpScan(){
            if(!scanning)return;
            Action apply;
            var start=Stopwatch.GetTimestamp();
            for(int i=0;i<8&&scanning&&updates.TryTake(out apply);i++){
                apply();
                if(Stopwatch.GetTimestamp()-start>Stopwatch.Frequency/500)break;
            }
        }
        static void Scan(){
            var job=new ScanJob();
            job.id=Interlocked.Increment(ref scanVersion);
            job.sources=roots.ToArray();
            job.blocked=new HashSet<string>(excluded,cmp);
            job.cachePath=config==null?null:Path.ChangeExtension(config,"tags-v2");
            backgroundIndex=0;nextBackground=0;
            updates=job.queue;
            scanning=true;repaint=0;notice="Scanning folders...";
            tracks=new List<string>();catalog=new Dictionary<string,Song>(cmp);
            foreach(var p in players){
                p.restoreSelection=p.Selected??p.restoreSelection;
                p.Filter(p.query);
            }
            ThreadPool.QueueUserWorkItem(delegate{job.Run();});
        }
        string restoreSelection;
        sealed class ScanJob {
            public int id;
            public string[] sources;
            public HashSet<string> blocked;
            public string cachePath;
            public readonly BlockingCollection<Action> queue=new BlockingCollection<Action>(12);
            readonly Dictionary<string,Song> cached=new Dictionary<string,Song>(cmp);
            readonly HashSet<string> seen=new HashSet<string>(cmp);
            readonly List<Song> all=new List<Song>();
            readonly List<Song> winners=new List<Song>();
            readonly Dictionary<string,List<Cluster>> groups=new Dictionary<string,List<Cluster>>(cmp);
            readonly Dictionary<string,string> aliases=new Dictionary<string,string>(cmp);
            sealed class Cluster { public int position;public double min,max; }
            // Return the position to insert or replace. Do not bridge versions
            // whose extreme durations differ by more than three seconds.
            public int Accept(Song row){
                string key=row.Identity();
                if(key!=null){
                    List<Cluster> variants;
                    if(!groups.TryGetValue(key,out variants))groups[key]=variants=new List<Cluster>();
                    if(variants.Count!=0){
                        row.Probe();
                        foreach(var group in variants){
                            if(row.seconds<=0)break;
                            var old=winners[group.position];
                            if(group.min==0){
                                old.Probe();
                                group.min=group.max=old.seconds;
                            }
                            if(group.min<=0||row.seconds<group.max-3||row.seconds>group.min+3)continue;
                            group.min=Math.Min(group.min,row.seconds);group.max=Math.Max(group.max,row.seconds);
                            if(!Better(row,old)){aliases[row.path]=old.path;return -1;}
                            aliases[old.path]=row.path;
                            winners[group.position]=row;
                            return group.position;
                        }
                    }
                    variants.Add(new Cluster{position=winners.Count,min=row.seconds,max=row.seconds});
                }
                winners.Add(row);return winners.Count-1;
            }
            readonly List<Song> batch=new List<Song>();
            readonly Stopwatch timer=Stopwatch.StartNew();
            int skipped,hits,metadata,unsupported,folders,unavailable;
            void Issue(ref int count,string kind,string path,Exception error){
                // Bound log writes on corrupt libraries. Totals are always reported.
                if(Interlocked.Increment(ref count)<=5)
                    Console.WriteLine("Library "+kind+": "+path+Environment.NewLine+error);
            }
            Song Fallback(Song row,Exception e){
                if(e is UnauthorizedAccessException||e is FileNotFoundException||e is DirectoryNotFoundException||
                    e is IOException&&((e.HResult&65535)==32||(e.HResult&65535)==33)){
                    Issue(ref unavailable,"cannot read",row.path,e);
                    return new Song{path=row.path,title=Path.GetFileNameWithoutExtension(row.path),unavailable="No access",failure=e.Message};
                }
                Issue(ref metadata,"metadata unavailable",row.path,e);
                return new Song{path=row.path,title=Path.GetFileNameWithoutExtension(row.path),bytes=row.bytes,stamp=row.stamp};
            }
            void Index(Song[] rows,int i){
                if(Cancel||rows[i].cached||rows[i].unavailable!=null)return;
                try{
                    rows[i].cached=rows[i].IndexTags();
                    if(!rows[i].cached)Interlocked.Increment(ref metadata);
                }
                catch(Exception ex){rows[i]=Fallback(rows[i],ex);}
            }
            bool Cancel {get{return id!=Volatile.Read(ref scanVersion);}}
            void Publish(Action a){
                while(!Cancel&&!queue.TryAdd(a,50)){}
            }
            bool Excluded(string path){
                for(var dir=new DirectoryInfo(path);dir!=null;dir=dir.Parent)
                    if(blocked.Contains(NormalFolder(dir.FullName)))return true;
                return false;
            }
            void Flush(){
                if(batch.Count==0||Cancel)return;
                var rows=batch.ToArray();batch.Clear();
                try{
                    Parallel.For(0,rows.Length,new ParallelOptions{MaxDegreeOfParallelism=4},i=>Index(rows,i));
                }catch(Exception ex){
                    Console.WriteLine("Library batch retry in "+Path.GetDirectoryName(rows[0].path)+": "+ex);
                    for(int i=0;i<rows.Length;i++)Index(rows,i);
                }
                if(Cancel)return;
                var positions=new int[rows.Length];
                for(int i=0;i<rows.Length;i++){
                    if(Cancel)return;
                    try{positions[i]=Accept(rows[i]);}
                    catch(Exception ex){
                        rows[i]=Fallback(rows[i],ex);
                        positions[i]=winners.Count;winners.Add(rows[i]);
                    }
                    all.Add(rows[i]);
                }
                timer.Restart();
                Publish(delegate{
                    for(int i=0;i<rows.Length;i++){
                        int position=positions[i];if(position<0)continue;
                        var s=rows[i];
                        string old=position<tracks.Count?tracks[position]:null;
                        if(old==null)tracks.Add(s.path);
                        else{catalog.Remove(old);tracks[position]=s.path;}
                        catalog[s.path]=s;
                        foreach(var p in players){
                            if(!p.Unfiltered){
                                int slot=old==null?-1:p.matches.IndexOf(old);
                                if(p.Matches(s,p.words)){
                                    if(slot<0)p.matches.Add(s.path);else p.matches[slot]=s.path;
                                }else if(slot>=0){
                                    p.matches.RemoveAt(slot);
                                    if(slot<p.selection||p.selection>=p.matches.Count)p.selection=Math.Max(0,p.selection-1);
                                }
                            }
                            if(cmp.Equals(p.restoreSelection,s.path)){
                                p.selection=Math.Max(0,p.matches.IndexOf(s.path));p.restoreSelection=null;
                            }
                        }
                    }
                    long tick=Stopwatch.GetTimestamp();
                    if(tick>=repaint){
                        notice="Scanning   /   "+tracks.Count+" files";
                        repaint=tick+Stopwatch.Frequency/5;
                        dirty=true;foreach(var p in players)if(p.browsing)p.screenDirty=true;
                    }
                });
            }
            void Walk(){
                var dirs=new Stack<DirectoryInfo>();
                foreach(string path in sources.Reverse()){
                    try{
                        if(Excluded(path))continue;
                        if(new DriveInfo(Path.GetPathRoot(path)).DriveType==DriveType.Network){
                            folders++;Console.WriteLine("Library network folder unsupported: "+path);continue;
                        }
                        dirs.Push(new DirectoryInfo(path));
                    }catch(Exception e){Issue(ref folders,"folder",path,e);}
                }
                while(dirs.Count>0&&!Cancel){
                    var dir=dirs.Pop();
                    try{
                        if(!seen.Add(NormalFolder(dir.FullName)))continue;
                        if(Unavailable(File.GetAttributes(dir.FullName))){folders++;Console.WriteLine("Library unavailable folder: "+dir.FullName);continue;}
                        foreach(var item in dir.EnumerateFileSystemInfos()){
                            if(Cancel)return;
                            try{
                                if(Unavailable(item.Attributes)){
                                    if(item is FileInfo&&extensions.Contains(item.Extension)){
                                        batch.Add(new Song{path=item.FullName,title=Path.GetFileNameWithoutExtension(item.Name),unavailable="Offline"});
                                        unavailable++;
                                        if(batch.Count>=32)Flush();
                                    }else skipped++;
                                    continue;
                                }
                                var child=item as DirectoryInfo;
                                if(child!=null){
                                    if(!blocked.Contains(child.FullName))dirs.Push(child);
                                    continue;
                                }
                                if(!extensions.Contains(item.Extension)){unsupported++;continue;}
                                var file=(FileInfo)item;
                                long length=file.Length,stamp=file.LastWriteTimeUtc.Ticks;
                                Song row;
                                if(length==0){
                                    row=new Song{path=file.FullName,title=Path.GetFileNameWithoutExtension(file.Name),unavailable="Empty file"};
                                    unavailable++;
                                }else if(cached.TryGetValue(file.FullName,out row)&&row.bytes==length&&row.stamp==stamp)hits++;
                                else row=new Song{path=file.FullName,title=Path.GetFileNameWithoutExtension(file.Name),bytes=length,stamp=stamp};
                                batch.Add(row);
                                if(batch.Count>=(all.Count==0?4:all.Count<128?32:256)||timer.ElapsedMilliseconds>=100)Flush();
                            }catch(Exception ex){
                                if(item is FileInfo&&extensions.Contains(item.Extension)&&(ex is IOException||ex is UnauthorizedAccessException)){
                                    Issue(ref unavailable,"cannot inspect",item.FullName,ex);
                                    batch.Add(new Song{path=item.FullName,title=Path.GetFileNameWithoutExtension(item.Name),unavailable="No access",failure=ex.Message});
                                    if(batch.Count>=32)Flush();
                                }else Issue(ref skipped,"entry",item.FullName,ex);
                            }
                        }
                    }catch(Exception ex){Issue(ref folders,"folder",dir.FullName,ex);}
                }
                Flush();
            }
            void ReadCache(){
                if(cachePath==null||!File.Exists(cachePath))return;
                try{
                    using(var r=new BinaryReader(File.OpenRead(cachePath))){
                        int n=r.ReadInt32();
                        for(int i=0;i<n&&!Cancel;i++){
                            var t=new Song{cached=true,path=r.ReadString(),bytes=r.ReadInt64(),stamp=r.ReadInt64(),
                                title=r.ReadString(),trackName=r.ReadString(),artist=r.ReadString(),genre=r.ReadString(),
                                bpm=r.ReadString(),album=r.ReadString(),credits=r.ReadString(),tagTitle=r.ReadString(),
                                seconds=r.ReadDouble(),bitrate=r.ReadInt32(),lossless=r.ReadBoolean(),precision=r.ReadInt64(),tagKey=r.ReadByte()};
                            if(t.tagKey>24)throw new InvalidDataException();
                            if(t.trackName=="")t.trackName=null;
                            cached[t.path]=t;
                        }
                    }
                }catch(Exception){cached.Clear();}
                string file=Path.ChangeExtension(cachePath,"keys-v1");
                if(!File.Exists(file))return;
                try{
                    lock(keyFileGate)using(var reader=new BinaryReader(File.OpenRead(file))){
                        while(reader.BaseStream.Position<reader.BaseStream.Length&&!Cancel){
                            string path=reader.ReadString();
                            long bytes=reader.ReadInt64(),stamp=reader.ReadInt64();
                            int key=reader.ReadInt32();double bpm=reader.ReadDouble();
                            Song row;
                            if(cached.TryGetValue(path,out row)&&row.bytes==bytes&&row.stamp==stamp&&key>=0&&key<=24){
                                row.estimateKey=key;row.keyChecked=true;
                                if(bpm>=0){row.analyzed=true;row.detected=bpm;}
                            }
                        }
                    }
                }catch(IOException){}catch(UnauthorizedAccessException){}

            }
            void StoreCache(){
                if(cachePath==null||Cancel||hits==all.Count&&cached.Count==all.Count)return;
                string temp=cachePath+".tmp";
                try{
                    using(var w=new BinaryWriter(File.Create(temp))){
                        w.Write(all.Count(t=>t.cached));
                        foreach(var t in all){
                            if(Cancel)return;
                            if(!t.cached)continue;
                            w.Write(t.path);w.Write(t.bytes);w.Write(t.stamp);
                            foreach(string field in new[]{t.title,t.trackName,t.artist,t.genre,t.bpm,t.album,t.credits,t.tagTitle})w.Write(field??"");
                            w.Write(t.seconds);w.Write(t.bitrate);w.Write(t.lossless);w.Write(t.precision);w.Write((byte)t.tagKey);
                        }
                    }
                    if(Cancel)return;
                    if(File.Exists(cachePath))File.Replace(temp,cachePath,null);else File.Move(temp,cachePath);
                }catch(Exception e){Console.WriteLine("Tag cache unavailable: "+e.Message);}
            }
            static readonly object gate=new object();
            public void Run(){
                lock(gate){
                    if(Cancel)return;
                    try{
                        ReadCache();Walk();if(Cancel)return;
                        var sorted=winners.OrderBy(t=>Path.GetFileNameWithoutExtension(t.path),cmp).ThenBy(t=>t.path,cmp)
                            .Select((t,k)=>{t.sortIndex=k;return t.path;}).ToList();
                        var styles=winners.Select(t=>Genre(t)).Distinct(cmp).OrderBy(x=>x,cmp).ToArray();
                        StoreCache();
                        Publish(delegate{
                            scanning=false;tracks=sorted;
                            foreach(var p in players){
                                string keep=p.restoreSelection??p.Selected;
                                p.restoreSelection=null;
                                string genre=p.genreIndex==0?null:p.GenreLabel();
                                p.genreIndex=Array.FindIndex(styles,v=>cmp.Equals(v,genre))+1;
                                while(keep!=null&&aliases.ContainsKey(keep))keep=aliases[keep];
                                p.keepAfterSort=keep;
                            }
                            genres=styles;
                            foreach(var p in players){
                                p.Filter(p.query);
                                if(p.keepAfterSort!=null)p.selection=Math.Max(0,p.matches.IndexOf(p.keepAfterSort));
                                p.keepAfterSort=null;
                            }
                            notice=tracks.Count+" tracks"+(unavailable>0?" / "+unavailable+" unavailable":"")+(folders>0?" / "+folders+" folder errors":"")+
                                (metadata>0?" / "+metadata+" filenames only":"")+(skipped>0?" / "+skipped+" skipped":"")+
                                (unsupported>0?" / "+unsupported+" unsupported":"")+(aliases.Count>0?" / "+aliases.Count+" duplicates":"");
                            Console.WriteLine("Library scan: "+notice);
                            Change();
                        });
                    }catch(Exception e){
                        Console.WriteLine("Library scan: "+e);
                        Publish(delegate{scanning=false;notice="Scan incomplete. Check folders and rescan.";Change();});
                    }
                }
            }
        }
        string keepAfterSort;
        public static void ScanTest(string path){
            roots.Clear();roots.Add(Path.GetFullPath(path));
            Scan();
            while(scanning){PumpScan();Thread.Sleep(1);}
            if(tracks.Count==0||notice.StartsWith("Scan incomplete"))throw new IOException(notice);
        }
        static void VerifyMerges(){
            var job=new ScanJob();
            Func<string,string,string,string,double,int,bool,Song> item=(path,title,artist,album,len,rate,lossless)=>
                new Song{path=path,tagTitle=title,credits=artist,album=album,seconds=len,bitrate=rate,lossless=lossless};
            if(job.Accept(item("a","One","A;B","Album",100,128,false))!=0||
               job.Accept(item("b","ONE","b;a","ALBUM",103,320,false))!=0||
               job.Accept(item("c","one","A;B","Album",101,256,false))!=-1||
               job.Accept(item("d","One","A;B","Album",101,200,true))!=0||
               job.Accept(item("e","One","A;C","Album",101,320,false))!=1||
               job.Accept(item("f","One","A;B","Album",103.1,320,false))!=2||
               job.Accept(item("g","One","A;B","Other",100,320,false))!=3||
               job.Accept(item("h","One","","Album",100,320,false))!=4)
                throw new Exception("Library identity, bitrate or duration");
        }
        static bool Unavailable(FileAttributes flags){return ((int)flags&(0x400|0x1000|0x40000|0x400000))!=0;}
    }
}
