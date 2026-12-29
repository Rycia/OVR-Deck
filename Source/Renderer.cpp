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
#include <DirectXPackedVector.h>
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
struct Vertex { V p; unsigned color; V normal; unsigned paint; };
struct Frame { V eye; float scale; V right; float ox; V up; float oy; V normal; float pad; V base;float travel; V ax;float mode; V ay;float spare; V az;float reserved; };
static_assert(sizeof(Frame)==128 && sizeof(Vertex)==32);
constexpr unsigned capacity=52000;
unsigned N,eyeHeight,samples;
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
#include "RiggedHands.inl"
#include "Post.inl"
ComPtr<ID3D11Buffer> sceneIndex;
ComPtr<ID3D11VertexShader> sceneVS;
ComPtr<ID3D11PixelShader> scenePS,handPS,studioPS;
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
cbuffer Controls:register(b1) {float4 control[77];};
cbuffer Lenses:register(b3) {float4 lensBox[128];};
Texture2D handMap:register(t33), handNormal:register(t34), handORM:register(t35), handEmission:register(t36);
Texture2D silk:register(t2);
Texture2D displayA:register(t8);
Texture2D artworkA:register(t9);
Texture2D displayB:register(t10);
Texture2D artworkB:register(t11);
Texture2D alignment:register(t12);
Texture2D baked:register(t7);
Texture2D wood:register(t0);
Texture2D grain:register(t1);
Texture2D brushed:register(t13);
Texture2D alloy:register(t14);
Texture2D polymer:register(t15);
Texture2D irradiance:register(t16);
Texture2D paintA:register(t24), paintM:register(t25), paintB:register(t26);
Texture2D ormA:register(t27), ormM:register(t28), ormB:register(t29);
Texture2D normalA:register(t37), normalM:register(t38), normalB:register(t39);
Texture2D aoA:register(t40), aoM:register(t41), aoB:register(t42), handAO:register(t43);
Texture2D artA:register(t30), artM:register(t31), artB:register(t32);
StructuredBuffer<float4> room:register(t61);
TextureCube studioCube:register(t18), customCube:register(t60);
Texture2D extraA:register(t44),extraM:register(t45),extraB:register(t46);
Texture2D emitA:register(t47),emitM:register(t48),emitB:register(t49);
Texture2D fineA:register(t50),fineM:register(t51),fineB:register(t52);
Texture2D capA:register(t53),capM:register(t54),capB:register(t55);
Texture2D handExtra:register(t56),handFine:register(t57),handCap:register(t58);
Texture2D kraft:register(t19);
Texture2D goldMetal:register(t20);
Texture2D chipped:register(t21);
Texture2D paperColor:register(t22);
Texture2D goldColor:register(t23);
SamplerState wrapSampler:register(s0);
SamplerState glass:register(s2);
// One filtered lookup per receiver. Cache dimensions are in deck metres.
float3 spill(float3 p){
    float2 uv=p.xy/float2(.960,.448)+.5;
    float fade=saturate(1-abs(p.z-.008)*22);
    return irradiance.SampleLevel(glass,uv,0).rgb*fade*fade;
}
struct Output { float4 pos:SV_Position; nointerpolation float4 color:COLOR; float3 local:TEXCOORD0; float2 ink:TEXCOORD1; float3 norm:NORMAL; float2 lens:TEXCOORD2; float2 paint:TEXCOORD3; };
Output vs(float3 p:POSITION,float4 c:COLOR,float3 norm:NORMAL,float2 paint:TEXCOORD0){
    Output o;o.paint=paint;
    o.color=c;o.norm=norm;o.ink=p.xy;o.lens=0;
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
            int mat=int(c.r*255+.5);
            // Local lens coordinates stay attached even while labels or sliders move.
            if(mat==16||(mat>=29&&mat<=32)||(mat>=10&&mat<=12)){
                float4 box=lensBox[id+(mat<=12?64:0)];
                o.lens=(p.xy*1000-box.xy)*abs(box.zw);
                if(box.z<0)o.lens.x+=4;
            }
            if(mat==33){
                // The stripe follows the shaft even with stationary text.
                float2 pivot;
                pivot.x=abs(p.x)<.04?0:sign(p.x)*.092;
                pivot.y=pivot.x==0?.058-.064*round((.058-p.y)/.064):.113-.042*round((.113-p.y)/.042);
                float2 cs=normalize(motion.yx);
                float2x2 turn=float2x2(cs.x,cs.y,-cs.y,cs.x);
                p.xy=pivot+mul(turn,p.xy-pivot);
                o.norm.xy=mul(turn,norm.xy);
            }else if((mat==20||mat==21)&&control[56][p.x<0?0:2]==11){
                float2 center=float2(p.x>0?.265:-.315,-.008);
                float2 cs=control[p.x<0?0:59].wz;
                if(dot(cs,cs)>.5){
                    float2x2 turn=float2x2(cs.x,cs.y,-cs.y,cs.x);
                    p.xy=center+mul(turn,p.xy-center);
                    o.norm.xy=mul(turn,norm.xy);
                }
            }else if(mat==18||mat==19){
                float2 center=float2(p.x>0?.265:-.315,-.008);
                float2 cs=normalize(motion.yx);
                float2x2 rotation=float2x2(cs.x,cs.y,-cs.y,cs.x);
                p.xy=center+mul(rotation,p.xy-center);
                o.norm.xy=mul(rotation,norm.xy);
            }else if(c.b>0)p.xy+=motion.xy;
            p.z-=motion.z;
            o.color.g=mat==18?atan2(motion.x,motion.y):motion.w;
            o.ink=p.xy;
            if(c.b==0 && int(c.r*255+.5)==16)o.ink.y+=motion.y;
        }
        // Only the table draw carries a width adjustment. Translate the rails rigidly.
        if(abs(p.x)>.40)p.x+=sign(p.x)*control[76].x;
        o.local=p;
        p=basePos+ax*p.x+ay*p.y+az*p.z;
    }else o.local=p;
    float3 ray=p-eye;
    float d=-dot(ray,normal);
    o.pos=float4(dot(ray,right)*scale+ox*d,dot(ray,up)*scale+oy*d,d-.032,d);
    return o;
}
float3 palette(float packed){
    uint c=(uint)packed;
    return float3(c>>16,(c>>8)&255,c&255)/255.;
}
float3 mappedNormal(Output i,float3 n,float3 sampled,float strength){
    // Reconstruct the tangent frame from the deformed mesh, including mirrored UVs.
    float3 dx=ddx(i.local),dy=ddy(i.local);
    float2 u=ddx(i.paint),w=ddy(i.paint);
    float det=u.x*w.y-u.y*w.x;
    float3 t=(dx*w.y-dy*u.y)*sign(det);
    t-=n*dot(t,n);
    float3 b=cross(n,t);
    float handed=sign(dot(b,(dy*u.x-dx*w.x)*sign(det)));
    float3 detail=sampled*2-1;
    // Both exporters flip V, so +Y in a Blender normal points against the bitangent.
    float3 perturb=(detail.x*t-detail.y*handed*b)*rsqrt(max(dot(t,t),1e-30));
    return normalize(n*max(.08,detail.z)+strength*perturb);
}
// Linear light for all surfaces. Keep the display and emitted LEDs in their authored space.
float3 linearColor(float3 c){return c*(c*(c*.305306+.682171)+.012523);}
float3 outputColor(float3 radiance){
    float3 c=saturate(radiance/(1+.48*radiance));
    float3 a=sqrt(c),b=sqrt(a);
    return saturate(.585122*a+.783141*b-.368263*sqrt(b));
}
float fifth(float x){float q=x*x;return q*q*x;}
float varianceRoughness(float3 n,float rough){
    float3 dx=ddx(n),dy=ddy(n);
    return sqrt(saturate(rough*rough+min(.065,.12*(dot(dx,dx)+dot(dy,dy)))));
}
// PackedExtra: occlusion, clearcoat, sheen, anisotropy. The view-aligned
// MatCap is an additive artist layer, independent of direct occlusion.
float3 finishLight(float3 n,float3 v,float3 base,float4 extra,float3 cap,float3 env,float3 tangent){
    float nv=saturate(dot(n,v));
    float edge=fifth(1-nv);
    float coat=extra.g*(.04+.96*edge);
    float sheen=extra.b*(1-nv)*(1-nv);
    float3 r=reflect(-v,n);
    float streak=saturate(1-abs(dot(r,tangent))*6);
    return env*coat+(.08+sqrt(base))*.44*sheen+env*extra.a*streak*streak*.46+cap;
}
float3 studioLight(float3 n,float3 v,float3 l,float3 base,float metal,float rough,
                   float shadow,float ao,float reflection,float specular,out float3 environment){
    float3 h=normalize(l+v);
    float nl=saturate(dot(n,l)),nv=max(.01,saturate(dot(n,v))),nh=saturate(dot(n,h));
    float a=rough*rough,a2=a*a;
    float den=nh*nh*(a2-1)+1;
    float D=a2/(3.14159*den*den+.00001);
    float k=(rough+1)*(rough+1)*.125;
    float G=.25/((nv*(1-k)+k)*(nl*(1-k)+k));
    float3 f0=lerp(.04,base,metal);
    float3 F=f0+(1-f0)*fifth(1-saturate(dot(h,v)));
    float3 r=reflect(-v,n);
    environment=float3(.13,.15,.18);
    [branch] if(travel<=0){
        if(abs(control[75].w)>1)environment=customCube.SampleLevel(glass,r,rough*(abs(control[75].w)-1)).rgb;
        else environment=studioCube.SampleLevel(glass,r,rough*5.5).rgb;
    }
    float3 fresnel=f0+max(0,1-rough-f0)*fifth(1-nv);
    float3 diffuse=base*(1-metal);
    float3 direct=((1-F)*diffuse*.31831+F*D*G*specular)*nl*3.55*float3(1,.95,.89);
    float3 ambient=diffuse*lerp(float3(.105,.095,.10),float3(.28,.325,.39),saturate(.52+.48*n.z));
    float3 tint=control[75].rgb;
    [branch] if(control[67].w>0)tint*=room[0].rgb;
    return (direct*shadow+(ambient+environment*fresnel*reflection)*ao*(.35+.65*shadow))*tint;
}
float4 shade(Output i,int skin,float3 accent,int module,bool hands,bool stockOnly){
    int baseIndex=64+module*4;
    float4 dyes=control[baseIndex], options=control[baseIndex+1];
    int flags=stockOnly?0:int(options.x);
    float4 pads=control[baseIndex+2];
    if(hands){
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
        float3 base=linearColor(i.color.rgb);
        float occlusion=1,handReflection=1,handSpecular=1;
        float3 emitted=0,matcap=0;float4 layer=float4(1,0,0,0);
        if(id==163||id==164){
            metal=.06;rough=.56;
            if(id==164){
                float3 tex=handMap.Sample(glass,i.paint).rgb;
                base*=linearColor(tex);
            }
            float4 hand=control[67];
            int flags=int(hand.x);
            [branch] if((flags&2)!=0 && hand.y>0){
                n=mappedNormal(i,n,handNormal.Sample(glass,i.paint).rgb,hand.y);
                r=reflect(-v,n);
            }
            [branch] if((flags&4)!=0){
                float4 mat=handORM.Sample(glass,i.paint);
                rough=max(.045,mat.g);
                if(flags&32){metal=mat.r;handReflection=mat.b;handSpecular=mat.a;}
                else{occlusion=mat.r;metal=mat.b;}
            }
            [branch] if((flags&64)!=0){layer=handExtra.Sample(glass,i.paint);occlusion=layer.r;}
            [branch] if(control[75].w>0){
                if(flags&128)n=mappedNormal(i,n,handFine.Sample(wrapSampler,i.paint*8).rgb,.32);
                if(flags&256)matcap=linearColor(handCap.Sample(glass,.5+.5*float2(dot(n,right),-dot(n,up))).rgb);
            }
            [branch] if((flags&16)!=0)occlusion=handAO.Sample(glass,i.paint).r;
            [branch] if((flags&8)!=0){
                float3 light=handEmission.Sample(glass,i.paint).rgb;
                emitted=linearColor(light)*hand.z;
            }
        }
        if(obsidian){
            rough=id==145?.21:.28;
            metal=.32;
            base*=float3(.33,.38,.49);
        }
        float3 environment;
        float3x3 basis=float3x3(ax,ay,az);
        float3 lit=studioLight(mul(basis,n),mul(basis,v),normalize(float3(-.65,.55,1)),base,metal,
            varianceRoughness(n,rough),1,occlusion,handReflection,handSpecular,environment)+emitted;
        if(control[75].w>0&&(int(control[67].x)&320))
            lit+=finishLight(n,v,base,layer,matcap,environment,ax)*occlusion;
        if(obsidian)lit+=.14*float3(.29,.69,1)*fifth(1-saturate(dot(n,v)));
        if(id==148||id==149){
            float spec=pow(saturate(dot(n,normalize(l+v))),36);
            lit+=base*.075+spec*float3(.43,.58,.66);
        }
        [branch] if(control[58].z>0){
            float3 p=mul(float3x3(ax,ay,az),i.local-basePos);
            if(p.z>-.004&&p.z<.096&&abs(p.x)<.46&&abs(p.y)<.22){
                float fade=saturate(1-abs(p.z-.009)*11);
                lit+=irradiance.SampleLevel(glass,p.xy/float2(.960,.448)+.5,0).rgb*
                    fade*fade*(.055+.28*saturate(-dot(n,az)));
            }
        }
        return float4(outputColor(lit),1);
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
    float3 p=i.local;
    float3 v=normalize(mul(float3x3(ax,ay,az),eye-basePos)-p);
    float3 n=normalize(i.norm);
    if(dot(n,v)<0)n=-n;
    if(m==17){
        float2 panelUV=clamp(i.ink,.002,.998);
        float3 face=abs(i.local.x)<.14?alignment.Sample(glass,panelUV).rgb:
            rightDeck?displayB.Sample(glass,panelUV).rgb:displayA.Sample(glass,panelUV).rgb;
        // Restore local contrast on text strokes without sharpening the rest of the booth.
        float3 soft=abs(i.local.x)<.14?alignment.SampleBias(glass,panelUV,1.25).rgb:
            rightDeck?displayB.SampleBias(glass,panelUV,1.25).rgb:displayA.SampleBias(glass,panelUV,1.25).rgb;
        face=saturate(face+clamp(.32*(face-soft),-.07,.10));
        // Coated screen glass. A narrow softbox glint fades over bright glyphs.
        if(travel<=0){
            float3 ray=reflect(-v,n);
            float band=1-smoothstep(.025,.23,abs(ray.x+.42*ray.z+.38));
            float rim=pow(1-saturate(dot(n,v)),4);
            float edge=1-smoothstep(.0,.035,min(min(panelUV.x,1-panelUV.x),min(panelUV.y,1-panelUV.y)));
            float shine=smoothstep(.61,.625,panelUV.x-.31*panelUV.y+.08*ray.x);
            face+=(.054*band+.13*rim+.038*shine+.036*edge)*float3(.69,.86,1)*(1-face);
        }
        if(travel<0){
            float t=panelUV.x+.29*panelUV.y+v.x*.3;
            face+=float3(.082,.009,.062)*smoothstep(.52,1.45,t)*(1-face);
        }
        return float4(face,1);
    }
    float4 player=control[rightDeck?59:0];
    float2 delta=p.xy-float2(rightDeck?.265:-.315,-.008);
    float radius=length(delta);
    if(m==21&&n.z>.9&&player.y>0){
        float2 cs=player.wz;
        float2 uv=float2(delta.x*cs.x-delta.y*cs.y,delta.x*cs.y+delta.y*cs.x);
        uv=uv*float2(1,-1)/.067+.5;
        float3 image=rightDeck?artworkB.Sample(glass,uv).rgb:artworkA.Sample(glass,uv).rgb;
        float glint=travel>0?0:.11*(1-smoothstep(.02,.27,abs(v.x+.35*v.y)));
        return float4(saturate(image*.94+glint),1);
    }
    if(m==33)return float4(1,.965,.87,1);
    if(m==34)return skin?float4(accent,1):float4(.96,.69,.35,1);
    if(m==23){
        // Seventeen segments from -40 dB to full scale, with gaps between lenses.
        float y=saturate(p.y/.136+.5)*17;
        float segment=floor(y);
        float peak=rightDeck?control[58].y:control[58].x;
        float3 lamp=segment>=16?float3(1,.15,.08):segment>=13?float3(1,.66,.12):float3(.14,1,.69);
        float power=peak>0&&segment<=peak*16?1:.12;
        float2 uv=float2((abs(p.x)-.032)/.0035,frac(y)*2-1);
        float diffuser=saturate(1-dot(uv,uv));
        return float4(lerp(.035,lerp(lamp*.76,lamp+.13,diffuser)*power,1-smoothstep(.28,.48,abs(frac(y)-.5))),1);
    }
    float3 cueColor=0;
    if(m>=25&&m<=32){
        int padIndex=(m-25)%4;
        cueColor=padIndex==0?float3(.29,1,.76):padIndex==1?float3(1,.57,.15):
            padIndex==2?float3(.28,.71,1):float3(1,.35,.67);
        if(skin==9)cueColor=lerp(float3(.51,.96,1),float3(1,.56,.89),padIndex/3.0);
        if(skin==10)cueColor=padIndex==0?float3(1,.68,.01):padIndex==1?float3(.56,1,.09):padIndex==2?accent:float3(1,.31,.91);
        if(skin==4)cueColor=(padIndex%2)==0?accent:float3(1,.06,.46);
        if(skin==5||skin==6||skin==7)cueColor=lerp(accent,1,padIndex*.11);
        if(skin==2||skin==8)cueColor=float3(.95,.97,1);
        if(skin&&pads[padIndex]>=0)cueColor=palette(pads[padIndex]);
        if(m<29)return float4(cueColor*(i.color.g>.5?1:.55),1);
        m=16;
    }
    if(m>=10&&m<=12){
        float3 led=m==10?float3(.09,.94,.82):m==11?float3(1,.64,.21):float3(.54,.72,1);
        if(skin)led=accent;
        if(i.color.g>1.5)return float4(1,.7451,.204,1); // unambiguous contact flash
        else if(i.color.g>.5)led=1;
        // The light pipe is brightest on axis. Its side wall absorbs light.
        float2 uv=i.lens;
        float edge=uv.x>2?abs(length(uv-float2(4,0))-1)*16:max(abs(uv.x),abs(uv.y));
        float core=1-smoothstep(.12,1,edge);
        return float4(saturate(led*(.76+.24*core)+.10*core*core),1);
    }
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
    if(m==5){rough=.48;metal=.68;albedo=float3(.039,.043,.051);}
    if(m==13||m==14){metal=.12;rough=.36;albedo=float3(.004,.008,.014);}
    if(m==15){metal=.55;rough=.5;albedo=float3(.025,.032,.047);}
    if(m==16){metal=.31;rough=.38;albedo=i.color.g>1.5?float3(.86,.32,.04):
        i.color.g>.5?(cueColor.x>0?cueColor*cueColor*.44:rightDeck?float3(.62,.21,.014):float3(.02,.47,.31)):float3(.033,.041,.054);}
    if(mode>0 && (m==6 || m==5)){
        // Static area-light shadow and contact occlusion, baked once per scene.
        float4 levels=baked.SampleLevel(wrapSampler,p.xy*float2(1,1)+float2(.5,m==6?.25:.75),0);
        shadow=mode==1?levels.r:mode==2?levels.g:levels.b;
    }
    if(m==24&&skin!=11&&(flags&1)==0){
        // Slotted front and rear grilles with two countersunk fasteners.
        float x=p.x-(abs(p.x)<.14?0:p.x<0?-.29:.29);
        float depth=p.z+.032;
        float2 d=float2((frac(x/.008+.5)-.5)*.008,max(0,abs(depth)-.006));
        float vent=abs(x)<.092?1-smoothstep(.0011,.002,length(d)):0;
        float screw=length(float2(abs(x)-.115,depth));
        if(abs(n.y)>.95){
            float brightness=.105+.04*saturate(n.y+1)+.026*saturate(depth*35);
            brightness*=1-.85*vent;
            brightness+=.38*(1-smoothstep(.0003,.001,abs(screw-.003)));
            if(screw<.002)brightness=.025;
            if(abs(depth-.019)<.0007)brightness=.035;
            float3 wall=skin==1?float3(3.7,3.8,4):skin==5?float3(1.44,1,.42):
                skin==3?float3(1.65,1.08,.69):skin==4?float3(1,.59,1.42):float3(.92,.97,1);
            if(skin==3)wall=paperColor.Sample(wrapSampler,float2(x*4,depth*5)+.73).rgb*5;
            return float4(brightness*wall,1);
        }
        m=8;
    }
    if(m==8){metal=.89;rough=.34;albedo=float3(.055,.064,.079);}
    if(m==9){
        metal=.94;rough=.24;albedo=float3(.69,.75,.82);
        float state=p.x<0?spare:reserved;
        if(state>0)albedo=state==3?float3(.07,1,.55):state==2?float3(1,.56,.11):float3(.17,.78,1);
    }
    if(m==7){albedo=float3(.53,.32,.14);rough=.25;metal=.94;}
    if(m==1){albedo=float3(.22,.26,.30);rough=.22;}

    if(m==18){albedo=float3(.135,.15,.17);metal=.91;rough=.32;}
    if(m==19){albedo=float3(.51,.56,.61);metal=.97;rough=.2;}
    if(m==20){albedo=float3(.026,.029,.035);metal=.68;rough=.29;}
    if(m==21){albedo=float3(.008,.012,.02);metal=.35;rough=.18;}
    if(m==22){albedo=float3(.013,.016,.021);metal=.02;rough=.57;}
    bool plate=m==5||m==13&&p.y>.135;
    bool trim=m==18||m==19||m==1||m==8;
    float2 panel=float2(p.x-(abs(p.x)<.14?0:rightDeck?.29:-.29),p.y);
    if(skin==1&&trim){albedo=float3(.62,.68,.72);rough=.24;}
    if(skin==9&&trim){albedo=float3(.94,.63,.29);rough=.27;}
    if(skin==10&&trim){albedo=float3(.05,.52,.86);rough=.29;}
    if(skin==4&&trim){albedo=float3(.19,.11,.3);rough=.29;}
    if(skin==5&&m==22){albedo=float3(.034,.027,.019);rough=.65;}
    // Sample only the active material. T and B follow the projected surface.
    bool plastic=m==22||m==16||m==15||m==14;
    bool steel=m==5||m==1||m==8||m==18||m==19||m==20||m==9;
    // Kraft covers the entire unit, including the buttons. Sample the intact
    // paper for small caps and the exposed fluting for the wrapped platter.
    bool paper=skin==3;
    bool gilded=skin==5&&trim;
    float2 stock=float2(panel.x+.72*p.z,-panel.y+p.z);
    [branch] if(paper){
        float2 uv=stock*2.35+.47;
        if(m==16||m==13||m==15||m==1||m==22||m==21)
            uv=.19+frac(stock*6)*float2(.145,.23);
        if(m==18){
            float a=(atan2(delta.y,delta.x)+atan2(player.z,player.w))*.159155;
            uv=float2(abs(frac(a*3)*2-1)*.225+.758,.78+radius*3.0);
        }
        if(m==20)uv=.22+delta*1.08;
        float4 map=kraft.Sample(wrapSampler,uv);
        float3 sheet=paperColor.Sample(wrapSampler,uv).rgb;
        float2 edge=float2(.14,.19)-abs(panel);
        float wear=plate?1-smoothstep(.001,.010,min(edge.x,edge.y)):0;
        float tint=m==14||m==22?.29:m==8||m==15||m==18?.54:m==16||m==21?1.48:1;
        albedo=sheet*sheet*float3(1,.94,1.12)*tint;
        albedo=lerp(albedo,albedo*1.38+.044,wear*saturate(map.a*1.6));
        metal=0;rough=.68+.25*map.b;
        if(travel<=0){
            float3 bump=float3(map.r-.5,.5-map.g,0);
            n=normalize(n+.66*(bump-dot(bump,n)*n));
        }
    }else if(gilded){
        float2 uv=stock*4;
        float4 map=goldMetal.Sample(wrapSampler,uv);
        float3 raw=goldColor.Sample(wrapSampler,uv).rgb;
        albedo=raw*raw*float3(1,.78,.43);
        metal=map.a;rough=clamp(map.b*.70,.18,.39);
        if(travel<=0){
            float3 bump=float3(map.r-.5,.5-map.g,0);
            n=normalize(n+.6*(bump-dot(bump,n)*n));
        }
    }else if(travel<=0&&(steel||plastic)){
        float2 uv=float2(p.x+p.z*.6,-p.y+p.z)*float2(3.8,5.5);
        float4 map;
        [branch] if(plastic)map=polymer.Sample(wrapSampler,uv*1.7);
        else if(m==5||m==20)map=brushed.Sample(wrapSampler,uv);
        else map=alloy.Sample(wrapSampler,uv);
        float2 slope=(map.rg-.496)*(plastic?.68:2.4);
        float3 perturb=float3(slope.x,-slope.y,.6*slope.x+slope.y);
        n=normalize(n+perturb-dot(perturb,n)*n);
        float grainValue=map.b-(plastic?.30:m==5||m==20?.47:.405);
        rough=clamp(rough+.75*grainValue,.16,.8);
        metal=lerp(metal,map.a,.26);
        albedo*=clamp(1+grainValue*1.75,.68,1.36);
    }
    float reflectionMask=1,specularMask=1,ao=1;
    float4 layer=float4(1,0,0,0);
    float3 matcap=0;
    [branch] if(skin!=0){
        float dye=plate?dyes.x:trim?dyes.y:m==20||m==21?dyes.w:dyes.z;
        if(dye>=0){float3 c=palette(dye);albedo=c*c;}
        [branch] if(flags&1){
            float3 c=module==0?paintA.Sample(glass,i.paint).rgb:module==1?paintM.Sample(glass,i.paint).rgb:paintB.Sample(glass,i.paint).rgb;
            albedo=linearColor(c)*(dye<0?float3(1,1,1):albedo);
        }
        [branch] if(flags&2){
            float4 mat=module==0?ormA.Sample(glass,i.paint):module==1?ormM.Sample(glass,i.paint):ormB.Sample(glass,i.paint);
            rough=max(.12,mat.g);
            if(flags&32){metal=mat.r;reflectionMask=mat.b;specularMask=mat.a;}
            else{metal=mat.b;if((flags&16)==0)ao=mat.r;}
        }
        [branch] if(flags&8){
            float3 detail=module==0?normalA.Sample(glass,i.paint).rgb:module==1?normalM.Sample(glass,i.paint).rgb:normalB.Sample(glass,i.paint).rgb;
            n=mappedNormal(i,normalize(i.norm),detail,1);
        }
        [branch] if(flags&64){
            layer=module==0?extraA.Sample(glass,i.paint):module==1?extraM.Sample(glass,i.paint):extraB.Sample(glass,i.paint);
            ao=layer.r;
        }
        [branch] if(control[75].w>0){
            if(flags&256){
                float2 uv=i.paint*8;
                float3 detail=module==0?fineA.Sample(wrapSampler,uv).rgb:module==1?fineM.Sample(wrapSampler,uv).rgb:fineB.Sample(wrapSampler,uv).rgb;
                n=mappedNormal(i,n,detail,.32);
            }
            if(flags&512){
                float3 world=ax*n.x+ay*n.y+az*n.z;
                float2 uv=.5+.5*float2(dot(world,right),-dot(world,up));
                matcap=linearColor(module==0?capA.Sample(glass,uv).rgb:module==1?capM.Sample(glass,uv).rgb:capB.Sample(glass,uv).rgb);
            }
        }
        [branch] if(flags&16){
            ao=module==0?aoA.Sample(glass,i.paint).r:module==1?aoM.Sample(glass,i.paint).r:aoB.Sample(glass,i.paint).r;
        }
    }
    // Shadows and local light share a deck-space fetch, even at 4K per eye.
    float4 footprintLight=0;
    [branch] if((mode>=2||control[58].z>0)&&p.z>-.005&&p.z<.054){
        footprintLight=irradiance.SampleLevel(glass,p.xy/float2(.960,.448)+.5,0);
        if(mode>=2)shadow*=1-.74*footprintLight.a*saturate(.65+.35*n.z);
    }
    float nl=saturate(dot(n,l)),nv=saturate(dot(n,v));
    float3 r=reflect(-v,n),f0=lerp(.04,albedo,metal),environment;
    rough=varianceRoughness(n,rough);
    float3 lit=studioLight(n,v,l,albedo,metal,rough,shadow,ao,reflectionMask,specularMask,environment);
    // A narrow satin lip, with twenty-four countersunk circular pockets.
    if(m==22&&travel<=0&&p.z>.002&&p.z<.021&&abs(p.x)<.135){
        lit+=float3(.032,.056,.095)*pow(saturate(dot(n,normalize(float3(-.7,-.6,.15)))),8);
    }
    if(m==18){
        // Darken the bowl by its physical depth below the tapered shell.
        float recess=saturate((.0725-radius-(p.z-.010)*1.083333)*218);
        lit*=1-.63*recess;
        if(!paper&&travel<=0){
            float angle=atan2(delta.y,delta.x)+i.color.g;
            float x=(frac(angle*3.81971863)-.5)*18.98;
            float y=(p.z*1000-10)*1.4743;
            float stud=length(float2(x,y-clamp(round(y/3.55),-1,1)*3.55));
            lit+=float3(.32,.36,.41)*(1-smoothstep(.32,.82,stud));
        }
    }
    if(!paper&&(m==18||m==19||m==1||m==9))lit=lit/(1+lit*(gilded?1.18:1.68));
    // Limit broad reflections on surfaces carrying lettering.
    if(m==5||m==13||m==15||m==16)
        lit=min(lit,albedo*.86+.014);
    if(!paper&&m==20&&i.norm.z>.9){
        // Radial brushing with a footprint-limited lathe pattern. Highlights
        // sweep in opposite directions as the eye moves over the platter.
        float2 radial=delta/max(.00001,radius);
        float ring=radius*1000;
        float footprint=fwidth(ring);
        float grooves=.5+.5*cos(ring*4.5)*(1-smoothstep(.2,.86,footprint));
        float facet=abs(dot(radial,normalize(float2(.62,.74)+v.xy*.85)));
        float fan=pow(facet,16)+.36*pow(facet,3);
        if(skin!=11&&(flags&1)==0)lit=min(lit,.042)*.65+float3(.009,.010,.013);
        if(travel<=0)lit+=float3(.115,.136,.169)*fan*(.55+.45*grooves);
        float grooveEdge=1-smoothstep(.18,.36+footprint,abs(ring-59.5));
        lit*=1-.66*grooveEdge;
        // Two engraved track bands and radial index ticks.
        float band=abs(ring-39);
        float phase=atan2(delta.y,delta.x)*15.278875;
        float indexMark=1-smoothstep(.12,.33,abs(frac(phase+.5)-.5));
        lit+=float3(.36,.4,.45)*indexMark*(1-smoothstep(1,1.6+footprint,band));
        lit+=.055*(1-smoothstep(.16,.48+footprint,abs(ring-55)));
        float rim=abs(ring-61.6);
        float3 ice=travel<0?float3(.61,.74,1):float3(.08,.41,1);
        if(skin)ice=accent;
        lit+=ice*(1-smoothstep(.45,.86+footprint,rim))*.84;
        if(travel<=0){
            float highlight=pow(abs(dot(radial,normalize(float2(.9,-.42)+.7*v.xy))),56);
            lit+=float3(.58,.82,1)*highlight*exp2(-rim*.75);
        }
    }
    // Skin layers are below the engraved legends and local light spill.
    // Neutral Studio bypasses the entire finish, including its decal lookup.
    [branch] if(skin!=0&&skin!=11){
        bool wheel=m==20||m==21;
        if(plate&&!paper){
            float t=saturate(.5+(p.y+.26*panel.x)/.38);
            float3 pigment=0;
            if(skin==1)pigment=lerp(float3(.83,.86,.91),1,t);
            if(skin==6)pigment=lerp(float3(.97,.27,.37),float3(1,.84,.26),t);
            if(skin==7)pigment=lerp(float3(.04,.65,.71),float3(.54,1,.85),t);
            if(skin==1||skin==6||skin==7)lit=(pigment*pigment*(.87+.21*nl)+lit*.61)*(.30+.70*shadow);
            else if(skin==9)lit=lit*.63+lerp(float3(.099,.043,.24),float3(.013,.026,.13),t)*shadow;
            else if(skin==10)lit=lit*.64+lerp(float3(.016,.022,.058),float3(.005,.059,.18),t)*shadow;
            else if(skin==4)lit=lit*float3(.48,.31,.91)+float3(.002,.003,.014);
            else lit*=skin==2?.38:.25;
        }
        if(skin==1&&m==20)lit=lit*.58+.056;
        if(skin==4&&m==20)lit=lit*float3(.76,.63,1.28)+float3(.012,.004,.026);
        if(skin>=5&&m==20)lit*=.48;
        if(skin==9&&wheel)lit+=lerp(float3(.013,.012,.07),float3(.095,.059,.31),saturate(length(delta)*15));
        if(skin==10&&wheel)lit+=lerp(float3(.12,.003,.16),float3(.004,.068,.22),saturate(.5+delta.x*8));
        if(gilded)lit+=albedo*.037;
        if(!paper&&(m==8||m==15))lit+=accent*accent*.014;
        [branch] if((plate||wheel)&&(flags&4)){
            float2 uv=panel/float2(.280,-.380)+.5;
            if(wheel){
                float2 cs=player.wz;
                uv=float2(delta.x*cs.x-delta.y*cs.y,delta.x*cs.y+delta.y*cs.x)/float2(.16,-.16)+.5;
            }
            uv=clamp(uv,.005,.995);
            float2 stamp=float2(uv.x,wheel?(456+336*uv.y)/792:456*uv.y/792);
            float4 sticker=module==0?artA.Sample(glass,stamp):module==1?artM.Sample(glass,stamp):artB.Sample(glass,stamp);
            float mask=sticker.a;
            if(plate){
                if(skin==4||skin==8)mask*=smoothstep(.102,.121,abs(panel.x));
                if(abs(p.x)>.14){
                    if(panel.y>-.088&&panel.y<.093&&panel.x>.06&&panel.x<.120)mask*=.1;
                    if(panel.y<-.090&&panel.y>-.113&&abs(panel.x-.04)<.052)mask*=.08;
                }else if(abs(panel.x)<.117&&panel.y<.14)mask*=.12;
            }
            if((skin==4||skin==8)&&travel<=0){
                float wear=chipped.Sample(wrapSampler,uv*1.4).a;
                lit=lerp(lit,float3(.28,.31,.34)*(.4+nl),wear*(skin==4?.58:.32));
                mask*=1-wear;
            }
            float3 paint=sticker.rgb*sticker.rgb*(.68+.52*nl)*(.42+.58*shadow);
            if(skin==4)paint*=1.85;
            if(skin==5)paint*=.74+.58*environment;
            lit=lerp(lit,paint,mask);
        }
    }
    if(!stockOnly&&skin!=0){
        if(control[75].w>0&&(flags&576)){
            float3 t=m==20?float3(-delta.y,delta.x,0)/max(radius,.0001):float3(1,0,0);
            lit+=finishLight(n,v,albedo,layer,matcap,environment,t)*ao;
        }
        if(flags&128){
            float3 e=module==0?emitA.Sample(glass,i.paint).rgb:module==1?emitM.Sample(glass,i.paint).rgb:emitB.Sample(glass,i.paint).rgb;
            lit+=linearColor(e)*options.z;
        }
    }
    // Two fixed virtual strip lights in booth space. Their reflections move
    // with the observer without a VR mirror view or a screen-space pass.
    if(travel<0){
        float cold=1-smoothstep(.025,.21+rough*.29,abs(r.x+.42*r.y-.18));
        float rose=1-smoothstep(.04,.33+rough*.22,abs(r.x-.52*r.y+.32));
        float3 tint=float3(.052,.22,1)*cold+float3(1,.042,.41)*rose;
        float3 bounce=lerp(float3(.1,.19,.58),float3(.56,.038,.32),saturate(.5+p.x+p.y));
        float strength=m==5?.048:m==20?.115:m==6?.013:m==16?.018:.035;
        if(skin!=1&&skin!=3&&skin!=6&&skin!=7)lit*=float3(.72,.61,.82);
        lit+=reflectionMask*(tint+bounce*.23)*(strength+f0*(.72-rough)*.48)*(.22+.78*shadow);
    }
    [branch] if(control[58].z>0&&p.z>-.005&&p.z<.054){
        // Keep backlit pads, cap faces and their legends readable. The
        // housings and brushed edges pick up more light at grazing angles.
        float response=m==5?.148:m==16&&n.z>.9?.032:m==20?.085:.16;
        float heightFade=saturate(1-abs(p.z-.008)*22);
        float3 localLight=footprintLight.rgb*(1+.65*control[57].w)*heightFade*heightFade;
        lit+=localLight*(response*1.68+.105*(1-nv))*(.76+.24*shadow);
        // Project the reflected direction a short distance toward the LED
        // plane. Rough metal uses a wider, softer lobe. No scene capture.
        [branch] if(control[58].z>1&&metal>.48&&travel<=0){
            float dist=clamp(abs(p.z-.009),.005,.019);
            float3 rayHit=float3(p.xy+r.xy*dist/(.48+abs(r.z)),.008);
            float3 bounce=spill(rayHit);
            lit+=reflectionMask*lerp(bounce,localLight,rough)*(.12+.41*(1-nv))*(1-rough)*metal;
        }
    }
    float3 color=outputColor(lit);
    if(!paper&&m==16&&p.y<-.09&&abs(p.x)>.14&&abs(delta.x+.064)<.021&&i.norm.z>.9){
        float2 d=p.xy-float2(rightDeck?.201:-.379,p.y<-.136?-.16:-.113);
        float glint=pow(abs(dot(d/max(.00001,length(d)),normalize(float2(.55,.74)+v.xy*.65))),12);
        if(travel<=0)color+=float3(.16,.18,.2)*glint;
    }
    // Opal polymer. A broad, saturated skirt surrounds the milky LED core.
    // This is intrinsic to the lens, independent of secondary light spill.
    bool luminous=m==16&&i.color.g>.5;
    if(m==16){
        bool roundCap=i.lens.x>2;
        float2 uv=abs(i.lens-float2(roundCap?4:0,0));
        float rr=dot(uv,uv);
        float edge=roundCap?rr:max(uv.x,uv.y);
        float bevel=smoothstep(.72,1,edge);
        float core=saturate(1-.72*rr);
        core*=core;
        if(paper){
            color*=1-.34*bevel;
            if(luminous)color+=float3(.27,.12,.01)*(.68+.32*core);
        }else if(luminous){
            float3 hue=cueColor.x>0?cueColor:i.color.g>1.5?float3(1,.66,.18):
                rightDeck?float3(1,.56,.12):float3(.13,.99,.73);
            if(skin&&cueColor.x==0&&i.color.g<1.5)hue=accent;
            float3 opal=lerp(hue*(.79-.20*bevel),lerp(hue,1,.53),core);
            color=lerp(color,opal*(1+.24*control[57].w),.85)*(.72+.28*saturate(n.z));
        }else{
            color*=1-.18*bevel;
            if(cueColor.x>0)color+=cueColor*(.042+.13*core);
        }
    }
    if((m==5||m==13||m==16||(m==21&&player.y==0))&&n.z>.9){
        float text=silk.Sample(wrapSampler,i.ink*float2(.9765625,-1.953125)+.5).r;
        bool black=paper||luminous||plate&&(skin==1||skin==3||skin==6||skin==7);
        if(m!=21||skin<3||skin==11)color=lerp(color,skin&&options.y>=0&&!luminous?palette(options.y):black?float3(.035,.046,.063):skin==5?float3(1,.81,.49):float3(.87,.96,1),text);
    }
    return float4(color,1);
}
[earlydepthstencil]
float4 psHands(Output i):SV_Target {return shade(i,0,0,0,true,true);}
[earlydepthstencil]
float4 psStudio(Output i):SV_Target {return shade(i,0,0,0,false,true);}
[earlydepthstencil]
float4 ps(Output i):SV_Target {
    int mat=int(i.color.r*255+.5);
    int module=abs(i.local.x)<.14?1:i.local.x<0?0:2;
    int skin=(i.color.a>.5||mat==6||mat==9||all(i.paint==0))?0:int(control[56][module]);
    float4 result=shade(i,skin,palette(control[57][module]),module,false,false);
    if((skin==2||skin==8)&&!all(result.rgb==float3(1,.7451,.204))){
        float mono=dot(result.rgb,float3(.26,.62,.12));
        float grain=0;
        if(skin==2&&mat==5){
            float2 xy=floor(i.local.xy*1250);
            grain=(frac(52.982*frac(dot(xy,float2(.06711,.00584))))-.5)*.066;
        }
        result.rgb=saturate((mono-.25)*(skin==2?1.17:1.08)+.25+grain);
    }
    return result;
}
)";
}

