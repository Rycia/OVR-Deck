using System;
using System.Numerics;
using System.Drawing;
using System.Drawing.Imaging;
using Valve.VR;
partial class Deck {
    // A repeatable render fixture for inspecting meshes without an active headset.
    static Rig Fixture(int side,Vector3 wrist,Vector3 horizontal,Vector3 vertical,float curl) {
        Rig rig=new Rig(side){visible=true};
        Vector3 normal=Vector3.Cross(horizontal,vertical);
        Vector3 across=side==0?horizontal:-horizontal;
        var p=rig.joints;p[1]=wrist;
        p[2]=wrist+across*.024f+vertical*.019f-normal*.006f;
        p[3]=wrist+across*.056f+vertical*.044f-normal*(.011f+.026f*curl);
        p[4]=p[3]+across*(.018f-.035f*curl)+vertical*.025f-normal*.009f;
        p[5]=p[4]+across*(.015f-.032f*curl)+vertical*.016f-normal*.004f;
        float[,] lengths={{.039f,.024f,.017f},{.044f,.027f,.019f},{.041f,.025f,.018f},{.032f,.019f,.016f}};
        for(int f=0;f<4;f++){
            int baseJoint=7+5*f;
            p[baseJoint]=wrist+across*(.029f-.0195f*f)+vertical*new[]{.081f,.085f,.081f,.071f}[f];
            p[baseJoint-1]=Vector3.Lerp(wrist,p[baseJoint],.27f);
            for(int j=0;j<3;j++){
                float a=curl*new[]{1.35f,2.95f,4.16f}[j];
                var direction=Vector3.Normalize(vertical+across*((1.5f-f)*.13f*(1-curl)));
                p[baseJoint+j+1]=p[baseJoint+j]+lengths[f,j]*(direction*(float)Math.Cos(a)-normal*(float)Math.Sin(a));
            }
        }
        return rig;
    }
    static void HandPreview(){
        var head=new HmdMatrix34_t{m0=1,m5=1,m10=1};
        Place(head);
        var view=new Stereo();
        center=-Vector3.UnitZ*2f+Vector3.UnitY*.055f;
        int n=3072;
        using(surface=new Surface(n)){
            Vector3 wrist=Vector3.UnitZ*(-.31f)-Vector3.UnitY*.088f;
            var left=Fixture(0,wrist-Vector3.UnitX*.083f,Vector3.UnitX,Vector3.UnitY,0);
            var right=Fixture(1,wrist+Vector3.UnitX*.077f,Vector3.Normalize(new Vector3(.8f,0,-.6f)),Vector3.UnitY,.68f);
            int shadow=settings.shadows;
            bool clay=Array.IndexOf(Environment.GetCommandLineArgs(),"--clay")>=0;
            bool compare=Array.IndexOf(Environment.GetCommandLineArgs(),"--hand-material-test")>=0;
            for(int h=0;h<handStyles.Count;h++){
                settings.handSkin=h;
                if(clay)settings.shadows=-1;
                surface.fixtureTime=0;
                view.Render(head,eyes,new[]{left,right},0,false,true);
                if(settings.handSkin!=h)throw new Exception("Hand fallback during fixture");
                settings.shadows=shadow;
                int[] rgba=surface.Capture();
                var style=handStyles[h];
                if(compare && !clay && (style.flags&15)==15){
                    int original=style.flags;
                    foreach(int channel in new[]{2,4,8,16,0}){
                        if(channel==16&&(original&16)==0)continue;
                        if(channel==0&&(style.pulseHz==0||style.pulseDepth==0))continue;
                        style.flags=original&~channel;
                        surface.fixtureTime=channel==0?.5/style.pulseHz:0;
                        view.Render(head,eyes,new[]{left,right},0,false,true);
                        int[] other=surface.Capture();
                        int changed=0;
                        for(int j=0;j<rgba.Length;j++)if(rgba[j]!=other[j])changed++;
                        Console.WriteLine("Hand "+style.id+" "+(channel==0?"pulse":channel==2?"normal":channel==4?"ORM":channel==16?"AO":"emissive")+" changed "+changed+" stereo pixels");
                        if(changed<10)throw new Exception("Hand material comparison had no visible effect");
                    }
                    style.flags=original;
                }
                using(var image=new Bitmap(1320,960)){
                    int cyan=0,amber=0,coverage=0;
                    for(int j=0;j<image.Height;j++)for(int i=0;i<image.Width;i++){
                        int c=rgba[(j+n/2-480)*n*2+n/2-660+48+i];
                        int r=c&255,g=c>>8&255,b=c>>16&255;
                        if(c!=0)coverage++;
                        if(g>230 && b>243 && r<90)cyan++;
                        if(r==255 && g>=190 && b<140)amber++;
                        int bg=22+8*j/960;
                        image.SetPixel(i,j,c==0?Color.FromArgb(bg,bg+4,bg+11):Color.FromArgb(r,g,b));
                    }
                    image.Save(FileAt((handStyles[h].id==0?"Skeleton":handStyles[h].id==1?"Facet":"Hand-"+handStyles[h].id)+(clay?"-clay.png":".png")),ImageFormat.Png);
                    if(!clay && (coverage<500||handStyles[h].id<=1&&amber==0||handStyles[h].id==1&&cyan<80))throw new Exception("Missing hand materials.");
                }
            }
        }
    }
}
