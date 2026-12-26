#define NOMINMAX
#include <d3d11.h>
#include <d3dcompiler.h>
#include <wrl/client.h>
#include <algorithm>
#include <array>
#include <cmath>
#include <cstdio>
#include <cstring>
#include <vector>
#include <dxgi1_4.h>
#include <unordered_map>

using Microsoft::WRL::ComPtr;
#define API extern "C" __declspec(dllexport)
#define CHECK(call) do { HRESULT hr=(call); if(FAILED(hr)) return hr; } while(false)
namespace {
struct V { float x,y,z; };
V operator+(V a,V b){return {a.x+b.x,a.y+b.y,a.z+b.z};}
V operator-(V a,V b){return {a.x-b.x,a.y-b.y,a.z-b.z};}
V operator*(V v,float s){return {v.x*s,v.y*s,v.z*s};}
V cross(V a,V b){return {a.y*b.z-a.z*b.y,a.z*b.x-a.x*b.z,a.x*b.y-a.y*b.x};}
V unit(V v){return v*(1.f/std::sqrt(std::max(1e-16f,v.x*v.x+v.y*v.y+v.z*v.z)));}
struct Vertex { V p; unsigned color; V normal; };
struct Frame { V eye; float scale; V right; float ox; V up; float oy; V normal; float pad; V base;float travel; V ax;float mode; V ay;float spare; V az;float reserved; };
static_assert(sizeof(Frame)==128 && sizeof(Vertex)==28);
constexpr unsigned capacity=52000;
unsigned N,samples;
ComPtr<ID3D11Texture2D> panel;
ComPtr<ID3D11Query> finished;
bool pending=false;
ComPtr<ID3D11Device> dev;
ComPtr<ID3D11DeviceContext> ctx;
ComPtr<ID3D11Texture2D> packed,msaa,resolved;
ComPtr<ID3D11RenderTargetView> target;
ComPtr<ID3D11DepthStencilView> depth;
ComPtr<ID3D11Buffer> vertices,constants,scene,indices,controlBuffer;
std::vector<Vertex> data;
#include "Facet.inl"
#include "Post.inl"
ComPtr<ID3D11Buffer> sceneIndex;
ComPtr<ID3D11VertexShader> sceneVS;
ComPtr<ID3D11PixelShader> scenePS;
ComPtr<ID3D11InputLayout> sceneLayout;
ComPtr<ID3D11SamplerState> sceneSampler,panelSampler;
unsigned filterMode;
ComPtr<ID3D11RasterizerState> twoSided,backCull;
struct Stats {float gpu; int triangles,draws,uniqueVertices;};
Stats stats={};
struct Timer {
    ComPtr<ID3D11Query> disjoint,start,end;
    bool waiting=false;
    bool begin(){
        if(!disjoint){
            D3D11_QUERY_DESC q={D3D11_QUERY_TIMESTAMP,0};
            if(FAILED(dev->CreateQuery(&q,&start))||FAILED(dev->CreateQuery(&q,&end)))return false;
            q.Query=D3D11_QUERY_TIMESTAMP_DISJOINT;
            if(FAILED(dev->CreateQuery(&q,&disjoint)))return false;
        }
        if(waiting){
            D3D11_QUERY_DATA_TIMESTAMP_DISJOINT d={};UINT64 a,b;
            const UINT f=D3D11_ASYNC_GETDATA_DONOTFLUSH;
            if(ctx->GetData(disjoint.Get(),&d,sizeof(d),f)!=S_OK||
               ctx->GetData(start.Get(),&a,sizeof(a),f)!=S_OK||
               ctx->GetData(end.Get(),&b,sizeof(b),f)!=S_OK)return false;
            if(!d.Disjoint&&d.Frequency&&b>=a)stats.gpu=float((b-a)*1000.0/d.Frequency);
            waiting=false;
        }
        ctx->Begin(disjoint.Get());ctx->End(start.Get());return true;
    }
    void finish(){ctx->End(end.Get());ctx->End(disjoint.Get());waiting=true;}
} timer;
struct Exact {
    size_t operator()(const Vertex& v)const{
        size_t h=2166136261u;
        auto bytes=reinterpret_cast<const unsigned char*>(&v);
        for(unsigned i=0;i<sizeof(v);i++)h=(h^bytes[i])*16777619u;
        return h;
    }
    bool operator()(const Vertex& a,const Vertex& b)const{return !memcmp(&a,&b,sizeof(a));}
};
const char shader[]=R"(
cbuffer Camera {
    float3 eye; float scale;
    float3 right; float ox;
    float3 up; float oy;
    float3 normal; float pad;
    float3 basePos; float travel;
    float3 ax; float mode;
    float3 ay; float spare;
    float3 az; float reserved;
};
cbuffer Controls:register(b1) {float4 control[64];};
Texture2D silk:register(t2);
Texture2D displayA:register(t8);
Texture2D artworkA:register(t9);
Texture2D displayB:register(t10);
Texture2D artworkB:register(t11);
Texture2D alignment:register(t12);
Texture2D baked:register(t7);
Texture2D wood:register(t0);
Texture2D grain:register(t1);
SamplerState wrapSampler:register(s0);
SamplerState glass:register(s2);
struct Output { float4 pos:SV_Position; nointerpolation float4 color:COLOR; float3 local:TEXCOORD0; float2 ink:TEXCOORD1; float3 norm:NORMAL; };
Output vs(float3 p:POSITION,float4 c:COLOR,float3 norm:NORMAL){
    Output o;
    o.color=c;o.norm=norm;o.ink=p.xy;
    if(c.a<.5){
        int id=int(c.g*255+.5);
        float4 motion=id==0?float4(0,0,0,0):control[id];
        if(c.b>2.5/255.0){
            bool mixer=abs(p.x)<.14;
            if((mixer?max(control[0].x,control[59].x):control[p.x<0?0:59].x)==0){o.pos=float4(0,0,-1,1);o.local=0;return o;}
            o.ink=float2((p.x+(mixer?.128:(p.x<0?.418:-.162)))/.256,1-dot(p.yz-float2(.165,.024),float2(.5,.8660254))/.144);
        }else if(c.b>1.5/255.0){
            // Inverse of the clockwise indicator rotation, about the dial center.
            float2 d=p.xy-motion.xy;
            o.ink=motion.xy+float2(d.x*motion.w-d.y*motion.z,d.x*motion.z+d.y*motion.w);
        }else{
            if(c.b>0)p.xy+=motion.xy;
            p.z-=motion.z;
            o.color.g=motion.w;
            o.ink=p.xy;
            if(c.b==0 && int(c.r*255+.5)==16)o.ink.y+=motion.y;
        }
        o.local=p;
        p=basePos+ax*p.x+ay*p.y+az*p.z;
    }else o.local=p;
    float3 ray=p-eye;
    float d=-dot(ray,normal);
    o.pos=float4(dot(ray,right)*scale+ox*d,dot(ray,up)*scale+oy*d,d-.032,d);
    return o;
}
[earlydepthstencil]
float4 ps(Output i):SV_Target {
    if(i.color.a>.5){
        if(mode<0){
            float3 normal=normalize(i.norm);
            float3 v=normalize(eye-i.local);
            if(dot(v,normal)<0)normal=-normal;
            float3 l=normalize(float3(-.68,.73,.58));
            float brightness=.33+.47*saturate(dot(normal,l))+.12*pow(saturate(dot(normal,normalize(l+v))),22)
                    +.16*pow(1-saturate(dot(normal,v)),3);
            return float4(brightness*float3(.97,.98,1),1);
        }
        // Direct emissions stay visible in shadow. Metal plates use Fresnel and
        // a roughness-filtered strip reflection in world space.
        int id=int(255*i.color.a+.5);
        if(id==255){
            float spark=saturate(dot(normalize(i.norm),normalize(float3(-.38,.62,.69))));
            return float4(1,.749+.24*pow(spark,16),.17+.68*pow(spark,24),1);
        }
        if(id==161||id==162){
            float facing=saturate(abs(dot(normalize(i.norm),normalize(eye-i.local))));
            float3 edge=id==162?float3(.04,.96,.58):float3(.02,.63,1);
            return float4(lerp(edge,float3(.83,1,1),smoothstep(.64,.98,facing)),1);
        }
        if(id==150)return float4(.20,.97,1,1);
        float3 n=normalize(i.norm),v=normalize(eye-i.local);
        if(dot(n,v)<0)n=-n;
        float3 l=normalize(float3(-.52,.83,.36)),r=reflect(-v,n);
        float metal=(id==147||id==146)?.91:(id==148||id==149)?.6:.68;
        float rough=id==147?.20:id==149?.21:id==148?.33:.43;
        bool obsidian=id==145||id==151;
        float3 base=i.color.rgb*i.color.rgb;
        if(obsidian){
            rough=id==145?.21:.28;
            metal=.32;
            base*=float3(.33,.38,.49);
        }
        float3 F0=lerp(.04,base,metal);
        float3 F=F0+(1-F0)*pow(1-saturate(dot(n,v)),5);
        float3 environment=travel>0?float3(.16,.19,.24):float3(.32,.48,.68)*(.25+.7*saturate(.5+.5*r.y));
        float strip=1-smoothstep(.02,.055+rough*.62,abs(dot(r,normalize(float3(.89,-.12,.44)))-.24));
        environment+=float3(1,.98,.94)*strip*(1.3-rough);
        if(obsidian){
            float stripeDistance=abs(dot(r,normalize(float3(.41,.8,-.5)))+.24);
            environment+=float3(.58,.81,1.08)*(1-smoothstep(.01,.17,stripeDistance));
            environment+=.17*float3(.46,.52,.83)*(1-smoothstep(.03,.54,abs(r.x+.31)));
        }
        float key=saturate(dot(n,l));
        float3 diffuse=base*(.45+1.45*key)*(1-metal*.76);
        float3 lit=diffuse+environment*F+float3(.07,.18,.21)*pow(1-saturate(dot(v,n)),4);
        if(id==148||id==149){
            float spec=pow(saturate(dot(n,normalize(l+v))),36);
            lit+=base*.075+spec*float3(.43,.58,.66);
        }
        return float4(sqrt(saturate(lit/(1+lit*.32))),1);
    }
    int m=int(i.color.r*255+.5);
    float cursorState=0;
    [unroll] for(int hand=0;hand<2;hand++){
        float4 cursor=control[62+hand];
        if(cursor.w>0 && abs(i.local.z-cursor.z)<.003){
            float radius=length(i.local.xy-cursor.xy);
            if(radius<.0045)cursorState=radius>.0033?-1:cursor.w;
        }
    }
    if(cursorState<0)return float4(.02,.04,.06,1);
    if(cursorState>1)return float4(.23,1,.65,1);
    if(cursorState>0)return float4(.95,.97,1,1);
    bool rightDeck=i.local.x>0;
    if(m==17){
        float2 panelUV=clamp(i.ink,.002,.998);
        float3 face=abs(i.local.x)<.14?alignment.Sample(glass,panelUV).rgb:
            rightDeck?displayB.Sample(glass,panelUV).rgb:displayA.Sample(glass,panelUV).rgb;
        // Restore local contrast on text strokes without sharpening the rest of the booth.
        float3 soft=abs(i.local.x)<.14?alignment.SampleBias(glass,panelUV,1.25).rgb:
            rightDeck?displayB.SampleBias(glass,panelUV,1.25).rgb:displayA.SampleBias(glass,panelUV,1.25).rgb;
        return float4(saturate(face+clamp(.32*(face-soft),-.07,.10)),1);
    }
    float4 player=control[rightDeck?59:0];
    if(player.y>0 && (m==13||m==15) && i.local.z>.016 && i.norm.z>.9){
        float2 d=i.local.xy-float2(rightDeck?.265:-.315,-.008);
        if(dot(d,d)<.063*.063){
            float2 cs=player.wz;
            float2 uv=float2(d.x*cs.x-d.y*cs.y,d.x*cs.y+d.y*cs.x);
            uv=uv*float2(1,-1)/.126+.5;
            return float4(rightDeck?artworkB.Sample(wrapSampler,uv).rgb:artworkA.Sample(wrapSampler,uv).rgb,1);
        }
    }
    if(m>=10&&m<=12){
        float3 led=m==10?float3(.09,.94,.82):m==11?float3(1,.64,.21):float3(.54,.72,1);
        return float4(i.color.g>1.5?float3(1,.7451,.204):i.color.g>.5?1:led,1);
    }
    float3 p=i.local;
    float3 v=normalize(mul(float3x3(ax,ay,az),eye-basePos)-p);
    float3 n=normalize(i.norm);
    if(dot(n,v)<0)n=-n;
    float3 l=normalize(float3(-.65,.55,1)),h=normalize(l+v);
    float3 albedo=float3(.07,.09,.12);
    float rough=.33,metal=.83,shadow=1;
    if(m==6){
        float2 uv=float2(p.x+p.z*.4,p.y+p.z)*float2(.92,1.6)+.5;
        float3 rgb=wood.Sample(wrapSampler,uv).rgb;
        albedo=rgb*rgb*float3(.58,.49,.44);
        rough=clamp(grain.Sample(wrapSampler,uv).r*.68+.17,.22,.8);
        metal=0;
    }
    if(m==5){rough=.47;metal=.48;albedo=float3(.028,.041,.061);}
    if(m==13||m==14){metal=.12;rough=.36;albedo=float3(.004,.008,.014);}
    if(m==15){metal=.55;rough=.5;albedo=float3(.025,.032,.047);}
    if(m==16){metal=.31;rough=.38;albedo=i.color.g>1.5?float3(.86,.32,.04):
        i.color.g>.5?float3(.02,.55,.35):float3(.068,.096,.14);}
    if(mode>0 && (m==6 || m==5)){
        // Static area-light shadow and contact occlusion, baked once per scene.
        float4 levels=baked.SampleLevel(wrapSampler,p.xy*float2(1,1)+float2(.5,m==6?.25:.75),0);
        shadow=mode==1?levels.r:mode==2?levels.g:levels.b;
    }
    if(m==8){metal=.89;rough=.34;albedo=float3(.12,.15,.18);}
    if(m==9){
        metal=.94;rough=.24;albedo=float3(.69,.75,.82);
        float state=p.x<0?spare:reserved;
        if(state>0)albedo=state==3?float3(.07,1,.55):state==2?float3(1,.56,.11):float3(.17,.78,1);
    }
    if(m==7){albedo=float3(.53,.32,.14);rough=.25;metal=.94;}
    if(m==1){albedo=float3(.22,.26,.30);rough=.22;}

    float nl=saturate(dot(n,l)),nv=max(.01,saturate(dot(n,v))),nh=saturate(dot(n,h));
    float a2=rough*rough*rough*rough;
    float den=nh*nh*(a2-1)+1;
    float D=a2/(3.14159*den*den+.00001);
    float k=(rough+1)*(rough+1)*.125;
    float G=.25/((nv*(1-k)+k)*(nl*(1-k)+k));
    float3 f0=lerp(.04,albedo,metal);
    float3 F=f0+(1-f0)*pow(1-saturate(dot(h,v)),5);
    float3 r=reflect(-v,n);
    float soft=rough*.55;
    float strip=1-smoothstep(.03,.055+soft,abs(r.x+.40*r.y-.38));
    float3 environment=travel>0?float3(.16,.19,.24):float3(.52,.69,.95)*(.08+.24*saturate(r.z))+strip*(1-rough)*float3(1,.91,.79);
    float3 lit=((1-F)*(1-metal)*albedo*.31831+F*D*G)*nl*3.4*float3(1,.93,.82)*shadow;
    lit+=(albedo*.21*(1-metal)+environment*f0)*(.32+.68*shadow);
    // Limit broad reflections on surfaces carrying lettering.
    if(m==5||m==13||m==15||m==16)
        lit=min(lit,albedo*.86+.014);
    float3 color=sqrt(saturate(lit/(1+lit*.55)));
    if((m==5||m==13||m==16)&&n.z>.9){
        float text=silk.Sample(wrapSampler,i.ink*float2(.9765625,-1.953125)+.5).r;
        color=lerp(color,float3(.87,.96,1),text);
    }
    return float4(color,1);
}
)";
}