#include "Glow.inl"
#include "Probe.inl"

static HRESULT Device(){
    if(dev)return S_OK;
    HRESULT result=D3D11CreateDevice(nullptr,D3D_DRIVER_TYPE_HARDWARE,nullptr,0,nullptr,0,D3D11_SDK_VERSION,&dev,nullptr,&ctx);
    if(FAILED(result)) CHECK(D3D11CreateDevice(nullptr,D3D_DRIVER_TYPE_WARP,nullptr,0,nullptr,0,D3D11_SDK_VERSION,&dev,nullptr,&ctx));
    return S_OK;
}
API unsigned BudgetMiB(unsigned* used){
    ComPtr<IDXGIDevice> device;ComPtr<IDXGIAdapter> adapter;ComPtr<IDXGIAdapter3> info;
    DXGI_QUERY_VIDEO_MEMORY_INFO mem={};
    if(!dev||FAILED(dev.As(&device))||FAILED(device->GetAdapter(&adapter))||FAILED(adapter.As(&info))||
       FAILED(info->QueryVideoMemoryInfo(0,DXGI_MEMORY_SEGMENT_GROUP_LOCAL,&mem)))return 0;
    *used=unsigned(mem.CurrentUsage>>20);
    return unsigned(mem.Budget>>20);
}
API HRESULT ResizeEyes(unsigned n,unsigned h,unsigned aa,unsigned filter,ID3D11Texture2D** output){
    ctx->OMSetRenderTargets(0,nullptr,nullptr);
    post={};filterMode=filter;
    packed.Reset();resolved.Reset();msaa.Reset();target.Reset();depth.Reset();
    N=n;eyeHeight=h;samples=aa;*output=nullptr;
    if(!n)return S_OK;
    D3D11_TEXTURE2D_DESC desc={2*N,eyeHeight,1,1,DXGI_FORMAT_R8G8B8A8_UNORM,{1,0},D3D11_USAGE_DEFAULT,D3D11_BIND_SHADER_RESOURCE|D3D11_BIND_RENDER_TARGET};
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
// Analytically broaden the softboxes with each roughness level. Store linear
// radiance above white so reflections keep their colour on polished surfaces.
static HRESULT StudioEnvironment(){
    using DirectX::PackedVector::XMFLOAT3PK;
    constexpr UINT size=64,levels=7;
    D3D11_TEXTURE2D_DESC d={size,size,levels,6,DXGI_FORMAT_R11G11B10_FLOAT,{1,0},D3D11_USAGE_DEFAULT,
        D3D11_BIND_SHADER_RESOURCE,0,D3D11_RESOURCE_MISC_TEXTURECUBE};
    ComPtr<ID3D11Texture2D> cube;
    ComPtr<ID3D11ShaderResourceView> view;
    CHECK(dev->CreateTexture2D(&d,nullptr,&cube));
    CHECK(dev->CreateShaderResourceView(cube.Get(),nullptr,&view));
    XMFLOAT3PK pixels[size*size];
    for(UINT face=0;face<6;face++)for(UINT mip=0;mip<levels;mip++){
        UINT width=size>>mip;
        float blur=.55f*mip*mip/36.f;
        for(UINT j=0;j<width;j++)for(UINT i=0;i<width;i++){
            float x=(2*i+1.f)/width-1,y=(2*j+1.f)/width-1;
            V axis[]={{1,-y,-x},{-1,-y,x},{x,1,y},{x,-1,-y},{x,-y,1},{-x,-y,-1}};
            V r=unit(axis[face]);
            auto box=[&](float dist,float w){
                float s=w+blur;
                return w/s*std::exp(-dist*dist/(s*s));
            };
            float sky=std::max(0.f,r.z);
            float key=box(r.x+.4f*r.y-.38f,.075f)*sky;
            float rim=box(r.x-.32f*r.z+.57f,.065f)*std::max(0.f,.65f+.35f*r.z);
            float rail=box(r.z-.18f,.048f)*std::max(0.f,-r.y);
            V light=V{.07f,.085f,.11f}+V{.16f,.20f,.26f}*sky+V{3.7f,3.38f,2.92f}*key+
                    V{1.28f,1.95f,2.9f}*rim+V{2.4f,2.7f,3.1f}*rail;
            pixels[j*width+i]=XMFLOAT3PK(light.x,light.y,light.z);
        }
        ctx->UpdateSubresource(cube.Get(),D3D11CalcSubresource(mip,face,levels),nullptr,pixels,width*4,0);
    }
    ctx->PSSetShaderResources(18,1,view.GetAddressOf());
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
            float height=slab?.037f:group?.018f:.023f,total=0;
            auto distance=[&](float u,float v){
                if(!slab){
                    if(group){
                        u+=.025f;v+=.008f;
                        return std::sqrt(u*u+v*v)-.079f;
                    }
                    float side=std::abs(u)-.092f;
                    float ySide=v-.113f+.042f*std::clamp(std::round((.113f-v)/.042f),0.f,4.f);
                    float yMid=v-.058f+.064f*std::clamp(std::round((.058f-v)/.064f),0.f,2.f);
                    return std::min(std::sqrt(side*side+ySide*ySide)-.014f,std::sqrt(u*u+yMid*yMid)-.017f);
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
API HRESULT Start(unsigned n,unsigned h,unsigned aa,unsigned filter,ID3D11Texture2D** output){
    CHECK(Device());
    CHECK(ResizeEyes(n,h,aa,filter,output));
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
    auto variant=[&](const char* entry,ComPtr<ID3D11PixelShader>& dst)->HRESULT{
        ComPtr<ID3DBlob> code;
        CHECK(compile(entry,"ps_5_0",&code));
        return dev->CreatePixelShader(code->GetBufferPointer(),code->GetBufferSize(),nullptr,&dst);
    };
    CHECK(variant("psHands",handPS));
    CHECK(variant("psStudio",studioPS));
    CHECK(compile("ps","ps_5_0",&p));
    ComPtr<ID3D11VertexShader> vs;
    ComPtr<ID3D11PixelShader> ps;
    CHECK(dev->CreateVertexShader(v->GetBufferPointer(),v->GetBufferSize(),nullptr,&vs));
    CHECK(dev->CreatePixelShader(p->GetBufferPointer(),p->GetBufferSize(),nullptr,&ps));
    D3D11_INPUT_ELEMENT_DESC elements[]={
        {"POSITION",0,DXGI_FORMAT_R32G32B32_FLOAT,0,0,D3D11_INPUT_PER_VERTEX_DATA,0},
        {"COLOR",0,DXGI_FORMAT_R8G8B8A8_UNORM,0,12,D3D11_INPUT_PER_VERTEX_DATA,0},
        {"NORMAL",0,DXGI_FORMAT_R32G32B32_FLOAT,0,16,D3D11_INPUT_PER_VERTEX_DATA,0},
        {"TEXCOORD",0,DXGI_FORMAT_R16G16_UNORM,0,28,D3D11_INPUT_PER_VERTEX_DATA,0}};
    ComPtr<ID3D11InputLayout> layout;
    CHECK(dev->CreateInputLayout(elements,4,v->GetBufferPointer(),v->GetBufferSize(),&layout));
    D3D11_BUFFER_DESC b={capacity*sizeof(Vertex),D3D11_USAGE_DYNAMIC,D3D11_BIND_VERTEX_BUFFER,D3D11_CPU_ACCESS_WRITE};
    CHECK(dev->CreateBuffer(&b,nullptr,&vertices));
    b.BindFlags=D3D11_BIND_INDEX_BUFFER;
    b.ByteWidth=110000*sizeof(unsigned short);
    CHECK(dev->CreateBuffer(&b,nullptr,&indices));
    ctx->IASetIndexBuffer(indices.Get(),DXGI_FORMAT_R16_UINT,0);
    b={sizeof(Frame),D3D11_USAGE_DEFAULT,D3D11_BIND_CONSTANT_BUFFER};
    CHECK(dev->CreateBuffer(&b,nullptr,&constants));
    b.ByteWidth=77*16;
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
    CHECK(StudioEnvironment());
    *output=packed.Get();
    return S_OK;
}

static ComPtr<ID3D11Texture2D> playerMaps[29];
static ComPtr<ID3D11ShaderResourceView> playerViews[29];
static unsigned textureCap=2048;
API void ResetRack(){
    panelLights.clear();for(auto& tint:panelTint)tint={};
    for(int j=5;j<29;j++){playerMaps[j].Reset();playerViews[j].Reset();}
    ID3D11ShaderResourceView* empty[12]={};ctx->PSSetShaderResources(116,12,empty);
}
API void TextureCap(unsigned value){textureCap=std::clamp(value,256u,2048u);}
API void AliasMap(int dest,int source){
    ComPtr<ID3D11ShaderResourceView> v;
    ctx->PSGetShaderResources(source,1,&v);
    ctx->PSSetShaderResources(dest,1,v.GetAddressOf());
}
// Exact mip payload, excluding driver alignment. Reuse existing GPU mips
// when shrinking. The context drops the old view after the final alias moves.
API HRESULT LimitMap(int slot,unsigned limit,unsigned* bytes,unsigned* side){
    ComPtr<ID3D11ShaderResourceView> srv;
    ctx->PSGetShaderResources(slot,1,&srv);
    if(!srv)return E_INVALIDARG;
    ComPtr<ID3D11Resource> resource; srv->GetResource(&resource);
    ComPtr<ID3D11Texture2D> tex;CHECK(resource.As(&tex));
    D3D11_TEXTURE2D_DESC d;tex->GetDesc(&d);
    unsigned skip=0,original=d.MipLevels;
    while(std::max(d.Width,d.Height)>limit&&d.MipLevels>1){
        d.Width=std::max(1u,d.Width/2);d.Height=std::max(1u,d.Height/2);
        skip++;d.MipLevels--;
    }
    if(skip){
        d.Usage=D3D11_USAGE_DEFAULT;d.BindFlags=D3D11_BIND_SHADER_RESOURCE;
        d.MiscFlags&=D3D11_RESOURCE_MISC_TEXTURECUBE;
        ComPtr<ID3D11Texture2D> reducedTex;CHECK(dev->CreateTexture2D(&d,nullptr,&reducedTex));
        ComPtr<ID3D11ShaderResourceView> view;CHECK(dev->CreateShaderResourceView(reducedTex.Get(),nullptr,&view));
        for(unsigned face=0;face<d.ArraySize;face++)for(unsigned i=0;i<d.MipLevels;i++)
            ctx->CopySubresourceRegion(reducedTex.Get(),face*d.MipLevels+i,0,0,0,tex.Get(),face*original+i+skip,nullptr);
        ctx->PSSetShaderResources(slot,1,view.GetAddressOf());
    }
    *side=std::max(d.Width,d.Height);*bytes=0;
    bool compressed=d.Format==DXGI_FORMAT_BC7_UNORM||d.Format==DXGI_FORMAT_BC6H_UF16;
    for(unsigned i=0;i<d.MipLevels;i++){
        unsigned w=std::max(1u,d.Width>>i),h=std::max(1u,d.Height>>i);
        *bytes+=d.ArraySize*(compressed?((w+3)/4)*((h+3)/4)*16:w*h*(d.Format==DXGI_FORMAT_R8_UNORM?1:4));
    }
    return S_OK;
}
API void ClearSkinMap(int slot){
    if((slot>=19&&slot<=58)||(slot>=62&&slot<116)){ID3D11ShaderResourceView* empty=nullptr;ctx->PSSetShaderResources(slot,1,&empty);}
}
// DX10 BC7, one 2D texture. Require a full mip chain so edge detail is
// filtered in VR. Skip oversized source levels before allocating GPU memory.
API HRESULT EnvironmentBC6(const unsigned char* file,int size){
    if(!file){ID3D11ShaderResourceView* none=nullptr;ctx->PSSetShaderResources(60,1,&none);return S_OK;}
    if(size<148)return E_INVALIDARG;
    unsigned h[37];memcpy(h,file,sizeof(h));
    unsigned side=h[4],count=h[7];
    if(h[0]!=0x20534444||h[1]!=124||h[19]!=32||h[21]!=0x30315844||
       h[32]!=95||h[33]!=3||!(h[34]&4)||h[35]!=1||side!=h[3]||
       count<2||count>12||side!=(1u<<(count-1)))return E_INVALIDARG;
    D3D11_SUBRESOURCE_DATA levels[72]={};unsigned off=148,skip=0;
    while((side>>skip)>textureCap)skip++;
    for(unsigned face=0;face<6;face++)for(unsigned m=0;m<count;m++){
        unsigned blocks=((side>>m)+3)/4,len=blocks*blocks*16;
        if(len>unsigned(size)-off)return E_INVALIDARG;
        if(m>=skip)levels[face*(count-skip)+m-skip]={file+off,blocks*16,len};
        off+=len;
    }
    if(off!=unsigned(size))return E_INVALIDARG;
    D3D11_TEXTURE2D_DESC d={side>>skip,side>>skip,count-skip,6,DXGI_FORMAT_BC6H_UF16,{1,0},D3D11_USAGE_IMMUTABLE,
        D3D11_BIND_SHADER_RESOURCE,0,D3D11_RESOURCE_MISC_TEXTURECUBE};
    ComPtr<ID3D11Texture2D> cube;ComPtr<ID3D11ShaderResourceView> srv;
    CHECK(dev->CreateTexture2D(&d,levels,&cube));
    CHECK(dev->CreateShaderResourceView(cube.Get(),nullptr,&srv));
    ctx->PSSetShaderResources(60,1,srv.GetAddressOf());return S_OK;
}
API HRESULT SkinBC7(const unsigned char* file,int size,unsigned slot){
    if(!file||size<148||slot<24||slot>=116)return E_INVALIDARG;
    unsigned h[37];memcpy(h,file,sizeof(h));
    if(h[0]!=0x20534444||h[1]!=124||h[19]!=32||h[21]!=0x30315844||
       (h[32]!=98&&h[32]!=99)||h[33]!=3||(h[34]&4)||h[35]!=1)return E_INVALIDARG;
    unsigned w=h[4],height=h[3],count=h[7];
    if(!w||!height||w>16384||height>16384||!count||count>15)return E_INVALIDARG;
    unsigned off=148,n=0;
    D3D11_SUBRESOURCE_DATA levels[15]={};
    D3D11_TEXTURE2D_DESC d={0,0,0,1,DXGI_FORMAT_BC7_UNORM,{1,0},D3D11_USAGE_IMMUTABLE,D3D11_BIND_SHADER_RESOURCE};
    for(unsigned i=0;i<count;i++){
        unsigned pitch=((w+3)/4)*16,len=pitch*((height+3)/4);
        if(len>unsigned(size)-off)return E_INVALIDARG;
        if(w<=textureCap&&height<=textureCap){
            if(!n){d.Width=w;d.Height=height;}
            levels[n++]={file+off,pitch,len};
        }
        off+=len;
        if((i+1==count)!=(w==1&&height==1))return E_INVALIDARG;
        w=std::max(1u,w/2);height=std::max(1u,height/2);
    }
    if(off!=unsigned(size)||!n)return E_INVALIDARG;
    d.MipLevels=n;
    ComPtr<ID3D11Texture2D> texture;ComPtr<ID3D11ShaderResourceView> srv;
    CHECK(dev->CreateTexture2D(&d,levels,&texture));
    CHECK(dev->CreateShaderResourceView(texture.Get(),nullptr,&srv));
    ctx->PSSetShaderResources(slot,1,srv.GetAddressOf());
    return S_OK;
}
API HRESULT Wood(const void* bits,UINT width,UINT height,UINT stride,UINT slot){
    if(width>2048||height>2048)return E_INVALIDARG;
    D3D11_TEXTURE2D_DESC d={width,height,0,1,DXGI_FORMAT_B8G8R8A8_UNORM,{1,0},D3D11_USAGE_DEFAULT,
        D3D11_BIND_SHADER_RESOURCE|D3D11_BIND_RENDER_TARGET,0,D3D11_RESOURCE_MISC_GENERATE_MIPS};
    ComPtr<ID3D11Texture2D> tex;
    ComPtr<ID3D11ShaderResourceView> srv;
    // Keep the roughness and print maps single-channel, including all mips.
    std::vector<unsigned char> red;
    if((slot>=8&&slot<=12)||(slot>=128&&slot<152)){
        if(slot>=128&&(slot>=140||!(slot&1))){
            auto prev=glow.screen[0];glow.screenTint(bits,width,height,stride,0);
            panelTint[slot-128]=glow.screen[0];glow.screen[0]=prev;
        }
        if(slot<128&&!(slot&1))glow.screenTint(bits,width,height,stride,slot==8?0:slot==10?2:1);
        unsigned idx=slot>=128?slot-128+5:slot-8;
        auto& map=playerMaps[idx];auto& view=playerViews[idx];
        if(!map){
            CHECK(dev->CreateTexture2D(&d,nullptr,&map));
            CHECK(dev->CreateShaderResourceView(map.Get(),nullptr,&view));
        }
        ctx->UpdateSubresource(map.Get(),0,nullptr,bits,stride,0);
        ctx->GenerateMips(view.Get());if(slot<128)ctx->PSSetShaderResources(slot,1,view.GetAddressOf());
        return S_OK;
    }
    if((slot!=0&&slot<13)||(slot>=40&&slot<=43)||slot>=116||(slot>=62&&(slot-62)%9==4)){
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
API HRESULT Draw(const Vertex* button,int count,const V* left,const V* right,const Frame* frames,const float* controls,const int* ends,unsigned mask,const D3D11_RECT* rects,unsigned lod,Stats* report,const float* rack,int sections){
    if(sections<0||sections>12)return E_INVALIDARG;
    bool timed=timer.begin();
    stats.draws=stats.triangles=0;
    ctx->UpdateSubresource(controlBuffer.Get(),0,nullptr,controls,0,0);
    if(count&&!sections&&(controls[58*4+2]>0||frames->mode>=2))glow.update(controls,*frames,left,right);
    if(count&&sections&&(mask&8)){
        panelLights.resize(sections);
        for(int j=0;j<sections;j++){
            auto values=rack+308*j;
            int part=int(values[305]);
            if(part<0||(!values[234]&&frames->mode<2))continue;
            auto& lights=panelLights[j];
            if(!lights.view)CHECK(lights.panel(glow,part));
            Frame frame=*frames;
            frame.base=frame.base+frame.ax*values[306];
            lights.screen[part]=panelTint[int(values[307])-128];
            lights.update(values,frame,left,right);
        }
        ctx->PSSetShaderResources(16,1,glow.view.GetAddressOf());
    }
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
    coarse=(lod&1)!=0;if(left&&!skinHand(left,0,frames->pad))hand(left,frames->pad);
    coarse=(lod&2)!=0;if(right&&!skinHand(right,1,frames->pad))hand(right,frames->pad);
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
    // Borrow the existing shader slots for a bank, then restore the binding cache.
    ID3D11ShaderResourceView* saved[128]={};
    if(sections)ctx->PSGetShaderResources(0,128,saved);
    float clear[4]={};
    D3D11_VIEWPORT viewport={0,0,float(N),float(eyeHeight),0,1};
    ctx->ClearRenderTargetView(post.output.Get(),clear);
    for(int i=0;i<2;i++){
        auto rect=rects[i];
        if(rect.right<=rect.left||rect.bottom<=rect.top)continue;
        ctx->RSSetViewports(1,&viewport);
        ctx->RSSetScissorRects(1,&rect);
        ctx->IASetInputLayout(sceneLayout.Get());
        ctx->VSSetShader(sceneVS.Get(),nullptr,0);

        ctx->PSSetSamplers(0,1,sceneSampler.GetAddressOf());
        ctx->PSSetSamplers(2,1,panelSampler.GetAddressOf());
        ctx->OMSetRenderTargets(1,target.GetAddressOf(),depth.Get());
        ctx->ClearRenderTargetView(target.Get(),clear);
        ctx->ClearDepthStencilView(depth.Get(),D3D11_CLEAR_DEPTH,1,0);
        ctx->UpdateSubresource(constants.Get(),0,nullptr,frames+i,0,0);
        UINT stride=sizeof(Vertex),offset=0;

        ctx->RSSetState(twoSided.Get());
        if(!data.empty()){
            ctx->PSSetShader(handPS.Get(),nullptr,0);
            ctx->IASetVertexBuffers(0,1,vertices.GetAddressOf(),&stride,&offset);
            ctx->IASetIndexBuffer(indices.Get(),DXGI_FORMAT_R16_UINT,0);
            ctx->DrawIndexed((UINT)elements.size(),0,0);
            stats.draws++;stats.triangles+=int(elements.size()/3);
        }
        ctx->IASetVertexBuffers(0,1,scene.GetAddressOf(),&stride,&offset);
        if(count&&sections&&(mask&8)){
            if(!(mask&64))ctx->RSSetState(backCull.Get());
            ctx->IASetIndexBuffer(sceneIndex.Get(),DXGI_FORMAT_R32_UINT,0);
            const int slots[]={24,27,30,37,40,44,47,50,53};
            for(int j=-1;j<sections;j++){
                auto values=j<0?controls:rack+308*j;
                auto desc=values+304;
                int part=j<0?3:int(desc[1]);
                if(part<0)continue;
                Frame frame=frames[i];
                bool stock=j<0||values[224+part]==0;
                if(j>=0){
                    frame.base=frame.base+frame.ax*desc[2];
                    int map=int(desc[3])-128+5;
                    ctx->PSSetShaderResources(16,1,panelLights[j].view.GetAddressOf());
                    if(part==1)ctx->PSSetShaderResources(12,1,playerViews[map].GetAddressOf());
                    else{
                        ctx->PSSetShaderResources(8+part,1,playerViews[map].GetAddressOf());
                        ctx->PSSetShaderResources(9+part,1,playerViews[map+1].GetAddressOf());
                    }
                    ctx->PSSetShaderResources(2,1,saved+116+j);
                    if(!stock){
                        int bank=int(values[227]);
                        for(int k=0;k<9;k++)ctx->PSSetShaderResources(slots[k]+part,1,saved+(bank<3?slots[k]+bank:62+(bank-3)*9+k));
                    }
                }
                ctx->PSSetShader(stock?studioPS.Get():scenePS.Get(),nullptr,0);
                ctx->UpdateSubresource(constants.Get(),0,nullptr,&frame,0,0);
                ctx->UpdateSubresource(controlBuffer.Get(),0,nullptr,values,0,0);
                int at=part+((lod&4)?4:0);
                int start=at?ends[at-1]:0;
                int length=ends[at]-start;
                ctx->DrawIndexed(length,start,0);
                stats.draws++;stats.triangles+=length/3;
            }
            ctx->PSSetShaderResources(2,54,saved+2);
            ctx->UpdateSubresource(controlBuffer.Get(),0,nullptr,controls,0,0);
        }else if(count&&!sections){
            bool stock=controls[224]==0&&controls[225]==0&&controls[226]==0;
            ctx->PSSetShader(stock?studioPS.Get():scenePS.Get(),nullptr,0);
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
    if(sections)for(auto v:saved)if(v)v->Release();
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
    for(unsigned j=0;j<eyeHeight;j++)memcpy(pixels+j*2*N,(char*)m.pData+j*m.RowPitch,N*8);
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
    panelLights.clear();sphere.clear();textureCap=2048;probe={};glow={};post={};timer={};stats={};
    twoSided.Reset();backCull.Reset();sceneIndex.Reset();sceneLayout.Reset();sceneVS.Reset();scenePS.Reset();studioPS.Reset();handPS.Reset();sceneSampler.Reset();panelSampler.Reset();
    controlBuffer.Reset();indices.Reset();scene.Reset();vertices.Reset();constants.Reset();target.Reset();depth.Reset();
    resolved.Reset();packed.Reset();msaa.Reset();ctx.Reset();dev.Reset();
}
