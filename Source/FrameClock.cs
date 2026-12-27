using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Valve.VR;

partial class Deck {
    // Overlay clients synchronize with IVROverlay, leaving scene frame submission to VRChat.
    sealed class FrameClock {
        readonly CVRSystem system;
        readonly CVROverlay overlays;
        readonly Stopwatch timer = Stopwatch.StartNew();
        long nextRefresh, lastWake, waits, timeouts, errors, predictions, fallbacks;
        float rate, period, photons;
        double predictionSum;
        bool hasTiming;
        uint timeoutMs;
        // When the scene's sync events arrive at a fraction of headset refresh,
        // use an absolute cadence, rather than alternating long and short frames.
        [DllImport("kernel32.dll",EntryPoint="CreateWaitableTimerExW")]
        static extern SafeWaitHandle CreateTimer(IntPtr attr, IntPtr name, uint flags, uint access);
        [DllImport("kernel32.dll")]
        static extern bool SetWaitableTimer(SafeWaitHandle h,ref long due,int repeat,IntPtr cb,IntPtr context,bool resume);
        [DllImport("kernel32.dll")]
        static extern uint WaitForSingleObject(SafeWaitHandle h,uint timeout);
        readonly SafeWaitHandle tick=CreateTimer(IntPtr.Zero,IntPtr.Zero,2,0x100002);
        long deadline,lastSubmit=-1,shortest=long.MaxValue;
        public static long Interval(float hz){return (long)Math.Ceiling(Stopwatch.Frequency/(double)hz);}
        // Enforce minimum separation even after missed sync, refresh changes
        // and long stalls. No catch-up credits and no busy waiting.
        long lastDraw=-1;
        public bool DrawSlot(out long waited){
            if(!Slot(lastDraw,out waited))return false;
            lastDraw=Stopwatch.GetTimestamp();
            return true;
        }
        public bool SubmitSlot(out long waited){return Slot(lastSubmit,out waited);}
        bool Slot(long previous,out long waited){
            long start=Stopwatch.GetTimestamp();
            long due=previous+Interval(rate);
            waited=0;
            if(previous>=0&&start<due){
                long delay=-(long)Math.Ceiling((due-start)*10000000.0/Stopwatch.Frequency);
                if(!tick.IsInvalid&&SetWaitableTimer(tick,ref delay,0,IntPtr.Zero,IntPtr.Zero,false))
                    WaitForSingleObject(tick,timeoutMs+1);
                else Thread.Sleep((int)Math.Ceiling(-delay/10000.0));
                waited=Stopwatch.GetTimestamp()-start;
                if(start+waited<due)return false;
            }
            return true;
        }
        public void Submitted(){
            long now=Stopwatch.GetTimestamp();
            if(lastSubmit>=0)shortest=Math.Min(shortest,now-lastSubmit);
            lastSubmit=now;
        }
        public double ShortestMs {get{return shortest==long.MaxValue?0:shortest*1000.0/Stopwatch.Frequency;}}
        int missed,window;
        bool timed;

        void TimedWait(){
            long step=Interval(rate);
            long now=timer.ElapsedTicks;
            deadline+=step;
            // Keep input sampling close to the next legal draw time.
            if(lastDraw>=0&&Target(rate)>=rate)
                deadline=Math.Max(deadline,now+(lastDraw+step-Stopwatch.GetTimestamp())-Stopwatch.Frequency/2000);
            if(deadline<now){deadline=now;return;}
            long delay=-(long)((deadline-now)*10000000.0/Stopwatch.Frequency);
            if(delay>=0)return;
            if(!tick.IsInvalid && SetWaitableTimer(tick,ref delay,0,IntPtr.Zero,IntPtr.Zero,false))
                WaitForSingleObject(tick,timeoutMs+2);
            else Thread.Sleep((int)Math.Ceiling(-delay/10000.0));
        }

        public FrameClock(CVRSystem vr, CVROverlay overlay) {
            system = vr;
            overlays = overlay;
            Refresh();
        }

        public float Hz { get { return rate; } }
        void Refresh() {
            nextRefresh = timer.ElapsedMilliseconds + 1000;
            ETrackedPropertyError error = 0;
            float hz = system.GetFloatTrackedDeviceProperty(0,
                ETrackedDeviceProperty.Prop_DisplayFrequency_Float, ref error);
            bool validRate = error == 0 && hz >= 30 && hz <= 360;
            // Use the conservative floor when no display frequency is available.
            rate = validRate ? hz : 30;
            displayHz=rate;
            period = 1f / rate;
            timeoutMs = (uint)Math.Ceiling(period * 1000);
            error = 0;
            float delay = system.GetFloatTrackedDeviceProperty(0,
                ETrackedDeviceProperty.Prop_SecondsFromVsyncToPhotons_Float, ref error);
            hasTiming = validRate && error == 0 && delay >= 0 && delay <= .04f;
            photons = hasTiming ? delay : 0;
        }

        public void RefreshIfDue(){
            if(timer.ElapsedMilliseconds<nextRefresh)return;
            float previous=rate;Refresh();
            if(rate!=previous)dirty=true;
        }
        public void Resume(){Refresh();deadline=timer.ElapsedTicks;}
        public void Wait() {
            if (timer.ElapsedMilliseconds >= nextRefresh) Refresh();
            if(timed){
                TimedWait();
                waits++;
                return;
            }
            EVROverlayError result = overlays.WaitFrameSync(timeoutMs);
            if (result == EVROverlayError.TimedOut) timeouts++;
            else if (result != EVROverlayError.None) errors++;

            // A timeout already consumed a frame. Avoid spinning if a driver instead
            // returns immediately with an error or a stream of duplicate signals.
            double elapsed = (timer.ElapsedTicks - lastWake) / (double)Stopwatch.Frequency;
            if (result != EVROverlayError.None || (waits > 0 && elapsed < period * .65)) {
                int remaining = (int)Math.Ceiling((period - elapsed) * 1000);
                if (remaining > 0) Thread.Sleep(remaining);
            }
            if(result!=EVROverlayError.None || (waits>0 && elapsed>1.7*period))missed++;
            if(++window>=12){
                if(missed>=4){timed=true;deadline=timer.ElapsedTicks;}
                missed=window=0;
            }
            lastWake = timer.ElapsedTicks;
            waits++;
        }

        // Call immediately before GetDeviceToAbsoluteTrackingPose. Never reuse the
        // previous vsync phase if a streaming driver loses its timing source.
        public float Prediction() {
            float phase = 0;
            ulong frame = 0;
            if (!hasTiming || !system.GetTimeSinceLastVsync(ref phase, ref frame) ||
                !(phase >= 0 && phase <= period)) {
                fallbacks++;
                return hasTiming ? Math.Min(.025f,photons+.5f*period) : 0;
            }
            float seconds = Math.Min(.035f, period - phase + photons);
            predictionSum += seconds;
            predictions++;
            return seconds;
        }

        public string Stats() {
            return string.Format(CultureInfo.InvariantCulture,
                (timed?"Timer cadence ":"Frame sync ")+"{0:0.#} Hz, {1} waits, {2} timeouts, {3} errors. Vsync prediction {4:0.0} ms, {5} timing fallbacks.",
                rate, waits, timeouts, errors, predictions == 0 ? 0 : 1000 * predictionSum / predictions, fallbacks);
        }
    }
}
