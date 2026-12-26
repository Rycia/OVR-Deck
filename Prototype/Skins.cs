using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;

partial class Deck {
    static readonly string[] skinNames={"Studio","Clean","Noir","Catscratch","Cyber","Goldtooth","Sunset","Marine","Edge"};
    static readonly string[] skinNotes={"Graphite & brushed steel","Porcelain & silver","Black & white film","Paws & corrugated kraft","Worn alloy & neon","Satin black & gold","Ember to tangerine","Lagoon to seafoam","Thorns & splatter"};
    // 24-bit sRGB integers fit exactly in the float control buffer. Zero keeps the original LED colors.
    static readonly int[] lampColors={0,0x97D9FF,0xEEEEEE,0xFF993B,0x03E7FF,0xFFB643,0xFF572E,0x05FFCC,0xEAF6FF};
    static readonly int[] finishes={0x242933,0xF1F3F4,0x080808,0xB5865F,0x2C173F,0x151315,0xFC9D29,0x62E4D7,0x08090B};
    static int skinTarget;
    static Bitmap skinIcons;
    static void SkinIcons(){
        if(skinIcons!=null)return;
        using(var atlas=SkinAtlas()){
            skinIcons=new Bitmap(448,264);
            using(var g=Graphics.FromImage(skinIcons)){
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                g.DrawImage(atlas,new Rectangle(0,0,448,264));
            }
        }
    }
    static Color RGB(int rgb){return Color.FromArgb(255,Color.FromArgb(rgb));}
    static void SkinPanel(Graphics g){
        SkinIcons();
        Text(g,"MODULE FINISH",866,122,17,dim,true);
        Text(g,"Choose a module, then a skin.",865,147,22,mint,true);
        int[] current={draft.skinA,draft.skinMixer,draft.skinB};
        for(int j=0;j<4;j++){
            string label=new[]{"Deck A","Mixer","Deck B","All modules"}[j];
            if(j<3)label+="   /   "+skinNames[current[j]];
            Button(g,400+j,40+j*303,212,292,label,skinTarget==j);
        }
        int selected=skinTarget==3?(current[0]==current[1]&&current[1]==current[2]?current[0]:-1):current[skinTarget];
        for(int i=0;i<skinNames.Length;i++){
            int x=40+405*(i%3),y=305+155*(i/3);
            var area=new Rectangle(x,y,391,140);targets.Add(410+i,area);
            bool active=i==selected;
            Tile(g,area,active?Color.FromArgb(24,57,58):card,10,hover==410+i);
            var c=RGB(finishes[i]);var led=RGB(i==0?0x2CF8CE:lampColors[i]);
            var panel=new Rectangle(x+15,y+16,106,108);
            using(var bg=new LinearGradientBrush(panel,c,i==6?RGB(0xBD2454):i==7?RGB(0x016477):ControlPaintDark(c),80f))
                g.FillRectangle(bg,panel);
            int col=i==8?3:i>=3&&i<=5?i-3:-1;
            if(col>=0)g.DrawImage(skinIcons,panel,new Rectangle(col*112,0,112,152),GraphicsUnit.Pixel);
            using(var platter=new LinearGradientBrush(panel,RGB(0x43484D),RGB(0x040609),42f))
                g.FillEllipse(platter,x+32,y+23,72,72);
            if(col>=0)g.DrawImage(skinIcons,new Rectangle(x+33,y+24,70,70),
                new Rectangle(col*112,152,112,112),GraphicsUnit.Pixel);
            using(var ring=new Pen(led,3)){
                g.DrawEllipse(ring,x+34,y+25,68,68);
                if(i!=3)g.DrawEllipse(ring,x+56,y+47,24,24);
                for(int k=0;k<4;k++)g.DrawLine(ring,x+27+k*22,y+108,x+42+k*22,y+108);
            }
            Text(g,skinNames[i],x+137,y+31,29,active?mint:Color.White,true);
            Text(g,skinNotes[i],x+138,y+79,19,dim);
            if(active)using(var pen=new Pen(mint,3))g.DrawLine(pen,x+139,y+119,x+365,y+119);
        }
    }
    static Color ControlPaintDark(Color c){return Color.FromArgb(c.R/2,c.G/2,c.B/2);}
    static Bitmap SkinAtlas(){
        return Directory.Exists(FileAt("Assets"))?new Bitmap(FileAt(@"Assets\Interface\Skins.png")):DrawSkins();
    }
    // Offline contact sheet from actual eye-buffer captures.
    static void SkinGallery(){
        using(var sheet=new Bitmap(1656,1062))
        using(var g=Graphics.FromImage(sheet))
        using(var font=Typefaces.Screen(27)){
            g.Clear(RGB(0x10151D));
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            for(int i=0;i<skinNames.Length;i++){
                int x=18+i%3*546,y=18+i/3*348;
                using(var pic=new Bitmap(FileAt(skinNames[i]+".png"))){
                    g.DrawImage(pic,new Rectangle(x,y,528,260));
                    using(var bar=new SolidBrush(RGB(i==0?0x2CF8CE:lampColors[i])))g.FillRectangle(bar,x,y+279,5,28);
                    g.DrawString(skinNames[i],font,Brushes.White,x+14,y+272);
                }
            }
            sheet.Save(FileAt("SkinGallery.png"),System.Drawing.Imaging.ImageFormat.Png);
        }
    }
    // One static mipmapped sheet for the four illustrated skins. Upper row
    // covers 280 x 380 mm, lower row rotates with each 160 mm platter.
    static Bitmap DrawSkins(){
        var bitmap=new Bitmap(4*448,1056);
        using(var g=Graphics.FromImage(bitmap)){
            g.Clear(Color.Transparent);g.SmoothingMode=SmoothingMode.AntiAlias;
            for(int j=0;j<4;j++)for(int k=0;k<2;k++){
                var state=g.Save();bool wheel=k==1;
                g.SetClip(new Rectangle(j*448,wheel?608:0,448,wheel?448:608));
                g.TranslateTransform(j*448+224,wheel?832:304);
                float scale=wheel?2.8f:1.6f;g.ScaleTransform(scale,scale);
                var rng=new Random(8317+j*109+k);
                if(j==0)CatPrint(g,wheel,rng);
                if(j==1)CircuitPrint(g,wheel,rng);
                if(j==2)ChainPrint(g,wheel);
                if(j==3)ThornPrint(g,wheel,rng);
                g.Restore(state);
            }
        }
        return bitmap;
    }
    static void Paw(Graphics g,float x,float y,float size,float turn,Brush b){
        var saved=g.Save();g.TranslateTransform(x,y);g.RotateTransform(turn);g.ScaleTransform(size,size);
        g.FillEllipse(b,-4,-1,8,6);g.FillEllipse(b,-5,1,5,4);g.FillEllipse(b,0,1,5,4);
        for(int i=0;i<4;i++)g.FillEllipse(b,-6.3f+i*3.35f,i==0||i==3?-4:-6.4f,2.8f,3.8f);
        g.Restore(saved);
    }
    static void CatPrint(Graphics g,bool wheel,Random random){
        using(var coffee=new SolidBrush(RGB(0x321C19)))
        using(var cream=new SolidBrush(RGB(0xFFF2BC)))
        using(var coral=new SolidBrush(RGB(0xED5328)))
        using(var line=new Pen(coffee,1.35f)){
            if(wheel){
                // Exposed fluting of a wound strip of corrugated board.
                using(var board=new SolidBrush(RGB(0xB08855)))g.FillEllipse(board,-80,-80,160,160);
                using(var paper=new Pen(RGB(0xEFCD8F),.63f))
                using(var flute=new Pen(RGB(0x674227),.56f))
                for(int j=0;j<13;j++){
                    float r=34+j*2.75f;
                    g.DrawEllipse(paper,-r,-r,2*r,2*r);
                    int steps=(int)(r*1.8)*2;
                    var path=new PointF[steps+1];
                    for(int k=0;k<=steps;k++){
                        double a=k*2*Math.PI/steps;float d=r+.36f+(k%2)*2.02f;
                        path[k]=new PointF(d*(float)Math.Cos(a),d*(float)Math.Sin(a));
                    }
                    g.DrawLines(flute,path);
                }
                g.FillEllipse(coffee,-35,-35,70,70);g.FillEllipse(cream,-32,-32,64,64);
                g.FillEllipse(coral,-28,-28,56,56);
                for(int j=0;j<24;j++){Paw(g,0,-69,.73f,0,cream);g.RotateTransform(15);}
                // A tuxedo cat with headphones and a little stylus nose.
                using(var band=new Pen(coffee,3))g.DrawArc(band,-19,-22,38,39,180,180);
                g.FillPolygon(coffee,new[]{new Point(-16,-17),new Point(-5,-10),new Point(5,-10),new Point(16,-17),new Point(15,4),new Point(-15,4)});
                g.FillEllipse(coffee,-16,-10,32,25);
                foreach(int sign in new[]{-1,1}){
                    int x=sign*7;
                    g.FillEllipse(cream,x-4,-5,8,7);g.FillEllipse(coffee,x-1,-5,2,6);
                    g.FillEllipse(cream,sign*19-3,-5,6,13);
                    g.FillEllipse(cream,sign*4-5,4,10,7);
                    for(int k=0;k<3;k++)g.DrawLine(line,sign*7,6+k,sign*17,3+k*4);
                }
                g.FillEllipse(coral,-2,3,4,3);Paw(g,0,21,.69f,0,cream);
            }else{
                using(var stripe=new Pen(coral,3.7f)){
                    foreach(int col in new[]{0xBE3924,0xFD8B30,0xFFD261}){
                        stripe.Color=RGB(col);g.DrawLine(stripe,-132,-188,-132,190);
                        g.DrawLine(stripe,-132,180,140,180);g.TranslateTransform(4,-4);
                    }
                }
                g.TranslateTransform(-12,12);
                for(int i=0;i<8;i++)Paw(g,125+(i%2)*5,97-i*29,.98f,-18+(i%2)*21,coffee);
                for(int i=0;i<5;i++)Paw(g,-113+(i%2)*9,63-i*29,1.07f,15,cream);
                foreach(int x in new[]{-54,38}){
                    g.FillEllipse(cream,x-10,75,20,20);g.FillEllipse(coral,x-9,76,18,18);
                    Paw(g,x,85,1.15f,x/3,cream);
                }
                using(var scratch=new Pen(cream,1.15f))
                    for(int i=0;i<3;i++)g.DrawArc(scratch,42+i*5,-93,60,70,102,87);
            }
        }
    }
    static void CircuitPrint(Graphics g,bool wheel,Random rng){
        using(var cyan=new Pen(RGB(0x09ECFF),1.05f))
        using(var pink=new Pen(RGB(0xFF2086),2.4f))
        using(var hazard=new Pen(RGB(0xF2CE37),3.1f))
        using(var chip=new Pen(Color.FromArgb(150,166,162,164),.53f)){
            if(wheel){
                for(int i=0;i<36;i++){
                    g.DrawLine(i%9==0?pink:cyan,0,-52,0,i%9==0?-59:-54);
                    if(i%9==0){
                        g.DrawArc(pink,-48,-48,96,96,195,50);
                        g.DrawArc(cyan,-45,-45,90,90,195,68);
                        g.DrawArc(cyan,-58,-58,116,116,201,55);
                        g.DrawArc(pink,-28,-28,56,56,192,74);
                    }
                    g.RotateTransform(10);
                }
            }else{
                for(int s=-1;s<=1;s+=2){
                    var state=g.Save();g.ScaleTransform(s,s);
                    for(int k=0;k<4;k++){
                        int x=114+k*5;
                        g.DrawLines(k==2?pink:cyan,new[]{new Point(x,-184),new Point(x,-88+k*4),
                            new Point(x-9,-79+k*4),new Point(x-9,17+k*4),new Point(x,26+k*4),new Point(x,90+k*4)});
                        g.DrawEllipse(cyan,x-2,90+k*4,4,4);
                    }
                    for(int i=0;i<11;i++)g.DrawLine(hazard,-72+6*i,185,-67+6*i,178);
                    for(int i=0;i<30;i++)g.DrawLine(cyan,26+3*i,184,26+3*i,177+rng.Next(7));
                    g.DrawLines(pink,new[]{new Point(5,168),new Point(23,168),new Point(31,160),new Point(78,160)});
                    g.DrawLine(cyan,-137,72,-78,72);g.Restore(state);
                }
            }
            // Dry-brushed chips clustered near seams with long hairline scuffs.
            int w=wheel?80:140,h=wheel?80:190;
            for(int j=0;j<470;j++){
                int x=rng.Next(-w,w),y=rng.Next(-h,h);
                if(!wheel&&j%3==0)x=(w-rng.Next(1,19))*(j%2==0?1:-1);
                int span=rng.Next(1,10);
                for(int k=0;k<span;k++){
                    int a=x+rng.Next(-3,4),b=y+rng.Next(-3,4);
                    g.DrawLine(chip,a,b,a+1+rng.Next(2),b-1);
                }
                if(j%17==0)g.DrawLine(chip,x,y,x+21,y-12);
            }
        }
    }
    static void ChainPrint(Graphics g,bool wheel){
        using(var gold=new Pen(RGB(0xD49437),1.6f))
        using(var shine=new Pen(RGB(0xFFDF92),.7f)){
            if(wheel){
                foreach(int r in new[]{25,29,44,53,56,58})g.DrawEllipse(shine,-r,-r,r*2,r*2);
                for(int i=0;i<36;i++){
                    g.DrawEllipse(gold,-5.7f,-51.7f,11.4f,6);
                    g.DrawArc(shine,-5.7f,-51.7f,11.4f,6,175,155);
                    g.RotateTransform(10);
                }
            }else{
                foreach(int side in new[]{-1,1}){
                    int x=side*128;
                    g.DrawLine(shine,x-side*6,-165,x-side*6,166);
                    g.DrawLine(gold,x+side*6,-165,x+side*6,166);
                    for(int j=-15;j<=15;j++){
                        g.DrawEllipse(gold,x-3,j*10-7,6,14);
                        g.DrawArc(shine,x-3,j*10-7,6,14,100,155);
                    }
                    g.DrawLine(shine,-116,side*182,116,side*182);
                }
            }
        }
    }
    static void ThornPrint(Graphics g,bool wheel,Random rng){
        using(var chalk=new SolidBrush(RGB(0xF0F0EC)))
        using(var scratch=new Pen(chalk,.65f)){
            int w=wheel?80:140,h=wheel?80:190;
            for(int j=0;j<120;j++){
                int x=rng.Next(-w,w),y=rng.Next(-h,h);
                for(int i=0;i<15;i++){
                    float d=i==0?2+rng.Next(3):.5f+(float)rng.NextDouble()*1.5f;
                    g.FillEllipse(chalk,x+rng.Next(-13,14),y+rng.Next(-15,16),d,d);
                }
            }
            if(wheel){
                for(int j=0;j<18;j++){
                    g.FillPolygon(chalk,new[]{new Point(-7,-39),new Point(-3,-45),new Point(-5,-48),
                        new Point(10,-62),new Point(0,-49),new Point(7,-52),new Point(-4,-42)});
                    g.DrawArc(scratch,-47,-47,94,94,242,24);
                    g.DrawLine(scratch,4,-41,13,-61);
                    g.RotateTransform(20);
                }
            }else{
                // Mirrored barbs, hand-cut wedges and ragged filaments.
                for(int sign=-1;sign<=1;sign+=2){
                    var state=g.Save();g.ScaleTransform(sign,1);
                    for(int j=0;j<12;j++){
                        var barb=g.Save();
                        int y=-172+j*30;
                        g.TranslateTransform(134,y);
                        g.ScaleTransform(.58f+(float)rng.NextDouble()*.71f,.47f+(float)rng.NextDouble()*.94f);
                        g.TranslateTransform(-134,-y);
                        g.FillPolygon(chalk,new[]{new Point(139,y-18),new Point(125,y+3),new Point(129,y-17),
                            new Point(119,y),new Point(77+(j*7)%26,y+41),new Point(116,y+12),
                            new Point(98,y+42),new Point(131,y+9),new Point(126,y+35)});
                        g.DrawBezier(scratch,134,y-5,114,y+16,107,y+24,59,y+42);
                        g.DrawLine(scratch,128,y-12,69,y+40);
                        g.Restore(barb);
                    }
                    for(int j=0;j<8;j++){
                        int x=j*15;
                        g.FillPolygon(chalk,new[]{new Point(x,190),new Point(x+32,156-j*2),new Point(x+18,178),new Point(x+39,166),new Point(x+10,189)});
                    }
                    g.Restore(state);
                }
            }
        }
    }
}
