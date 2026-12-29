using System;
using System.IO;
using System.Drawing;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Valve.VR;

partial class Deck {
    [StructLayout(LayoutKind.Sequential)]
    struct Stats { public float gpu; public int triangles,draws,unique; }
    static Stats stats;
    [DllImport("DeckRenderer.dll")] static extern int BudgetMiB(out int used);
    static int autoBudget=256;
    static readonly int[] budgets={0,128,256,512,1024},rates={0,30,45,60,72,90,120};
    static readonly string[] filters={"None","FXAA","SMAA"};
    static int Budget {get{return settings.memory==0?autoBudget:budgets[settings.memory];}}
    static void RefreshBudget(){
        int used;int mb=BudgetMiB(out used);
        // DXGI's local budget belongs to this process. Reserve most for other consumers.
        autoBudget=mb==0?256:mb<2048?128:mb<6144?256:512;
        if(surface!=null&&surface.size>0){
            // Keep room for eye buffers even if the previous budget check
            // already reduced their size. Avoid a resolution/texture seesaw.
            int n=RequestedEye;
            int eyes=Estimate(n,settings.aa,settings.filter)-SceneMiB;
            int reserve=Math.Min(eyes,(Budget-FixedMiB)*3/4);
            TexturePressure(mb==0?int.MaxValue:mb-used,SceneMiB+reserve,Budget,surface.Growth);
        }
    }
    static bool distant;
    static int DesiredFilter(){int level=Level(PostBit);return level>=3?0:level==2?Math.Min(1,settings.filter):settings.filter;}
    static int BytesPerPixel(int aa,int filter){return (aa==1?16:12+8*aa)+(filter==2?6:0);}
    const int FixedMiB=94;
    static int SceneMiB {get{return FixedMiB+Rack.sections.Count*6+((materialBytes+1048575)>>20);}}
    static int Estimate(int n,int aa,int filter){return SceneMiB+EyeCost(n,BytesPerPixel(aa,filter));}
    static float displayHz;
    static float Target(float hz){return settings.cap==0?hz:Math.Min(hz,rates[settings.cap]);}
    static readonly MonitorData monitor=new MonitorData();
    sealed class MonitorData {
        struct Point {
            public float fps,hz,cpu,gpu,scene;
            public int skips,size,rows,aa,filter,mb,triangles,draws,tier;
            public uint drops;
            public long time;
        }
        readonly Point[] history=new Point[120];
        int next,length,count,skipped;
        long from=-1;
        double totalCPU,totalGPU;
        public float scene;
        public uint dropped;
        long previous=-1,intervalTicks;
        int intervals;
        public void Pause(){previous=-1;intervalTicks=intervals=0;from=-1;totalCPU=totalGPU=count=skipped=0;dropped=0;}
        public void Tick(long now,float hz,bool rendered,bool missed,long begin){
            if(from<0)from=now;
            if(missed)skipped++;
            if(rendered){
                long current=Stopwatch.GetTimestamp();
                if(previous>=0){intervalTicks+=current-previous;intervals++;}
                previous=current;
                count++;
                totalCPU+=(Stopwatch.GetTimestamp()-begin)*1000.0/Stopwatch.Frequency;
                totalGPU+=stats.gpu;
            }
            if(now-from<500)return;
            var point=new Point{time=now,fps=intervals==0?0:(float)(intervals*(double)Stopwatch.Frequency/intervalTicks),hz=hz,cpu=(float)(totalCPU/Math.Max(1,count)),
                gpu=(float)(totalGPU/Math.Max(1,count)),scene=scene,drops=dropped,skips=skipped,
                size=surface.size,rows=surface.height,aa=surface.samples,filter=surface.filter,mb=SceneMiB+(int)Math.Ceiling(surface.size*(double)surface.height*BytesPerPixel(surface.samples,surface.filter)/1048576),
                triangles=stats.triangles,draws=stats.draws,tier=Tier};
            history[next]=point;next=(next+1)%history.Length;length=Math.Min(length+1,history.Length);
            Pause();from=now;
        }
        Point Sample(int offset){return history[(next+history.Length-1-offset)%history.Length];}
        public string Summary(){
            if(length==0)return "Waiting for active frames";
            var p=Sample(0);
            return String.Format("{0:F1} fps   /   {1:F0} Hz     CPU {2:F2} ms     GPU {3:F2} ms     SteamVR GPU {4:F2} ms",p.fps,p.hz,p.cpu,p.gpu,p.scene);
        }
        public void Export(){
            try{
                Directory.CreateDirectory(logs);
                string name="Frames-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".csv";
                using(var file=new StreamWriter(Path.Combine(logs,name))){
                    file.WriteLine("uptime_ms,overlay_fps,hz,overlay_cpu_wall_ms,overlay_gpu_ms,steamvr_gpu_ms,sampled_drops,gpu_busy_skips,eye_px,msaa,post,estimate_mib,triangles,draw_calls,tier,eye_height_px");
                    for(int i=length-1;i>=0;i--){
                        var p=Sample(i);
                        file.WriteLine(String.Format(CultureInfo.InvariantCulture,"{0},{1:F2},{2},{3:F3},{4:F3},{5:F3},{6},{7},{8},{9},{10},{11},{12},{13},{14},{15}",
                            p.time,p.fps,p.hz,p.cpu,p.gpu,p.scene,p.drops,p.skips,p.size,p.aa,filters[p.filter],p.mb,p.triangles,p.draws,p.tier,p.rows));
                    }
                }
                status="Saved "+name;
            }catch(Exception e){status="Export failed";Console.WriteLine(e.Message);}
        }
        public void Paint(Graphics g){
            var p=Sample(0);
            Text(g,"LAST ACTIVE FRAMES    /    Paused while the dashboard is open",48,154,22,mint,true);
            Text(g,Summary(),48,201,27,Color.White,true);
            Text(g,p.size+"×"+p.rows+" per eye     "+p.aa+"x samples     "+filters[p.filter]+" post     Tier "+p.tier+"     ~"+p.mb+" MiB     "+p.triangles+" triangles     "+p.draws+" draws",48,268,23,dim);
            string hint=p.skips>0?"GPU still busy":p.scene>900/p.hz?"High scene GPU time":p.gpu>1?"Overlay GPU above 1 ms":p.cpu>.5?"CPU / submission above 0.5 ms":"Within overlay timing targets";
            Text(g,"Sampled drops "+p.drops+"     Busy skips "+p.skips+"     "+(length==0?"":hint),48,313,24,Color.White);
            Text(g,"Overlay frame cost    /    last 60 active seconds    /    0–3 ms",48,387,21,dim);
            Text(g,"CPU",1000,387,22,Color.Orange,true);Text(g,"GPU",1120,387,22,mint,true);
            for(int j=0;j<=3;j++)g.DrawLine(Pens.SlateGray,52,610-58*j,1228,610-58*j);
            for(int k=0;k<2;k++)using(var pen=new Pen(k==0?Color.Orange:mint,3)){
                float last=0;
                for(int j=0;j<length;j++){
                    var a=Sample(j);
                    float y=610-58*Math.Min(3,k==0?a.cpu:a.gpu);
                    if(j>0)g.DrawLine(pen,1228-9.8f*(j-1),last,1228-9.8f*j,y);
                    last=y;
                }
            }
            Button(g,130,50,664,280,"Performance");
            Button(g,131,350,664,240,"Export CSV");
            Button(g,43,610,664,240,"Open logs");
            Text(g,status,862,681,19,dim);
        }
    }

    static void SetQuality(int id){
        if(id>=140&&id<=143){
            int k=id-140;
            draft.resolution=new[]{50,75,100,200}[k];draft.aa=new[]{1,1,2,4}[k];
            draft.memory=new[]{1,2,3,4}[k];draft.cap=new[]{1,3,0,0}[k];
            draft.shadows=k;draft.filter=k==1?1:0;
            draft.texture=k==0?0:k==1?2:3;draft.adaptive=k==0?0:511;draft.glow=draft.detail=draft.reflections=draft.mesh=k<2?0:1;
        }
        if(id>=144&&id<=148)draft.memory=id-144;
        if(id>=149&&id<=155)draft.cap=id-149;
        if(id>=156&&id<=158)draft.filter=id-156;
        if(id==159){draft.filter=2;draft.aa=2;}
        if(id==160)draft.detail=1-draft.detail;
        if(id==161||id==163||id==164)draft.reflections=id==161?0:id-162;
        if(id==162)draft.nearOnly=1-draft.nearOnly;
    }
}