static HRESULT Device(){
    if(dev)return S_OK;
    HRESULT result=D3D11CreateDevice(nullptr,D3D_DRIVER_TYPE_HARDWARE,nullptr,0,nullptr,0,D3D11_SDK_VERSION,&dev,nullptr,&ctx);
    if(FAILED(result)) CHECK(D3D11CreateDevice(nullptr,D3D_DRIVER_TYPE_WARP,nullptr,0,nullptr,0,D3D11_SDK_VERSION,&dev,nullptr,&ctx));
    return S_OK;
}
API unsigned BudgetMiB(){
    ComPtr<IDXGIDevice> device;ComPtr<IDXGIAdapter> adapter;ComPtr<IDXGIAdapter3> info;
    DXGI_QUERY_VIDEO_MEMORY_INFO mem={};
    if(!dev||FAILED(dev.As(&device))||FAILED(device->GetAdapter(&adapter))||FAILED(adapter.As(&info))||
       FAILED(info->QueryVideoMemoryInfo(0,DXGI_MEMORY_SEGMENT_GROUP_LOCAL,&mem)))return 0;
    return unsigned(mem.Budget>>20);
}
API HRESULT ResizeEyes(unsigned n,unsigned aa,unsigned filter,ID3D11Texture2D** output){
    ctx->OMSetRenderTargets(0,nullptr,nullptr);
    post={};filterMode=filter;
    packed.Reset();resolved.Reset();msaa.Reset();target.Reset();depth.Reset();
    N=n;samples=aa;*output=nullptr;
    if(!n)return S_OK;
    D3D11_TEXTURE2D_DESC desc={2*N,N,1,1,DXGI_FORMAT_R8G8B8A8_UNORM,{1,0},D3D11_USAGE_DEFAULT,D3D11_BIND_SHADER_RESOURCE|D3D11_BIND_RENDER_TARGET};
    CHECK(dev->CreateTexture2D(&desc,nullptr,&packed));
    // Reuse a single multisample target and depth buffer across both eyes.
    desc.Width=N;
    if(aa>1)CHECK(dev->CreateTexture2D(&desc,nullptr,&resolved));
    desc.SampleDesc.Count=samples;
    desc.BindFlags=D3D11_BIND_RENDER_TARGET|(samples==1?D3D11_BIND_SHADER_RESOURCE:0);
    CHECK(dev->CreateTexture2D(&desc,nullptr,&msaa));
    CHECK(dev->CreateRenderTargetView(msaa.Get(),nullptr,&target));
    desc.Format=DXGI_FORMAT_D24_UNORM_S8_UINT;
    desc.BindFlags=D3D11_BIND_DEPTH_STENCIL;
    ComPtr<ID3D11Texture2D> z;
    CHECK(dev->CreateTexture2D(&desc,nullptr,&z));
    CHECK(dev->CreateDepthStencilView(z.Get(),nullptr,&depth));
    CHECK(post.init(filter));
    *output=packed.Get();
    return S_OK;
}
static HRESULT BakeShadows(){
    constexpr int resolution=1024;
    std::vector<unsigned> pixels(resolution*resolution,0xff000000);
    auto smooth=[](float t){
        t=std::clamp(t,0.f,1.f);return t*t*(3-2*t);
    };
    for(int level=0;level<3;level++){
        int taps=level==0?1:level==1?4:12;
        float dx[12],dy[12];
        for(int k=0;k<taps;k++){
            float a=2.39996f*k,r=taps==1?0.f:std::sqrt((k+.5f)/taps)*.014f;
            dx[k]=std::cos(a)*r;dy[k]=std::sin(a)*r;
        }
        for(int j=0;j<resolution;j++)for(int i=0;i<resolution;i++){
            const bool slab=j<resolution/2;
            float x=(i+.5f)/resolution-.5f,y=(j+.5f)/resolution-(slab?.25f:.75f);
            int group=x<-.145f?-1:x>.145f?1:0;
            x-=group*.29f;
            float height=slab?.037f:.031f,total=0;
            auto distance=[&](float u,float v){
                if(!slab){
                    u+=.025f;v+=.008f;
                    return group?std::sqrt(u*u+v*v)-.079f:1.f;
                }
                float a=std::abs(u)-.127f,b=std::abs(v)-.177f;
                float m=std::min(std::max(a,b),0.f);
                a=std::max(a,0.f);b=std::max(b,0.f);
                return std::sqrt(a*a+b*b)+m-.013f;
            };
            for(int k=0;k<taps;k++)
                total+=smooth(.5f+distance(x-.65f*height-dx[k],y+.55f*height-dy[k])/.006f);
            float ao=level?.54f+.46f*smooth(distance(x,y)/.016f):1.f;
            pixels[j*resolution+i]|=unsigned(255*ao*(.26f+.74f*total/taps)+.5f)<<(8*level);
        }
    }
    ComPtr<ID3D11ShaderResourceView> view;
    CHECK(post.table(resolution,resolution,resolution*4,DXGI_FORMAT_R8G8B8A8_UNORM,pixels.data(),&view));
    ctx->PSSetShaderResources(7,1,view.GetAddressOf());
    return S_OK;
}
API HRESULT Start(unsigned n,unsigned aa,unsigned filter,ID3D11Texture2D** output){
    CHECK(Device());
    CHECK(ResizeEyes(n,aa,filter,output));
    D3D11_QUERY_DESC eventDesc={D3D11_QUERY_EVENT,0};
    CHECK(dev->CreateQuery(&eventDesc,&finished));
    ComPtr<ID3DBlob> v,p;
    auto compile=[](const char* entry,const char* target,ID3DBlob** code){
        ComPtr<ID3DBlob> errors;
        HRESULT hr=D3DCompile(shader,strlen(shader),nullptr,nullptr,nullptr,entry,target,0,0,code,&errors);
        if(FAILED(hr) && errors)std::fprintf(stderr,"%s",static_cast<const char*>(errors->GetBufferPointer()));
        return hr;
    };
    CHECK(compile("vs","vs_5_0",&v));
    CHECK(compile("ps","ps_5_0",&p));
    ComPtr<ID3D11VertexShader> vs;
    ComPtr<ID3D11PixelShader> ps;
    CHECK(dev->CreateVertexShader(v->GetBufferPointer(),v->GetBufferSize(),nullptr,&vs));
    CHECK(dev->CreatePixelShader(p->GetBufferPointer(),p->GetBufferSize(),nullptr,&ps));
    D3D11_INPUT_ELEMENT_DESC elements[]={
        {"POSITION",0,DXGI_FORMAT_R32G32B32_FLOAT,0,0,D3D11_INPUT_PER_VERTEX_DATA,0},
        {"COLOR",0,DXGI_FORMAT_R8G8B8A8_UNORM,0,12,D3D11_INPUT_PER_VERTEX_DATA,0},
        {"NORMAL",0,DXGI_FORMAT_R32G32B32_FLOAT,0,16,D3D11_INPUT_PER_VERTEX_DATA,0}};
    ComPtr<ID3D11InputLayout> layout;
    CHECK(dev->CreateInputLayout(elements,3,v->GetBufferPointer(),v->GetBufferSize(),&layout));
    D3D11_BUFFER_DESC b={capacity*sizeof(Vertex),D3D11_USAGE_DYNAMIC,D3D11_BIND_VERTEX_BUFFER,D3D11_CPU_ACCESS_WRITE};
    CHECK(dev->CreateBuffer(&b,nullptr,&vertices));
    b.BindFlags=D3D11_BIND_INDEX_BUFFER;
    b.ByteWidth=110000*sizeof(unsigned short);
    CHECK(dev->CreateBuffer(&b,nullptr,&indices));
    ctx->IASetIndexBuffer(indices.Get(),DXGI_FORMAT_R16_UINT,0);
    b={sizeof(Frame),D3D11_USAGE_DEFAULT,D3D11_BIND_CONSTANT_BUFFER};
    CHECK(dev->CreateBuffer(&b,nullptr,&constants));
    b.ByteWidth=64*16;
    CHECK(dev->CreateBuffer(&b,nullptr,&controlBuffer));
    ctx->VSSetConstantBuffers(1,1,controlBuffer.GetAddressOf());
    ctx->PSSetConstantBuffers(1,1,controlBuffer.GetAddressOf());
    D3D11_RASTERIZER_DESC rs={D3D11_FILL_SOLID,D3D11_CULL_NONE};
    rs.ScissorEnable=TRUE;rs.DepthClipEnable=TRUE;rs.MultisampleEnable=TRUE;
    ComPtr<ID3D11RasterizerState> state;
    CHECK(dev->CreateRasterizerState(&rs,&state));
    twoSided=state;
    rs.CullMode=D3D11_CULL_BACK;rs.FrontCounterClockwise=TRUE;
    CHECK(dev->CreateRasterizerState(&rs,&backCull));
    sceneLayout=layout;sceneVS=vs;scenePS=ps;
    ctx->IASetInputLayout(layout.Get());
    UINT stride=sizeof(Vertex),offset=0;
    ctx->IASetVertexBuffers(0,1,vertices.GetAddressOf(),&stride,&offset);
    ctx->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
    ctx->VSSetShader(vs.Get(),nullptr,0);
    ctx->PSSetShader(ps.Get(),nullptr,0);
    ctx->VSSetConstantBuffers(0,1,constants.GetAddressOf());
    data.reserve(capacity);
    shapes();
    CHECK(BakeShadows());
    *output=packed.Get();
    return S_OK;
}

