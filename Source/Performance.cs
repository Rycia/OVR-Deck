using System;
using System.Runtime.InteropServices;
using Valve.VR;
partial class Deck {
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint pid);
    static uint armedScene;
    static bool AllowScene(uint scene,uint foreground){
        // Launching from Explorer or a desktop shortcut gives the launcher
        // focus. Only an observed transition away from the scene is tab-out.
        if(armedScene!=scene)armedScene=0;
        if(settings.focus==0){armedScene=0;return true;}
        if(scene!=0&&scene==foreground)armedScene=scene;
        return armedScene==0||scene==foreground;
    }
    static bool Focused(){
        uint pid;
        GetWindowThreadProcessId(GetForegroundWindow(),out pid);
        return AllowScene(OpenVR.Applications.GetCurrentSceneProcessId(),pid);
    }
    static readonly Quality quality=new Quality();
    static int activeShadows=-1;
    const int ResolutionBit=1,SampleBit=2,PostBit=4,ShadowBit=8,ReflectionBit=16,MeshBit=32,HandBit=64,GlowBit=128;
    // Keep visible near-field light even on a busy compositor. At lower
    // tiers only the extra reflected lookup and distant spill are dropped.
    static int GlowMode(){
        if(settings.glow==0||Dynamic(GlowBit)&&distant)return 0;
        return Level(GlowBit)>=2?1:2;
    }
    static bool Dynamic(int bit){return (settings.adaptive&bit)!=0;}
    static int Tier {get{return settings.adaptive!=0?quality.level:0;}}
    static int Level(int bit){return Dynamic(bit)?quality.level:0;}
    static bool Reduce(int bit){return Dynamic(bit)&&(distant||quality.level>=3);}
    static int DesiredSize(){
        int limit=settings.resolution==0?autoSize:settings.resolution;
        int bytes=BytesPerPixel(DesiredAA(),DesiredFilter());
        int budgetLimit=(int)Math.Sqrt(Math.Max(0,Budget-SceneMiB)*1048576.0/bytes)/16*16;
        limit=Math.Min(limit,Math.Max(1024,budgetLimit));
        if(Dynamic(ResolutionBit)&&distant)limit=Math.Min(limit,1536);
        int level=Level(ResolutionBit);
        return Math.Min(limit,level==0?4096:level==1?2560:level==2?1920:level==3?1536:1024);
    }
    static int DesiredAA(){
        int level=Level(SampleBit);
        int a=Math.Min(settings.aa,level==0?8:level==1?4:level==2?2:1);
        if(Dynamic(SampleBit)&&distant)a=Math.Min(a,2);
        while(a>1&&Estimate(1024,a,DesiredFilter())>Budget)a/=2;
        return a;
    }
    static int DesiredShadows(){
        if(Dynamic(ShadowBit)&&distant)return 0;
        return Math.Min(settings.shadows,Math.Max(0,3-Level(ShadowBit)));
    }
    sealed class Quality {
        public int level=3;
        long start=-1;
        int count,bad,good,samples,pressure,heavy,cooldown;
        uint lastIndex;
        public void Pause(){start=-1;count=bad=good=samples=pressure=heavy=0;}
        public void Reset(){Pause();level=3;cooldown=0;}
        public void Evaluate(float fps,float hz,bool stressed,bool headroom){
            if(fps<hz*.86f||stressed){
                good=0;
                if(level<4&&(++bad>=2||fps<hz*.58f)){
                    level=Math.Min(4,level+(fps<hz*.58f?2:1));bad=0;cooldown=8;
                }
            }else{
                bad=0;
                if(cooldown>0){cooldown--;return;}
                if(level>0&&fps>=hz*.94f&&headroom){
                    if(++good>=6){level=Math.Max(0,level-1);good=0;}
                }else good=0;
            }
        }
        public void Tick(long now,float hz,bool rendered){
            if(start<0){start=now;return;}
            if(rendered)count++;
            if(rendered&&count%5==0&&OpenVR.Compositor!=null){
                var timing=new Compositor_FrameTiming{m_nSize=(uint)Marshal.SizeOf(typeof(Compositor_FrameTiming))};
                if(OpenVR.Compositor.GetFrameTiming(ref timing,0)&&timing.m_nFrameIndex!=lastIndex){
                    lastIndex=timing.m_nFrameIndex;
                    monitor.scene=timing.m_flTotalRenderGpuMs;monitor.dropped+=timing.m_nNumDroppedFrames;
                    float budget=1000f/hz;
                    samples++;
                    if(timing.m_nNumDroppedFrames>0||timing.m_flClientFrameIntervalMs>budget*1.25f||
                       timing.m_flTotalRenderGpuMs>budget)pressure++;
                    if(timing.m_flTotalRenderGpuMs>budget*.81f)heavy++;
                }
            }
            if(now-start<1000)return;
            float fps=count*1000f/(now-start);
            int old=level;
            if(settings.adaptive!=0)Evaluate(fps,Target(hz),stats.gpu>1.6f||samples>=3&&pressure*4>=samples,
                stats.gpu<.92f&&(samples<3||(heavy*5<samples&&pressure*10<samples)));
            if(old!=level)
                Console.WriteLine("Overlay "+fps.ToString("F1")+" fps / "+hz+" Hz, stressed samples "+pressure+"/"+samples+", quality tier "+level);
            count=samples=pressure=heavy=0;start=now;
        }
    }
    static void VerifyQuality(){
        if(!AllowScene(123,456)||!AllowScene(123,123)||AllowScene(123,456)||!AllowScene(123,123)||!AllowScene(789,456))
            throw new Exception("Scene focus transition");
        armedScene=0;
        Console.WriteLine("Launcher, foreground, tab-out, resume and new scene passed.");
        var original=settings;
        int oldLevel=quality.level;
        settings=new Options{resolution=2048,aa=4,shadows=2,filter=2,memory=4};
        for(int flags=0;flags<256;flags++)for(int k=0;k<5;k++){
            settings.adaptive=flags;quality.level=k;
            if(GlowMode()!=((flags&GlowBit)==0||k<2?2:1)||DesiredSize()>2048||DesiredAA()>4||DesiredShadows()>2||DesiredFilter()>2||
               ((flags&1)==0&&DesiredSize()!=2048)||((flags&2)==0&&DesiredAA()!=4)||
               ((flags&4)==0&&DesiredFilter()!=2)||((flags&8)==0&&DesiredShadows()!=2))
                throw new Exception("Dynamic limits");
        }
        settings.adaptive=GlowBit;quality.level=0;distant=true;
        if(GlowMode()!=0)throw new Exception("Distant glow");
        distant=false;settings.glow=0;
        if(GlowMode()!=0)throw new Exception("Glow cap");
        settings=original;quality.level=oldLevel;
        Console.WriteLine("1280 independent quality combinations passed.");
        var q=new Quality();
        int saved=settings.cap;
        foreach(float hz in new[]{30f,59.94f,72f,80f,90f,100f,120f,144f}){
            for(int k=0;k<rates.Length;k++){
                settings.cap=k;
                if(Target(hz)>hz||FrameClock.Interval(hz)*((double)hz)<System.Diagnostics.Stopwatch.Frequency)
                    throw new Exception("Headset cadence ceiling");
            }
        }
        settings.cap=saved;
        Console.WriteLine("Headset cadence ceiling passed for 56 rate combinations.");
        q.Evaluate(45,90,false,true);
        if(q.level!=4)throw new Exception("Slow frame response");
        for(int j=0;j<35;j++)q.Evaluate(90,90,false,true);
        if(q.level!=0)throw new Exception("Quality restoration");
        q.Evaluate(90,90,true,false);q.Evaluate(90,90,true,false);
        if(q.level!=1)throw new Exception("Compositor pressure ignored");
        for(int j=0;j<20;j++)q.Evaluate(90,90,false,false);
        if(q.level!=1)throw new Exception("Insufficient headroom");
        Console.WriteLine("Dynamic downshift, headroom and restoration passed.");
    }
}
