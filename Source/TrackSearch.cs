using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Collections.Generic;

partial class Deck {
    partial class LocalPlayer {
        static readonly char[] genreSeparators={',',';','\0'};
        static readonly string[] unknownGenre={"Unspecified"};
        partial class Song {
            public string[] styles;
            public string styleSource;
        }
        static string[] Styles(Song t){
            if(String.IsNullOrWhiteSpace(t.genre))return unknownGenre;
            if(t.styleSource!=t.genre){
                t.styles=SplitStyles(t.genre);
                t.styleSource=t.genre;
            }
            return t.styles;
        }
        static string[] SplitStyles(string raw){
            return raw.Split(genreSeparators,StringSplitOptions.RemoveEmptyEntries)
                .Select(x=>x.Trim()).Where(x=>x.Length>0).Distinct(cmp).ToArray();
        }
        static string JoinGenres(string raw){return String.Join(", ",SplitStyles(raw));}
        double TempoReference(){
            double b=Other.LiveBpm();
            if(b<=0)b=LiveBpm();
            Song selected;
            if(b<=0&&Selected!=null&&catalog.TryGetValue(Selected,out selected))b=Tempo(selected);
            return b;
        }

        // Compile once on submit. Keep the reference fixed while scans and analysis add rows.
        TrackQuery search=new TrackQuery("",0);
        sealed class TrackQuery {
            readonly List<Predicate<Song>> tests=new List<Predicate<Song>>();
            public bool dynamicFields,relative;
            public string error;
            public readonly double basis;
            static string Fold(string s){return s.Replace("'","").Replace("’","").Replace("‘","").Replace("ʼ","");}
            static bool Has(string text,string term){
                if(String.IsNullOrEmpty(text))return false;
                if(text.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0)return true;
                return text.IndexOfAny(apostrophes)>=0&&Fold(text).IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0;
            }
            static readonly char[] apostrophes={'\'','’','‘','ʼ'};
            static bool Numeric(string s,out double n){
                return double.TryParse(s,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out n)&&n<=999;
            }
            static bool AnyText(Song t,string term){
                return Has(t.title,term)||Has(t.trackName,term)||Has(t.artist,term)||Has(t.credits,term)
                    ||Has(t.album,term)||Has(Genre(t),term)||Has(t.path,term);
            }
            public TrackQuery(string text,double reference){
                basis=reference;
                foreach(var part in text.Contains(":")?text.Split(','):new[]{text}){
                    var clause=part.Trim().Trim('"').Trim();
                    if(clause=="")continue;
                    int colon=clause.IndexOf(':');
                    string tag=colon>0?clause.Substring(0,colon).Trim().ToLowerInvariant():"";
                    string value=clause.Substring(colon+1).Trim().Trim('"').Trim();
                    if(tag!=""&&value==""){error="Enter a value after "+tag+":";break;}
                    if(tag=="bpm"||tag=="bpmr"){
                        dynamicFields=true;
                        double n;
                        if(!Numeric(value.EndsWith("%")?value.Substring(0,value.Length-1):value,out n)){error="Use bpm:120 or bpmr:3";break;}
                        if(tag=="bpmr"||n<10||value.EndsWith("%")){
                            relative=true;
                            if(basis<=0){error="Select or load a track with BPM first";break;}
                            tests.Add(t=>{double b=Tempo(t);return b>0&&Math.Abs(b-basis)<=basis*n/100+.00001;});
                        }else tests.Add(t=>Math.Abs(Tempo(t)-n)<.00001);
                    }else if(tag=="key"||tag=="mix"){
                        int code=ParseKey(value);
                        if(code==0){error="Use a key like 8A or Am";break;}
                        dynamicFields=true;
                        tests.Add(t=>tag=="key"?KeyOf(t)==code:Compatible(code,KeyOf(t)));
                    }else if(tag=="ext"){
                        var ext="."+value.TrimStart('.');
                        tests.Add(t=>t.path.EndsWith(ext,StringComparison.OrdinalIgnoreCase));
                    }else{
                        if(tag!=""&&tag!="title"&&tag!="artist"&&tag!="album"&&tag!="genre"&&tag!="path"){
                            if(tag.Length==1&&value.StartsWith("\\")){tag="";value=clause;}
                            else{error="Unknown tag: "+tag;break;}
                        }
                        var terms=Fold(value).Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
                        if(tag=="genre"){
                            tests.Add(t=>{
                                foreach(var style in Styles(t)){
                                    bool all=true;
                                    foreach(var term in terms)if(!Has(style,term)){all=false;break;}
                                    if(all)return true;
                                }
                                return false;
                            });
                        }else foreach(string term in terms){
                            switch(tag){
                                case "title":tests.Add(t=>Has(String.IsNullOrEmpty(t.trackName)?t.title:t.trackName,term));break;
                                case "artist":tests.Add(t=>Has(t.artist,term)||Has(t.credits,term));break;
                                case "album":tests.Add(t=>Has(t.album,term));break;
                                case "path":tests.Add(t=>Has(t.path,term));break;
                                default:tests.Add(t=>AnyText(t,term));break;
                            }
                        }
                    }
                }
            }
            public bool Accept(Song t){
                if(error!=null)return false;
                foreach(var test in tests)if(!test(t))return false;
                return true;
            }
        }

