// Bounded chroma analysis on a worker. Downsample and window short slices
// across the same first minute used by the browser and beat estimator.

static int musicalKey(const Clip& clip){
    constexpr int N=4096;
    constexpr double pi=3.141592653589793;
    int rate=clip.fmt.nSamplesPerSec,ch=clip.fmt.nChannels;
    int stride=std::max(1,rate/8000),span=N*stride;
    int length=std::min(int(clip.frames()),60*rate);
    if(length<rate*2)return 0;
    int windows=std::min(96,length/span);
    using C=std::complex<float>;
    std::vector<C> x(N),twiddle(N/2);
    std::vector<float> hann(N),power(N/2);
    for(int i=0;i<N;i++)hann[i]=float(.5-.5*std::cos(2*pi*i/N));
    for(int i=0;i<N/2;i++)twiddle[i]=std::polar(1.f,float(-2*pi*i/N));
    double totals[12]={};
    int used=0;
    for(int w=0;w<windows;w++){
        int start=(length-span)*w/(windows-1);
        for(int i=0;i<N;i++){
            int sum=0;
            const short* p=&clip.pcm[(start+i*stride)*ch];
            for(int k=0;k<stride*ch;k++)sum+=p[k];
            x[i]=hann[i]*sum/(32768.f*stride*ch);
        }
        for(int i=1,j=0;i<N;i++){
            int bit=N>>1;
            while(j&bit){j^=bit;bit>>=1;}
            j|=bit;
            if(i<j)std::swap(x[i],x[j]);
        }
        for(int len=2;len<=N;len*=2)
            for(int j=0;j<N;j+=len)
                for(int k=0;k<len/2;k++){
                    C a=x[j+k],b=x[j+k+len/2]*twiddle[k*(N/len)];
                    x[j+k]=a+b;x[j+k+len/2]=a-b;
                }
        double bin=double(rate)/(stride*N);
        int low=int(48/bin),high=int(1800/bin);
        float peak=0;
        for(int i=low-1;i<=high;i++){
            power[i]=std::norm(x[i]);
            peak=std::max(peak,power[i]);
        }
        if(peak<.01f)continue;
        double chroma[12]={},weight=0;
        for(int i=low;i<high;i++){
            double a=power[i-1],b=power[i],c=power[i+1];
            if(b<a||b<=c||b<peak*.003)continue;
            double hz=bin*(i+.5*(a-c)/(a+c-2*b));
            double pitch=69+12*std::log2(hz/440);
            int note=int(std::round(pitch));
            double strength=std::pow(b/peak,.38)*(1-1.6*std::abs(pitch-note));
            chroma[note%12]+=strength;weight+=strength;
        }
        if(weight>0){
            for(int i=0;i<12;i++)totals[i]+=chroma[i]/weight;
            ++used;
        }
    }
    if(used<3)return 0;
    double variance=0;
    for(double v:totals)variance+=std::pow(v/used-1./12,2);
    if(variance<.004||*std::max_element(totals,totals+12)>used*.74)return 0;
    // Triad tones carry the most weight. Normalize minor and major scores
    // separately so the brighter profile does not win by construction.
    static const double profiles[2][12]={
        {6.5,2,3.4,5.5,2.4,3.5,2,5,3.5,2.5,3.8,2.9},
        {6.5,2.2,3.5,2.3,5,4,2.4,5.3,2.4,3.6,2.3,3}
    };
    double best=-2,second=-2;
    int code=0;
    for(int mode=0;mode<2;mode++){
        double mean=0,norm=0;
        for(double v:profiles[mode])mean+=v/12;
        for(double v:profiles[mode])norm+=(v-mean)*(v-mean);
        for(int root=0;root<12;root++){
            double score=0;
            for(int i=0;i<12;i++)score+=totals[(root+i)%12]/used*(profiles[mode][i]-mean);
            score/=std::sqrt(norm*variance);
            if(score>best){
                second=best;best=score;
                code=1+12*mode+(7*(root+(mode?0:3))+7)%12;
            }else second=std::max(second,score);
        }
    }
    return best>.44&&best-second>.018?code:0;
}
