// Only the smoothed RGB tint survives the sample. Never map the mirror to CPU memory.
struct WorldProbe {
    ComPtr<ID3D11ComputeShader> shader;
    ComPtr<ID3D11ShaderResourceView> view;
    ComPtr<ID3D11UnorderedAccessView> target;
    HRESULT Init(){
        static const char source[]=R"(
Texture2D<float4> eye:register(t0);
RWStructuredBuffer<float4> tint:register(u0);
[numthreads(1,1,1)]
void cs(){
    uint w,h;eye.GetDimensions(w,h);
    float3 sum=0;
    // Upper and side strips limit feedback from the controllers and booth.
    for(int j=0;j<3;j++)for(int k=0;k<12;k++){
        float t=(k+.5)/12;
        float2 uv=j==0?float2(.2+.6*t,.21):float2(j==1?.18:.82,.22+.5*t);
        sum+=saturate(eye.Load(int3(uv*float2(w,h),0)).rgb);
    }
    float3 c=sum/36;
    float avg=dot(c,float3(.333333,.333333,.333333));
    float3 next=clamp((c+.12)/(avg+.12),.60,1.55);
    tint[0]=float4(lerp(tint[0].rgb,next,.33),1);
})";
        ComPtr<ID3DBlob> code;
        CHECK(D3DCompile(source,sizeof(source)-1,nullptr,nullptr,nullptr,"cs","cs_5_0",0,0,&code,nullptr));
        D3D11_BUFFER_DESC desc={};
        desc.ByteWidth=desc.StructureByteStride=16;
        desc.BindFlags=D3D11_BIND_SHADER_RESOURCE|D3D11_BIND_UNORDERED_ACCESS;
        desc.MiscFlags=D3D11_RESOURCE_MISC_BUFFER_STRUCTURED;
        float white[]={1,1,1,1};D3D11_SUBRESOURCE_DATA data={white};
        ComPtr<ID3D11Buffer> buffer;
        CHECK(dev->CreateBuffer(&desc,&data,&buffer));
        CHECK(dev->CreateShaderResourceView(buffer.Get(),nullptr,&view));
        CHECK(dev->CreateUnorderedAccessView(buffer.Get(),nullptr,&target));
        return dev->CreateComputeShader(code->GetBufferPointer(),code->GetBufferSize(),nullptr,&shader);
    }
} probe;
API ID3D11Device* ProbeDevice(){return dev.Get();}
API HRESULT SampleWorld(ID3D11ShaderResourceView* input){
    if(!dev||!input)return E_INVALIDARG;
    ComPtr<ID3D11Device> owner;input->GetDevice(&owner);
    D3D11_SHADER_RESOURCE_VIEW_DESC d={};input->GetDesc(&d);
    if(owner.Get()!=dev.Get()||d.ViewDimension!=D3D11_SRV_DIMENSION_TEXTURE2D)return E_INVALIDARG;
    if(!probe.shader){probe={};CHECK(probe.Init());}
    ID3D11ShaderResourceView* blank=nullptr;
    ID3D11UnorderedAccessView* empty=nullptr;
    ctx->PSSetShaderResources(61,1,&blank);
    ctx->CSSetShader(probe.shader.Get(),nullptr,0);
    ctx->CSSetShaderResources(0,1,&input);
    ctx->CSSetUnorderedAccessViews(0,1,probe.target.GetAddressOf(),nullptr);
    ctx->Dispatch(1,1,1);
    ctx->CSSetUnorderedAccessViews(0,1,&empty,nullptr);
    ctx->CSSetShaderResources(0,1,&blank);
    ctx->CSSetShader(nullptr,nullptr,0);
    ctx->PSSetShaderResources(61,1,probe.view.GetAddressOf());
    return S_OK;
}
API HRESULT TestWorld(){
    D3D11_TEXTURE2D_DESC d={};
    d.Width=d.Height=d.MipLevels=d.ArraySize=d.SampleDesc.Count=1;
    d.Format=DXGI_FORMAT_R8G8B8A8_UNORM;d.BindFlags=D3D11_BIND_SHADER_RESOURCE;
    unsigned red=0xff0000ff;D3D11_SUBRESOURCE_DATA data={&red,4};
    ComPtr<ID3D11Texture2D> tex;ComPtr<ID3D11ShaderResourceView> input;
    CHECK(dev->CreateTexture2D(&d,&data,&tex));
    CHECK(dev->CreateShaderResourceView(tex.Get(),nullptr,&input));
    return SampleWorld(input.Get());
}
