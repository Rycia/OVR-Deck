using System;
using System.Drawing;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
partial class Deck {
    partial class Surface {
        // One reusable array per renderer. Slot 76 describes the mesh instance.
        readonly Vector4[] packets=new Vector4[77*12];
        int rackVersion=-1,alignmentCursor;
        [DllImport(DLL)] static extern void ResetRack();
        void BuildPackets(){
            LocalPlayer.PrepareSections();
            // Spread waveform rasterization over frames. First paint is immediate.
            int n=Rack.sections.Count;
            for(int i=0;i<n;i++){
                var panel=Rack.sections[(i+alignmentCursor)%n];
                if(panel.visible&&panel.screen!=null&&panel.next!=0&&LocalPlayer.DrawSection(panel)){
                    alignmentCursor=(panel.index+1)%n;
                    break;
                }
            }
            foreach(var s in Rack.sections){
                int start=s.index*77,t=s.template;
                packets[start+76]=new Vector4(0,s.visible?t:-1,s.Shift*.001f,s.Map);
                if(!s.visible)continue;
                int bank=Array.IndexOf(bankIds,s.node);
                var f=skins[effective[bank]];
                Array.Copy(booth.anim,0,packets,start,76);
                packets[start+62].X-=s.Shift*.001f;
                packets[start+63].X-=s.Shift*.001f;
                packets[start+56]=new Vector4(f.style,f.style,f.style,bank);
                packets[start+57]=new Vector4(f.led,f.led,f.led,booth.anim[57].W);
                Array.Copy(finishData,bank*3,packets,start+64+t*4,3);
                packets[start+58]=new Vector4(LocalPlayer.Signal(s.left),LocalPlayer.Signal(s.right),booth.anim[58].Z,settings.contacts);
                packets[start]=packets[start+59]=Vector4.Zero;
                foreach(var p in s.parts){
                    var v=p.Visual();
                    if(p.code==36&&p.lit&&Rack.deck[s.node].enabled)v.Y=-.060f;
                    packets[start+p.slot]=v;
                    if(p.kind==Motion.Jog)packets[start+(t==0?0:59)]=new Vector4(0,0,v.X/.058f,v.Y/.058f);
                    if(p.kind!=Motion.Dial)continue;
                    float scale=settings.rotateText==1?1000f/(p.w*.32f):0;
                    packets[start+p.inkSlot]=new Vector4((p.cx-s.Shift)*.001f,p.cy*.001f,v.X*scale,scale==0?1:v.Y*scale);
                }
                if(t!=1)Rack.deck[s.node].UploadPlayer(packets,s.Map,start);
                else{packets[start].X=1;if(s.next==0)LocalPlayer.DrawSection(s);}
            }
        }
    }
    partial class LocalPlayer {
        public static void ResetDisplays(){
            foreach(var p in players){p.Refresh();p.lastUpload=0;}
            alignDirty=true;
        }
        public static float Signal(int n){
            if(n==0)return 0;
            if(n<7)return Rack.deck[n].Meter();
            float level=0;
            foreach(var p in players)if(Rack.plan.Feeds(p.channel,n))level=Math.Max(level,p.Meter());
            return level;
        }
        public static void PrepareSections(){
            if(!alignDirty)return;
            foreach(var s in Rack.sections)s.dirty=true;
            alignDirty=false;
        }
        static void InputLane(Graphics g,int n,int y,Color color){
            if(n==0){Fit(g,"UNASSIGNED",22,y-28,740,56,27,dim);return;}
            if(n<7){
                Scope(g,25,y-64,750,128,color);
                var p=Rack.deck[n];
                p.Lane(g,y,color);
                Marker(g,400,y-65,y+65,Color.White,5);
                p.LaneBadges(g,y);
                return;
            }
            Fit(g,Rack.Label(n).ToUpperInvariant()+"   /   INPUTS",20,y-122,750,52,30,color);
            int x=26;
            using(var brush=new SolidBrush(color)){
                foreach(var p in players)if(Rack.plan.Feeds(p.channel,n)){
                    Fit(g,p.letter, x,y-55,110,50,30,Color.White);
                    g.FillRectangle(brush,x,y+4,Math.Min(110,110*p.Meter()),12);
                    x+=125;
                }
            }
        }
        public static bool DrawSection(Section s){
            long ms=players[0].now;
            if(ms<s.next)return false;
            if(!s.dirty){
                bool moving=false;
                foreach(var p in players)if(p.playing&&(Rack.plan.Feeds(p.channel,s.left)||Rack.plan.Feeds(p.channel,s.right))){moving=true;break;}
                if(!moving)return false;
            }
            using(var g=Graphics.FromImage(s.screen)){
                g.Clear(glassBlack);
                g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                InputLane(g,s.left,123,mint);
                InputLane(g,s.right,319,amber);
                Fit(g,Rack.Label(s.node).ToUpperInvariant()+"    /    "+Rack.Tag(s.left)+"    "+Rack.Tag(s.right),20,394,385,50,26,dim);
                Fit(g,"OUT   >   "+Rack.Label(Rack.plan.output[s.node]).ToUpperInvariant(),432,394,355,50,26,Color.White);
            }
            Surface.UploadMap(s.screen,s.Map);s.next=ms+66;s.dirty=false;return true;
        }
    }
}
