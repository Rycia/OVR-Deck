// Post passes sample a single eye so filters never cross the stereo seam.
cbuffer Post : register(b2) { float4 metrics; };
#define SMAA_RT_METRICS metrics
#define SMAA_HLSL_4
#define SMAA_PRESET_MEDIUM
#include "SMAA/SMAA.hlsl"
Texture2D src : register(t3);
Texture2D areaMap : register(t4);
Texture2D searchMap : register(t5);
Texture2D weights : register(t6);
struct Screen {float4 pos:SV_Position; float2 uv:TEXCOORD;};
Screen screenVS(uint id:SV_VertexID){
    Screen o;
    o.uv=float2((id<<1)&2,id&2);
    o.pos=float4(o.uv*float2(2,-2)+float2(-1,1),0,1);
    return o;
}
float2 edgesPS(Screen s):SV_Target{
    float4 off[3]; SMAAEdgeDetectionVS(s.uv,off);
    return SMAALumaEdgeDetectionPS(s.uv,off,src);
}
float4 weightsPS(Screen s):SV_Target{
    float4 off[3]; float2 pixel;
    SMAABlendingWeightCalculationVS(s.uv,pixel,off);
    return SMAABlendingWeightCalculationPS(s.uv,pixel,off,src,areaMap,searchMap,0);
}
float4 blendPS(Screen s):SV_Target{
    float4 off; SMAANeighborhoodBlendingVS(s.uv,off);
    return SMAANeighborhoodBlendingPS(s.uv,off,src,weights);
}
float4 tap(float2 uv){return src.SampleLevel(LinearSampler,uv,0);}
float brightness(float4 c){return dot(c,float4(.25,.5,.25,.15));}
// Directional FXAA. Limit the search radius to preserve small labels.
float4 fastPS(Screen s):SV_Target{
    float2 uv=s.uv, d=metrics.xy;
    float4 mid=tap(uv);
    float nw=brightness(tap(uv-d)), ne=brightness(tap(uv+d*float2(1,-1)));
    float sw=brightness(tap(uv+d*float2(-1,1))), se=brightness(tap(uv+d));
    float lo=min(brightness(mid),min(min(nw,ne),min(sw,se)));
    float hi=max(brightness(mid),max(max(nw,ne),max(sw,se)));
    if(hi-lo<max(.04,hi*.13))return mid;
    float2 dir=float2(sw+se-nw-ne,nw+sw-ne-se);
    dir=clamp(dir/(min(abs(dir.x),abs(dir.y))+.03125*(nw+ne+sw+se)+.008),-4,4)*d;
    float4 a=.5*(tap(uv-dir/6)+tap(uv+dir/6));
    float4 b=.5*a+.25*(tap(uv-dir*.5)+tap(uv+dir*.5));
    return brightness(b)<lo||brightness(b)>hi?a:b;
}
