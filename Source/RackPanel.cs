using System;
using System.Drawing;
using System.Linq;
partial class Deck {
    static int picked=1;
    static bool choosingFinish;
    static string rackMessage="";
    static readonly string[] presets={"Beginner   2 + 1","Intermediate   3 + 1","Advanced   4 + 1","Expert   6 + 3"};
    static void RackPanel(Graphics g){
        var layout=Rack.plan;
        if(!layout.order.Contains(picked))picked=layout.order[0];
        if(choosingFinish){SkinPanel(g);return;}
        for(int i=0;i<4;i++){
            var preset=Plan.Preset(i);
            Button(g,60000+i,40+302*i,115,293,presets[i],layout.order.SequenceEqual(preset.order)&&layout.order.All(n=>layout.output[n]==preset.output[n]));
        }
        Text(g,"LEFT TO RIGHT    /    "+layout.order.Count+" of 9",44,196,20,dim,true);
        for(int j=0;j<layout.order.Count;j++){
            int id=layout.order[j],y=230+j*60;
            var box=new Rectangle(40,y,410,54);
            targets.Add(60010+id,box);
            Tile(g,box,picked==id?mint:card,7,hover==60010+id);
            Text(g,(j+1)+"    "+Rack.Label(id),58,y+10,23,picked==id?ink:Color.White,true);
            Text(g,"→  "+Rack.Label(layout.output[id]),286,y+10,22,picked==id?ink:dim);
        }
        Tile(g,new Rectangle(478,210,762,465),card,14);
        Text(g,Rack.Label(picked),505,229,31,Color.White,true);
        Button(g,60020,825,225,175,"Move up");Button(g,60021,1014,225,196,"Move down");
        Text(g,"OUTPUT",505,321,20,dim,true);
        if(picked==7)Text(g,"Stream   /   Library → Audio",668,316,25,mint,true);
        else{
                int col=0;
                foreach(int m in layout.order.Where(t=>t>=7&&t!=picked).OrderBy(t=>t)){
            var test=layout.Copy();test.output[picked]=m;
                if(test.Valid())Button(g,60030+m,666+col++*184,307,176,Rack.Label(m),layout.output[picked]==m);
                }
        }
        Text(g,picked>6?"INPUTS":"SOURCE",505,403,20,dim,true);
        if(picked>6){
            var inputs=layout.Inputs(picked);
            Text(g,inputs.Length==0?"Route a deck here to connect it":String.Join("     ",inputs.Select(Rack.Tag)),668,397,25,Color.White,true);
        }else Button(g,60023,666,389,540,"Library   /   "+Rack.Label(picked));
        Text(g,"FINISH",505,491,20,dim,true);
        Button(g,60024,666,474,540,skins[Rack.Style(picked)].name+"    ›");
        if(picked!=7)Button(g,60022,505,575,240,"Remove "+Rack.Tag(picked));
        Text(g,picked==7?"Main stays connected to Stream.":"Top is left. Changes save automatically.",765,596,19,dim);
        Button(g,60025,480,699,181,"+ Deck");Button(g,60026,673,699,181,"+ Mixer");
        Text(g,"6 decks  /  3 mixers",891,704,22,mint,true);
        Text(g,"3 mixer levels including Main",891,738,19,dim);
        if(rackMessage!=""){Tile(g,new Rectangle(763,570,464,96),card,8);LocalPlayer.Fit(g,rackMessage,768,575,446,86,21,Color.Orange);}
    }
    partial class LocalPlayer {
        public static void OpenSource(int n){current=Rack.deck[n];audioPage=choosing=false;}
    }
    static void EditRack(int id){
        rackMessage="";
        if(id>=60011&&id<=60019){picked=id-60010;return;}
        if(id==60024){choosingFinish=true;skinTarget=picked>6?1:0;skinPage=0;return;}
        if(id==60027){choosingFinish=false;return;}
        if(id==60023){LocalPlayer.OpenSource(picked);tab=DashboardTab.Library;return;}
        if(LocalPlayer.Busy()){rackMessage="Pause all decks and wait for loads to finish.";return;}
        var p=Rack.plan.Copy();int i=p.order.IndexOf(picked);
        if(id>=60000&&id<=60003)p=Plan.Preset(id-60000);
        else if(id==60020||id==60021){
            int to=i+(id==60020?-1:1);
            if(i<0||to<0||to>=p.order.Count)return;
            p.order.RemoveAt(i);p.order.Insert(to,picked);
        }else if(id==60022&&picked!=7){
            foreach(int child in p.Inputs(picked))p.output[child]=p.output[picked];
            p.order.Remove(picked);
        }else if(id==60025||id==60026){
            int n=Enumerable.Range(id==60025?1:8,id==60025?6:2).FirstOrDefault(t=>!p.order.Contains(t));
            if(n==0){rackMessage="Module limit reached.";return;}
            p.order.Insert(i+1,n);
            p.output[n]=7;
            // A full Main needs a free channel for a new bus. Put the
            // selected direct input (or last direct deck) behind that bus.
            if(n>7&&!p.Valid()){
                int via=p.output[picked]==7?picked:p.Inputs(7).LastOrDefault(t=>t<7);
                if(via!=0)p.output[via]=n;
            }
            if(!p.Valid())foreach(int m in p.order.Where(t=>t>=7&&t!=n)){p.output[n]=m;if(p.Valid())break;}
            if(p.Valid())picked=n;
        }else if(id>=60037&&id<=60039)p.output[picked]=id-60030;
        else return;
        if(!p.Valid()){rackMessage="Keep one deck and at most six inputs per mixer.";return;}
        if(!p.order.Contains(picked))picked=p.order[0];
        LocalPlayer.Configure(p);LocalPlayer.SaveRack();
    }
}
