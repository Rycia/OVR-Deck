// Facet: one stream for both hands. RGBA8 alpha selects the hand material.
// All positions are computed from the current SteamVR model-space joints.
constexpr unsigned Steel=0x913d3025, Rim=0x92726456, Joint=0x9342382a;
constexpr unsigned Blue=0x94fdc958, Edge=0x95ffde8c, Light=0x96fffa39;
constexpr unsigned Plate=0x97534538, Onyx=0x98251d17, Gold=0xff2bbfff;
constexpr int sides=20;
std::vector<unsigned short> elements;
unsigned cursor=0;
void sequential(){while(cursor<data.size())elements.push_back((unsigned short)cursor++);}
void connect(unsigned first){
    for(int k=0;k<sides;k++){
        unsigned short i=(unsigned short)(first+k),j=(unsigned short)(first+(k+1)%sides);
        unsigned short a=i+sides,b=j+sides;
        elements.insert(elements.end(),{i,j,b,i,b,a});
    }
}
V circle[sides];
std::vector<V> sphere;
float dot(V a,V b){return a.x*b.x+a.y*b.y+a.z*b.z;}
float length(V a){return std::sqrt(dot(a,a));}
V lerp(V a,V b,float t){return a+(b-a)*t;}
bool coarse=false;
void shapes(){
    constexpr float pi=3.141592654f;
    for(int k=0;k<sides;k++)circle[k]={std::cos((k+.5f)*2*pi/sides),std::sin((k+.5f)*2*pi/sides),0};
    elements.reserve(110000);
    for(int j=0;j<=10;j++){
        float angle=(j-5)*pi/10;
        for(int k=0;k<sides;k++)sphere.push_back(circle[k]*std::cos(angle)+V{0,0,std::sin(angle)});
    }
}
void tri(V a,V b,V c,unsigned material){
    V n=unit(cross(b-a,c-a));
    data.push_back({a,material,n}); data.push_back({b,material,n}); data.push_back({c,material,n});
}
void quad(V a,V b,V c,V d,unsigned mat){
    tri(a,b,c,mat);tri(a,c,d,mat);
}
void ball(V p,float r,unsigned mat){
    sequential();
    int step=coarse?2:1;
    for(int j=0;j<=10;j+=step)for(int i=0;i<sides;i+=step){
        V n=sphere[j*sides+i]; data.push_back({p+n*r,mat,n});
    }
    if(!coarse){for(int k=0;k<10;k++)connect(cursor+k*sides);}
    else for(int k=0;k<5;k++)for(int i=0;i<10;i++){
        unsigned short a=cursor+k*10+i,b=cursor+k*10+(i+1)%10;
        unsigned short c=a+10,d=b+10;
        elements.insert(elements.end(),{a,b,d,a,d,c});
    }
    cursor=(unsigned)data.size();
}
// Split the plate into a curved triangular crown and a narrow chamfer.
// Explicit tangent derivatives preserve the continuous surface inside a plate
// and deliberately break at the obsidian cuts.
void plate(V a,V b,V c,V out,unsigned mat,float mm){
    V center=(a+b+c)*(1.f/3);
    V e1=b-a,e2=c-a;
    V n=unit(cross(e1,e2));
    if(dot(n,out)<0)n=n*(-1);
    float area=length(cross(e1,e2));
    if(area<1e-9f)return;
    float radius=area/(length(e1)+length(e2)+length(c-b));
    float sag=std::min(2.65f*mm,radius*.215f);
    float margin=std::min(.15f,.36f*mm/std::max(mm,radius));
    V base[]={a,b,c},corners[3];
    for(int i=0;i<3;i++)corners[i]=lerp(base[i],center,margin)+out*(.48f*mm);
    int cuts=coarse?2:4;
    Vertex patch[5][5];
    for(int i=0;i<=cuts;i++)for(int j=0;j<=cuts-i;j++){
        float u=float(i)/cuts,v=float(j)/cuts,w=1-u-v;
        float height=3*sag*(u*v+v*w+w*u);
        V pt=corners[0]*w+corners[1]*u+corners[2]*v+n*height;
        V tangent=e1*(1-margin)+n*(3*sag*(w-u));
        V bitangent=e2*(1-margin)+n*(3*sag*(w-v));
        V normal=unit(cross(tangent,bitangent));
        if(dot(normal,out)<0)normal=normal*(-1);
        patch[i][j]={pt,mat,normal};
    }
    for(int i=0;i<cuts;i++)for(int j=0;j<cuts-i;j++){
        data.push_back(patch[i][j]);data.push_back(patch[i+1][j]);data.push_back(patch[i][j+1]);
        if(i+j+1<cuts){
            data.push_back(patch[i+1][j]);data.push_back(patch[i+1][j+1]);data.push_back(patch[i][j+1]);
        }
    }
    for(int side=0;side<3;side++){
        V a=lerp(base[side],center,.02f)-out*(.12f*mm);
        V b=lerp(base[(side+1)%3],center,.02f)-out*(.12f*mm);
        V last{};
        for(int j=0;j<=cuts;j++){
            V edge=side==0?patch[j][0].p:side==1?patch[cuts-j][j].p:patch[0][cuts-j].p;
            if(j)quad(lerp(a,b,float(j-1)/cuts),lerp(a,b,float(j)/cuts),edge,last,Rim);
            last=edge;
        }
    }
}
void seam(V a,V b,V out,float mm){
    V span=unit(cross(out,b-a))*(.38f*mm);
    V raised=out*(1.12f*mm);
    quad(a+raised-span,b+raised-span,b+raised+span,a+raised+span,Light);
}
void palm(const V* p,V across,V up,float mm){
    V wrist=p[1],mid=(p[7]+p[12]+p[17]+p[22])*.25f;
    V forward=unit(mid-wrist);
    V heel=wrist-forward*(20*mm);
    V thumb=p[3]-unit(p[3]-p[2])*(2*mm);
    // Plate perimeter passes through each MCP then dips into the webbing.
    V outline[]={
        heel-across*(24*mm),wrist+forward*(9*mm)-across*(23*mm),
        lerp(wrist,p[22],.63f)-across*(19*mm),
        p[22]-across*(7*mm)-forward*(4*mm),p[22]-forward*(2*mm),
        lerp(p[22],p[17],.48f)-forward*(5*mm),p[17]-forward*(2*mm),
        lerp(p[17],p[12],.5f)-forward*(5*mm),p[12]-forward*(2*mm),
        lerp(p[12],p[7],.5f)-forward*(5*mm),p[7]-forward*(2*mm),
        p[7]+across*(8*mm)-forward*(4*mm),
        lerp(p[7],wrist,.34f)+across*(15*mm),
        thumb+forward*(7.5f*mm)-across*(4*mm),
        thumb-forward*(7.5f*mm)-across*(2*mm),
        wrist+forward*(8*mm)+across*(24*mm),heel+across*(24*mm)};
    V top[17],bottom[17];
    for(int i=0;i<17;i++){
        float h=mm*(i==0||i==16?9.f:i>=3&&i<=11?6.3f:i==13||i==14?7:10);
        top[i]=outline[i]+up*h;bottom[i]=outline[i]-up*h;
    }
    for(int i=0;i<17;i++){
        int k=(i+1)%17;
        quad(top[i],top[k],bottom[k],bottom[i],Steel);
    }
    for(int face:{-1,1}){
        auto ring=face>0?top:bottom;
        V out=up*float(face);
        auto tile=[&](V a,V b,V c,unsigned color){
            tri(a,b,c,Onyx);
            plate(a,b,c,out,color,mm);
        };
        V A=lerp(wrist,mid,.71f)-across*(17*mm)+out*(13*mm);
        V B=lerp(wrist,mid,.80f)+across*(6*mm)+out*(14*mm);
        V C=lerp(wrist,mid,.66f)+across*(22*mm)+out*(12*mm);
        V D=lerp(wrist,mid,.27f)+across*(13*mm)+out*(15*mm);
        V E=lerp(wrist,mid,.30f)-across*(14*mm)+out*(14*mm);
        tile(A,B,E,Steel);tile(B,D,E,Steel);tile(B,C,D,Steel);
        tile(ring[2],A,E,Plate);tile(ring[1],ring[2],E,Steel);
        tile(ring[2],ring[3],A,Steel);
        for(int j=3;j<11;j++){
            V apex=j<6?A:j<9?B:C;
            tile(ring[j],ring[j+1],apex,j%2?Plate:Steel);
        }
        tile(A,ring[6],B,Plate);tile(B,ring[9],C,Steel);
        tile(C,ring[11],ring[12],Plate);tile(C,ring[12],D,Plate);
        tile(ring[12],ring[13],D,Steel);tile(D,ring[13],ring[14],Plate);
        tile(D,ring[14],ring[15],Steel);tile(E,D,ring[15],Plate);
        tile(E,ring[15],ring[1],Steel);
        tile(ring[0],ring[1],ring[15],Plate);tile(ring[15],ring[16],ring[0],Steel);
        for(int i=3;i<=13;i++)seam(ring[i],ring[i+1],out,mm);
        for(int i:{0,1,2,15})seam(ring[i],ring[i+1],out,mm);
        seam(A,ring[3],out,mm);seam(A,ring[6],out,mm);
        seam(B,ring[8],out,mm);seam(C,ring[11],out,mm);
        seam(C,D,out,mm);seam(D,ring[14],out,mm);
        seam(D,ring[15],out,mm*.83f);seam(E,ring[1],out,mm*.83f);
    }
}
void finger(V a,V b,V& side,V up,float r,bool end,bool index,float mm){
    V axis=unit(b-a);
    // Transport the transverse axis along the digit. No world-axis roll switch.
    V projected=side-axis*dot(side,axis);
    side=unit(dot(projected,projected)>.0001f?projected:cross(up,axis));
    V other=unit(cross(axis,side));
    float len=length(b-a);
    if(len<.001f)return;
    // A recessed ball between opposing rolled lips. The end segments
    // taper to a rounded fingertip instead of a flat cap.
    float start=std::min(.12f*len,.84f*mm);
    float stop=len-(end?(index?2.65f:0.f)*mm:std::min(.12f*len,1.02f*mm));
    float span=std::max(.0001f,stop-start);
    struct Section {float t,width;};
    const Section body[]={{0,.72f},{.017f,.88f},{.047f,.99f},{.10f,1},{.30f,.88f},
        {.56f,.80f},{.79f,.846f},{.92f,.917f},{.967f,.94f},{.99f,.86f},{1,.72f}};
    const Section tip[]={{0,.72f},{.022f,.87f},{.065f,.95f},{.13f,.945f},{.4f,.85f},
        {.65f,.747f},{.76f,.69f},{.87f,.57f},{.94f,.413f},{.985f,.225f},{1,.001f}};
    const Section* path=end?tip:body;
    sequential();
    for(int j=0;j<11;j++){
        int lo=std::max(0,j-1),hi=std::min(j+1,10);
        float slope=(path[hi].width-path[lo].width)*r/((path[hi].t-path[lo].t)*span);
        V center=a+axis*(start+path[j].t*span);
        float radius=path[j].width*r;
        unsigned mat=(j<2||(!end&&j>=9))?Edge:Blue;
        for(int k=0;k<sides;k++){
            V n=side*circle[k].x+other*circle[k].y;
            // Broad longitudinal facets soften at both rolled edges.
            V flank=side*circle[k-(k%2)].x+other*circle[k-(k%2)].y;
            V normal=unit(lerp(n,flank,j>=3&&j<=7?.42f:0.f)-axis*slope);
            data.push_back({center+n*radius,mat,normal});
        }
        if(j)connect(cursor+(j-1)*sides);
    }
    cursor=(unsigned)data.size();
}
// Beveled bearing cup on the palm side of the joint.
void socket(V center,V axis,V tangent,float radius){
    V side=unit(tangent-axis*dot(axis,tangent)),other=cross(axis,side);
    sequential();
    for(int j=0;j<5;j++){
        float d=std::array<float,5>{-.98f,-.49f,-.26f,-.18f,-.14f}[j];
        float r=std::array<float,5>{1.07f,1.04f,.96f,.90f,.74f}[j];
        float slope=std::array<float,5>{0,.18f,.50f,1.6f,3.f}[j];
        for(int k=0;k<sides;k++){
            V n=side*circle[k].x+other*circle[k].y;
            data.push_back({center+(axis*d+n*r)*radius,j==3?Light:Steel,unit(n+axis*slope)});
        }
        if(j)connect(cursor+(j-1)*sides);
    }
    cursor=(unsigned)data.size();
}
void hand(const V* p,float scale){
    float mm=.001f*scale;
    V mid=(p[7]+p[12]+p[17]+p[22])*.25f;
    V across=unit(p[7]-p[22]),up=unit(cross(across,mid-p[1]));
    if(dot(up,up)<.1f)return;
    palm(p,across,up,mm);
    // Thumb MCP->IP->tip, remaining fingers MCP->PIP->DIP->tip.
    for(int digit=0;digit<5;digit++){
        int root=digit?digit*5+2:3,tip=5+5*digit;
        float width=std::array<float,5>{9.4f,8.4f,8.8f,8.15f,7.1f}[digit]*mm;
        V side=digit?across:unit(cross(up,p[3]-p[2]));
        if(!coarse)socket(p[root],unit(digit?mid-p[1]:p[3]-p[2]),side,width);
        for(int j=root;j<tip;j++){
            float r=width*(1-.105f*(j-root));
            ball(p[j],r*.81f,Joint);
            finger(p[j],p[j+1],side,up,r,j+1==tip,j+1==10,mm);
        }
    }
    ball(p[10],4.5f*mm,Gold);
}
