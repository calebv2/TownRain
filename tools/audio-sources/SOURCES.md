# Audio sources

| File | Title | Author | Source | License | Downloaded |
| --- | --- | --- | --- | --- | --- |
| `669487__xkeril__rain-on-roofs-hq.mp3` | Rain on roofs | xkeril | https://freesound.org/people/xkeril/sounds/669487/ (public HQ preview: https://cdn.freesound.org/previews/669/669487_13504080-hq.mp3) | Creative Commons 0 (http://creativecommons.org/publicdomain/zero/1.0/) | 2026-12-04 |

The author's description says: moderate/heavy rain hitting and dripping on roof tiles, recorded from a window.

`roof-rain.wav` is derived from it with:

```powershell
ffmpeg -ss 1.0 -t 26.0 -i 669487__xkeril__rain-on-roofs-hq.mp3 -ac 1 -ar 22050 -c:a pcm_s16le roof-rain.wav
```

That is 26 s of steady rain (1.0–27.0 s of the original), 16-bit mono 22050 Hz. `tools/generate_audio.py` normalizes it, crossfades it into a seamless loop and writes `build/audio/roof-rain.pcm`.
