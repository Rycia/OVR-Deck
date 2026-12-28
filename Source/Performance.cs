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
    static double ResolutionFraction(double usage){
        if(usage<=.50)return 1;
        if(usage<=.75)return 1-2*(usage-.50);
        return Math.Max(0,(.90-usage)/.30);
    }
    static int BudgetResolution(int ceiling,int bytes,int scene,int budget,bool dynamicSize,int tier){
        int floor=ScaledEye(25);
        ceiling=Math.Max(floor,ceiling);
        int fit=(int)Math.Sqrt(Math.Max(0,budget-scene)*1048576.0/bytes*LongEye*LongEye/eyeWidth/eyeRows);
        while(fit>floor&&EyeCost(fit,bytes)+scene>budget)fit--;
        int highest=Math.Max(floor,Math.Min(ceiling,fit));
        if(!dynamicSize||highest==floor)return highest;
        // Solve against candidate allocations, never the previous render size.
        // This monotone search cannot alternate between high and low targets.
        int fixedCost=budget==128?FixedMiB:0;
        int low=floor,high=highest;
        while(low<high){
            int n=(low+high+1)/2;
            double use=(scene-fixedCost+Columns(n)*(double)Rows(n)*bytes/1048576)/(budget-fixedCost);
            double fraction=Math.Min(ResolutionFraction(use),1-.05*tier);
            if(n<=floor+(ceiling-floor)*fraction)low=n;
            else high=n-1;
        }
        return low==ceiling?low:Math.Max(floor,low/16*16);
    }
    static int DesiredSize(){
        int ceiling=RequestedEye;
        if(Dynamic(ResolutionBit)&&ceiling>LongEye)
            ceiling=Math.Min(ceiling,ScaledEye(100+quality.boost*25));
        return BudgetResolution(ceiling,
            BytesPerPixel(DesiredAA(),DesiredFilter()),SceneMiB,Budget,
            Dynamic(ResolutionBit),Level(ResolutionBit));
    }
    static int DesiredAA(){
        int level=Level(SampleBit);
        int a=Math.Min(settings.aa,level==0?8:level==1?4:level==2?2:1);
        if(Dynamic(SampleBit)&&distant)a=Math.Min(a,2);
        // If AA is adaptive, favor legible displays over subpixel coverage.
        int minimum=Dynamic(SampleBit)?Math.Min(ScaledEye(75),RequestedEye):ScaledEye(25);
        while(a>1&&Estimate(minimum,a,DesiredFilter())>Budget)a/=2;
        return a;
    }
    static int DesiredShadows(){
        if(Dynamic(ShadowBit)&&distant)return 0;
        return Math.Min(settings.shadows,Math.Max(0,3-Level(ShadowBit)));
    }
    sealed class Quality {
        public int level,boost;
        int surplus;
        long start=-1;
        int warmup=2,overBudget;
        int count,bad,good,samples,pressure,heavy,cooldown;
        uint lastIndex;
        public void Pause(){start=-1;warmup=2;surplus=0;count=bad=good=samples=pressure=heavy=overBudget=0;}
        public void Reset(){Pause();level=boost=surplus=0;cooldown=0;}
        public void Evaluate(float fps,float hz,bool stressed,bool headroom){
            if(warmup>0){warmup--;return;}
            if(fps<hz*.86f||stressed){
                surplus=0;
                if(boost>0){good=0;if(++bad>=2){boost=0;cooldown=8;bad=0;}return;}
                good=0;
                if(level<4&&++bad>=2){
                    level=Math.Min(4,level+(fps<hz*.58f?2:1));bad=0;cooldown=8;
                }
            }else{
                bad=0;
                if(cooldown>0){cooldown--;return;}
                if(level==0&&fps>=hz*.97f&&headroom&&Dynamic(ResolutionBit)&&settings.resolution>100){
                    if(++surplus>=6){boost=Math.Min((settings.resolution-100)/25,boost+1);surplus=0;}
                }else surplus=0;
                if(level>0&&fps>=hz*.94f&&headroom){
                    if(++good>=6){level=Math.Max(0,level-1);good=0;}
                }else good=0;
            }
        }
        public void Tick(long now,float hz,bool rendered){
            if(start<0){start=now;return;}
            if(rendered){
                count++;
                if(stats.gpu>200f/hz)overBudget++;
            }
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
            int old=level,oldBoost=boost;
            if((settings.adaptive&~TextureBit)!=0)Evaluate(fps,Target(hz),
                count>=5&&overBudget*4>=count||samples>=3&&pressure*4>=samples,
                overBudget*10<count&&(samples<3||(heavy*5<samples&&pressure*10<samples)));
            if(old!=level||oldBoost!=boost)dirty=true;
            if(old!=level)
                Console.WriteLine("Overlay "+fps.ToString("F1")+" fps / "+hz+" Hz, stressed samples "+pressure+"/"+samples+", quality tier "+level);
            count=samples=pressure=heavy=overBudget=0;start=now;
        }
    }
    static void VerifyQuality(){
        if(!AllowScene(123,456)||!AllowScene(123,123)||AllowScene(123,456)||!AllowScene(123,123)||!AllowScene(789,456))
            throw new Exception("Scene focus transition");
        armedScene=0;
        Console.WriteLine("Launcher, foreground, tab-out, resume and new scene passed.");
        if(new Options().memory!=3||ResolutionFraction(.5)!=1||ResolutionFraction(.75)!=.5||ResolutionFraction(.90)!=0)
            throw new Exception("VRAM defaults and anchors");
        VerifyEyes();
        int combinations=0;
        foreach(int ceiling in new[]{1024,2048,2880,3072,4096})
        foreach(int bytes in new[]{16,22,28,34,44,50,76,82})
        foreach(int scene in new[]{97,105,125,126,210,500})
        for(int tier=0;tier<=4;tier++){
            int last=ScaledEye(25);
            foreach(int budget in new[]{128,256,512,1024}){
                int n=BudgetResolution(ceiling,bytes,scene,budget,true,tier);
                if(n<last||n>ceiling||n>ScaledEye(25)&&scene+EyeCost(n,bytes)>budget||
                    BudgetResolution(ceiling,bytes,scene,budget,false,tier)<n)
                    throw new Exception("VRAM scale "+budget+" / "+scene+" / "+n);
                last=n;combinations++;
            }
        }
        Console.WriteLine(combinations+" budget, skin, AA and quality combinations passed");
        foreach(int budget in new[]{128,256,512,1024}){
            int scene=budget==128?97:125;
            int bytes=budget==128?16:28;
            Console.WriteLine("Budget {0} MiB: 2K -> {1}, 4K -> {2}",budget,
                BudgetResolution(2048,bytes,scene,budget,true,0),BudgetResolution(4096,bytes,scene,budget,true,0));
        }
        var original=settings;
        int oldLevel=quality.level;
        settings=new Options{resolution=100,aa=4,shadows=2,filter=2,memory=4};
        for(int flags=0;flags<256;flags++)for(int k=0;k<5;k++){
            settings.adaptive=flags;quality.level=k;
            if(GlowMode()!=((flags&GlowBit)==0||k<2?2:1)||DesiredSize()>2048||DesiredAA()>4||DesiredShadows()>2||DesiredFilter()>2||
               ((flags&1)==0&&DesiredSize()!=2048)||((flags&2)==0&&DesiredAA()!=4)||
               ((flags&4)==0&&DesiredFilter()!=2)||((flags&8)==0&&DesiredShadows()!=2))
                throw new Exception("Dynamic limits");
        }
        settings.resolution=200;settings.aa=1;settings.adaptive=ResolutionBit;quality.Reset();
        if(DesiredSize()!=2048)throw new Exception("Premature supersampling");
        for(int k=0;k<26;k++)quality.Evaluate(90,90,false,true);
        if(DesiredSize()!=4096)throw new Exception("Unused supersampling headroom");
        quality.Evaluate(45,90,true,false);
        if(DesiredSize()!=4096)throw new Exception("Isolated supersampling hitch");
        quality.Evaluate(45,90,true,false);
        if(DesiredSize()!=2048)throw new Exception("Supersampling pressure");
        quality.Reset();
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
        q.Reset();
        for(int j=0;j<3;j++)q.Evaluate(45,90,false,true);
        if(q.level!=0)throw new Exception("Cold start or isolated hitch");
        for(int j=0;j<3;j++)q.Evaluate(45,90,false,true);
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
