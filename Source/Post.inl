#include "screenVS.h"
#include "fastPS.h"
#include "edgesPS.h"
#include "weightsPS.h"
#include "blendPS.h"
#include "SMAA/AreaTex.h"
#include "SMAA/SearchTex.h"

struct PostProcess {
    ComPtr<ID3D11VertexShader> vs;
    ComPtr<ID3D11PixelShader> fast,edges,weights,blend;
    ComPtr<ID3D11Buffer> metrics;
    ComPtr<ID3D11ShaderResourceView> input,area,search,edgeView,weightView;
    ComPtr<ID3D11RenderTargetView> output,edgeRT,weightRT;
    ComPtr<ID3D11SamplerState> linear,point;
    HRESULT table(unsigned w,unsigned h,unsigned pitch,DXGI_FORMAT format,const void* bytes,ID3D11ShaderResourceView** view){
        D3D11_TEXTURE2D_DESC d={w,h,1,1,format,{1,0},D3D11_USAGE_IMMUTABLE,D3D11_BIND_SHADER_RESOURCE};
        D3D11_SUBRESOURCE_DATA init={bytes,pitch};
        ComPtr<ID3D11Texture2D> t;
        CHECK(dev->CreateTexture2D(&d,&init,&t));
        return dev->CreateShaderResourceView(t.Get(),nullptr,view);
    }
    HRESULT init(unsigned filter){
        CHECK(dev->CreateRenderTargetView(packed.Get(),nullptr,&output));
        if(!filter)return S_OK;
        CHECK(dev->CreateShaderResourceView(samples>1?resolved.Get():msaa.Get(),nullptr,&input));
        CHECK(dev->CreateVertexShader(screenVS,sizeof(screenVS),nullptr,&vs));
        float values[]={1.f/N,1.f/eyeHeight,float(N),float(eyeHeight)};
        D3D11_BUFFER_DESC b={16,D3D11_USAGE_IMMUTABLE,D3D11_BIND_CONSTANT_BUFFER};
        D3D11_SUBRESOURCE_DATA data={values};
        CHECK(dev->CreateBuffer(&b,&data,&metrics));
        D3D11_SAMPLER_DESC sd={};
        sd.Filter=D3D11_FILTER_MIN_MAG_LINEAR_MIP_POINT;
        sd.AddressU=sd.AddressV=sd.AddressW=D3D11_TEXTURE_ADDRESS_CLAMP;
        sd.ComparisonFunc=D3D11_COMPARISON_NEVER;
        CHECK(dev->CreateSamplerState(&sd,&linear));
        if(filter==1)return dev->CreatePixelShader(fastPS,sizeof(fastPS),nullptr,&fast);
        sd.Filter=D3D11_FILTER_MIN_MAG_MIP_POINT;
        CHECK(dev->CreateSamplerState(&sd,&point));
        CHECK(dev->CreatePixelShader(edgesPS,sizeof(edgesPS),nullptr,&edges));
        CHECK(dev->CreatePixelShader(weightsPS,sizeof(weightsPS),nullptr,&weights));
        CHECK(dev->CreatePixelShader(blendPS,sizeof(blendPS),nullptr,&blend));
        CHECK(table(AREATEX_WIDTH,AREATEX_HEIGHT,AREATEX_PITCH,DXGI_FORMAT_R8G8_UNORM,areaTexBytes,&area));
        CHECK(table(SEARCHTEX_WIDTH,SEARCHTEX_HEIGHT,SEARCHTEX_PITCH,DXGI_FORMAT_R8_UNORM,searchTexBytes,&search));
        D3D11_TEXTURE2D_DESC d={N,eyeHeight,1,1,DXGI_FORMAT_R8G8_UNORM,{1,0},D3D11_USAGE_DEFAULT,D3D11_BIND_SHADER_RESOURCE|D3D11_BIND_RENDER_TARGET};
        ComPtr<ID3D11Texture2D> e,w;
        CHECK(dev->CreateTexture2D(&d,nullptr,&e));
        CHECK(dev->CreateRenderTargetView(e.Get(),nullptr,&edgeRT));
        CHECK(dev->CreateShaderResourceView(e.Get(),nullptr,&edgeView));
        d.Format=DXGI_FORMAT_R8G8B8A8_UNORM;
        CHECK(dev->CreateTexture2D(&d,nullptr,&w));
        CHECK(dev->CreateRenderTargetView(w.Get(),nullptr,&weightRT));
        return dev->CreateShaderResourceView(w.Get(),nullptr,&weightView);
    }
    void pass(ID3D11RenderTargetView* dst,ID3D11PixelShader* shader,ID3D11ShaderResourceView* source){
        ctx->OMSetRenderTargets(1,&dst,nullptr);
        ctx->PSSetShaderResources(3,1,&source);
        ctx->PSSetShader(shader,nullptr,0);
        ctx->Draw(3,0);
    }
    void run(int eye,D3D11_RECT bounds){
        ID3D11SamplerState* samplers[]={linear.Get(),point.Get()};
        ctx->PSSetSamplers(0,2,samplers);
        ctx->PSSetConstantBuffers(2,1,metrics.GetAddressOf());
        ctx->VSSetShader(vs.Get(),nullptr,0);
        ctx->IASetInputLayout(nullptr);
        if(edges){
            float zero[4]={};
            ctx->ClearRenderTargetView(edgeRT.Get(),zero);
            ctx->ClearRenderTargetView(weightRT.Get(),zero);
            ctx->PSSetSamplers(0,1,point.GetAddressOf());
            pass(edgeRT.Get(),edges.Get(),input.Get());
            ctx->PSSetSamplers(0,1,linear.GetAddressOf());
            ctx->PSSetShaderResources(4,1,area.GetAddressOf());
            ctx->PSSetShaderResources(5,1,search.GetAddressOf());
            pass(weightRT.Get(),weights.Get(),edgeView.Get());
            ctx->OMSetRenderTargets(0,nullptr,nullptr);
            ctx->PSSetShaderResources(6,1,weightView.GetAddressOf());
        }
        D3D11_VIEWPORT vp={float(eye*N),0,float(N),float(eyeHeight),0,1};
        ctx->RSSetViewports(1,&vp);
        bounds.left+=eye*N;bounds.right+=eye*N;
        ctx->RSSetScissorRects(1,&bounds);
        pass(output.Get(),fast?fast.Get():blend.Get(),input.Get());
        ID3D11ShaderResourceView* none[4]={};
        ctx->PSSetShaderResources(3,4,none);
        ctx->OMSetRenderTargets(0,nullptr,nullptr);
    }
} post;
