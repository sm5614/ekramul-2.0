# Test plan (manual, hardware-dependent) – nothing here has been run yet

Mark a line only after you have actually done it.

## Playback
- [ ] Open MP4, MKV, AVI, MOV, WMV, WebM, FLV, MPG, TS, VOB sample files (Ctrl+O and drag-and-drop)
- [ ] Play, pause, stop, resume; Space toggles
- [ ] Left/Right = 10 s; Shift+Left/Right = 30 s; Home/End; click and drag the timeline (UI stays responsive)
- [ ] Up/Down = 5 %, Ctrl+Up/Down = 10 %, M mutes, mouse wheel changes volume, HUD shows percentage
- [ ] [ ] 0 change speed through 0.25×–2.0×; button cycles the same list
- [ ] Aspect cycle, rotate, loop (L), A-B repeat (A, A, A), next frame (.), screenshot (Ctrl+S, PNG and JPG, overwrite prompt)
## Subtitles / audio
- [ ] Same-name .srt next to the video loads automatically; Load file…; V, O, G, H
- [ ] File with two audio tracks: switch track; audio delay ± 50 ms
## Interface
- [ ] Resize, maximize, restore; fullscreen on each monitor; Esc exits; keys work in fullscreen
- [ ] Controls hide after ~2.5 s while playing, stay while paused, cursor hides in fullscreen
- [ ] Dark / Light / Windows theme; relaunch keeps the choice; 125 %, 150 %, 200 % display scaling
- [ ] Windows "Show animations" off → no animation
## Errors
- [ ] Text file renamed to .mp4, truncated video, deleted file, file locked by another program: friendly message, no crash
- [ ] Open/close 50 times; close the window during playback (process exits fully)
## Performance (record numbers, do not guess)
Use Task Manager (Details tab, GPU engine column) with 720p, 1080p, 1440p, 4K files:
startup time to window, idle RAM, RAM during playback, CPU %, GPU decode (Video Decode engine) with hardware acceleration on vs off, 2-hour soak.
