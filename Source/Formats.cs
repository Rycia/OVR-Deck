using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Diagnostics;
using System.Threading;
using System.Runtime.InteropServices;
partial class Deck {
    partial class LocalPlayer {
        partial class Song {
            public long bytes,stamp,precision;
            public bool cached,lossless,keyChecked;
            // Session-only. A rescan rechecks access, even for cached metadata.
            public string unavailable,failure;
            public string Reason {get{
                if(!String.IsNullOrEmpty(failure))return failure;
                switch(unavailable){
                    case "Offline":return "This file is offline or linked. Keep a local copy.";
                    case "Empty file":return "The file has zero bytes. Restore a complete copy.";
                    case "Too large":return "Decoded audio exceeds the 192 MiB track limit.";
                    case "Decode error":return "The decoder could not read the audio stream.";
                    default:return "Windows could not read the file. Check access.";
                }
            }}
            public int tagKey,estimateKey,sortIndex;
            public string album="",credits="",tagTitle="";
            public double seconds;
            public int bitrate;
            public bool IndexTags(bool cover=false){
                string ext=Path.GetExtension(path).ToLowerInvariant();
                bool simple=ext==".mp3"||ext==".wav"||ext==".wave";
                if(simple){
                    try{Tags(cover);}catch(Exception){if(!cover)throw;}
                    // Native tag reader avoids probing the payload on every MP3.
                    if(ext==".mp3"||cover)return true;
                }
                if(!tagReaderReady)return simple;
                ReadExtendedTags(ext,simple,cover);
                return true;
            }
            // Keep all TagLib types behind a JIT boundary so missing or
            // blocked assemblies cannot prevent the MP3/WAV reader running.
            [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
            void ReadExtendedTags(string ext,bool simple,bool cover){
                using(var f=TagLib.File.Create(path,TagLib.ReadStyle.Average|TagLib.ReadStyle.PictureLazy)){
                    var tag=f.Tag;
                    if(!String.IsNullOrWhiteSpace(tag.Title))trackName=tagTitle=tag.Title;
                    if(!String.IsNullOrWhiteSpace(tag.Album))album=tag.Album;
                    if(tag.Performers.Length>0){
                        credits=String.Join("\0",tag.Performers);
                        artist=FirstArtist(credits);
                    }
                    if(tagKey==0)tagKey=ParseKey(tag.InitialKey);
                    if(tag.BeatsPerMinute>0&&ParseTempo(bpm)<=0)bpm=tag.BeatsPerMinute.ToString();
                    if(tag.Genres.Length>0)genre=JoinGenres(String.Join(",",tag.Genres));
                    if(!simple)title=(artist==""?"":artist+"  /  ")+(trackName??title);
                    var prop=f.Properties;
                    seconds=prop.Duration.TotalSeconds;bitrate=prop.AudioBitrate;
                    string description=(prop.Description??"").ToLowerInvariant();
                    lossless=description.Contains("lossless")||description.Contains("alac")||description.Contains("flac")||
                        description.Contains("pcm")||ext==".flac"||ext==".ape"||ext==".tta"||ext==".wv"||ext==".aiff"||ext==".aif"||ext==".wav"||ext==".wave";
                    precision=(long)prop.AudioSampleRate*Math.Max(1,prop.AudioChannels)*Math.Max(1,prop.BitsPerSample);
                    if(cover&&art==null&&tag.Pictures.Length>0){
                        var pic=tag.Pictures.FirstOrDefault(x=>x.Type==TagLib.PictureType.FrontCover)??tag.Pictures[0];
                        if(pic.Data.Count>16*1024*1024)return;
                        using(var ms=new MemoryStream(pic.Data.Data))
                        using(var img=Image.FromStream(ms))
                            if(Math.Min(img.Width,img.Height)>=100&&(long)img.Width*img.Height<=24000000)art=new Bitmap(img,384,384);
                    }
                }
            }
            public string Identity(){
                if(String.IsNullOrWhiteSpace(album)||String.IsNullOrWhiteSpace(credits)||String.IsNullOrWhiteSpace(tagTitle))return null;
                var artists=credits.Split(new[]{'\0',';'},StringSplitOptions.RemoveEmptyEntries)
                    .Select(x=>x.Trim().Normalize()).Where(x=>x.Length!=0).Distinct(cmp).OrderBy(x=>x,cmp).ToArray();
                if(artists.Length==0)return null;
                return tagTitle.Trim().Normalize()+"\0"+album.Trim().Normalize()+"\0"+String.Join("\0",artists);
            }
            public void Probe(){
                if(seconds>0||!tagReaderReady)return;
                try{ReadDuration();}catch(Exception){}
            }
            [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
            void ReadDuration(){
                using(var f=TagLib.File.Create(path,TagLib.ReadStyle.Average|TagLib.ReadStyle.PictureLazy)){
                    seconds=f.Properties.Duration.TotalSeconds;bitrate=f.Properties.AudioBitrate;
                }
            }
        }
        static bool Better(Song a,Song b){
            if(a.lossless!=b.lossless)return a.lossless;
            if(a.lossless&&a.precision!=b.precision)return a.precision>b.precision;
            if(a.bitrate!=b.bitrate)return a.bitrate>b.bitrate;
            return cmp.Compare(a.path,b.path)<0;
        }
    }
}

partial class Deck {
    partial class LocalPlayer {
        [DllImport(dll)]static extern int ReadLocalPcm(IntPtr pipe,out IntPtr clip,[Out]float[] peaks,int count,out int frames,out int rate);
        static readonly string decoder=FindDecoder();
        static string FindDecoder(){
            foreach(string item in new[]{AppDomain.CurrentDomain.BaseDirectory}.Concat((Environment.GetEnvironmentVariable("PATH")??"").Split(';'))){
                try{
                    string dir=item.Trim('"',' ');
                    if(!AllowedPath(dir))continue;
                    var candidate=Path.Combine(dir,"ffmpeg.exe");
                    if(File.Exists(candidate))return candidate;
                }catch(Exception){}
            }
            return null;
        }
        static int Fallback(Song track,bool preview){
            if(decoder==null||!AllowedPath(track.path)||track.path.Contains("\""))return -1;
            var info=new ProcessStartInfo(decoder){
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,
                Arguments="-nostdin -v error -protocol_whitelist file,pipe -threads 2 -i \""+track.path+"\" -map 0:a:0 -vn -sn -dn "+
                    (preview?"-t 60 ":"")+"-ac 2 -ar 48000 -f s16le pipe:1"
            };
            using(var proc=Process.Start(info)){
                Action stop=delegate{try{if(!proc.HasExited)proc.Kill();}catch(Exception){}};
                using(var timer=new Timer(_=>stop(),null,preview?15000:60000,Timeout.Infinite)){
                    try{
                        proc.ErrorDataReceived+=delegate{};proc.BeginErrorReadLine();
                        var pipe=(FileStream)proc.StandardOutput.BaseStream;
                        int hr=ReadLocalPcm(pipe.SafeFileHandle.DangerousGetHandle(),out track.clip,track.peaks,track.peaks.Length,out track.frames,out track.rate);
                        GC.KeepAlive(pipe);
                        if(hr<0)return hr;
                        return proc.WaitForExit(3000)&&proc.ExitCode==0?0:-1;
                    }finally{stop();}
                }
            }
        }
    }
}
