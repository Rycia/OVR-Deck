using System;
using System.IO;
using System.Text;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Valve.VR;

partial class Deck {
    const string appKey="rycia.ovrdeck";
    static string dataDir=Path.GetFullPath(FileAt(@"..\..\OVR Deck Data"));
    static string logs=Path.Combine(dataDir,"Logs");
    static string prefs=Path.Combine(dataDir,"Settings.txt");
    static ulong panel,thumb;
    enum DashboardTab { Graphics, Hands, Other, Console, MIDI, Controls, Stats, Library, Modules }
    static DashboardTab tab=DashboardTab.Graphics;
    static bool dirty=true,reposition;
    static readonly string dashboardVersion=FileVersionInfo.GetVersionInfo(typeof(Deck).Assembly.Location).FileVersion;
    static int hover=-1;
    static string status="";
    static List<string> lines=new List<string>();
    static DateTime day;
    static void Rotate(){
        if(day==DateTime.Today)return;
        Directory.CreateDirectory(logs);
        day=DateTime.Today;
        foreach(string f in Directory.GetFiles(logs,"OVRDeck-????-??-??.log")){
            DateTime d;
            if(DateTime.TryParseExact(Path.GetFileName(f),"'OVRDeck-'yyyy-MM-dd'.log'",CultureInfo.InvariantCulture,DateTimeStyles.None,out d)
                && d<day.AddDays(-6) && (File.GetAttributes(f)&FileAttributes.ReparsePoint)==0)
                try{File.Delete(f);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
    class Log : TextWriter {
        public override Encoding Encoding{get{return Encoding.UTF8;}}
        public override void WriteLine(string msg){
            lock(lines){
                string entry=DateTime.Now.ToString("HH:mm:ss")+"  "+msg;
                try{Rotate();File.AppendAllText(Path.Combine(logs,"OVRDeck-"+day.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)+".log"),entry+Environment.NewLine);}
                catch(Exception){entry="Log file unavailable. "+entry;}
                foreach(var line in entry.Replace("\r","").Split('\n'))lines.Add(line);
                while(lines.Count>100)lines.RemoveAt(0);
                if(tab==DashboardTab.Console)dirty=true;
            }
        }
    }
    class Options {
        public int resolution=100,aa=2,forward=54,height=-33,shadows=2,gestures=0,hand=100,pitch=0,yaw=0,roll=0;
        public int buttons=0,sliders=2,knobs=2,jogs=3,smooth=1,adaptive=511,focus=1,pointer=2,mesh=1,anchor=0,rotateText=1,resetDelayMs=250,jogGain=3;
        public int skinA,skinMixer,skinB,handSkin,environment,advanced=1,exposure=4,contacts=1,rhythm,world,texture=3;
        public int memory=3,cap,filter,detail=1,reflections=1,glow=1,nearOnly,shiftX,shiftY,shiftZ;
        public Options Copy(){return (Options)MemberwiseClone();}
        public override string ToString(){return resolution+" "+aa+" "+forward+" "+height+" "+shadows+" "+gestures+" "+hand+" "+pitch+" "+yaw+" "+roll+" "+buttons+" "+sliders+" "+knobs+" "+jogs+" "+smooth+" "+(adaptive==0?0:1)+" "+focus+" "+memory+" "+cap+" "+filter+" "+detail+" "+reflections+" "+nearOnly+" "+shiftX+" "+shiftY+" "+shiftZ+" "+adaptive+" "+pointer+" "+mesh+" "+anchor+" "+rotateText+" "+resetDelayMs+" "+jogGain+" "+glow+" "+skins[skinA].id+" "+skins[skinMixer].id+" "+skins[skinB].id+" "+handStyles[handSkin].id+" "+environment+" "+advanced+" "+exposure+" "+contacts+" "+rhythm+" "+world+" "+texture;}
    }
    static Options settings=new Options(),draft=new Options();
    static int[] sizes={25,50,75,100,125,150,200},samples={1,2,4,8};
    static int Angle(int[] a,int i){return i<a.Length && a[i]>=-90 && a[i]<=90?a[i]:0;}
    static int Choice(int[] a,int i,int max,int fallback){
        return i<a.Length&&a[i]>=0&&a[i]<=max?a[i]:fallback;
    }
    static Options LoadSettings(){
        try{
            if(File.Exists(prefs)){
                int[] a=Array.ConvertAll(File.ReadAllText(prefs).Trim().Split(' '),int.Parse);
                if(a.Length>=4 && Array.IndexOf(sizes,ScaleSetting(a[0]))>=0 && Array.IndexOf(samples,a[1])>=0 &&
                   a[2]>=15 && a[2]<=200 && a[3]>=-150 && a[3]<=100)
                    return new Options{resolution=ScaleSetting(a[0]),aa=a[1],forward=a[2],height=a[3],shadows=a.Length>4 && a[4]>=0 && a[4]<=3?a[4]:2,gestures=a.Length>5 && a[5]==1?1:0,hand=a.Length>6 && a[6]>=75 && a[6]<=125?a[6]:100,pitch=Angle(a,7),yaw=Angle(a,8),roll=Angle(a,9),
                        buttons=Choice(a,10,2,0),sliders=Choice(a,11,2,2),knobs=Choice(a,12,3,2),
                        jogs=Choice(a,13,3,3),smooth=Choice(a,14,1,1),adaptive=Choice(a,26,511,Choice(a,15,1,1)*127)|(a.Length<34&&Choice(a,15,1,1)!=0?GlowBit:0),
                        glow=Choice(a,33,1,Choice(a,21,2,1)==0?0:1),pointer=Choice(a,27,2,2),mesh=Choice(a,28,1,1),anchor=Choice(a,29,1,0),rotateText=Choice(a,30,1,1),resetDelayMs=Choice(a,31,1000,250),jogGain=Choice(a,32,6,3),focus=Choice(a,16,1,1),
                        memory=Choice(a,17,4,3),cap=Choice(a,18,6,0),filter=Choice(a,19,2,0),
                        detail=Choice(a,20,1,1),reflections=Choice(a,21,2,1),nearOnly=Choice(a,22,1,0),shiftX=Angle(a,23),shiftY=Angle(a,24),shiftZ=Angle(a,25),
                        environment=Choice(a,38,4,0),advanced=Choice(a,39,1,1),exposure=Choice(a,40,8,4),contacts=Choice(a,41,1,1),rhythm=Choice(a,42,2,0),world=Choice(a,43,1,0),texture=Choice(a,44,3,3),
                        handSkin=HandIndex(a),skinA=SkinIndex(a,34),skinMixer=SkinIndex(a,35,1),skinB=SkinIndex(a,36,2)};
            }
        }catch(Exception ex){Console.WriteLine(ex.Message);}
        return new Options();
    }
    static bool PreviewActive(bool dashboard,bool visible){
        return dashboard&&visible&&tab==DashboardTab.Hands;
    }
    static void RestartGraphics(bool preview=false){
        int n=DesiredSize(),aa=DesiredAA(),filter=DesiredFilter();
        if(preview){
            n=Math.Min(n,1536);
            aa=Math.Min(aa,2);
            filter=0;
        }
        activeShadows=preview?0:DesiredShadows();
        int width=Columns(n),height=Rows(n);
        if(surface!=null&&surface.size==width&&surface.height==height&&surface.samples==aa&&surface.filter==filter)return;
        if(surface!=null)overlay.ClearOverlayTexture(layers[0]);
        try{
            if(surface==null)surface=new Surface(width,aa,filter,height);
            else surface.Resize(width,aa,filter,height);
        }catch(Exception ex){
            Console.WriteLine("Graphics fallback: "+ex.Message);
            if(surface==null){
                overlay.ClearOverlayTexture(panel);
                ResetGPU();surface=new Surface(Columns(1024),1,0,Rows(1024));Upload();
            }else surface.Resize(Columns(1024),1,0,Rows(1024));
            settings.texture=0;settings.glow=0;settings.filter=0;settings.resolution=50;settings.aa=1;settings.shadows=0;settings.adaptive=0;
            activeShadows=0;draft=settings.Copy();
            status="Unsupported setting. Reduced resolution and disabled AA.";
        }
        Check(overlay.SetOverlayTexelAspect(layers[0],surface.height/(float)surface.size));
        Console.WriteLine("Running "+surface.size+"x"+surface.height+" px per eye / "+surface.samples+" sample(s), shadows "+activeShadows);
    }
    [DllImport("DeckRenderer.dll",EntryPoint="Stop")] static extern void ResetGPU();
    [DllImport("DeckRenderer.dll")] static extern int Panel(IntPtr pixels,int stride,out IntPtr ptr);
    static void OpenPanel(){
        draft=settings.Copy();forceGestures=settings.gestures==1;
        Check(overlay.CreateDashboardOverlay(appKey+".dashboard","OVR Deck",ref panel,ref thumb));
        Check(overlay.SetOverlayWidthInMeters(panel,2.25f));
        Check(overlay.SetOverlayInputMethod(panel,VROverlayInputMethod.Mouse));
        var scale=new HmdVector2_t{v0=1280,v1=800};
        Check(overlay.SetOverlayMouseScale(panel,ref scale));
        Check(overlay.SetOverlayFromFile(thumb,FileAt(@"Assets\Interface\Deck.png")));
        Upload();
        Console.WriteLine("Dashboard settings ready.");
    }
    static void Upload(){
        using(var b=Paint()){
            var bits=b.LockBits(new Rectangle(0,0,1280,800),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            IntPtr ptr;
            try{Marshal.ThrowExceptionForHR(Panel(bits.Scan0,bits.Stride,out ptr));}
            finally{b.UnlockBits(bits);}
            var texture=new Texture_t{handle=ptr,eType=ETextureType.DirectX,eColorSpace=EColorSpace.Gamma};
            Check(overlay.SetOverlayTexture(panel,ref texture));
        }
        dirty=false;
    }
    static bool PollPanel(){
        Rotate();
        VREvent_t ev=new VREvent_t();
        for(int e=0;e<64&&overlay.PollNextOverlayEvent(panel,ref ev,(uint)Marshal.SizeOf(typeof(VREvent_t)));e++){
            var type=(EVREventType)ev.eventType;
            LocalPlayer.Events(type);
            if(type==EVREventType.VREvent_OverlayShown)dirty=true;
            if(type!=EVREventType.VREvent_MouseButtonDown && type!=EVREventType.VREvent_MouseMove)continue;
            var mouse=ev.data.mouse;
            int id=Hit((int)mouse.x,800-(int)mouse.y);
            if(hover!=id){hover=id;dirty=true;}
            if(type==EVREventType.VREvent_MouseButtonDown && mouse.button==1 && id>=0){
                Click(id);dirty=true;break;
            }
        }
        if(dirty && overlay.IsOverlayVisible(panel))Upload();
        bool result=reposition;reposition=false;return result;
    }
    static void Click(int id){
        if(id>=60000&&id<60100){EditRack(id);return;}
        if(id==220){graphicsPage=4;return;}
        if(id>=221&&id<=225)draft.environment=id-221;
        if(id==226||id==227)draft.advanced=id-226;
        if(id==228||id==229)draft.exposure=Math.Max(0,Math.Min(8,draft.exposure+(id==228?-1:1)));
        if(id==230||id==231)draft.contacts=id-230;
        if(id>=232&&id<=234)draft.rhythm=id-232;
        if(id==235||id==236)draft.world=id-235;
        bool refreshed=id==189||id==406;
        if(refreshed)RefreshPresets(id==189);
        if(id==186){handPage=2;handPageStart=draft.handSkin/6*6;return;}
        if(id==187||id==188){
            int total=(handStyles.Count+5)/6;
            handPageStart=((handPageStart/6+total+(id==187?-1:1))%total)*6;return;
        }
        bool selectedHand=id>=1000000&&id-1000000<handStyles.Count;
        if(selectedHand)draft.handSkin=id-1000000;
        if(id==185){graphicsPage=3;return;}
        if(id==404||id==405){
            int pages=SkinPages();
            skinPage=(skinPage+pages+(id==404?-1:1))%pages;return;
        }
        if(id>=400&&id<=403){skinTarget=id-400;skinPage=0;return;}
        if(id>=410&&id<410+skins.Count){
            if(!skins[id-410].Supports(skinTarget))return;
            if(choosingFinish){
                if(picked==1)draft.skinA=id-410;
                else if(picked==2)draft.skinB=id-410;
                else if(picked==7)draft.skinMixer=id-410;
                else{Rack.skin[picked]=skins[id-410].id;LocalPlayer.SaveRack();}
                choosingFinish=false;
            }else{
            if(skinTarget==0||skinTarget==3)draft.skinA=id-410;
            if(skinTarget==1||skinTarget==3)draft.skinMixer=id-410;
            if(skinTarget==2||skinTarget==3)draft.skinB=id-410;
            if(skinTarget==3&&Rack.Custom){foreach(int n in Rack.plan.order)Rack.skin[n]=skins[id-410].id;LocalPlayer.SaveRack();}
            }
        }
        if(id>=180&&id<=182){graphicsPage=id-180;return;}
        if(id==183||id==184){handPage=id-183;return;}
        if(id==130){tab=DashboardTab.Graphics;graphicsPage=2;return;}
        if(id==131){monitor.Export();return;}
        if(id>=140&&id<=164)SetQuality(id);
        if(id>=300&&id<=351||id>=352&&id<=355){current.LibraryClick(id);return;}
        if(id>=0 && id<=(int)DashboardTab.Modules){
            choosingFinish=false;rackMessage="";
            Midi.Home();tab=(DashboardTab)id;
            if(status=="Recenter on dashboard close")status="";
            return;
        }
        if(id>=70&&id<=75)Midi.ClickPort(id);
        if(id>=100&&id<=117||id==121)Midi.ClickProfile(id);
        if(id>=118&&id<=120)Midi.FileAction(id);
        if(id==76&&!probe)Toggle();
        if(id>=10 && id<=16)draft.resolution=sizes[id-10];
        if(id>=20 && id<=23)draft.aa=samples[id-20];
        if(id==30||id==31)draft.forward=Math.Max(15,Math.Min(200,draft.forward+(id==30?-1:1)));
        if(id==32||id==33)draft.height=Math.Max(-150,Math.Min(100,draft.height+(id==32?-1:1)));
        if(id==34||id==35)draft.hand=Math.Max(75,Math.Min(125,draft.hand+(id==34?-5:5)));
        int delta=id%2==0?-1:1;
        if(id==60||id==61)draft.pitch=Math.Max(-90,Math.Min(90,draft.pitch+delta));
        if(id==62||id==63)draft.yaw=Math.Max(-90,Math.Min(90,draft.yaw+delta));
        if(id==64||id==65)draft.roll=Math.Max(-90,Math.Min(90,draft.roll+delta));
        if(id==170||id==171)draft.shiftX=Math.Max(-90,Math.Min(90,draft.shiftX+delta*5));
        if(id==172||id==173)draft.shiftY=Math.Max(-90,Math.Min(90,draft.shiftY+delta*5));
        if(id==174||id==175)draft.shiftZ=Math.Max(-90,Math.Min(90,draft.shiftZ+delta*5));
        if(id==66){draft.shiftX=draft.shiftY=draft.shiftZ=0;draft.hand=100;draft.pitch=draft.yaw=draft.roll=0;}
        if(id==40)draft=new Options();
        if(id==45)draft.gestures=1-draft.gestures;
        if(id>=50 && id<=53)draft.shadows=id-50;
        if(id>=80&&id<=82)draft.buttons=id-80;
        if(id>=83&&id<=85)draft.sliders=id-83;
        if(id>=86&&id<=89)draft.knobs=id-86;
        if(id>=90&&id<=93)draft.jogs=id-90;
        if(id==94)draft.smooth=1-draft.smooth;
        if(id==165||id==166)draft.glow=id-165;
        if(id==167)draft.adaptive^=GlowBit;
        if(id>=237&&id<=240)draft.texture=id-237;
        if(id==241)draft.adaptive^=TextureBit;
        if(id>=190&&id<=196)draft.adaptive^=1<<(id-190);
        if(id>=200&&id<=202)draft.pointer=id-200;
        if(id==203||id==204)draft.anchor=id-203;
        if(id==205||id==206)draft.rotateText=id-205;
        if(id==207||id==208)draft.resetDelayMs=Math.Max(0,Math.Min(1000,draft.resetDelayMs+(id==207?-50:50)));
        if(id==209||id==210)draft.jogGain=Math.Max(0,Math.Min(6,draft.jogGain+(id==209?-1:1)));
        if(id==197||id==198)draft.mesh=id-197;
        if(id==96){draft.texture=0;draft.cap=1;draft.filter=0;draft.glow=draft.detail=draft.reflections=draft.mesh=0;draft.resolution=50;draft.aa=1;draft.shadows=0;draft.adaptive=0;}
        if(id==97)draft.focus=1-draft.focus;
        if((id>=221&&id<=241)||refreshed||selectedHand||(id>=410&&id<410+skins.Count)||(id>=190&&id<=198)||(id>=200&&id<=210)||(id>=170&&id<=175)||(id>=140&&id<=167)||(id>=80&&id<=97)||(id>=60 && id<=66)||(id>=10 && id<=40)||id==45||(id>=50 && id<=53)){
            bool graphics=id>=140&&id<=164||draft.resolution!=settings.resolution||draft.aa!=settings.aa||draft.adaptive!=settings.adaptive||draft.shadows!=settings.shadows;
            reposition=reposition||draft.forward!=settings.forward||draft.height!=settings.height;
            if(draft.memory!=settings.memory||draft.texture!=settings.texture||((draft.adaptive^settings.adaptive)&TextureBit)!=0){
                textureLimit=256<<draft.texture;quietSamples=0;
            }
            settings=draft.Copy();forceGestures=settings.gestures==1;status="";
            if(graphics)quality.Reset();
            draft=settings.Copy();
            try{File.WriteAllText(prefs,settings.ToString());}catch(Exception ex){status="Could not save settings.";Console.WriteLine(ex.Message);}
            Console.WriteLine("Settings "+settings);
        }
        if(id==42){reposition=true;status="Recenter on dashboard close";}
        if(id==43)try{Process.Start("explorer.exe","\""+logs+"\"");}catch(Exception ex){Console.WriteLine(ex.Message);}
        if(id==44)quit=true;
    }

    static Dictionary<int,Rectangle> targets=new Dictionary<int,Rectangle>();
    static int Hit(int px,int py){
        foreach(var t in targets)if(t.Value.Contains(px,py))return t.Key;
        return -1;
    }
    static Color mint=Color.FromArgb(81,237,198),ink=Color.FromArgb(10,13,17),dim=Color.FromArgb(160,181,198);
    static void Text(Graphics g,string text,int px,int py,int size,Color color,bool bold=false){
        using(var font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
        using(var brush=new SolidBrush(color))g.DrawString(text,font,brush,px,py);
    }
    static void Logo(Graphics g){
        g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var pen=new Pen(mint,10))g.DrawEllipse(pen,10,10,108,108);
        g.FillPolygon(Brushes.White,new[]{new Point(45,35),new Point(45,93),new Point(91,64)});
    }
    static Bitmap Paint(){
        var b=new Bitmap(1280,800);targets.Clear();
        using(var g=Graphics.FromImage(b)){
            Header(g);
            if(tab==DashboardTab.Modules)RackPanel(g);
            else if(tab==DashboardTab.Library)current.LibraryPaint(g);
            else if(tab==DashboardTab.Graphics)GraphicsPanel(g);
            else if(tab==DashboardTab.Hands)HandPanel(g);
            else if(tab==DashboardTab.Stats)monitor.Paint(g);
            else if(tab==DashboardTab.Controls){
                Text(g,"INTERACTION METHODS",48,151,21,mint,true);
                Text(g,"Jog sensitivity",615,140,25,Color.White,true);
                Button(g,209,815,119,115,"−");
                Text(g,jogScales[draft.jogGain].ToString("0.##")+"×",970,138,26,mint,true);
                Button(g,210,1114,119,116,"+");
                string[] titles={"Buttons","Sliders","Knobs","Jog wheels"};
                int[] starts={80,83,86,90},values={draft.buttons,draft.sliders,draft.knobs,draft.jogs};
                for(int i=0;i<4;i++){
                    string[] methods=i==0?new[]{"Press","Aim + click","Both"}:
                        i==1?new[]{"Touch cap","Click + drag","Grab + slide"}:
                        new[]{i==2?"Touch + slide":"Trace rim","Click + roll","Grab + roll","Grab + slide"};
                    int py=217+i*101,w=996/methods.Length;
                    Tile(g,new Rectangle(38,py-12,1204,90),card,16);
                    Text(g,titles[i],55,py+12,26,Color.White,true);
                    for(int k=0;k<methods.Length;k++)
                        Button(g,starts[i]+k,240+k*w,py,w-10,methods[k],values[i]==k);
                }
                Button(g,94,50,640,320,"Smoothing  "+(draft.smooth==1?"On":"Off"),draft.smooth==1);
                Text(g,"Pointer",422,656,25,Color.White,true);
                for(int i=0;i<3;i++)Button(g,200+i,550+i*228,640,218,new[]{"Off","Dot only","Beam + dot"}[i],draft.pointer==i);
                Text(g,"Laser anchor",50,731,24,Color.White,true);
                Button(g,203,234,713,152,"Palm",draft.anchor==0);
                Button(g,204,398,713,152,"Index",draft.anchor==1);
                Text(g,"Reset delay",616,731,24,Color.White,true);
                Button(g,207,814,713,116,"−");
                string delay=draft.resetDelayMs==0?"Off":(draft.resetDelayMs/1000.0).ToString("0.00",System.Globalization.CultureInfo.InvariantCulture)+" s";
                Text(g,delay,970,730,26,mint,true);
                Button(g,208,1114,713,116,"+");
            }else if(tab==DashboardTab.MIDI)Midi.PaintPorts(g);
            else if(tab==DashboardTab.Console){
                Text(g,"RECENT ACTIVITY",48,143,21,mint,true);
                Tile(g,new Rectangle(38,194,1204,462),card,16);
                int row=0;
                lock(lines)for(int j=Math.Max(0,lines.Count-12);j<lines.Count;j++){
                    string line=lines[j];
                    using(var font=new Font("Consolas",20,FontStyle.Regular,GraphicsUnit.Pixel))
                    using(var format=new StringFormat{FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter})
                        g.DrawString(line,font,Brushes.White,new Rectangle(60,208+row++*37,1158,32),format);
                }
                Button(g,43,50,696,270,"Open logs folder");
                Text(g,"Logs kept for 7 days",348,715,22,dim);
            }else if(tab==DashboardTab.Other){
                Text(g,"ROOM PLACEMENT",48,145,21,mint,true);
                Text(g,"Set the spawn position relative to your headset. Adjust in 1 cm steps.",48,187,24,dim);
                StepRow(g,250,"Forward","Closer or farther",30,draft.forward+" cm");
                StepRow(g,367,"Height","Below or above eye level",32,draft.height+" cm");
                Button(g,42,42,504,306,"Recenter deck");
                Text(g,status!=""?status:"Place the booth in front of you when the dashboard closes.",378,520,23,mint);
                OptionsRow(g,588,"Dial text","Labels on knob caps",205,draft.rotateText,"Fixed","Rotate");
                Text(g,"Restore graphics, hand calibration, placement and dial text defaults",48,728,23,dim);
                Button(g,40,905,710,325,"Reset all settings");
            }
        }
        return b;
    }
    static void TestPanel(){
        using(var logo=new Bitmap(128,128)){
            using(var g=Graphics.FromImage(logo))Logo(g);
            logo.Save(FileAt("Deck.png"),ImageFormat.Png);
        }
        UpdateEye("fixture","Quest 3",0,0);
        prefs=FileAt("test-settings.txt");
        var legacy=new Options{adaptive=158,resolution=3072};
        File.WriteAllText(prefs,string.Join(" ",legacy.ToString().Split(' '),0,34));
        var restored=LoadSettings();
        if(restored.resolution!=150||restored.skinA!=0||restored.skinMixer!=0||restored.skinB!=0||restored.adaptive!=158||restored.glow!=1)
            throw new Exception("Legacy finish defaults");
        using(var b=Paint())b.Save(FileAt("Dashboard.png"),ImageFormat.Png);
        Click(Hit(352,150));
        using(var b=Paint())b.Save(FileAt("Rendering.png"),ImageFormat.Png);
        if(tab!=DashboardTab.Graphics || Hit(450,250)!=10 || Hit(815,348)!=22 ||
            Hit(945,535)!=53 || targets.ContainsKey(42) || targets.ContainsKey(40))
            throw new Exception("Graphics tab controls");
        foreach(var a in targets)foreach(var other in targets)
            if(a.Key!=other.Key&&a.Value.IntersectsWith(other.Value))throw new Exception("Rendering controls overlap");
        for(int i=0;i<7;i++){
            Click(Hit(450+i*90,250));
            if(LoadSettings().resolution!=sizes[i])throw new Exception("Eye scale button");
        }
        Click(13);
        Click(Hit(570,721));Click(Hit(1120,721));
        if(LoadSettings().glow!=0||Dynamic(GlowBit)||!Dynamic(ReflectionBit))throw new Exception("Glow off or isolation");
        Click(Hit(866,721));Click(Hit(1120,721));
        if(LoadSettings().glow!=1||!Dynamic(GlowBit))throw new Exception("Glow restore");
        Click(Hit(930,626));
        if(settings.reflections!=2||LoadSettings().reflections!=2)throw new Exception("Club save");
        Click(Hit(590,626));
        if(settings.reflections!=0)throw new Exception("Reflections off");
        Click(Hit(770,626));
        if(settings.reflections!=1)throw new Exception("Studio selection");
        Click(Hit(945,535));
        Click(Hit(763,150));
        using(var b=Paint())if(graphicsPage!=3||Hit(180,390)!=410)throw new Exception("Skin page");
        Click(220);
        using(var b=Paint())b.Save(FileAt("Lighting.png"),ImageFormat.Png);
        Click(222);Click(229);Click(230);Click(226);Click(234);Click(236);
        var lighting=LoadSettings();
        if(lighting.environment!=1||lighting.exposure!=5||lighting.contacts!=0||lighting.advanced!=0||lighting.rhythm!=2||lighting.world!=1)throw new Exception("Lighting persistence");
        Click(221);Click(228);Click(231);Click(227);Click(232);Click(235);Click(185);
        using(var b=Paint()){}
        Click(403);
        for(int k=0;k<skins.Count;k++){
            if(!skins[k].Supports(3))continue;
            Click(410+k);var all=LoadSettings();
            if(all.skinA!=k||all.skinMixer!=k||all.skinB!=k)throw new Exception("Skin preset");
        }
        Click(400);Click(410+Math.Min(3,skins.Count-1));Click(401);Click(410+Math.Min(5,skins.Count-1));Click(402);Click(410+Math.Min(7,skins.Count-1));
        string selectedModules=draft.ToString();
        Click(Hit(1050,148));
        if(moduleGeneration==0||draft.ToString()!=selectedModules)throw new Exception("Module refresh");
        var savedSkins=LoadSettings();
        if(savedSkins.skinA!=Math.Min(3,Deck.skins.Count-1)||savedSkins.skinMixer!=Math.Min(5,Deck.skins.Count-1)||savedSkins.skinB!=Math.Min(7,Deck.skins.Count-1))throw new Exception("Independent skins");
        using(var b=Paint())b.Save(FileAt("Skins.png"),ImageFormat.Png);
        Click(403);Click(410);Click(400);Click(181);
        Click(Hit(645,60));
        using(var b=Paint())b.Save(FileAt("Other.png"),ImageFormat.Png);
        if(tab!=DashboardTab.Other || targets.ContainsKey(10) || Hit(1050,735)!=40)
            throw new Exception("Other tab controls");
        if(draft.rotateText!=1||Hit(600,630)!=205||Hit(1000,630)!=206)throw new Exception("Dial text defaults");
        Click(205);if(LoadSettings().rotateText!=0)throw new Exception("Fixed dial text");
        Click(206);if(LoadSettings().rotateText!=1)throw new Exception("Rotating dial text");
        Click(Hit(1160,300));Click(Hit(810,410));
        if(draft.forward!=55||draft.height!=-34)throw new Exception("Position controls");
        reposition=false;Click(Hit(165,525));
        if(!reposition)throw new Exception("Recenter control");
        Click(Hit(528,60));
        using(var b=Paint())b.Save(FileAt("Hands.png"),ImageFormat.Png);
        if(tab!=DashboardTab.Hands || targets.ContainsKey(42))throw new Exception("Hands tab controls");
        Click(Hit(1160,240));Click(61);Click(62);Click(65);
        if(LoadSettings().pitch!=1||LoadSettings().yaw!=-1||LoadSettings().roll!=1)throw new Exception("Angles");
        if(LoadSettings().hand!=105 || LoadSettings().shadows!=3 || LoadSettings().height!=-34)throw new Exception("Autosave");
        if(!PreviewActive(true,true)||PreviewActive(false,true)||PreviewActive(true,false))throw new Exception("Hand preview visibility");
        Click(Hit(525,155));
        using(var b=Paint()){
            if(handPage!=2||Hit(100,330)!=1000000)throw new Exception("Hand picker");
            b.Save(FileAt("HandSkins.png"),ImageFormat.Png);
        }
        for(int h=handStyles.Count-1;h>=0;h--){
            Click(1000000+h);
            Click(Hit(900,236));
            if(handGeneration==0||LoadSettings().handSkin!=h)throw new Exception("Hand skin persistence");
        }
        Click(Hit(400,155));
        if(!PreviewActive(true,true))throw new Exception("Position preview");
        using(var b=Paint())b.Save(FileAt("Alignment.png"),ImageFormat.Png);
        Click(Hit(1160,254));Click(Hit(800,375));Click(175);
        if(LoadSettings().shiftX!=5||LoadSettings().shiftY!=-5||LoadSettings().shiftZ!=5)throw new Exception("Hand offsets");
        Click(Hit(1090,60));
        using(var b=Paint())if(tab!=DashboardTab.Console || Hit(1200,60)!=44 || Hit(155,710)!=43)
            throw new Exception("Console controls");
        Click(Hit(801,60));
        using(var b=Paint())b.Save(FileAt("Midi.png"),ImageFormat.Png);
        if(targets.ContainsKey(72)||targets.ContainsKey(105)||targets.ContainsKey(120))throw new Exception("None exposed MIDI controls");
        Click(104);
        using(var b=Paint())if(!targets.ContainsKey(121))throw new Exception("Set None missing");
        if(tab!=DashboardTab.MIDI||Hit(1100,390)!=72||Hit(1100,490)!=75)throw new Exception("MIDI controls");
        Midi.TestProfiles();
        Click(Hit(415,60));
        using(var b=Paint())b.Save(FileAt("Controls.png"),ImageFormat.Png);
        if(tab!=DashboardTab.Controls||Hit(100,660)!=94)throw new Exception("Controls tab");
        if(draft.resetDelayMs!=250||Hit(870,745)!=207||Hit(1170,745)!=208)throw new Exception("Reset delay controls");
        Click(210);if(LoadSettings().jogGain!=4)throw new Exception("Jog gain");
        Click(209);
        Click(207);if(LoadSettings().resetDelayMs!=200)throw new Exception("Reset delay decrease");
        Click(208);if(LoadSettings().resetDelayMs!=250)throw new Exception("Reset delay increase");
        draft.resetDelayMs=0;Click(207);if(LoadSettings().resetDelayMs!=0)throw new Exception("Reset delay off");
        draft.resetDelayMs=1000;Click(208);if(LoadSettings().resetDelayMs!=1000)throw new Exception("Reset delay limit");
        Click(82);Click(84);Click(89);Click(90);Click(94);
        var saved=LoadSettings();
        if(saved.buttons!=2||saved.sliders!=1||saved.knobs!=3||saved.jogs!=0||saved.smooth!=0)
            throw new Exception("Controls persistence");
        Click(Hit(310,60));
        using(var b=Paint())if(tab!=DashboardTab.Graphics || !targets.ContainsKey(53))throw new Exception("Return to Graphics");
        Click(130);
        using(var b=Paint())b.Save(FileAt("Quality.png"),ImageFormat.Png);
        int beforeTexture=settings.adaptive;
        Click(Hit(460,725));Click(Hit(1100,725));
        if(LoadSettings().texture!=0||LoadSettings().adaptive!=(beforeTexture^TextureBit))throw new Exception("Texture controls");
        for(int k=1;k<=3;k++){
            Click(237+k);
            if(LoadSettings().texture!=k||TextureTarget>(256<<k))throw new Exception("Texture ceiling");
        }
        Click(142);if(LoadSettings().memory!=3||Budget!=512)throw new Exception("Balanced budget");
        Click(144);if(LoadSettings().memory!=0)throw new Exception("Auto budget");
        Click(148);if(LoadSettings().memory!=4||Budget!=1024)throw new Exception("1024 budget");
        Click(141);if(LoadSettings().glow!=0)throw new Exception("Performance glow");
        Click(143);if(LoadSettings().glow!=1||!Dynamic(GlowBit))throw new Exception("Ultra glow");
        Click(159);Click(145);Click(152);
        var q=LoadSettings();
        if(q.filter!=2||q.aa!=2||q.memory!=1||q.cap!=3||Estimate(DesiredSize(),DesiredAA(),DesiredFilter())>128)throw new Exception("Budget or presets");
        displayHz=72;
        using(var b=Paint())if(targets.ContainsKey(153)||targets.ContainsKey(154)||targets.ContainsKey(155))throw new Exception("FPS choices above headset limit");
        displayHz=0;
        Click(6);
        using(var b=Paint())b.Save(FileAt("Stats.png"),ImageFormat.Png);
        for(int i=0;i<nav.Length;i++){
            Click(nav[i]);
            if(PreviewActive(true,true)!=(nav[i]==1))throw new Exception("Preview leaked into another tab");
            using(var b=Paint()){
                if(Hit(1200,60)!=44)throw new Exception("Exit unavailable");
                foreach(var a in targets)foreach(var other in targets)
                    if(a.Key!=other.Key&&a.Value.IntersectsWith(other.Value))throw new Exception("Overlapping controls "+a.Key+" and "+other.Key);
            }
        }
        Click(0);Click(96);Click(97);
        var low=LoadSettings();
        if(low.resolution!=50||low.aa!=1||low.adaptive!=0||low.focus!=0||low.shadows!=0||low.glow!=0)
            throw new Exception("Recovery settings");
        for(int i=0;i<8;i++){
            Click(i==7?167:190+i);
            if(LoadSettings().adaptive!=(2<<i)-1)throw new Exception("Dynamic toggle");
        }
        Click(5);
        using(var b=Paint()){
            if(Hit(310,745)!=203||Hit(470,745)!=204)throw new Exception("Laser anchor hit targets");
        }
        if(LoadSettings().anchor!=0)throw new Exception("Palm default");
        Click(204);
        if(LoadSettings().anchor!=1)throw new Exception("Index anchor");
        Click(203);
        if(LoadSettings().anchor!=0)throw new Exception("Palm anchor");
        Click(201);
        if(LoadSettings().pointer!=1)throw new Exception("Pointer setting");
        Click(2);
        using(var b=Paint())Click(Hit(1050,735));
        if(LoadSettings().ToString()!=new Options().ToString())throw new Exception("Restore defaults");
        File.Delete(prefs);

        logs=Path.Combine(Path.GetDirectoryName(prefs),"LogTest-"+Guid.NewGuid());
        Directory.CreateDirectory(logs);
        string recent=Path.Combine(logs,"OVRDeck-"+DateTime.Today.AddDays(-6).ToString("yyyy-MM-dd")+".log");
        string expired=Path.Combine(logs,"OVRDeck-"+DateTime.Today.AddDays(-7).ToString("yyyy-MM-dd")+".log");
        File.WriteAllText(recent,"test");File.WriteAllText(expired,"test");
        Rotate();
        if(File.Exists(expired)||!File.Exists(recent))throw new Exception("Log rotation");
        File.Delete(recent);Directory.Delete(logs);
        Console.WriteLine("Dashboard controls and seven-day retention passed.");
        foreach(int aa in samples){
            try{using(var test=new Surface(1024,aa))Console.WriteLine(aa+"x created");}
            catch(Exception){ResetGPU();if(aa!=8)throw;Console.WriteLine("8x unavailable");}
        }
    }
}

