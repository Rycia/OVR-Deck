using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;

partial class Deck {
    static readonly string[] skinNames={"Studio","Clean","Noir","Catscratch","Cyber","Luxury","Sunset","Marine","Edge"};
    static readonly string[] skinNotes={"Graphite & brushed steel","Porcelain & silver","Black & white film","Worn corrugated kraft","Worn alloy & neon","Gilded trim & laurel","Ember to tangerine","Lagoon to seafoam","Barbed wire & bone"};
    // 24-bit sRGB integers fit exactly in the float control buffer. Zero keeps the original LED colors.
    static readonly int[] lampColors={0,0x97D9FF,0xEEEEEE,0xFF993B,0x03E7FF,0xFFB643,0xFF572E,0x05FFCC,0xEAF6FF};
    static readonly int[] finishes={0x242933,0xF1F3F4,0x080808,0xB5865F,0x2C173F,0x151315,0xFC9D29,0x62E4D7,0x08090B};
    static int skinTarget;
    static Bitmap skinIcons;
    static void SkinIcons(){
        if(skinIcons!=null)return;
        using(var atlas=SkinAtlas()){
            skinIcons=new Bitmap(672,264);
            using(var g=Graphics.FromImage(skinIcons)){
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                g.DrawImage(atlas,new Rectangle(0,0,672,264));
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
            int col=i>=3?i-3:-1;
            if(col>=0)g.DrawImage(skinIcons,panel,new Rectangle(col*112,0,112,152),GraphicsUnit.Pixel);
            using(var platter=new LinearGradientBrush(panel,RGB(i==3?0xF4CE84:0x43484D),RGB(i==3?0xAD7A4E:0x040609),42f))
                g.FillEllipse(platter,x+32,y+23,72,72);
            if(col>=0)g.DrawImage(skinIcons,new Rectangle(x+33,y+24,70,70),
                new Rectangle(col*112,152,112,112),GraphicsUnit.Pixel);
            using(var ring=new Pen(led,3)){
                g.DrawEllipse(ring,x+34,y+25,68,68);
                if(i<3)g.DrawEllipse(ring,x+56,y+47,24,24);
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
    // Source/Finishes holds rasterized Game-icons masks. Only the packed
    // atlas ships, with a gutter at the edges of each footprint in the shader.
    static Bitmap DrawSkins(){
        var atlas=new Bitmap(336*6,792);
        using(var g=Graphics.FromImage(atlas)){
            g.Clear(Color.Transparent);
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode=PixelOffsetMode.HighQuality;
            for(int i=0;i<6;i++){
                var save=g.Save();
                g.SetClip(new Rectangle(i*336,0,336,456));
                g.TranslateTransform(i*336+168,228);g.ScaleTransform(1.2f,1.2f);
                DrawStamps(g,i+3,false);g.Restore(save);
                save=g.Save();
                g.SetClip(new Rectangle(i*336,456,336,336));
                g.TranslateTransform(i*336+168,624);g.ScaleTransform(2.1f,2.1f);
                DrawStamps(g,i+3,true);g.Restore(save);
            }
        }
        return atlas;
    }
    // Convert the grayscale source to an ink coverage mask at build time.
    static void Stamp(Graphics g,string file,float x,float y,float size,int rgb,float turn=0,float opacity=1){
        using(var source=new Bitmap(FileAt(file+".png")))
        using(var ink=new System.Drawing.Imaging.ImageAttributes()){
            float r=((rgb>>16)&255)/255f,b=(rgb&255)/255f,green=((rgb>>8)&255)/255f;
            ink.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix(new[]{
                new float[]{0,0,0,opacity,0},new float[5],new float[5],new float[5],
                new float[]{r,green,b,0,1}}));
            var state=g.Save();
            g.TranslateTransform(x,y);g.RotateTransform(turn);g.ScaleTransform(size/384,size/384);
            g.DrawImage(source,new Rectangle(-192,-192,384,384),0,0,384,384,GraphicsUnit.Pixel,ink);
            g.Restore(state);
        }
    }
    // Cut edge of the wound corrugated strip. Bake the liners and flutes
    // into the rotating stamp once, leaving the kraft center label intact.
    static void CorrugatedEdge(Graphics g){
        var state=g.Save();
        g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var liner=new Pen(RGB(0xF6D699),.66f))
        using(var flute=new Pen(RGB(0x53311D),.60f))
        using(var seam=new Pen(RGB(0x563321),1.2f)){
            for(int j=0;j<12;j++){
                float radius=33+j*2.75f;
                g.DrawEllipse(liner,-radius,-radius,2*radius,2*radius);
                int steps=(int)(radius*1.8)*2;
                var path=new PointF[steps+1];
                for(int k=0;k<=steps;k++){
                    double angle=k*2*Math.PI/steps;
                    float d=radius+.36f+(k%2)*2.02f;
                    path[k]=new PointF(d*(float)Math.Cos(angle),d*(float)Math.Sin(angle));
                }
                g.DrawLines(flute,path);
            }
            g.DrawEllipse(seam,-32,-32,64,64);
        }
        g.Restore(state);
    }
    static void DrawStamps(Graphics g,int skin,bool disc){
        const int black=0x382017,red=0xA13416,gold=0xFFD895,white=0xF2ECDD;
        if(skin==3){
            if(disc){CorrugatedEdge(g);Stamp(g,"flat-paw-print",0,0,47,black,-10);}
            else{
                // Both side gutters are clear of the wheels, tempo scales and EQ.
                Stamp(g,"flat-paw-print",-123,48,15,black,-19);
                Stamp(g,"flat-paw-print",-120,23,14,black,13);
                Stamp(g,"flat-paw-print",-125,-2,14,black,-18);
                Stamp(g,"claw-slashes",126,16,19,red,-12);
            }
        }else if(skin==4){
            if(disc){
                Stamp(g,"cyber-eye",0,0,45,0x54F6FF);
                Stamp(g,"circuitry",0,0,110,0x18DCEA,0,.31f);
            }else foreach(int s in new[]{-1,1}){
                for(int k=-2;k<=2;k++)
                    Stamp(g,"circuitry",s*149,68*k,72,k==s?0xFC1465:0x27EEFD,s*90,.88f);
            }
        }else if(skin==5){
            if(disc){
                Stamp(g,"laurels",0,0,57,gold);
                Stamp(g,"fleur-de-lys",0,-4,23,gold);
            }else foreach(int s in new[]{-1,1}){
                Stamp(g,"fleur-de-lys",s*127,0,15,gold,s*90);
                for(int k=0;k<9;k++)foreach(int dir in new[]{-1,1})
                    Stamp(g,"curling-vines",s*127,dir*(19+k*18),18,gold,s*90);
            }
        }else if(skin==6||skin==7){
            if(disc)Stamp(g,skin==6?"sunset":"wave-crest",0,0,43,skin==6?0xFF9856:0x72F5DB);
        }else if(skin==8){
            if(disc){
                Stamp(g,"barbed-wire",0,0,111,white,-21);
                Stamp(g,"horned-skull",0,0,40,white);
            }else foreach(int s in new[]{-1,1}){
                Stamp(g,"evil-wings",s*139,-119,106,white,s*90);
                Stamp(g,"evil-wings",s*139,126,112,white,s*90);
                Stamp(g,"barbed-wire",s*163,9,118,white,s*33);
            }
        }
    }
}
