using System;
using System.Text;
using Valve.VR;

partial class Deck {
    // OpenVR's recommended render size includes lens correction and user scaling.
    // Only identify physical panels for models with a known specification.
    static int eyeWidth=2048,eyeRows=2048;
    static string eyeSource="SteamVR";
    static bool connected;
    static string deviceKey="";
    static string Property(CVRSystem vr,ETrackedDeviceProperty field){
        ETrackedPropertyError error=0;
        var value=new StringBuilder(512);
        vr.GetStringTrackedDeviceProperty(0,field,value,512,ref error);
        return error==0?value.ToString():"";
    }
    static bool PanelSize(string model,out int w,out int h){
        string id=model.ToLowerInvariant().Replace(" ","").Replace("_","").Replace("-","");
        w=h=0;
        if(id.Contains("quest3s")||id.Contains("quest2")){w=1832;h=1920;}
        else if(id.Contains("quest3")){w=2064;h=2208;}
        else if(id.Contains("questpro")){w=1800;h=1920;}
        else if(id.Contains("quest1")){w=1440;h=1600;}
        else if(id.Contains("vivepro2"))w=h=2448;
        else if(model.TrimStart().StartsWith("Index ",StringComparison.OrdinalIgnoreCase)||id=="index"||id.Contains("indexhmd")||id.Contains("valveindex")){w=1440;h=1600;}
        return w>0;
    }
    static bool UpdateEye(string key,string model,int w,int h){
        int width,height;
        bool known=PanelSize(model,out width,out height);
        string source=known?"Panel":"SteamVR";
        if(!known){
            if(w<256||h<256||w>16384||h>16384){
                if(connected&&key==deviceKey)return false;
                source="Fallback";w=h=2048;
            }
            width=w;height=h;
        }
        if(connected&&key==deviceKey&&width==eyeWidth&&height==eyeRows&&source==eyeSource)return false;
        deviceKey=key;connected=true;eyeWidth=width;eyeRows=height;
        eyeSource=source;
        dirty=true;quality.Reset();
        Console.WriteLine("Headset "+eyeSource+" "+width+" x "+height+" per eye");
        return true;
    }
    static bool ReadHeadset(CVRSystem vr){
        if(!vr.IsTrackedDeviceConnected(0)){
            if(!connected)return false;
            connected=false;dirty=true;quality.Reset();return true;
        }
        string model=Property(vr,ETrackedDeviceProperty.Prop_ModelNumber_String)+" "+
            Property(vr,ETrackedDeviceProperty.Prop_RegisteredDeviceType_String)+" "+
            Property(vr,ETrackedDeviceProperty.Prop_RenderModelName_String);
        uint w=0,h=0;vr.GetRecommendedRenderTargetSize(ref w,ref h);
        return UpdateEye(model+"|"+Property(vr,ETrackedDeviceProperty.Prop_SerialNumber_String),model,(int)w,(int)h);
    }
    static int ScaleSetting(int saved){
        switch(saved){
            case 0:return 100;
            case 1024:return 50;
            case 2048:return 100;
            case 3072:return 150;
            case 4096:return 200;
            default:return saved;
        }
    }
    static int LongEye {get{return Math.Max(eyeWidth,eyeRows);}}
    static int ScaledEye(int percent){
        int length=(LongEye*percent+50)/100;
        // Side-by-side D3D11 texture is limited to 16384 columns.
        return Math.Min(length,Math.Min(16384,8192*LongEye/eyeWidth));
    }
    static int Columns(int length){return Math.Max(1,(eyeWidth*length+LongEye/2)/LongEye);}
    static int Rows(int length){return Math.Max(1,(eyeRows*length+LongEye/2)/LongEye);}
    static string EyeLabel(int length){return Columns(length)+"×"+Rows(length);}
    static int RequestedEye {get{return ScaledEye(eco?Math.Min(settings.resolution,75):settings.resolution);}}
    static int EyeCost(int length,int bytes){
        return (int)Math.Ceiling(Columns(length)*(double)Rows(length)*bytes/1048576);
    }
    static void VerifyEyes(){
        int w=eyeWidth,h=eyeRows;
        bool live=connected;string old=deviceKey,source=eyeSource;
        try{
            UpdateEye("a","Oculus Quest 3",3210,3400);
            int i=0;
            foreach(int scale in sizes){
                int n=ScaledEye(scale);
                if(Columns(n)!=new[]{516,1032,1548,2064,2580,3096,4128}[i]||Rows(n)!=2208*scale/100)
                    throw new Exception("Eye scale "+scale);
                i++;
            }
            if(BudgetResolution(2208,28,125,512,true,0)!=2208||
                EyeCost(2208,28)!=122||EyeLabel(1104)!="1032×1104")throw new Exception("Panel budget");
            if(UpdateEye("a","Quest 3",4000,4100))throw new Exception("Panel followed supersampling");
            connected=false;
            if(!UpdateEye("a","Quest 3",0,0)||!UpdateEye("b","Quest 3S",0,0)||eyeWidth!=1832||
                !UpdateEye("c","unknown",2220,2470)||eyeRows!=2470||UpdateEye("c","unknown",0,0)||
                !UpdateEye("c","unknown",2496,2600)||eyeWidth!=2496)throw new Exception("Headset transition");
            Console.WriteLine("Seven eye scales, reconnect, headset swap and fallback passed");
        }finally{eyeWidth=w;eyeRows=h;connected=live;deviceKey=old;eyeSource=source;}
    }
}
