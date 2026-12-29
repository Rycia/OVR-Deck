using System;
using System.Numerics;
using Valve.VR;

partial class Deck {
    partial class Stereo {
        readonly int[] ends=new int[8],rects=new int[8];
        public int mask=63,lod;
        bool configured;
        public bool reference;
        float horizontal=1.25f,vertical=1.25f;
        public void Configure(CVRSystem vr){
            configured=true;horizontal=vertical=1.25f;
            for(int i=0;i<2;i++){
                float l=0,r=0,t=0,b=0;
                vr.GetProjectionRaw((EVREye)i,ref l,ref r,ref t,ref b);
                horizontal=Math.Max(horizontal,Math.Max(Math.Abs(l),Math.Abs(r))+.18f);
                vertical=Math.Max(vertical,Math.Max(Math.Abs(t),Math.Abs(b))+.18f);
            }
        }
        // Test conservative spheres against the union of the eye frusta.
        bool InSight(HmdMatrix34_t h,Vector3 p,float radius){
            var ray=p-Pos(h);
            float d=-Vector3.Dot(ray,Back(h));
            radius+=.065f;
            return d+radius>.032f &&
                Math.Abs(Vector3.Dot(ray,new Vector3(h.m0,h.m4,h.m8)))<=horizontal*d+radius*(float)Math.Sqrt(1+horizontal*horizontal)&&
                Math.Abs(Vector3.Dot(ray,new Vector3(h.m1,h.m5,h.m9)))<=vertical*d+radius*(float)Math.Sqrt(1+vertical*vertical);
        }
        public bool Visible(HmdMatrix34_t h,Rig[] rigs,bool preview=false){
            mask=lod=0;
            if(!preview&&InSight(h,center-z*.06f,.615f+Rack.Extra)){
                mask=8;
                if(Rack.Custom){
                    foreach(var section in Rack.sections){
                        section.visible=InSight(h,center+x*(section.offset*.001f),.36f);
                        if(section.visible)mask|=1<<section.template;
                    }
                }else for(int i=0;i<3;i++)if(InSight(h,center+x*(booth.modules[i].offset*.001f),(i!=2&&PlayerA.enabled||i!=0&&PlayerB.enabled)?.35f:.254f))mask|=1<<i;
            }
            for(int i=0;i<rigs.Length;i++){
                if(!rigs[i].visible)continue;
                var p=rigs[i].joints;
                var middle=(p[1]+p[12])*.5f;
                if(!InSight(h,middle,.23f))continue;
                // Hands behind the finite overlay plane projection cannot appear there.
                if(!preview&&mask==0&&Vector3.Dot(middle-Pos(h),Vector3.Normalize(center-Pos(h)))<-.25f)continue;
                if(!preview&&settings.nearOnly!=0&&Vector3.DistanceSquared(middle,center)>1.21f)continue;
                mask|=16<<i;
                if(settings.detail==0||!preview&&Dynamic(HandBit)&&(Tier>=3||Vector3.DistanceSquared(middle,Pos(h))>1.21f))lod|=1<<i;
            }
            return mask!=0;
        }
        // Project padded world bounds onto the stable overlay plane. Keep the
        // entire eye when a box intersects the near plane to avoid clipping.
        void Include(int side,Vector3 low,Vector3 high,bool local){
            var f=frames[side];
            int n=surface.size,j=side*4;
            for(int k=0;k<8;k++){
                var a=new Vector3((k&1)==0?low.X:high.X,(k&2)==0?low.Y:high.Y,(k&4)==0?low.Z:high.Z);
                var ray=(local?center+x*a.X+y*a.Y+z*a.Z:a)-f.eye;
                float d=-Vector3.Dot(ray,f.normal);
                if(d<=.032f){rects[j]=rects[j+1]=0;rects[j+2]=n;rects[j+3]=surface.height;return;}
                int u=(int)((1+f.ox+Vector3.Dot(ray,f.right)*f.scale/d)*n*.5f);
                int v=(int)((1-f.oy-Vector3.Dot(ray,f.up)*f.scale/d)*surface.height*.5f);
                rects[j]=Math.Max(0,Math.Min(rects[j],u-8));rects[j+1]=Math.Max(0,Math.Min(rects[j+1],v-8));
                rects[j+2]=Math.Min(n,Math.Max(rects[j+2],u+9));rects[j+3]=Math.Min(surface.height,Math.Max(rects[j+3],v+9));
            }
        }
        public void VerifyCalibration(HmdMatrix34_t head){
            var saved=center;
            var near=settings.nearOnly;
            var hands=new[]{Fixture(0,new Vector3(-.105f,-.09f,-.39f),Vector3.UnitX,Vector3.UnitY,0),
                Fixture(1,new Vector3(.105f,-.09f,-.39f),Vector3.UnitX,Vector3.UnitY,.4f)};
            center=Pos(head)+Vector3.UnitZ*2;
            settings.nearOnly=1;configured=true;Reanchor();
            if(Visible(head,hands)||!Visible(head,hands,true)||mask!=48)throw new Exception("Preview depends on deck placement");
            Render(head,eyes,hands,0,false,true);
            int[] first=surface.Capture();
            if(stats.draws!=2||mask!=48||Array.FindIndex(first,v=>v!=0)<0)throw new Exception("Expected hand-only stereo");
            settings.shiftY=20;
            Calibrate(hands[0],head,0);settings.shiftY=0;
            Render(head,eyes,hands,0,false,true);
            int[] shifted=surface.Capture();
            int changed=0;
            for(int i=0;i<first.Length;i++)if(first[i]!=shifted[i])changed++;
            if(changed<100)throw new Exception("Hand position did not update");
            hands[0].visible=false;
            if(!Visible(head,hands,true)||mask!=32)throw new Exception("Untracked hand retained");
            hands[1].visible=false;
            if(Visible(head,hands,true))throw new Exception("Preview without tracking");
            center=saved;settings.nearOnly=near;Reanchor();
            if(!Visible(head,hands)||(mask&15)!=15)throw new Exception("Booth lost after calibration");
            Render(head,eyes,hands,0,false);
            if(stats.draws!=2&&stats.draws!=3||stats.unique==0)throw new Exception("Missing booth after hands-only startup");
            configured=false;Reanchor();
            Console.WriteLine("Isolated dashboard hands, live offsets, lost tracking and booth restoration passed.");
        }
        void VerifyGlow(HmdMatrix34_t head,Rig[] hands){
            var saved=settings;
            settings=saved.Copy();settings.adaptive=0;
            Part slider=booth.all.Find(p=>p.kind==Motion.Vertical);
            float original=slider.value;
            foreach(int size in new[]{1024,2048}){
                bool low=size==1024;lod=low?7:0;
                surface.Resize(size,low?1:4);
                float travel=low?1:0;
                int[] off=null;
                int draws=0,repeatNoise=0;
                foreach(string test in new[]{"off","off repeat","cached","moving","off again"}){
                    bool moving=test=="moving";
                    settings.glow=test.StartsWith("off")?0:1;
                    float[] times=new float[25];
                    for(int j=-5;j<times.Length;j++){
                        slider.value=moving?((j&1)==0?.72f:.28f):original;
                        Render(head,eyes,hands,travel,false);
                        if(j>=0){
                            times[j]=stats.gpu;
                            if(test=="off")draws=stats.draws;
                            if(stats.draws!=draws+(moving?1:0))throw new Exception("Unexpected glow pass "+test);
                        }
                        System.Threading.Thread.Sleep(5);
                    }
                    Array.Sort(times);
                    var pixels=surface.Capture();
                    if(off==null)off=pixels;
                    int changed=0;
                    for(int k=0;k<pixels.Length;k++){
                        if(!moving&&(pixels[k]>>24)!=(off[k]>>24))throw new Exception("Light changed overlay coverage");
                        if(pixels[k]!=off[k])changed++;
                    }
                    // At 4x MSAA even two identical off frames can differ on
                    // subpixel edges. Bound that noise separately from coverage.
                    if(test=="off repeat")repeatNoise=changed;
                    int tolerance=Math.Max(size/2,repeatNoise*2);
                    if(test=="cached"&&changed<500||test=="off again"&&changed>tolerance)
                        throw new Exception("Glow toggle "+test+" changed "+changed);
                    Console.WriteLine("Glow "+size+" "+test+" GPU median "+times[times.Length/2].ToString("F3")+" ms, "+stats.draws+" draws, "+changed+" changed");
                }
            }
            // Reproduce a busy SteamVR session with dynamic glow and
            // reflections. Test the same pose without fader or meter motion.
            surface.Resize(1536,1);lod=0;
            int oldLevel=quality.level;
            settings.glow=0;settings.adaptive=GlowBit|ReflectionBit;
            quality.level=4;
            Render(head,eyes,hands,1,false);var dark=surface.Capture();
            settings.glow=1;Render(head,eyes,hands,1,false);
            var fallback=surface.Capture();
            if(GlowMode()!=1||ChangedLight(dark,fallback,"Tier 4 spill")<2000)
                throw new Exception("Missing reduced glow");
            // Keep Studio reflections fixed to isolate just the metal bounce.
            settings.adaptive=GlowBit;
            Render(head,eyes,hands,0,false);var diffuse=surface.Capture();
            settings.adaptive=0;
            Render(head,eyes,hands,0,false);var full=surface.Capture();
            if(ChangedLight(diffuse,full,"Metal bounce")<1000)
                throw new Exception("Missing metal reflections");
            quality.level=oldLevel;settings=saved;lod=0;
        }
        static int ChangedLight(int[] a,int[] b,string title){
            int count=0;
            for(int i=0;i<a.Length;i++){
                if((a[i]>>24)!=(b[i]>>24))throw new Exception("Glow silhouette");
                int peak=0;
                for(int shift=0;shift<=16;shift+=8)
                    peak=Math.Max(peak,((b[i]>>shift)&255)-((a[i]>>shift)&255));
                if(peak>=8)count++;
            }
            Console.WriteLine(title+" brightened "+count+" stereo pixels by at least 8/255");
            return count;
        }
        public void VerifyCulling(HmdMatrix34_t head,Rig hand){
            var empty=new Rig[0];
            var away=head;away.m0=away.m10=-1;away.m11+=.6f;
            if(Visible(away,empty)||!Visible(head,empty))throw new Exception("Frustum visibility");
            var side=head;side.m0=side.m10=0;side.m2=1;side.m8=-1;
            Visible(side,empty);
            if((mask&1)==0||(mask&4)!=0)throw new Exception("Side module culling "+mask);
            surface.Resize(1024,1);
            for(int level=0;level<2;level++)foreach(var offset in new[]{z*.8f-y*.3f,-z*.8f+y*.2f,x*.98f+z*.13f,-x*.98f+z*.13f,y*.88f+z*.09f}){
                lod=level*4;var h=head;var pos=center+offset;
                h.m3=pos.X;h.m7=pos.Y;h.m11=pos.Z;Reanchor();
                reference=true;Render(h,eyes,empty,0,false);
                var expected=surface.Capture();
                reference=false;Render(h,eyes,empty,0,false);
                var result=surface.Capture();
                int missing=0,visible=0,changed=0;
                for(int k=0;k<result.Length;k++){
                    if(expected[k]!=0){visible++;if(result[k]==0)missing++;}
                    if(expected[k]!=result[k])changed++;
                }
                Console.WriteLine("Cull test "+offset+" covered "+visible+", missing "+missing+", differing "+changed);
                if(visible<5000||missing>visible/1000)throw new Exception("Backface coverage");
            }
            Reanchor();
            lod=0;
            var hands=new[]{hand,Fixture(1,center+x*.15f+z*.07f,x,y,.2f)};
            int[] baseline=null;
            foreach(int mode in new[]{0,1,2,3,4,5,6}){
                int aa=new[]{1,1,1,2,2,4,8}[mode],filter=new[]{0,1,2,2,0,0,0}[mode];
                surface.Resize(1024,aa,filter);
                float[] times=new float[9];
                for(int j=-3;j<times.Length;j++){
                    Render(head,eyes,hands,0,false);
                    if(j>=0)times[j]=stats.gpu;
                    System.Threading.Thread.Sleep(10);
                }
                var pixels=surface.Capture();
                int changed=0,covered=0;
                if(baseline==null)baseline=pixels;
                for(int k=0;k<pixels.Length;k++){
                    if(baseline[k]!=pixels[k])changed++;
                    if(pixels[k]!=0)covered++;
                }
                Array.Sort(times);
                Console.WriteLine(aa+"x / "+filters[filter]+" GPU median "+times[4].ToString("F3")+" ms, "+stats.draws+" draws, "+stats.triangles+" triangles, "+covered+" pixels, "+changed+" changed");
                if(covered<100000||(mode!=0&&changed<100))throw new Exception("AA coverage");
            }
            int full=stats.triangles;
            VerifyGlow(head,hands);
            surface.Resize(1024,8);
            lod=7;Render(head,eyes,hands,0,false);lod=0;
            Console.WriteLine("Hands LOD "+full+" -> "+stats.triangles+" stereo triangles. Static vertices "+vertices.Length+" -> "+stats.unique);
            if(stats.triangles>=full||stats.unique>=vertices.Length)throw new Exception("Detail reduction");
            configured=true;
            mask=8;
            Render(head,eyes,empty,0,false);
            if(stats.triangles!=2*(ends[3]-ends[2])/3||stats.draws!=2)throw new Exception("Module ranges");
            mask=0;
            Render(head,eyes,empty,0,false);
            if(stats.draws!=0||Array.Exists(surface.Capture(),v=>v!=0))throw new Exception("Stale culled content");
            configured=false;mask=63;
            Console.WriteLine("Hidden modules and empty stereo target passed.");
        }
        void Bounds(Rig[] rigs,bool handsOnly){
            mask=configured?mask&63:63;
            if(reference)mask=127;
            if(handsOnly)mask&=48;
            for(int i=0;i<2;i++)if(i>=rigs.Length||!rigs[i].visible)mask&=~(16<<i);
            for(int side=0;side<2;side++){
                int j=side*4;
                rects[j]=surface.size;rects[j+1]=surface.height;rects[j+2]=rects[j+3]=0;
                if(reference){rects[j]=rects[j+1]=0;rects[j+2]=surface.size;rects[j+3]=surface.height;continue;}
                if(!handsOnly&&(mask&15)!=0)Include(side,new Vector3(-.58f-Rack.Extra,-.212f,-.12f),new Vector3(.58f+Rack.Extra,Rack.Custom?.27f:.212f,Rack.Custom?.175f:.04f),true);
                if(!handsOnly&&(PlayerA.enabled||PlayerB.enabled)&&(mask&2)!=0)Include(side,new Vector3(-.14f,.15f,-.01f),new Vector3(.14f,.27f,.175f),true);
                if(!handsOnly&&PlayerB.enabled&&(mask&4)!=0)Include(side,new Vector3(.15f,.15f,-.01f),new Vector3(.43f,.27f,.175f),true);
                if(!handsOnly&&PlayerA.enabled&&(mask&1)!=0)Include(side,new Vector3(-.43f,.15f,-.01f),new Vector3(-.15f,.27f,.175f),true);
                for(int i=0;i<2;i++)if((mask&(16<<i))!=0){
                    var p=rigs[i].joints;
                    var low=p[1];var high=low;
                    for(int k=2;k<=25;k++){low=Vector3.Min(low,p[k]);high=Vector3.Max(high,p[k]);}
                    var pad=new Vector3(.075f);
                    Include(side,low-pad,high+pad,false);
                }
            }
        }
    }
}
