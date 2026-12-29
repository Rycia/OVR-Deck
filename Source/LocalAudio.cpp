#define NOMINMAX
#include <windows.h>
#include <mfapi.h>
#include <mfidl.h>
#include <mfreadwrite.h>
#include <xaudio2.h>
#include <atomic>
#include <xapobase.h>
#pragma comment(lib,"xapobase.lib")
#include <mmdeviceapi.h>
#include <functiondiscoverykeys_devpkey.h>
#include <string>
#pragma comment(lib,"uuid.lib")
#include <wrl/client.h>
#include <vector>
#include <algorithm>
#include <memory>
#include <cmath>
#include <complex>
#pragma comment(lib,"mfplat.lib")
#pragma comment(lib,"mfreadwrite.lib")
#pragma comment(lib,"mfuuid.lib")
#pragma comment(lib,"xaudio2.lib")
#pragma comment(lib,"ole32.lib")
using Microsoft::WRL::ComPtr;
#define EXPORT extern "C" __declspec(dllexport)
#define OK(x) do{HRESULT hr=(x);if(FAILED(hr))return hr;}while(0)
namespace {
#include "Mixer.inl"
struct Clip {
    Strip strip;
    std::vector<double> pulses;
    WAVEFORMATEX fmt{};
    std::vector<short> pcm;
    unsigned frames() const {return unsigned(pcm.size()/fmt.nChannels);}
    HRESULT decode(const wchar_t* path,float* peaks,int count,bool preview=false){
        ComPtr<IMFSourceReader> reader;
        ComPtr<IMFByteStream> stream;
        OK(MFCreateFile(MF_ACCESSMODE_READ,MF_OPENMODE_FAIL_IF_NOT_EXIST,MF_FILEFLAGS_NONE,path,&stream));
        OK(MFCreateSourceReaderFromByteStream(stream.Get(),nullptr,&reader));
        DWORD audio=MF_SOURCE_READER_FIRST_AUDIO_STREAM;
        OK(reader->SetStreamSelection(MF_SOURCE_READER_ALL_STREAMS,FALSE));
        OK(reader->SetStreamSelection(audio,TRUE));
        ComPtr<IMFMediaType> requested,result;
        OK(MFCreateMediaType(&requested));
        OK(requested->SetGUID(MF_MT_MAJOR_TYPE,MFMediaType_Audio));
        OK(requested->SetGUID(MF_MT_SUBTYPE,MFAudioFormat_PCM));
        OK(requested->SetUINT32(MF_MT_AUDIO_BITS_PER_SAMPLE,16));
        OK(reader->SetCurrentMediaType(audio,nullptr,requested.Get()));
        OK(reader->GetCurrentMediaType(audio,&result));
        unsigned channels=MFGetAttributeUINT32(result.Get(),MF_MT_AUDIO_NUM_CHANNELS,0);
        unsigned rate=MFGetAttributeUINT32(result.Get(),MF_MT_AUDIO_SAMPLES_PER_SECOND,0);
        if(!channels||channels>2||rate<8000||rate>192000||MFGetAttributeUINT32(result.Get(),MF_MT_AUDIO_BITS_PER_SAMPLE,0)!=16)return E_INVALIDARG;
        fmt={WAVE_FORMAT_PCM,WORD(channels),rate,rate*channels*2,WORD(channels*2),16,0};
        for(;;){
            ComPtr<IMFSample> sample;DWORD flags=0;
            OK(reader->ReadSample(audio,0,nullptr,&flags,nullptr,&sample));
            if(flags&(MF_SOURCE_READERF_ERROR|MF_SOURCE_READERF_CURRENTMEDIATYPECHANGED))return E_FAIL;
            if(sample){
                ComPtr<IMFMediaBuffer> buf;
                OK(sample->ConvertToContiguousBuffer(&buf));
                DWORD len=0;OK(buf->GetCurrentLength(&len));
                if(len%fmt.nBlockAlign)return E_INVALIDARG;
                size_t start=pcm.size();
                if(start+len/2>96*1024*1024)return HRESULT_FROM_WIN32(ERROR_FILE_TOO_LARGE);
                pcm.resize(start+len/2);
                BYTE* data=nullptr;OK(buf->Lock(&data,nullptr,nullptr));
                memcpy(pcm.data()+start,data,len);buf->Unlock();
            }
            if((preview&&frames()>=rate*60)||(flags&MF_SOURCE_READERF_ENDOFSTREAM))break;
        }
        return summarize(peaks,count);
    }
    HRESULT summarize(float* peaks,int count){
        if(!frames())return E_FAIL;
        for(int i=0;i<count;i++){
            int high=0;
            for(size_t j=i*pcm.size()/count;j<(i+1)*pcm.size()/count;j++)high=std::max(high,abs(int(pcm[j])));
            peaks[i]=high/32768.f;
        }
        return S_OK;
    }
};
#include "KeyAnalysis.inl"
// Positive energy changes in bass and broadband bands at 200 Hz.
// Bound both analysis and preview decoding independently of track length.
void analyze(Clip& clip){
    const int rate=clip.fmt.nSamplesPerSec,ch=clip.fmt.nChannels;
    int n=int(std::min<unsigned>(rate*60,clip.frames())*200ull/rate);
    if(!clip.pulses.empty())return;
    auto& onset=clip.pulses;onset.resize(n);
    double low=0,prev=0,prevBass=0,avg=0;
    for(int t=0;t<n;t++){
        double energy=0,bass=0;
        for(int i=t*rate/200;i<(t+1)*rate/200;i++){
            double sample=clip.pcm[i*ch];
            if(ch==2)sample=(sample+clip.pcm[i*2+1])*.5;
            low+=(sample-low)*(900.0/rate);
            energy+=sample*sample;bass+=low*low;
        }
        energy=std::sqrt(energy);bass=std::sqrt(bass);
        double change=std::max(0.,energy-prev)+std::max(0.,bass-prevBass);
        prev=energy;prevBass=bass;
        avg+=.025*(change-avg);
        onset[t]=std::sqrt(std::max(0.,change-avg));
    }
}
// Fold onset energy into one beat. Smooth the circular histogram over
// roughly 15ms so a soft attack and a strong kick agree on a single phase.
int phase(Clip& clip,double bpm){
    if(!(bpm>=20&&bpm<=480)||clip.pulses.empty())return -1;
    constexpr int bins=512;
    double hist[bins]={},total=0,best=0,period=12000./bpm;
    for(size_t i=0;i<clip.pulses.size();i++){
        double energy=clip.pulses[i];
        int k=int(std::round(i*bins/period))%bins;
        hist[k]+=energy;total+=energy;
    }
    if(total<=0)return -1;
    int center=0,radius=std::clamp(int(3*bins/period),3,56);
    for(int i=0;i<bins;i++){
        double sum=0;
        for(int j=1-radius;j<radius;j++)sum+=hist[(i+j+bins)%bins]*(radius-std::abs(j));
        if(sum>best){best=sum;center=i;}
    }
    if(best<total*radius*radius/bins*1.35)return -1;
    return int(std::round(center*period*clip.fmt.nSamplesPerSec/(bins*200.)));
}
double estimate(Clip& clip){
    analyze(clip);
    auto& onset=clip.pulses;
    int n=int(onset.size());
    if(n<1200)return 0;
    double score[362]={};
    for(int lag=55;lag<=360;lag++){
        double dot=0,a=0,b=0;
        for(int t=lag+20;t<n;t++){
            double x=onset[t],y=onset[t-lag];
            dot+=x*y;a+=x*x;b+=y*y;
        }
        if(a*b>0)score[lag]=dot/std::sqrt(a*b);
    }
    auto peak=[&](int lag){return std::max({score[lag-1],score[lag],score[lag+1]});};
    int best=0;double max=0,mean=0;
    for(int lag=60;lag<=171;lag++){
        double s=score[lag]+.45*peak(lag*2);
        mean+=s/112;
        if(s>max){max=s;best=lag;}
    }
    if(!best||max<.19||max<mean*1.5)return 0;
    // A sub-frame pulse interval often correlates more strongly every
    // second beat. Prefer the fundamental when intervening hits are strong.
    if(best>=120&&peak(best/2)>.70*score[best]){
        int half=best/2;
        best=score[half]>=score[half+1]?half:half+1;
    }
    double l=score[best-1],c=score[best],h=score[best+1],curvature=2*c-l-h;
    double shift=curvature>0?std::clamp(.5*(h-l)/curvature,-.5,.5):0;
    // A longer baseline reduces rounding drift between the first and last bars.
    double lag=best+shift;
    int multiple=std::min(32,int(n/(3*lag)));
    if(multiple>=4){
        int mid=int(std::round(multiple*lag)),radius=std::min(16,1+multiple/2);
        double quality=0;
        for(int d=mid-radius;d<=mid+radius;d++){
            double dot=0;
            for(int j=d+10;j<n;j++)dot+=onset[j]*onset[j-d];
            if(dot>quality){lag=double(d)/multiple;quality=dot;}
        }
    }
    return std::round(120000/lag)*.1;
}
struct Player {
    PitchProbe probe;
    LevelMeter meter;
    std::shared_ptr<Clip> clip;
    std::unique_ptr<Player> phones;
    ComPtr<IXAudio2> engine;
    IXAudio2MasteringVoice* master=nullptr;
    IXAudio2SourceVoice* voice=nullptr;
    bool running=false;
    unsigned offset=0,loopStart=0,loopEnd=0;
    UINT64 baseline=0;
    std::wstring device;
    void release(){
        running=false;
        if(voice){voice->DestroyVoice();voice=nullptr;}
        if(master){master->DestroyVoice();master=nullptr;}
        engine.Reset();
    }
    ~Player(){release();}
    HRESULT init(){
        release();mode=-1;
        OK(XAudio2Create(&engine));
        OK(engine->CreateMasteringVoice(&master,0,0,device.empty()?0:XAUDIO2_NO_VIRTUAL_AUDIO_CLIENT,device.empty()?nullptr:device.c_str(),nullptr,AudioCategory_GameMedia));
        ComPtr<IXAPO> fx;fx.Attach(new(std::nothrow) ChannelFX(clip->strip,probe,meter));
        if(!fx)return E_OUTOFMEMORY;
        XAUDIO2_EFFECT_DESCRIPTOR effect={fx.Get(),TRUE,clip->fmt.nChannels};
        XAUDIO2_EFFECT_CHAIN chain={1,&effect};
        OK(engine->CreateSourceVoice(&voice,&clip->fmt,0,2.f,nullptr,nullptr,&chain));
        return voice->SetVolume(0.f);
    }
    int mode=-1;
    HRESULT pan(int side){
        if(mode==side)return S_OK;
        XAUDIO2_VOICE_DETAILS dest{};
        master->GetVoiceDetails(&dest);
        UINT src=clip->fmt.nChannels;
        if(dest.InputChannels<2||dest.InputChannels>XAUDIO2_MAX_AUDIO_CHANNELS)return E_INVALIDARG;
        float matrix[2*XAUDIO2_MAX_AUDIO_CHANNELS]={};
        for(UINT d=0;d<2;d++)for(UINT s=0;s<src;s++)
            matrix[d*src+s]=side==0?(src==1||d==s?1.f:0.f):(side==int(d+1)?1.f/src:0.f);
        OK(voice->SetOutputMatrix(master,src,dest.InputChannels,matrix));
        mode=side;return S_OK;
    }
    unsigned pos(){
        if(!running)return offset;
        XAUDIO2_VOICE_STATE s{};voice->GetState(&s);
        if(!s.BuffersQueued){running=false;offset=0;voice->Stop();return 0;}
        UINT64 actual=offset+s.SamplesPlayed-baseline;
        if(loopEnd>loopStart&&actual>=loopEnd)return loopStart+unsigned((actual-loopStart)%(loopEnd-loopStart));
        return unsigned(std::min<UINT64>(clip->frames(),actual));
    }
    HRESULT seek(unsigned frame,bool play){
        if(voice){
            OK(voice->Stop());OK(voice->FlushSourceBuffers());
        }
        running=false;
        meter.peak.store(0);
        offset=frame>=clip->frames()?0:frame;
        if(!play)return S_OK;
        if(!voice)OK(init());
        XAUDIO2_VOICE_STATE s{};voice->GetState(&s);baseline=s.SamplesPlayed;
        XAUDIO2_BUFFER b{};
        auto submit=[&](unsigned begin,unsigned end,bool repeat){
            b.pAudioData=reinterpret_cast<const BYTE*>(clip->pcm.data()+begin*clip->fmt.nChannels);
            b.AudioBytes=(end-begin)*clip->fmt.nBlockAlign;
            b.LoopCount=repeat?XAUDIO2_LOOP_INFINITE:0;
            b.LoopLength=repeat?end-begin:0;
            return voice->SubmitSourceBuffer(&b);
        };
        if(loopEnd>loopStart&&offset<loopEnd){
            if(offset!=loopStart)OK(submit(offset,loopEnd,false));
            OK(submit(loopStart,loopEnd,true));
        }else OK(submit(offset,clip->frames(),false));
        OK(voice->Start());
        running=true;return S_OK;
    }
};
}
EXPORT HRESULT DecodeLocal(const wchar_t* path,Player** out,float* peaks,int count,int* frames,int* rate){
    *out=nullptr;
    HRESULT com=CoInitializeEx(nullptr,COINIT_MULTITHREADED);
    if(FAILED(com))return com;
    HRESULT hr=MFStartup(MF_VERSION);
    if(SUCCEEDED(hr)){
        try{
            auto p=std::make_unique<Player>();p->clip=std::make_shared<Clip>();
            hr=p->clip->decode(path,peaks,count);
            if(SUCCEEDED(hr)){*frames=p->clip->frames();*rate=p->clip->fmt.nSamplesPerSec;*out=p.release();}
        }catch(...){hr=E_OUTOFMEMORY;}
        MFShutdown();
    }
    CoUninitialize();
    return hr;
}
// The optional decoder writes interleaved stereo s16le through a private pipe.
EXPORT HRESULT ReadLocalPcm(HANDLE pipe,Player** out,float* peaks,int count,int* frames,int* rate){
    *out=nullptr;
    try{
        auto p=std::make_unique<Player>();p->clip=std::make_shared<Clip>();
        auto& c=*p->clip;
        c.fmt={WAVE_FORMAT_PCM,2,48000,192000,4,16,0};
        short buffer[16384];DWORD n;
        for(;;){
            if(!ReadFile(pipe,buffer,sizeof(buffer),&n,nullptr)){
                if(GetLastError()==ERROR_BROKEN_PIPE)break;
                return E_FAIL;
            }
            if(!n)break;
            if(n%2)return E_FAIL;
            if(c.pcm.size()+n/2>96*1024*1024)return HRESULT_FROM_WIN32(ERROR_FILE_TOO_LARGE);
            c.pcm.insert(c.pcm.end(),buffer,buffer+n/2);
        }
        OK(c.summarize(peaks,count));
        *frames=c.frames();*rate=48000;*out=p.release();return S_OK;
    }catch(...){return E_OUTOFMEMORY;}
}
// Compute the waveform body on decode. Quantize RMS to one byte per bin.
EXPORT void WaveBody(Player* player,unsigned char* out,int bins){
    auto& clip=*player->clip;
    size_t size=clip.pcm.size();
    for(int i=0;i<bins;i++){
        size_t start=i*size/bins,end=(i+1)*size/bins;
        double sum=0;
        for(size_t j=start;j<end;j++){
            double x=clip.pcm[j];
            sum+=x*x;
        }
        out[i]=end==start?0:(unsigned char)std::min(255.,std::sqrt(sum/(end-start))/128.);
    }
}
EXPORT int BeatPhase(Player* p,double bpm){return phase(*p->clip,bpm);}
EXPORT double AnalyzeLocal(Player* player,const wchar_t* path,int* key){
    *key=0;
    if(player){try{*key=musicalKey(*player->clip);return estimate(*player->clip);}catch(...){return 0;}}
    if(!path||FAILED(CoInitializeEx(nullptr,COINIT_MULTITHREADED)))return 0;
    double bpm=-1;
    if(SUCCEEDED(MFStartup(MF_VERSION))){
        try{
            Clip clip;
            if(SUCCEEDED(clip.decode(path,nullptr,0,true))){*key=musicalKey(clip);bpm=estimate(clip);}
        }catch(...){}
        MFShutdown();
    }
    CoUninitialize();return bpm;
}
EXPORT int TestKey(int root,int major){
    try{
        Clip clip;
        clip.fmt.nSamplesPerSec=44100;clip.fmt.nChannels=1;
        for(int i=0;i<44100*3;i++){
            double sum=0;
            for(int interval:{0,major?4:3,7}){
                double freq=130.81278*std::exp2((root+interval)/12.);
                sum+=std::sin(6.28318530718*freq*i/44100);
            }
            clip.pcm.push_back(short(sum*8000));
        }
        return musicalKey(clip);
    }catch(...){return -1;}
}
EXPORT HRESULT DefaultOutput(wchar_t* name,int capacity){
    ComPtr<IMMDeviceEnumerator> e;
    ComPtr<IMMDevice> dev;
    OK(CoCreateInstance(__uuidof(MMDeviceEnumerator),nullptr,CLSCTX_ALL,IID_PPV_ARGS(&e)));
    OK(e->GetDefaultAudioEndpoint(eRender,eConsole,&dev));
    LPWSTR id=nullptr;OK(dev->GetId(&id));
    HRESULT hr=wcslen(id)<size_t(capacity)?S_OK:E_FAIL;
    if(SUCCEEDED(hr))wcscpy_s(name,capacity,id);
    CoTaskMemFree(id);return hr;
}
EXPORT void LocalDial(Player* p,int index,int value){
    if(index==15)p->clip->strip.depth.store(std::clamp(value,0,2));
    else if(index>=5&&index<15)p->clip->strip.buses[index/5-1].dials[index%5].store(std::clamp(value,0,127));
    else if(index>=0&&index<5)p->clip->strip.dials[index].store(std::clamp(value,0,127),std::memory_order_relaxed);
}
EXPORT HRESULT LocalSeek(Player* p,int frame,int play,const wchar_t* endpoint,int start,int end){
    if(start<0||end<start||unsigned(end)>p->clip->frames()||(end&&frame>=end))return E_INVALIDARG;
    ++p->clip->strip.seekSerial;
    p->loopStart=start;p->loopEnd=end;
    if(p->phones)p->phones->seek(0,false);
    if(play&&p->device!=endpoint){p->release();p->device=endpoint;}
    return p->seek(std::max(frame,0),play!=0);
}
EXPORT HRESULT LocalMonitor(Player* p,const wchar_t* id,int side,float level,float speed){
    if(!*id||!p->running||p->device.empty()||_wcsicmp(id,p->device.c_str())==0)return E_INVALIDARG;
    try{
        if(!p->phones||p->phones->device!=id){
            p->phones=std::make_unique<Player>();
            p->phones->clip=p->clip;p->phones->device=id;
        }
        auto& m=*p->phones;
        if(!m.voice)OK(m.init());
        OK(m.pan(side));
        OK(m.voice->SetVolume(level));
        OK(m.voice->SetFrequencyRatio(speed));
        if(!m.running){
            m.loopStart=p->loopStart;m.loopEnd=p->loopEnd;
            auto pos=p->pos();
            if(p->running)return m.seek(pos,true);
        }
        return S_OK;
    }catch(...){return E_OUTOFMEMORY;}
}
// Offline diagnostics read the actual XAudio2 send matrix on each voice.
EXPORT int ProbePitch(Player* p,int monitor,int start){
    if(monitor)p=p->phones.get();
    if(!p)return 0;
    if(start)p->probe.result.store(-1);
    return p->probe.result.load();
}
EXPORT float MutedTestLevel(Player* p,int monitor){
    if(monitor)p=p->phones.get();
    if(!p||!p->voice||FAILED(p->master->SetVolume(0)))return -1;
    float volume=0;p->voice->GetVolume(&volume);return volume;
}
EXPORT float LocalSendLevel(Player* p,int monitor,int destIndex){
    if(monitor)p=p->phones.get();
    if(!p||!p->voice||destIndex<0)return -1;
    XAUDIO2_VOICE_DETAILS dest{};p->master->GetVoiceDetails(&dest);
    if(unsigned(destIndex)>=dest.InputChannels)return -1;
    float matrix[2*XAUDIO2_MAX_AUDIO_CHANNELS]={};
    UINT src=p->clip->fmt.nChannels;
    p->voice->GetOutputMatrix(p->master,src,dest.InputChannels,matrix);
    float total=0;for(UINT s=0;s<src;s++)total+=matrix[destIndex*src+s];
    return total;
}
typedef void (__stdcall *Endpoint)(LPCWSTR,LPCWSTR);
EXPORT HRESULT LocalOutputs(Endpoint report){
    ComPtr<IMMDeviceEnumerator> e;
    ComPtr<IMMDeviceCollection> devices;
    OK(CoCreateInstance(__uuidof(MMDeviceEnumerator),nullptr,CLSCTX_ALL,IID_PPV_ARGS(&e)));
    OK(e->EnumAudioEndpoints(eRender,DEVICE_STATE_ACTIVE,&devices));
    UINT n=0;OK(devices->GetCount(&n));
    for(UINT i=0;i<n;i++){
        ComPtr<IMMDevice> dev;
        ComPtr<IPropertyStore> props;
        LPWSTR id=nullptr;PROPVARIANT v{};
        if(SUCCEEDED(devices->Item(i,&dev))&&SUCCEEDED(dev->OpenPropertyStore(STGM_READ,&props))
            &&SUCCEEDED(props->GetValue(PKEY_Device_FriendlyName,&v))&&v.vt==VT_LPWSTR
            &&SUCCEEDED(dev->GetId(&id)))report(id,v.pwszVal);
        PropVariantClear(&v);CoTaskMemFree(id);
    }
    return S_OK;
}
EXPORT int LocalPosition(Player* p,int* playing){
    int pos=p->pos();
    if(!p->running&&p->phones&&p->phones->running)p->phones->seek(0,false);
    *playing=p->running;return pos;
}
EXPORT void LocalMix(Player* p,float level,float ratio,int keyLock){
    p->clip->strip.pitchRatio.store(keyLock?ratio:1.f);
    if(p->voice){p->voice->SetVolume(level);p->voice->SetFrequencyRatio(ratio);}
}
EXPORT void LocalClose(Player* p){delete p;}

