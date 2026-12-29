// Deck-space irradiance cache. Each emitter contributes one soft footprint,
// independent of the headset resolution, MSAA, viewing angle and number of eyes.
namespace {
struct Glow {
    static constexpr UINT width=480,height=224,limit=224;
    struct Light {float x,y,w,h; V rgb; float reach;};
    struct Source {Light shape; float kind,slot,padding[2];};
    static_assert(sizeof(Source)==48 && sizeof(Light)==32);
    std::vector<Source> sources;
    std::array<Light,limit> cache{};
    ComPtr<ID3D11Buffer> buffer,lenses;
    ComPtr<ID3D11RenderTargetView> target;
    ComPtr<ID3D11ShaderResourceView> view;
    ComPtr<ID3D11VertexShader> vs;
    ComPtr<ID3D11PixelShader> ps;
    ComPtr<ID3D11BlendState> additive;
    bool valid=false;
    unsigned previous=0;
    V screen[3]={};
    void screenTint(const void* bits,unsigned w,unsigned h,unsigned stride,int k){
        V sum={};
        for(unsigned y=h/16;y<h;y+=std::max(1u,h/8))for(unsigned x=w/32;x<w;x+=std::max(1u,w/16)){
            auto c=(const unsigned char*)bits+stride*y+4*x;
            sum=sum+V{float(c[2]*c[2]),float(c[1]*c[1]),float(c[0]*c[0])};
        }
        auto q=[](float a){return std::round(a/520200.f)/16.f;};
        screen[k]={q(sum.x),q(sum.y),q(sum.z)};
    }

    HRESULT makeTarget(){
        D3D11_TEXTURE2D_DESC d={width,height,1,1,DXGI_FORMAT_R8G8B8A8_UNORM,{1,0},D3D11_USAGE_DEFAULT,
            D3D11_BIND_RENDER_TARGET|D3D11_BIND_SHADER_RESOURCE};
        ComPtr<ID3D11Texture2D> map;
        CHECK(dev->CreateTexture2D(&d,nullptr,&map));
        CHECK(dev->CreateRenderTargetView(map.Get(),nullptr,&target));
        CHECK(dev->CreateShaderResourceView(map.Get(),nullptr,&view));
        return S_OK;
    }
    // Share the compiled shaders and emitter buffer across panels. Each
    // independent footprint is 420 KiB and serves both eyes.
    HRESULT panel(const Glow& shared,int part){
        vs=shared.vs;ps=shared.ps;buffer=shared.buffer;additive=shared.additive;
        for(const auto& s:shared.sources)
            if((std::abs(s.shape.x)<140?1:s.shape.x<0?0:2)==part)sources.push_back(s);
        return makeTarget();
    }
    HRESULT init(const Source* items,UINT count,const float* coords){
        if(!count||count>limit)return E_INVALIDARG;
        sources.assign(items,items+count);
        CHECK(makeTarget());
        D3D11_BUFFER_DESC b={sizeof(cache),D3D11_USAGE_DEFAULT,D3D11_BIND_CONSTANT_BUFFER};
        CHECK(dev->CreateBuffer(&b,nullptr,&buffer));
        D3D11_SUBRESOURCE_DATA layout={coords};
        b.ByteWidth=128*16;b.Usage=D3D11_USAGE_IMMUTABLE;
        CHECK(dev->CreateBuffer(&b,&layout,&lenses));
        ctx->VSSetConstantBuffers(3,1,lenses.GetAddressOf());
        D3D11_BLEND_DESC blend={};
        blend.RenderTarget[0]={TRUE,D3D11_BLEND_ONE,D3D11_BLEND_ONE,D3D11_BLEND_OP_ADD,
            D3D11_BLEND_ONE,D3D11_BLEND_ONE,D3D11_BLEND_OP_ADD,D3D11_COLOR_WRITE_ENABLE_ALL};
        CHECK(dev->CreateBlendState(&blend,&additive));
        static const char code[]=R"(
            struct Lamp {float4 box;float4 light;};
            cbuffer Emitters:register(b2){Lamp lamps[224];}
            struct Hit {float4 pos:SV_Position;float2 offset:TEXCOORD0;
                nointerpolation float2 size:TEXCOORD1;nointerpolation float4 light:COLOR;};
            Hit vs(uint v:SV_VertexID,uint id:SV_InstanceID){
                Lamp l=lamps[id];
                float2 corner=float2(v==1||v==4||v==5?1:-1,v==2||v==3||v==5?1:-1);
                Hit o;
                o.size=l.box.zw;
                float2 halfSize=l.light.w<0?abs(o.size):o.size.x<0?-o.size.xx:o.size;
                o.offset=corner*(halfSize+abs(l.light.w));
                o.pos=float4((l.box.xy+o.offset)/float2(480,-224),0,1);
                o.light=l.light;
                return o;
            }
            float4 ps(Hit i):SV_Target{
                if(i.light.w<0){
                    float2 delta=i.offset-i.size*clamp(dot(i.offset,i.size)/max(.001,dot(i.size,i.size)),-1,1);
                    float weight=saturate(1-dot(delta,delta)/(i.light.w*i.light.w));
                    return float4(0,0,0,weight*weight*i.light.r);
                }
                float2 q=abs(i.offset)-i.size+2;
                float d=i.size.x<0?abs(length(i.offset)+i.size.x):max(0,length(max(q,0))-2);
                float falloff=saturate(1-d/i.light.w);
                return float4(i.light.rgb*falloff*(.32+.68*falloff),0);
            }
        )";
        ComPtr<ID3DBlob> v,p;
        CHECK(D3DCompile(code,sizeof(code)-1,nullptr,nullptr,nullptr,"vs","vs_5_0",0,0,&v,nullptr));
        CHECK(D3DCompile(code,sizeof(code)-1,nullptr,nullptr,nullptr,"ps","ps_5_0",0,0,&p,nullptr));
        CHECK(dev->CreateVertexShader(v->GetBufferPointer(),v->GetBufferSize(),nullptr,&vs));
        CHECK(dev->CreatePixelShader(p->GetBufferPointer(),p->GetBufferSize(),nullptr,&ps));
        return S_OK;
    }

