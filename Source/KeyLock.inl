// XAudio2 advances the source clock at the transport ratio. Read grains of
// that signal at the inverse ratio to recover pitch without retiming cues.
// Each voice owns its history. Both stereo channels share the same splice.
struct PitchLock {
    static constexpr int size=32768,mask=size-1;
    float history[size][2];
    long long write=0;
    double cursor=0,tail=0,step=1,tailStep=1;
    unsigned serial=0;
    int remaining=0,fade=0,overlap=0;
    float wet=0;
    void reset(){
        write=remaining=fade=0;wet=0;cursor=tail=0;step=tailStep=1;
    }
    float read(double pos,unsigned ch) const {
        long long i=static_cast<long long>(pos);
        if(pos<0||i+1>=write||i<write-size)return 0;
        float a=history[i&mask][ch];
        return a+float(pos-i)*(history[(i+1)&mask][ch]-a);
    }
    // Find the best waveform match with bounded work even at 192 kHz.
    int match(int delay,int radius,unsigned channels,unsigned rate) const {
        int best=delay,inc=std::max(1,int(rate/12000));
        double cost=1e30;
        for(int pass=0;pass<2;pass++){
            int middle=pass?best:delay,range=pass?inc:radius;
            for(int d=middle-range;d<=middle+range;d+=pass?1:inc){
                if(d<delay-radius||d>delay+radius)continue;
                double diff=0,energy=1e-9;
                for(int j=-overlap/2;j<overlap/2;j+=inc){
                    int idx=int((write-d+j)&mask);
                    for(unsigned c=0;c<channels;c++){
                        float x=read(tail+j,c),y=history[idx][c];
                        diff+=(x-y)*(x-y);energy+=x*x+y*y;
                    }
                }
                double distance=double(d-delay)/radius;
                double score=diff/energy+.003*distance*distance;
                if(score<cost){best=d;cost=score;}
            }
        }
        return best;
    }
    void process(float* pcm,unsigned frames,unsigned channels,unsigned rate,float ratio,unsigned epoch){
        if(serial!=epoch){reset();serial=epoch;}
        if(ratio==1.f&&wet==0){write=remaining=0;return;}
        int radius=int(rate*.0055),hop=int(rate*.014);
        double inverse=1./ratio;
        // Shorten grains for deep jog bends, keeping all reads behind input.
        if(inverse>2)hop=int(hop/(inverse-1));
        int blend=hop/2;
        int delay=radius+4+int(std::ceil(std::max(double(blend),(hop+blend)*(inverse-1))));
        float ramp=1.f/(rate*.005f);
        for(unsigned i=0;i<frames;i++,pcm+=channels){
            for(unsigned c=0;c<channels;c++)history[write&mask][c]=pcm[c];
            ++write;
            if(!remaining){
                if(ratio==1.f){
                    if(wet==0)continue;
                    // Fade into the unprocessed path when switched off mid-grain.
                    step=1;fade=0;remaining=int(rate*.005f)+1;
                }else if(write<delay+radius+blend+4){
                    wet=0;continue;
                }else if(wet==1&&std::abs(write-cursor-delay)<radius*.66){
                    // Keep continuous samples as long as the playheads are close.
                    step=inverse;remaining=hop;fade=0;
                }else{
                    tail=cursor;tailStep=step;step=inverse;overlap=blend;
                    int lag=delay;
                    if(wet>0&&tail+overlap/2<write-1&&delay-radius>overlap/2){
                        lag=match(delay,radius,channels,rate);
                    }
                    cursor=double(write-lag);
                    fade=wet>0?overlap:0;
                    remaining=hop;
                }
            }
            float mix=1.f-float(fade)/overlap;
            mix=mix*mix*(3-2*mix);
            wet=std::clamp(wet+(ratio==1.f?-ramp:ramp),0.f,1.f);
            for(unsigned c=0;c<channels;c++){
                float val=read(cursor,c);
                if(fade)val=mix*val+(1-mix)*read(tail,c);
                pcm[c]+=wet*(val-pcm[c]);
            }
            cursor+=step;tail+=tailStep;
            if(fade)--fade;
            --remaining;
        }
    }
};
