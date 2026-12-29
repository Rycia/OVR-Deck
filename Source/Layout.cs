using System;
using System.Drawing;
using System.Drawing.Drawing2D;

partial class Deck {
    static readonly Color card=Color.FromArgb(21,25,31),lineColor=Color.FromArgb(49,57,67);
    static int graphicsPage,handPage;
    static bool openPreview;
    static readonly int[] nav={0,5,1,2,7,4,8,6,3};
    static readonly string[] namesNav={"Graphics","Controls","Hands","Deck","Library","MIDI","Modules","Stats","Logs"};
    static void Tile(Graphics g,Rectangle r,Color fill,int radius,bool highlight=false){
        int d=radius*2;
        using(var path=new GraphicsPath()){
            path.AddArc(r.Left,r.Top,d,d,180,90);path.AddArc(r.Right-d,r.Top,d,d,270,90);
            path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);path.AddArc(r.Left,r.Bottom-d,d,d,90,90);
            path.CloseFigure();
            using(var brush=new SolidBrush(fill))g.FillPath(brush,path);
            if(highlight)using(var pen=new Pen(Color.White,3))g.DrawPath(pen,path);
        }
    }
    static void Button(Graphics g,int id,int px,int py,int width,string label,bool active=false){
        bool navButton=id>=0&&id<=8;
        bool sub=id>=180&&id<=185;
        Rectangle box=new Rectangle(px,py,width,navButton||sub||id==44?60:66);
        targets.Add(id,box);
        Color bg=id==44?Color.FromArgb(73,37,48):navButton?active?Color.FromArgb(25,60,63):ink:
            active?mint:sub?card:Color.FromArgb(35,42,51);
        Color fg=id==44?Color.FromArgb(255,164,176):navButton?active?mint:Color.FromArgb(200,213,226):active?ink:Color.White;
        Tile(g,box,bg,5,hover==id);
        if(navButton&&active)using(var pen=new Pen(mint,4))g.DrawLine(pen,px+18,box.Bottom+12,box.Right-18,box.Bottom+12);
        using(var format=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center,
                FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter})
        using(var brush=new SolidBrush(fg)){
            int size=navButton||sub?23:24;
            using(var f=new Font("Segoe UI",size,FontStyle.Bold,GraphicsUnit.Pixel)){
                float w=g.MeasureString(label,f).Width;
                if(w>width-12)size=Math.Max(18,(int)(size*(width-12)/w));
            }
            using(var f=new Font("Segoe UI",size,FontStyle.Bold,GraphicsUnit.Pixel))
                g.DrawString(label,f,brush,box,format);
        }
    }
    static void Header(Graphics g){
        g.Clear(ink);
        g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TranslateTransform(34,27);g.ScaleTransform(.44f,.44f);Logo(g);g.ResetTransform();
        Text(g,"OVR Deck",98,26,29,Color.White,true);
        Text(g,dashboardVersion,100,64,16,dim);
        using(var pen=new Pen(lineColor,2))g.DrawLine(pen,40,98,1240,98);
        for(int i=0;i<nav.Length;i++)Button(g,nav[i],250+100*i,26,96,namesNav[i],(int)tab==nav[i]);
        Button(g,44,1150,26,96,"Exit");
    }
    static void Row(Graphics g,int y,string name,string hint){
        Tile(g,new Rectangle(38,y,1204,102),card,16);
        Text(g,name,60,y+14,26,Color.White,true);
        Text(g,hint,61,y+53,20,dim);
    }
    static void DynamicButton(Graphics g,int index,int y){
        Button(g,index==8?241:index==7?167:190+index,1050,y,168,"Dynamic",(draft.adaptive&(1<<index))!=0);
    }
    static void OptionsRow(Graphics g,int y,string name,string hint,int id,int active,params string[] labels){
        bool compact=tab==DashboardTab.Graphics&&(graphicsPage==1||graphicsPage==4);
        if(compact){
            Tile(g,new Rectangle(38,y,1204,89),card,12);
            Text(g,name,60,y+9,25,Color.White,true);
            Text(g,hint,61,y+45,20,dim);
            y-=7;
        }else Row(g,y,name,hint);
        int bit=id==237?8:id==165?7:id==10?0:id==20?1:id==156?2:id==50?3:id==197?5:-1;
        int w=(bit>=0?630:816)/labels.Length;
        if(bit>=0)DynamicButton(g,bit,y+18);
        for(int i=0;i<labels.Length;i++)Button(g,id+i,410+w*i,y+18,w-8,labels[i],i==active);
    }
    static void StepRow(Graphics g,int y,string name,string hint,int id,string value){
        Row(g,y,name,hint);
        Button(g,id,750,y+18,116,"−");
        Button(g,id+1,1102,y+18,116,"+");
        using(var font=new Font("Segoe UI",29,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var fmt=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center})
            g.DrawString(value,font,Brushes.White,new Rectangle(867,y,234,102),fmt);
    }
    static void GraphicsPanel(Graphics g){
        Button(g,180,40,124,205,"Presets",graphicsPage==0);
        Button(g,181,255,124,205,"Rendering",graphicsPage==1);
        Button(g,182,470,124,205,"Performance",graphicsPage==2);
        Button(g,185,685,124,149,"Skins",graphicsPage==3);
        Button(g,220,848,124,150,"Lighting",graphicsPage==4);
        if(graphicsPage==3){SkinPanel(g);return;}
        if(graphicsPage==4){
            OptionsRow(g,204,"Environment","Custom uses Studio.dds",221,draft.environment,"Studio","Warm","Night","Hall","Custom");
            StepRow(g,300,"Exposure","Quarter-stop increments",228,((draft.exposure-4)*.25).ToString("+0.00;-0.00;0.00")+" EV");
            OptionsRow(g,412,"Material layers","Follow Dynamic reflections",226,draft.advanced,"Off","On");
            OptionsRow(g,508,"Hand shadows","Medium or High shadows",230,draft.contacts,"Off","On");
            OptionsRow(g,604,"Music response","Internal decks",232,draft.rhythm,"Off","Level","Beat");
            OptionsRow(g,700,"Scene tint (beta)","SteamVR mirror  /  5 Hz",235,draft.world,"Off","On");
            return;
        }
        Text(g,"NEXT FRAME",1010,120,17,dim,true);
        Text(g,EyeLabel(DesiredSize())+"   /   "+DesiredAA()+"x   /   "+filters[DesiredFilter()],1008,148,16,mint,true);
        if(graphicsPage==0){
            string[] titles={"Potato","Performance","Balanced","Ultra"};
            string[] hints={"50%    /    30 FPS    /    No AA","75%    /    60 FPS    /    FXAA","100%    /    Native    /    2x MSAA","200%    /    Native    /    4x MSAA"};
            string[] cues={"Lowest load","Busy worlds","Everyday mixing","Maximum detail"};
            for(int k=0;k<4;k++){
                int x=38+k%2*608,y=214+k/2*169;
                Tile(g,new Rectangle(x,y,596,157),card,16);
                Text(g,cues[k],x+24,y+26,25,Color.White,true);
                Text(g,hints[k],x+24,y+94,22,dim);
                bool selected=draft.resolution==new[]{50,75,100,200}[k]&&draft.aa==new[]{1,1,2,4}[k]&&
                    draft.shadows==k&&draft.filter==(k==1?1:0)&&draft.cap==new[]{1,3,0,0}[k]&&
                    draft.memory==new[]{1,2,3,4}[k]&&draft.texture==(k==0?0:k==1?2:3)&&draft.adaptive==(k==0?0:511)&&draft.glow==draft.detail&&draft.mesh==draft.detail&&draft.detail==(k<2?0:1)&&draft.reflections==draft.detail;
                Button(g,140+k,x+355,y+18,220,titles[k],selected);
            }
            Text(g,"Presets update the settings under Rendering and Performance.",48,571,23,dim);
            Button(g,159,912,551,308,"2x MSAA + SMAA",draft.filter==2&&draft.aa==2);
            Button(g,96,42,662,290,"Low graphics");
            Text(g,"Recover at 50% and 30 FPS with shadows and antialiasing off.",362,679,23,dim);
        }else if(graphicsPage==1){
            OptionsRow(g,205,"Resolution per eye",connected?eyeSource+"  "+eyeWidth+"×"+eyeRows+"  /  100%":"Waiting for headset",10,Array.IndexOf(sizes,draft.resolution),"25%","50%","75%","100%","125%","150%","200%");
            OptionsRow(g,301,"Multisampling","Geometry edges",20,Array.IndexOf(samples,draft.aa),"Off","2x","4x","8x");
            OptionsRow(g,397,"Post AA","Applied after multisampling",156,draft.filter,"Off","FXAA","SMAA");
            OptionsRow(g,493,"Shadows","Table, platters and knobs",50,draft.shadows,"Off","Low","Medium","High");
            Tile(g,new Rectangle(38,589,1204,89),card,12);
            Text(g,"Reflections",60,598,25,Color.White,true);
            Text(g,"Metal and glass",61,634,20,dim);
            Button(g,161,410,600,202,"Off",draft.reflections==0);
            Button(g,163,620,600,202,"Studio",draft.reflections==1);
            Button(g,164,830,600,202,"Club",draft.reflections==2);
            DynamicButton(g,4,600);
            OptionsRow(g,685,"Emissive glow",GlowMode()==0?(draft.glow==0?"Off":"Paused at distance"):GlowMode()==1?"Light spill  /  Reduced":"Light spill  /  Full",165,draft.glow,"Off","On");
        }else{
            OptionsRow(g,210,"VRAM budget","Estimated usage in MiB",144,draft.memory,"Auto "+autoBudget,"128","256","512","1024");
            int choices=7;
            while(displayHz>0&&choices>1&&rates[choices-1]>=displayHz)choices--;
            var labels=new string[choices];labels[0]="Native";
            for(int i=1;i<choices;i++)labels[i]=rates[i].ToString();
            OptionsRow(g,327,"Max overlay FPS",displayHz>0?"Effective cap  "+Target(displayHz).ToString("0.#")+" FPS":"Limited by headset",149,draft.cap>=choices?0:draft.cap,labels);
            OptionsRow(g,444,"Deck detail","Geometry",197,draft.mesh,"Low","High");
            Row(g,561,"Pause on tab out","Desktop focus");
            Text(g,"Pause after switching away from the VR app.",415,594,22,dim);
            Button(g,97,1000,579,218,draft.focus==1?"On":"Off",draft.focus==1);
            OptionsRow(g,674,"Max texture size","Active "+TextureTarget+" px  /  Skins "+(skinBytes/1048576.0).ToString("0.0")+" MiB",237,draft.texture,"256","512","1024","2048");
        }
    }
    static void HandPanel(Graphics g){
        Button(g,183,40,124,210,"Size & angles",handPage==0);
        Button(g,184,260,124,180,"Position",handPage==1);
        Button(g,186,450,124,150,"Skins",handPage==2);
        Text(g,openPreview?"Open pose fallback":"Live hand preview",622,136,24,mint,true);
        Button(g,66,980,120,255,"Reset hands");
        if(handPage==2){HandPicker(g);return;}
        if(handPage==0){
            StepRow(g,205,"Hand size","Scale from wrist",34,draft.hand+"%");
            StepRow(g,316,"Pitch","Tilt up or down",60,draft.pitch+"°");
            StepRow(g,427,"Yaw","Turn in or out",62,draft.yaw+"°");
            StepRow(g,538,"Roll","Twist around the wrist",64,draft.roll+"°");
            Button(g,45,40,674,332,forceGestures?"Gesture priority":"Finger tracking");
            Button(g,162,385,674,287,"Near deck only",draft.nearOnly==1);
            Button(g,160,702,674,330,"Detailed hands",draft.detail==1);
            DynamicButton(g,6,674);
        }else{
            StepRow(g,213,"Outward","Mirrored for the left hand",170,draft.shiftX+" mm");
            StepRow(g,332,"Up","Along the controller up axis",172,draft.shiftY+" mm");
            StepRow(g,451,"Forward","Along the controller aim axis",174,draft.shiftZ+" mm");
            Text(g,"FINGERTIP ALIGNMENT",48,603,21,mint,true);
            Text(g,"Adjust in 5 mm steps. Each change moves the hand and its touch points together.",48,649,24,Color.White);
            Text(g,"Reset hands restores the tracked position, size and angles.",48,702,23,dim);
        }
    }
}
