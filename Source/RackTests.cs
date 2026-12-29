using System;
using System.Linq;
using System.Xml.Linq;
using System.Numerics;
using System.Diagnostics;
partial class Deck {
    partial class LocalPlayer {
        static void CheckRack(bool condition,string what){
            if(!condition)throw new Exception("Module test: "+what);
        }
        static void RackShot(string name){
            using(var b=Paint())b.Save(FileAt(name+".png"),System.Drawing.Imaging.ImageFormat.Png);
        }
        static void VerifyRack(Stereo view,Valve.VR.HmdMatrix34_t head,string wav){
            var offsets=new[]{Vector3.Zero,Vector3.Zero};
            var rigs=new Rig[0];
            if(!PlayerB.enabled)PlayerB.LibraryClick(300);
            prefs=FileAt("rack-test-settings.txt");draft=settings.Copy();
            Click((int)DashboardTab.Modules);current=PlayerA;
            // Exhaust all parent assignments of the two submixers and six decks.
            int valid=0;
            for(int i=0;i<6561;i++){
                var p=Plan.Preset(3);int k=i;
                foreach(int id in p.order)if(id!=7){p.output[id]=7+k%3;k/=3;}
                bool legal=p.output[8]!=8&&p.output[9]!=9&&!(p.output[8]==9&&p.output[9]==8)&&
                    p.order.All(id=>p.Inputs(id).Length<=6);
                CheckRack(p.Valid()==legal,"graph "+i);
                if(legal)valid++;
            }
            Console.WriteLine("Module routes: {0} valid / 6561 assignments",valid);
            head.m3=0;head.m7=.66f;head.m11=1.1f;
            view.mask=15;view.lod=0;
            for(int i=0;i<4;i++){
                Click(60000+i);
                CheckRack(players.Count==new[]{2,3,4,6}[i]&&Rack.plan.Valid(),"preset "+i+" "+rackMessage);
                foreach(var p in players){
                    if(p.song==null){p.Load(wav);p.WaitForPlayer();}
                    CheckRack(p.song!=null&&p.lamp==p.Control(36)&&p.level==p.Control(20),"binding "+p.letter);
                    p.browsing=p.typing=false;p.now+=1000;
                }
                Change();view.Reanchor();
                view.Render(head,offsets,rigs,0,false);
                view.BoothPreview("Rack"+i+".png");
                var clock=Stopwatch.StartNew();
                var samples=new float[121];
                for(int j=-160;j<samples.Length;j++){
                    while(!surface.Ready()){
                        if(clock.ElapsedMilliseconds>30000)throw new TimeoutException("Rack benchmark");
                        System.Threading.Thread.Yield();
                    }
                    view.Render(head,offsets,rigs,0,false);
                    if(j>=0)samples[j]=stats.gpu;
                }
                Array.Sort(samples);
                Console.WriteLine("Rack {0} eye {1} GPU median {2:F3} p95 {3:F3} ms draws {4} triangles {5} scene {6} MiB",
                    presets[i],surface.size,samples[60],samples[114],stats.draws,stats.triangles,SceneMiB);
            }
            // One material bank per node. Verify the independent lighting pass
            // has visible receivers and hiding an instance reduces submissions.
            int priorGlow=settings.glow;
            settings.glow=0;view.Render(head,offsets,rigs,0,false);
            var dark=surface.Capture();int full=stats.triangles;
            Rack.sections[0].visible=false;view.Render(head,offsets,rigs,0,false);
            CheckRack(stats.triangles<full,"hidden deck");
            Rack.sections[0].visible=true;settings.glow=1;view.Render(head,offsets,rigs,0,false);
            int changed=0;var lit=surface.Capture();
            for(int k=0;k<lit.Length;k++)if(lit[k]!=dark[k])changed++;
            CheckRack(changed>1000,"light spill");
            Console.WriteLine("Module culling passed, glow changed "+changed+" stereo pixels.");
            settings.glow=priorGlow;
            Click(60018);RackShot("Modules");
            CheckRack(Hit(125,680)==60015&&Hit(600,735)==60025&&Hit(770,735)==60026,"panel targets");
            Click(60024);RackShot("ModuleSkins");Click(60027);
            foreach(var p in players){
                var ray=p.bottom+rise*75+front*240;
                CheckRack(p.Point(0,ray,-front,true,false),"ray "+p.letter);
                CheckRack(!players.Any(q=>q!=p&&q.Point(0,ray,-front,true,false)),"ray overlap");
            }
            booth.Cancel();
            Click(60013);Click(60024);Click(411);
            Click(60019);Click(60024);Click(412);
            CheckRack(Rack.Style(3)==1&&Rack.Style(9)==2&&Rack.Style(8)==0,"independent finishes");
            view.Render(head,offsets,rigs,0,false);view.BoothPreview("RackSkins.png");
            Click(60013);Click(60024);Click(410);
            Click(60019);Click(60024);Click(410);
            var e=Rack.deck[5];var clip=e.song;int pos=e.frame;
            Click(60015);Click(60020);
            CheckRack(e.song==clip&&e.frame==pos&&Rack.plan.order[6]==5,"reorder");
            Click(60023);CheckRack(current==e&&tab==DashboardTab.Library,"source selection");
            RackShot("RackLibrary");Click((int)DashboardTab.Modules);
            Click(60021);Click(60025);CheckRack(Rack.plan.order.Count==9&&rackMessage!="","deck limit");
            Click(60026);CheckRack(Rack.plan.order.Count==9&&rackMessage!="","mixer limit");
            Click(60018);Click(60039);
            CheckRack(Rack.plan.output[8]==9,"third layer");
            Click(60019);Click(60038);CheckRack(Rack.plan.output[9]==7&&rackMessage!="","cycle");
            CheckRack(Plan.Read(XElement.Load(config).Element("modules")).output[8]==9,"save and reload");
            var f=Rack.live.First(t=>t.ch==8&&t.code==20);
            var m=Rack.live.First(t=>t.section.node==9&&t.code==30);
            var pflKey=Rack.live.First(t=>t.ch==8&&t.code==37);
            Rack.Dispatch(f,0);CheckRack(Rack.Level(1,1)==0&&Rack.Level(4,1)>0,"group isolation");
            Rack.Dispatch(pflKey,127);CheckRack(Rack.GroupCue(1)&&Rack.Level(1,1,true)>0&&!Rack.GroupCue(6),"group PFL");
            Rack.Dispatch(pflKey,127);Rack.Dispatch(f,127);Rack.Dispatch(m,0);
            CheckRack(Rack.Level(1,1)==0&&Rack.Level(6,1)==0,"nested gain");
            Rack.Dispatch(m,64);
            CheckRack(Rack.live.Where(t=>t.section.node==9&&t.code==30).All(t=>Math.Abs(t.value-.5f)<.01f),"linked masters");
            Rack.Dispatch(e.level,127);CheckRack(e.volume>.39f,"deck E fader");
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"--rack-audio")>=0){
                headphones="";phonesLevel=0;
                foreach(var p in players){
                    p.volume=0;p.Mix();p.Seek(0,true);
                    CheckRack(p.playing&&MutedTestLevel(p.song.clip,0)==0,"muted voice "+p.letter);
                }
                foreach(var p in players)Rack.Dispatch(p.level,64);
                Rack.Dispatch(f,0);
                System.Threading.Thread.Sleep(220);
                foreach(var p in players){
                    p.Tick(p.now+220);
                    float level=MutedTestLevel(p.song.clip,0);
                    CheckRack(p.playing&&p.frame>0&&Math.Abs(level-(p.channel<=3?0:.4f*64/127))<.001,"muted split "+p.letter);
                }
                Rack.Dispatch(f,127);Rack.Dispatch(m,32);
                foreach(var p in players){
                    CheckRack(Math.Abs(MutedTestLevel(p.song.clip,0)-.2f*64/127)<.001,"nested voice "+p.letter);
                    p.Seek(p.frame,false);
                }
                Rack.Dispatch(m,64);
                Console.WriteLine("Six simultaneous muted XAudio2 clocks and three-level source gains passed.");
            }
            e.playing=true;Click(60000);e.playing=false;CheckRack(players.Count==6&&rackMessage!="","pause guard");
            Click(60018);Click(60022);CheckRack(Rack.plan.output[1]==9&&players.Count==6,"reparent");
            Click(60019);Click(60022);CheckRack(Rack.plan.Inputs(7).Length==6,"six channels");
            view.Render(head,offsets,rigs,0,false);view.BoothPreview("SixInputs.png");
            // Five direct inputs and a three-input bus including the empty
            // third mixer exercise the maximum of twelve rendered sections.
            Click(60011);Click(60026);
            CheckRack(picked==8&&Rack.plan.output[1]==8&&Rack.plan.Inputs(7).Length==6,"insert into full main");
            Click(60012);Click(60026);Click(60038);Click(60012);Click(60038);
            CheckRack(Rack.sections.Count==12,"maximum width");
            view.Render(head,offsets,rigs,0,false);
            Click(60000);Click(60026);CheckRack(picked==8,"add bus");
            Click(60025);CheckRack(picked==3,"add deck");Click(60038);
            CheckRack(Rack.plan.output[3]==8,"connect");
            Click(60011);Click(60022);Click(60012);Click(60022);Click(60013);Click(60022);
            CheckRack(players.Count==1&&current.channel==3&&rackMessage!="","last deck");
            Click(60018);Click(60022);CheckRack(Rack.sections.Count==2,"single deck");
            view.Render(head,offsets,rigs,0,false);view.BoothPreview("Single.png");
            Click(60000);CheckRack(Rack.plan.Classic&&players.Count==2&&Rack.live.Count==0,"classic");
            view.Render(head,offsets,rigs,0,false);
            Console.WriteLine("Module presets, limits, mixer layers, reordering, monitoring and graph persistence passed.");
        }
    }
}
