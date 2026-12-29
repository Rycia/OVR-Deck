// A voice-local XAPO. The master and cue voices read the same controls but
// keep independent filter state and can run at different endpoint rates.
#include "KeyLock.inl"
struct Equalizer {
    std::atomic<int> dials[5]={{64},{64},{64},{64},{64}};
};
struct Strip : Equalizer {
    std::atomic<float> pitchRatio{1};
    std::atomic<unsigned> seekSerial{0};
    Equalizer buses[2];std::atomic<int> depth{0};
};
struct Tone {
    struct State { float low=0,upper=0,one=0,two=0; } state[2];
    float level[4]={1,1,1,1},cut=0,wet=0;
    float lo=0,hi=0,slew=0;
    unsigned rate=0;
    int side=0;
    bool fresh=true;
    void process(const Equalizer& controls,float* pcm,unsigned frames,unsigned channels,unsigned hz){
        if(rate!=hz){
            rate=hz;
            lo=1-std::exp(-6.2831853f*240/hz);
            hi=1-std::exp(-6.2831853f*2800/hz);
            slew=1-std::exp(-1.f/(.006f*hz));
        }
        float target[4];
        for(int i=0;i<4;i++){
            int v=controls.dials[i].load(std::memory_order_relaxed);
            target[i]=v==0?0.f:std::exp2((v-64)/(v<64?16.f:42.f));
            if(fresh)level[i]=target[i];
        }
        int filter=controls.dials[4].load(std::memory_order_relaxed)-64;
        int next=filter==0?0:filter>0?1:-1;
        float t=std::abs(filter)/(filter>0?63.f:64.f);
        float maximum=std::min(18000.f,hz*.45f);
        float freq=next>0?28.f*std::pow(std::min(10000.f,maximum)/28.f,t):maximum*std::pow(65.f/maximum,t);
        float cutoff=1-std::exp(-6.2831853f*freq/hz);
        if(fresh){side=next;wet=next?1.f:0.f;cut=cutoff;fresh=false;}
        for(unsigned i=0;i<frames;i++){
            for(int k=0;k<4;k++)level[k]+=(target[k]-level[k])*slew;
            if(side!=next&&wet<.001f){side=next;cut=cutoff;}
            wet+=((side!=0&&side==next?1.f:0.f)-wet)*slew;
            if(side==next)cut+=(cutoff-cut)*slew;
            for(unsigned c=0;c<channels;c++,pcm++){
                State& s=state[c];
                float x=*pcm;
                s.low+=lo*(x-s.low);
                s.upper+=hi*(x-s.upper);
                // Complementary bands sum to the dry signal at noon.
                float y=(s.low*level[3]+(s.upper-s.low)*level[2]+(x-s.upper)*level[1])*level[0];
                s.one+=cut*(y-s.one);
                float first=side>0?y-s.one:s.one;
                s.two+=cut*(first-s.two);
                *pcm=y+wet*((side>0?first-s.two:s.two)-y);
            }
        }
    }
};
static const XAPO_REGISTRATION_PROPERTIES stripRegistration={
    {0x96261453,0xb952,0x4153,{0xb5,0xb9,0x2e,0xf3,0x37,0x68,0x7b,0x41}},
    L"OVR Deck Channel",L"Rycia",1,0,
    XAPO_FLAG_INPLACE_REQUIRED|XAPO_FLAG_INPLACE_SUPPORTED|XAPO_FLAG_CHANNELS_MUST_MATCH|
    XAPO_FLAG_FRAMERATE_MUST_MATCH|XAPO_FLAG_BITSPERSAMPLE_MUST_MATCH|XAPO_FLAG_BUFFERCOUNT_MUST_MATCH,1,1,1,1
};
// Enabled only by the offline muted playback test.
struct PitchProbe {
    std::atomic<int> result{0};
    unsigned elapsed=0,count=0;
    float last=0;
    void measure(float* pcm,unsigned frames,unsigned channels,unsigned rate){
        if(result.load(std::memory_order_relaxed)!=-1)return;
        for(unsigned i=0;i<frames;i++){
            float x=pcm[i*channels];
            if(elapsed>=rate/10&&last<0&&x>=0)++count;
            last=x;
            if(++elapsed>=rate/10+rate/4){
                result.store(int(count*4));elapsed=count=0;return;
            }
        }
    }
};
// Pre-fader sample peak with a short release. No callbacks or locks on the audio thread.
struct LevelMeter {
    std::atomic<float> peak{0};
    void process(const float* pcm,unsigned count,float seconds){
        float value=peak.load(std::memory_order_relaxed)*std::exp(-seconds*4.f);
        for(unsigned j=0;j<count;j++)value=std::max(value,std::abs(pcm[j]));
        peak.store(value,std::memory_order_relaxed);
    }
};
class ChannelFX final:public CXAPOBase {
    Strip& controls;
    PitchProbe& probe;
    LevelMeter& meter;
    Tone tone,bus[2];
    PitchLock pitch;
    UINT32 channels=0,rate=0;
public:
    ChannelFX(Strip& s,PitchProbe& test,LevelMeter& level):CXAPOBase(&stripRegistration),controls(s),probe(test),meter(level){}
    STDMETHOD(LockForProcess)(UINT32 n,const XAPO_LOCKFORPROCESS_PARAMETERS* in,UINT32 m,const XAPO_LOCKFORPROCESS_PARAMETERS* out) override {
        if(n!=1||m!=1||in->pFormat->nChannels>2||in->pFormat->wBitsPerSample!=32)return E_INVALIDARG;
        channels=in->pFormat->nChannels;rate=in->pFormat->nSamplesPerSec;
        return CXAPOBase::LockForProcess(n,in,m,out);
    }
    STDMETHOD_(void,Reset)() override {tone=Tone{};bus[0]=bus[1]=Tone{};pitch.reset();}
    STDMETHOD_(void,Process)(UINT32,const XAPO_PROCESS_BUFFER_PARAMETERS* in,UINT32,XAPO_PROCESS_BUFFER_PARAMETERS* out,BOOL active) override {
        out->BufferFlags=in->BufferFlags;out->ValidFrameCount=in->ValidFrameCount;
        if(active&&in->BufferFlags==XAPO_BUFFER_VALID){
            auto pcm=static_cast<float*>(in->pBuffer);
            pitch.process(pcm,in->ValidFrameCount,channels,rate,controls.pitchRatio.load(),controls.seekSerial.load());
            probe.measure(pcm,in->ValidFrameCount,channels,rate);
            tone.process(controls,pcm,in->ValidFrameCount,channels,rate);
            for(int j=0,n=controls.depth.load();j<n;j++)bus[j].process(controls.buses[j],pcm,in->ValidFrameCount,channels,rate);
            meter.process(pcm,in->ValidFrameCount*channels,float(in->ValidFrameCount)/rate);
        }
    }
};
