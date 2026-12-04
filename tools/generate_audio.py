from pathlib import Path
import wave
import numpy as np
destination = Path(__file__).resolve().parent.parent / 'build' / 'audio'
destination.mkdir(parents=True, exist_ok=True)
rng=np.random.default_rng(721)
sr=22050
def smoothnoise(n,step):
    return np.interp(np.arange(n),np.arange(0,n+step,step),rng.normal(size=(n+step-1)//step+1)[:len(np.arange(0,n+step,step))])
def save(name,a,loop=False):
    if loop:
        k=sr//2
        f=np.linspace(0,1,k)
        a=a.copy();a[:k]=a[-k:]*(1-f)+a[:k]*f;a=a[:-k]
    a=a/max(abs(a))*.84
    (destination / (name+'.pcm')).write_bytes((a*32767).astype('<i2').tobytes())
n=sr*7;t=np.arange(n)/sr
h=rng.normal(size=n)
save('rain-bed',(h-np.roll(h,2)*.58+smoothnoise(n,5)*.58)*(.8+.1*np.sin(1.1*t)),True)
roof=.075*smoothnoise(n,7)
for i in range(770):
    m=rng.integers(0,n-1200);l=1100;tt=np.arange(l)/sr;freq=rng.uniform(340,930)
    roof[m:m+l]+=rng.uniform(.2,.95)*np.exp(-tt*rng.uniform(90,190))*(np.sin(2*np.pi*freq*tt)+.5*np.sin(2*np.pi*1.57*freq*tt)+.3*rng.normal(size=l))
save('roof-bed',roof,True)
roof_bed_rms=np.sqrt(np.mean(np.frombuffer((destination/'roof-bed.pcm').read_bytes(),'<i2').astype(float)**2))
def load_wav(path):
    with wave.open(str(path)) as w:
        if (w.getframerate(),w.getnchannels(),w.getsampwidth())!=(sr,1,2): raise ValueError(f'{path} must be 16-bit mono {sr} Hz')
        return np.frombuffer(w.readframes(w.getnframes()),'<i2').astype(float)
# CC0 recording of rain on roof tiles (see tools/audio-sources/SOURCES.md).
recorded=load_wav(Path(__file__).resolve().parent/'audio-sources'/'roof-rain.wav')
recorded-=recorded.mean()
k=sr//2;f=np.linspace(0,np.pi/2,k)
recorded[:k]=recorded[-k:]*np.cos(f)+recorded[:k]*np.sin(f);recorded=recorded[:-k] # equal-power crossfade for uncorrelated rain
recorded*=roof_bed_rms/np.sqrt(np.mean(recorded**2)) # same loudness as roof-bed; WeatherPlayback sets the balance
if max(abs(recorded))>32767*.98: recorded*=32767*.98/max(abs(recorded))
(destination/'roof-rain.pcm').write_bytes(np.round(recorded).astype('<i2').tobytes())
t=np.arange(sr*6)/sr; thunder=np.zeros(len(t))
for onset,f,decay in [(0,56,1.1),(.27,84,1.8),(.85,50,1.1),(1.65,42,1.3),(2.5,60,1.8)]:
    dt=np.maximum(t-onset,0); env=(1-np.exp(-dt*15))*np.exp(-dt*decay)
    thunder+=env*(smoothnoise(len(t),110)+.36*smoothnoise(len(t),38)+.21*np.sin(2*np.pi*f*dt))
save('thunder',thunder*np.clip((6-t)*2,0,1))
# Lightning effects use their own seed so the sounds above stay byte-identical.
spark=np.random.default_rng(9137)
# Hair-raising warning: static crackle that builds for about a second before a bolt hits the player.
n=int(sr*1.25);t=np.arange(n)/sr
crackle=.05*spark.normal(size=n)*np.clip(t/1.1,0,1)**2
for i in range(520):
    at=t[-1]*np.sqrt(spark.uniform())*1.05 # density rises towards the strike
    m=min(int(at*sr),n-80);l=spark.integers(12,70)
    crackle[m:m+l]+=spark.uniform(.25,1)*spark.choice([-1,1])*np.exp(-np.arange(l)/spark.uniform(3,14))*spark.normal(1,.35,size=l)
crackle+=.09*np.sin(2*np.pi*118*t)*np.clip(t/1.15,0,1)**3*(1+.5*np.sign(np.sin(2*np.pi*59*t))) # electrical hum
crackle-=np.convolve(crackle,np.ones(9)/9,'same') # keep it thin and high
save('crackle',crackle*np.clip((n-np.arange(n))/(sr*.04),0,1))
# Close strike: an instant whip-crack followed by a short tearing burst.
n=int(sr*1.6);t=np.arange(n)/sr
noise=spark.normal(size=n)
crack=noise*np.exp(-t*38)+.55*(noise-np.roll(noise,1))*np.exp(-t*90)
crack+=.6*np.convolve(spark.normal(size=n),np.ones(24)/24,'same')*np.exp(-t*5)*(1-np.exp(-t*60))
save('crack',crack*np.clip((n-np.arange(n))/(sr*.1),0,1))