EXPORT float LocalPeak(Player* p){return p->meter.peak.load(std::memory_order_relaxed);}
EXPORT int MonitorPosition(Player* p){return p->phones&&p->phones->running?int(p->phones->pos()):-1;}
EXPORT double TestTone(int dial,int value,int hz){
    Strip strip;
    strip.dials[dial]=value;
    Tone tone;
    float pcm[4800];
    for(int i=0;i<4800;i++)pcm[i]=float(std::sin(i*6.28318530718*hz/48000));
    tone.process(strip,pcm,4800,1,48000);
    double energy=0;
    for(int i=2400;i<4800;i++)energy+=pcm[i]*pcm[i];
    return std::sqrt(energy/1200);
}

// Diagnostic only. Feed the same speed-shifted test tone a source voice
// would supply and measure the restored frequency after the startup ramp.
EXPORT double TestPitch(float ratio,int hz){
    auto lock=std::make_unique<PitchLock>();
    float block[512*2];
    int crossings=0;
    float last=0;
    double energy=0;
    for(int i=0;i<hz*2;i+=512){
        int n=std::min(512,hz*2-i);
        for(int j=0;j<n;j++){
            block[2*j]=float(std::sin(6.28318530718*440*ratio*(i+j)/hz));
            block[2*j+1]=-block[2*j];
        }
        lock->process(block,n,2,hz,ratio,1);
        for(int j=0;j<n;j++){
            float x=block[2*j];
            if(!std::isfinite(x)||x!=-block[2*j+1])return -1;
            if(i+j>=hz){
                if(x>=0&&last<0)++crossings;
                energy+=x*x;
            }
            last=x;
        }
    }
    return energy>hz*.35?crossings:-2;
}