        void VerifyMountedSearch(){
            selection=matches.FindIndex(p=>Tempo(catalog[p])==104);
            if(selection<0)throw new Exception("Missing 104 BPM fixture");
            Load();WaitForPlayer();browsing=true;message="";
            Press(132,0);Press(131,0);Press(132,0);
            if(Rows!=4)throw new Exception("Row density");
            Press(2,0);Press(26,0);
            DrawDisplay(display);
            display.Save(FileAt("TagKeys.png"),System.Drawing.Imaging.ImageFormat.Png);
            foreach(int id in new[]{152,32,48,32,51,28,24,26,156,142,25}){
                DrawDisplay(display);
                if(!keys.ContainsKey(id))throw new Exception("Missing keyboard target "+id);
                Press(id,0);
            }
            if(query!="genre:elec, bpmr:3"||!search.relative||search.basis!=104||matches.Count!=2||
                matches.Any(x=>Math.Abs(Tempo(catalog[x])-search.basis)>search.basis*.03+.00001))
                throw new Exception("Mounted tag entry "+query+" / "+search.error);
            DrawDisplay(display);display.Save(FileAt("TagSearch.png"),System.Drawing.Imaging.ImageFormat.Png);
            Press(3,0);
            Filter("artist:holizna, genre:elec",true);
            DrawDisplay(display);display.Save(FileAt("BrowseStudy.png"),System.Drawing.Imaging.ImageFormat.Png);
            Press(3,0);Press(132,0);Press(131,0);Press(132,0);
            if(matches.Count!=6||!Unfiltered||Rows!=5)throw new Exception("Reset tag search");
            selection=0;Load();WaitForPlayer();browsing=true;
            Console.WriteLine("On-deck tag keyboard, row density and 104 BPM ±3% matched 104 and 107.");
        }
        static void VerifySearch(){
            var sample=new Song{path=@"D:\Sets\file.flac",trackName="Crab Rave",title="Crab Rave",
                credits="Noisestorm\0Guest",album="ReallyCoolAlbumNameHere",genre="Alternative, Electronic;Progressive\0Metal",bpm="123.6",tagKey=8};
            foreach(var q in new[]{"genre:alt, artist:noisestorm, crab rave, bpm:5","bpmr:3","bpm:3","bpm:123.6",
                "genre:progressive, genre:metal","title:crab rave,artist:guest","genre:electr, album:reallycoolalbumnamehere",
                "key:Am, mix:9A, ext:flac, path:sets","genre:alt\""})
                if(!new TrackQuery(q,120).Accept(sample))throw new Exception("Search omitted "+q);
            foreach(var q in new[]{"bpm:120","bpmr:2.9","artist:crab","genre:alt,genre:jazz","bpm:abc","key:9A","unknown:x","genre:progressive metal"})
                if(new TrackQuery(q,120).Accept(sample))throw new Exception("Search overmatched "+q);
            sample.genre="Progressive Metal";sample.artist="Tristam";sample.trackName="Til' It’s Over";
            if(!new TrackQuery("tristam til its over",0).Accept(sample)||!new TrackQuery("genre:progressive, genre:metal",0).Accept(sample))
                throw new Exception("Plain title or genre search");
            if(new TrackQuery("crab, rave",0).Accept(sample))throw new Exception("Literal comma");
            sample.title="Crab, Rave";sample.bpm="120";
            if(!new TrackQuery("crab, rave",0).Accept(sample)||!new TrackQuery("bpm:120",0).Accept(sample)||
                new TrackQuery("bpm:3",0).error==null)throw new Exception("Search reference");
            Console.WriteLine("Tagged search, literal commas, multiple genres, apostrophes, keys and BPM boundaries passed.");
        }
    }
}