static ComPtr<ID3D11Texture2D> playerMaps[5];
static ComPtr<ID3D11ShaderResourceView> playerViews[5];
API HRESULT Wood(const void* bits,UINT width,UINT height,UINT stride,UINT slot){
    D3D11_TEXTURE2D_DESC d={width,height,0,1,DXGI_FORMAT_B8G8R8A8_UNORM,{1,0},D3D11_USAGE_DEFAULT,
        D3D11_BIND_SHADER_RESOURCE|D3D11_BIND_RENDER_TARGET,0,D3D11_RESOURCE_MISC_GENERATE_MIPS};
    ComPtr<ID3D11Texture2D> tex;
    ComPtr<ID3D11ShaderResourceView> srv;
    // Keep the roughness and print maps single-channel, including all mips.
    std::vector<unsigned char> red;
    if(slot>=8&&slot<=12){
        auto& map=playerMaps[slot-8];auto& view=playerViews[slot-8];
        if(!map){
            CHECK(dev->CreateTexture2D(&d,nullptr,&map));
            CHECK(dev->CreateShaderResourceView(map.Get(),nullptr,&view));
        }
        ctx->UpdateSubresource(map.Get(),0,nullptr,bits,stride,0);
        ctx->GenerateMips(view.Get());ctx->PSSetShaderResources(slot,1,view.GetAddressOf());
        return S_OK;
    }
    if(slot!=0){
        red.resize(width*height);
        for(UINT y=0;y<height;y++)for(UINT x=0;x<width;x++)
            red[y*width+x]=static_cast<const unsigned char*>(bits)[y*stride+x*4+2];
        d.Format=DXGI_FORMAT_R8_UNORM;bits=red.data();stride=width;
    }
    CHECK(dev->CreateTexture2D(&d,nullptr,&tex));
    ctx->UpdateSubresource(tex.Get(),0,nullptr,bits,stride,0);
    CHECK(dev->CreateShaderResourceView(tex.Get(),nullptr,&srv));
    ctx->GenerateMips(srv.Get());
    ctx->PSSetShaderResources(slot,1,srv.GetAddressOf());
    D3D11_SAMPLER_DESC sd={};
    sd.Filter=D3D11_FILTER_ANISOTROPIC;sd.MaxAnisotropy=4;
    sd.AddressU=sd.AddressV=sd.AddressW=D3D11_TEXTURE_ADDRESS_WRAP;
    sd.MaxLOD=D3D11_FLOAT32_MAX;sd.ComparisonFunc=D3D11_COMPARISON_NEVER;
    ComPtr<ID3D11SamplerState> sampler;
    CHECK(dev->CreateSamplerState(&sd,&sampler));
    sceneSampler=sampler;
    if(!panelSampler){
        sd.AddressU=sd.AddressV=sd.AddressW=D3D11_TEXTURE_ADDRESS_CLAMP;
        sd.MaxAnisotropy=8;sd.MipLODBias=-.45f;
        CHECK(dev->CreateSamplerState(&sd,&panelSampler));
    }
    ctx->PSSetSamplers(0,1,sampler.GetAddressOf());
    ctx->PSSetConstantBuffers(0,1,constants.GetAddressOf());
    return S_OK;
}
// Thin emissive tapered tube shares the dynamic hand draw and depth buffer.
static void pointerBeam(const Frame& f,const float* controls,int side){
    auto start=controls+4*(60+side),hit=controls+4*(62+side);
    if(start[3]<=0||hit[3]<=0)return;
    auto world=[&](const float* p){return f.base+f.ax*p[0]+f.ay*p[1]+f.az*p[2];};
    V a=world(start),b=world(hit);
    if(length(b-a)<.008f)return;
    V dir=unit(b-a);
    V u=unit(cross(dir,std::abs(dir.y)<.9f?V{0,1,0}:V{1,0,0}));
    V v=cross(dir,u);
    sequential();
    for(int j=0;j<2;j++)for(int k=0;k<sides;k++){
        V n=u*circle[k].x+v*circle[k].y;
        V p=j?b+n*.00082f:a+n*.00058f;
        data.push_back({p,hit[3]>1?0xa2ffffffu:0xa1ffffffu,n});
    }
    connect(cursor);cursor=unsigned(data.size());
}
API HRESULT Draw(const Vertex* button,int count,const V* left,const V* right,const Frame* frames,const float* controls,const int* ends,unsigned mask,const D3D11_RECT* rects,unsigned lod,Stats* report){
    bool timed=timer.begin();
    stats.draws=stats.triangles=0;
    ctx->UpdateSubresource(controlBuffer.Get(),0,nullptr,controls,0,0);
    if(button && count){
        std::unordered_map<Vertex,unsigned,Exact,Exact> lookup;
        std::vector<Vertex> unique;
        std::vector<unsigned> order;
        for(int i=0;i<count;i++){
            auto item=lookup.emplace(button[i],unsigned(unique.size()));
            if(item.second)unique.push_back(button[i]);
            order.push_back(item.first->second);
        }
        stats.uniqueVertices=int(unique.size());
        D3D11_BUFFER_DESC b={UINT(unique.size()*sizeof(Vertex)),D3D11_USAGE_IMMUTABLE,D3D11_BIND_VERTEX_BUFFER};
        D3D11_SUBRESOURCE_DATA init={unique.data()};
        CHECK(dev->CreateBuffer(&b,&init,&scene));
        b.ByteWidth=UINT(order.size()*sizeof(unsigned));b.BindFlags=D3D11_BIND_INDEX_BUFFER;
        init.pSysMem=order.data();
        CHECK(dev->CreateBuffer(&b,&init,&sceneIndex));
    }
    data.clear();elements.clear();cursor=0;
    coarse=(lod&1)!=0;if(left)hand(left,frames->pad);
    coarse=(lod&2)!=0;if(right)hand(right,frames->pad);
    if(count&&left)pointerBeam(*frames,controls,0);
    if(count&&right)pointerBeam(*frames,controls,1);
    sequential();
    if(elements.size()>110000||data.size()>capacity)return E_INVALIDARG;
    if(!data.empty()){
    D3D11_MAPPED_SUBRESOURCE map;
    CHECK(ctx->Map(vertices.Get(),0,D3D11_MAP_WRITE_DISCARD,0,&map));
    memcpy(map.pData,data.data(),data.size()*sizeof(Vertex));
    ctx->Unmap(vertices.Get(),0);
    CHECK(ctx->Map(indices.Get(),0,D3D11_MAP_WRITE_DISCARD,0,&map));
    memcpy(map.pData,elements.data(),elements.size()*sizeof(unsigned short));
    ctx->Unmap(indices.Get(),0);
    }
    float clear[4]={};
    D3D11_VIEWPORT viewport={0,0,float(N),float(N),0,1};
    ctx->ClearRenderTargetView(post.output.Get(),clear);
    for(int i=0;i<2;i++){
        auto rect=rects[i];
        if(rect.right<=rect.left||rect.bottom<=rect.top)continue;
        ctx->RSSetViewports(1,&viewport);
        ctx->RSSetScissorRects(1,&rect);
        ctx->IASetInputLayout(sceneLayout.Get());
        ctx->VSSetShader(sceneVS.Get(),nullptr,0);
        ctx->PSSetShader(scenePS.Get(),nullptr,0);
        ctx->PSSetSamplers(0,1,sceneSampler.GetAddressOf());
        ctx->PSSetSamplers(2,1,panelSampler.GetAddressOf());
        ctx->OMSetRenderTargets(1,target.GetAddressOf(),depth.Get());
        ctx->ClearRenderTargetView(target.Get(),clear);
        ctx->ClearDepthStencilView(depth.Get(),D3D11_CLEAR_DEPTH,1,0);
        ctx->UpdateSubresource(constants.Get(),0,nullptr,frames+i,0,0);
        UINT stride=sizeof(Vertex),offset=0;

        ctx->RSSetState(twoSided.Get());
        if(!data.empty()){
            ctx->IASetVertexBuffers(0,1,vertices.GetAddressOf(),&stride,&offset);
            ctx->IASetIndexBuffer(indices.Get(),DXGI_FORMAT_R16_UINT,0);
            ctx->DrawIndexed((UINT)elements.size(),0,0);
            stats.draws++;stats.triangles+=int(elements.size()/3);
        }
        ctx->IASetVertexBuffers(0,1,scene.GetAddressOf(),&stride,&offset);
        if(count){
            if(!(mask&64))ctx->RSSetState(backCull.Get());
            ctx->IASetIndexBuffer(sceneIndex.Get(),DXGI_FORMAT_R32_UINT,0);
            // Merge adjacent visible modules and the table into one draw.
            for(int part=0;part<4;){
                if(!(mask&(1<<part))){part++;continue;}
                int offset=(lod&4)?4:0;
                int start=part+offset?ends[part+offset-1]:0;
                while(part<4&&(mask&(1<<part)))part++;
                int length=ends[part+offset-1]-start;
                ctx->DrawIndexed(length,start,0);
                stats.draws++;stats.triangles+=length/3;
            }
        }
        ctx->OMSetRenderTargets(0,nullptr,nullptr);
        if(samples>1)ctx->ResolveSubresource(resolved.Get(),0,msaa.Get(),0,DXGI_FORMAT_R8G8B8A8_UNORM);
        if(filterMode){
            ctx->RSSetState(twoSided.Get());
            post.run(i,rect);
            stats.draws+=filterMode==1?1:3;
        }else{
            D3D11_BOX region={UINT(rect.left),UINT(rect.top),0,UINT(rect.right),UINT(rect.bottom),1};
            ctx->CopySubresourceRegion(packed.Get(),0,i*N+rect.left,rect.top,0,samples==1?msaa.Get():resolved.Get(),0,&region);
        }
    }
    if(timed)timer.finish();*report=stats;
    ctx->End(finished.Get());pending=true;
    ctx->Flush();
    return dev->GetDeviceRemovedReason();
}
// Check once per headset tick. Never spin waiting for a congested GPU.
API HRESULT FrameReady(){
    if(!pending)return S_OK;
    HRESULT hr=ctx->GetData(finished.Get(),nullptr,0,D3D11_ASYNC_GETDATA_DONOTFLUSH);
    if(hr==S_OK)pending=false;
    return hr;
}
API HRESULT ReadPixels(unsigned* pixels){
    D3D11_TEXTURE2D_DESC d;
    packed->GetDesc(&d);
    d.Usage=D3D11_USAGE_STAGING;d.CPUAccessFlags=D3D11_CPU_ACCESS_READ;d.BindFlags=0;
    ComPtr<ID3D11Texture2D> staging;
    CHECK(dev->CreateTexture2D(&d,nullptr,&staging));
    ctx->CopyResource(staging.Get(),packed.Get());
    D3D11_MAPPED_SUBRESOURCE m;
    CHECK(ctx->Map(staging.Get(),0,D3D11_MAP_READ,0,&m));
    for(unsigned j=0;j<N;j++)memcpy(pixels+j*2*N,(char*)m.pData+j*m.RowPitch,N*8);
    ctx->Unmap(staging.Get(),0);
    return S_OK;
}
API HRESULT Panel(const void* pixels,UINT stride,ID3D11Texture2D** out){
    CHECK(Device());
    if(!panel){
        D3D11_TEXTURE2D_DESC d={1280,800,1,1,DXGI_FORMAT_B8G8R8A8_UNORM,{1,0},D3D11_USAGE_DEFAULT,D3D11_BIND_SHADER_RESOURCE};
        CHECK(dev->CreateTexture2D(&d,nullptr,&panel));
    }
    ctx->UpdateSubresource(panel.Get(),0,nullptr,pixels,stride,0);
    ctx->Flush();
    *out=panel.Get();
    return S_OK;
}
API void Stop(){
    pending=false;finished.Reset();panel.Reset();
    if(ctx)ctx->ClearState();
    for(auto& v:playerViews)v.Reset();for(auto& t:playerMaps)t.Reset();
    sphere.clear();post={};timer={};stats={};
    twoSided.Reset();backCull.Reset();sceneIndex.Reset();sceneLayout.Reset();sceneVS.Reset();scenePS.Reset();sceneSampler.Reset();panelSampler.Reset();
    controlBuffer.Reset();indices.Reset();scene.Reset();vertices.Reset();constants.Reset();target.Reset();depth.Reset();
    resolved.Reset();packed.Reset();msaa.Reset();ctx.Reset();dev.Reset();
}
