// Validated, precompiled skin. No FBX parsing, file IO or allocations in the pose loop.
struct BindFrame { V anchor,x,y,z;float length; };
struct SkinPoint { V p,n;unsigned uv; unsigned char bone[4];float weight[4]; };
static_assert(sizeof(BindFrame)==52 && sizeof(SkinPoint)==48);
struct SkinGeometry {
    BindFrame rest[21];
    std::vector<SkinPoint> points;
    std::vector<unsigned short> triangles;
};
std::array<SkinGeometry,4> rigGeometry;
unsigned handTone=0;
bool sane(V v){return std::abs(v.x)<=2&&std::abs(v.y)<=2&&std::abs(v.z)<=2;}
struct JointPose {
    V offset,x,y,z;
    V rotate(V p)const{return x*p.x+y*p.y+z*p.z;}
};
bool skinHand(const V* p,int side,float scale){
    if(!handTone)return false;
    const auto& mesh=rigGeometry[(coarse?2:0)+side];
    V across=unit(p[7]-p[22]);
    if(dot(across,across)<.5f)return false;
    JointPose transforms[21];
    for(int k=0;k<=20;k++){
        int digit=(k-1)/4,link=(k-1)%4;
        int a=k==0||link==0?1:digit==0?link+1:6+(digit-1)*5+link;
        int b=k==0?12:digit==0?link+2:7+(digit-1)*5+link;
        const auto& rest=mesh.rest[k];
        V axis=p[b]-p[a],x=unit(axis),z=unit(cross(x,across));
        if(dot(z,z)<.5f)return false;
        V y=cross(z,x)*scale;z=z*scale;x=axis*(1/rest.length);
        auto& t=transforms[k];
        t.x=x*rest.x.x+y*rest.y.x+z*rest.z.x;
        t.y=x*rest.x.y+y*rest.y.y+z*rest.z.y;
        t.z=x*rest.x.z+y*rest.y.z+z*rest.z.z;
        t.offset=p[a]-t.rotate(rest.anchor);
    }
    sequential();
    unsigned first=(unsigned)data.size();
    for(const auto& q:mesh.points){
        V pos={},normal={};
        for(int j=0;j<4&&q.weight[j]>0;j++){
            const auto& t=transforms[q.bone[j]];
            pos=pos+(t.offset+t.rotate(q.p))*q.weight[j];
            normal=normal+t.rotate(q.n)*q.weight[j];
        }
        data.push_back({pos,handTone,unit(normal),q.uv});
    }
    for(auto i:mesh.triangles)elements.push_back((unsigned short)(first+i));
    cursor=(unsigned)data.size();
    ball(p[10],.0045f*scale,Gold);
    return true;
}
}
API HRESULT SetHandSkin(const unsigned char* bytes,int size,unsigned color,int textured){
    handTone=0;
    if(!bytes||!size){rigGeometry={};return S_OK;}
    if(size<8||memcmp(bytes,"OVRHAND1",8))return E_INVALIDARG;
    const auto* end=bytes+size;bytes+=8;
    std::array<SkinGeometry,4> next;
    for(auto& mesh:next){
        unsigned nv,ni;
        if(end-bytes<8)return E_INVALIDARG;
        memcpy(&nv,bytes,4);memcpy(&ni,bytes+4,4);bytes+=8;
        if(nv<3||nv>24000||ni<3||ni>51000||ni%3)return E_INVALIDARG;
        if(size_t(end-bytes)<sizeof(mesh.rest)+sizeof(SkinPoint)*nv+2*ni)return E_INVALIDARG;
        memcpy(mesh.rest,bytes,sizeof(mesh.rest));bytes+=sizeof(mesh.rest);
        for(const auto& f:mesh.rest)if(!sane(f.anchor)||!sane(f.x)||!sane(f.y)||!sane(f.z)||!(f.length>.002f&&f.length<.4f))return E_INVALIDARG;
        mesh.points.resize(nv);mesh.triangles.resize(ni);
        memcpy(mesh.points.data(),bytes,nv*sizeof(SkinPoint));bytes+=nv*sizeof(SkinPoint);
        memcpy(mesh.triangles.data(),bytes,ni*2);bytes+=ni*2;
        for(auto idx:mesh.triangles)if(idx>=nv)return E_INVALIDARG;
        for(const auto& q:mesh.points){
            if(!sane(q.p)||!sane(q.n))return E_INVALIDARG;
            float sum=0;
            for(int j=0;j<4;j++){
                if(q.bone[j]>=21||!(q.weight[j]>=0&&q.weight[j]<=1))return E_INVALIDARG;
                sum+=q.weight[j];
            }
            if(std::abs(sum-1)>.001f)return E_INVALIDARG;
        }
    }
    if(bytes!=end)return E_INVALIDARG;
    rigGeometry=std::move(next);
    handTone=(textured?0xa4000000u:0xa3000000u)|((color>>16)&255)|(color&0xff00)|((color&255)<<16);
    return S_OK;
}
namespace {