    void update(const float* controls,const Frame& frame,const V* left,const V* right){
        // Match Texture.cs Lamp. Quantize motion below half a texel. Only
        // changes visible at the meter's segment resolution dirty the cache.
        bool dirty=!valid;
        unsigned i=0;
        auto append=[&](Light a){
            if(i==limit)return;
            if(memcmp(&cache[i],&a,sizeof(a))){cache[i]=a;dirty=true;}
            ++i;
        };
        const bool lights=controls[58*4+2]>0;
        if(lights)for(const auto& s:sources){
            Light a=s.shape;
            int slot=int(s.slot);
            const float* state=controls+4*slot;
            float active=state[3];
            switch(int(s.kind)){
                case 1: case 2: // key or moving indicator
                    if(s.kind==2){
                        a.x+=std::round(state[0]*1000);a.y+=std::round(state[1]*1000);
                    }
                    if(active>0)a.rgb=(active>1?V{1,.55f,.04f}:V{.94f,.97f,1})*.84f;
                    break;
                case 3: a.rgb=a.rgb*(active>0?.96f:.30f);break;
                case 4:{
                    float level=controls[58*4+slot/17];
                    if(level<=0||level*16<slot%17)a.rgb={};
                    break;
                }
                case 5:
                    if((slot==58?std::max(controls[0],controls[59*4]):state[0])==0)a.rgb={};
                    break;
                case 6:
                    if(active==0)a.rgb={};
                    else if(active>1)a.rgb={.74f,.31f,.03f};
                    break;
            }
            int module=std::abs(s.shape.x)<140?1:s.shape.x<0?0:2;
            int finish=int(controls[56*4+module]);
            if(finish&&s.kind!=4&&active<1.5f){
                unsigned rgb=unsigned(controls[57*4+module]);
                if(s.kind==3&&finish==4&&s.shape.rgb.x>.8f)rgb=0xff1075;
                float pad=s.kind==3?controls[(66+4*module)*4+int(s.padding[0])]:-1;
                if(pad>=0)rgb=unsigned(pad);
                if(pad>=0||s.kind!=3||finish!=1&&finish!=3){
                    V tone={float(rgb>>16)/255,float((rgb>>8)&255)/255,float(rgb&255)/255};
                    float strength=std::max(a.rgb.x,std::max(a.rgb.y,a.rgb.z));
                    a.rgb=V{tone.x*tone.x,tone.y*tone.y,tone.z*tone.z}*strength;
                }
            }
            if(s.kind==5&&dot(a.rgb,a.rgb)>0){
                a.w=85;a.reach=58;
                a.rgb=a.rgb*.22f+screen[module]*1.4f;
            }
            append(a);
        }
        const float* emission=controls+71*4;
        for(auto joints:{left,right})if(joints){
            auto local=[&](int j){
                V p=(joints[j]-frame.base)*1000;
                return V{std::round(dot(p,frame.ax)),std::round(dot(p,frame.ay)),std::round(dot(p,frame.az))};
            };
            V palm=(local(1)+local(12))*.5f;
            if(std::abs(palm.x)>610||std::abs(palm.y)>380||std::abs(palm.z)>235)continue;
            if(lights&&controls[234]>1&&emission[3]>0&&palm.z>0&&palm.z<100){
                float scale=std::round((1-palm.z*.01f)*controls[270]*16)*.0625f;
                append({palm.x,palm.y,7,7,V{emission[0],emission[1],emission[2]}*scale,64});
            }
            if(frame.mode<2||controls[235]==0)continue;
            auto capsule=[&](V a,V b,float radius,float strength){
                V p=(a+b)*.5f;
                if(p.z<-6||p.z>102)return;
                float height=std::max(0.f,p.z-8);
                float shade=strength*(1-height*.01f);
                append({p.x+height*.23f,p.y-height*.18f,(b.x-a.x)*.5f,(b.y-a.y)*.5f,
                    {shade,0,0},-(radius*frame.pad+height*.37f)});
            };
            capsule((local(1)+palm)*.5f,(palm+local(12))*.5f,44,.55f);
            for(int tip:{5,10,15,20,25}){
                capsule(local(tip-1),local(tip),12,.65f);
                if(frame.mode>=3)capsule(local(tip-3),local(tip-1),15,.39f);
            }
        }
        if(i!=previous){dirty=true;previous=i;}
        if(!dirty)return;
        valid=true;
        ID3D11ShaderResourceView* none=nullptr;
        ctx->PSSetShaderResources(16,1,&none);
        ctx->UpdateSubresource(buffer.Get(),0,nullptr,cache.data(),0,0);
        ctx->VSSetConstantBuffers(2,1,buffer.GetAddressOf());
        float black[4]={};
        ctx->ClearRenderTargetView(target.Get(),black);
        ctx->OMSetRenderTargets(1,target.GetAddressOf(),nullptr);
        ctx->OMSetBlendState(additive.Get(),nullptr,~0u);
        D3D11_VIEWPORT vp={0,0,float(width),float(height),0,1};
        D3D11_RECT bounds={0,0,width,height};
        ctx->RSSetViewports(1,&vp);ctx->RSSetScissorRects(1,&bounds);
        ctx->RSSetState(twoSided.Get());
        ctx->IASetInputLayout(nullptr);
        ctx->VSSetShader(vs.Get(),nullptr,0);
        ctx->PSSetShader(ps.Get(),nullptr,0);
        if(i){ctx->DrawInstanced(6,i,0,0);stats.draws++;stats.triangles+=2*i;}
        ctx->OMSetBlendState(nullptr,nullptr,~0u);
        ctx->OMSetRenderTargets(0,nullptr,nullptr);
        ctx->PSSetShaderResources(16,1,view.GetAddressOf());
    }
} glow;
static std::vector<Glow> panelLights;
static V panelTint[24]={};
}
API HRESULT Lamps(const Glow::Source* items,UINT count,const float* coords){
    glow={};
    return glow.init(items,count,coords);
}
