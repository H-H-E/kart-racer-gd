# Neon Cab performance pass

Measured on December 13, 2026 with Godot 4.6.3 Mono, a Debug C# assembly, Windows, Intel Iris Xe and OpenGL Compatibility. All rendered measurements used 1280×720, VSync disabled and dummy audio. These are local development measurements. Mobile devices and exported builds still need profiling.

## Seven stationary cabs

The same camera and shadow-casting sun render seven vehicles in isolation. The benchmark alternates source, baked, baked, source. Each pass warms up for 45 frames and measures 180. The ranges below cover four measurements per variant across two runs. System load varied considerably.

| Per frame | Modular GLB | Batched mesh |
|---|---:|---:|
| Draw calls including shadow passes | 6,860 | 490 |
| Submitted primitives | 823,100 | 808,330 |
| Render CPU time | 10.62–23.55 ms | 1.93–3.43 ms |
| GPU time | 3.89–5.52 ms | 1.96–2.98 ms |

The first bake increased primitives to 889,770. Setting the cab's LOD bias to 0.8 brought that below the source count. In the seeded gameplay capture, 99.25% of pixels matched the original exactly. About 0.21% differed by more than 10 levels in any 8-bit channel. This checks one view. Check close-ups, motion and distant transitions when changing the model.

## First gameplay pass

Each scenario ran for seven seconds after three seconds of warmup. These comparisons used the existing garage and video settings (Crown Victoria, pixelation 1). The visual comparison above used the default Neon Cab and pixelation 2. Benchmarks now isolate settings in the output directory. Fresh profiles will use game defaults.

| Scenario | Mean frame ms before → after | P95 frame ms before → after | Peak nodes before → after |
|---|---:|---:|---:|
| Solo with two rivals | 16.8 → 12.2 | 21.7 → 18.9 | 1,831 → 1,183 |
| Six rivals | 19.9 → 13.2 | 35.0 → 18.9 | 2,812 → 1,357 |
| Endless Road | 10.4 → 11.3 | 14.8 → 15.4 | 1,391 → 1,221 |

AI collisions move the camera, streamed roads vary and background load changes. Solo draws averaged 422 before and 559 after. Endless Road was slightly slower in this comparison and faster in an earlier pass. Use the stationary grid to isolate the car's cost. The city still exceeded the 16.7 ms budget for 60 FPS at the 95th percentile.

Rain and skyline traffic each upload one transform buffer per frame. Solo rain CPU time fell from 132 to 48 microseconds per call. Sharing meshes and materials within each car and skipping hidden effects cut the driving effects update from 27 to 10 microseconds per call. Both probes recorded zero managed allocations. Total managed allocation rates still depend on frame rate. Normal gameplay also avoids reserving 30,000 benchmark samples (3,120,000 bytes of payload).

## Frame pacing and distance

The new benchmark uses wall-clock intervals between main-loop updates. The earlier table used engine delta, which can hide stalls. Compare `metrics.frame_ms`, `frames_over_60hz` and `wall_fps` from the same run. The CPU and GPU viewport counters include both the 3D world and the native UI when pixelation is enabled. A 60 Hz frame has 16.67 ms. The benchmark runs uncapped to measure headroom and cannot measure display presentation timing.

The old highway was physically blocked at Z ≈ 94 m by a city wall while the HUD kept counting distance. Highway tests now report actual furthest Z and stop at game over. The play-path test drives through two stream boundaries, checks that the road and moving traffic are recycled and returns to the city. The road seed fixes the layout. AI decisions, collisions and camera views can still vary across runs.

The `visual-worst` city benchmark waits for the player and six AI drivers. Normal `endless-road` ramps up to four pursuers. The additional `endless-six` benchmark raises the pack to six in that process only and waits for the sixth spawn before warmup. Allow time for the approach and countdown.

At 2× and 3× the game draws the world on the selected pixel grid with 2× MSAA and keeps the UI at display resolution. Larger even pixel sizes use the 2× grid and quantize again in the shader. Native 1× skips both the grid and the pixel filter. The extended city horizon spans roughly 398–482 m, with a repeating stretch of roadside towers in highway mode. The expressway highlight is shaded directly on the asphalt.

The updated seven-car grid recorded 126 draws and 665,130 submitted primitives. The opaque triangles share a single shadow surface per cab, with its own nine levels of detail. The visible mesh still uses the 14 original materials. The shadow resource costs another 1.29 MiB on disk.

### Local frame intervals

These runs used the same Windows development machine as the grid. The default rows used 24 seconds of sampling after three seconds of warmup. The native rows used isolated profiles with the Crown Victoria selected, 20 seconds in the city and 18 seconds on the highway. The earlier six-rival city reference was 20.52 ms p95, 28.16 ms p99 and 88.84% on budget over 18 seconds. The old highway could not follow the same route.

| Scenario | P95 ms | P99 ms | Over 16.67 ms | Longest ms |
|---|---:|---:|---:|---:|
| Six city rivals, default | 14.59 | 17.32 | 39 / 2,564 | 32.77 |
| Endless Road, default | 5.98 | 7.35 | 2 / 5,988 | 385.95 |
| Six highway rivals, default | 6.08 | 7.29 | 10 / 5,160 | 377.02 |
| Six city rivals, native | 9.41 | 10.84 | 2 / 2,949 | 21.41 |
| Endless Road, native | 7.24 | 8.77 | 4 / 4,040 | 38.94 |

The six-pursuer CSV contains nine consecutive frames of 291–377 ms at the end of the run, nearly three seconds of poor pacing. Even a high on-time percentage can hide a visible freeze. Scene load, shader warmup and camera motion vary between runs. These observations do not establish a 60 FPS lock or a speed ranking between graphics settings. The budget script reports timings for diagnosis and enforces only the node ceiling.

The 30-second repeats below used the default profile. The six-pursuer run reached Z 990 m with all six present at the end. The long sequence of stalls did not recur. The normal highway still showed a spike near 14 seconds in several runs, including the 91.94 ms frame below. Trace that interval on target devices before claiming sustained 60 FPS.

| Repeat | P95 ms | P99 ms | Over 16.67 ms | Longest ms |
|---|---:|---:|---:|---:|
| Six city rivals | 14.64 | 16.92 | 34 / 2,944 | 61.13 |
| Endless Road | 11.11 | 13.51 | 12 / 3,524 | 91.94 |
| Six highway rivals | 11.43 | 12.71 | 11 / 3,557 | 57.27 |

## Reproduce

Use the Mono console executable as `godot` after importing the project and building the C# assembly. Run the grid separately from gameplay. Use a fresh output directory for a clean profile.

```powershell
godot --path . --rendering-driver opengl3 --disable-vsync --audio-driver Dummy --resolution 1280x720 --script res://perf/neon_cab_grid.gd
foreach ($scenario in 'visual-worst','endless-road','endless-six') {
    godot --path . --rendering-driver opengl3 --disable-vsync --audio-driver Dummy --resolution 1280x720 -- --perf-scenario=$scenario --perf-warmup=3 --perf-duration=24 --perf-output=artifacts/performance/local
    ./tools/check-perf-budget.ps1 -SummaryPath artifacts/performance/local
}
godot --headless --fixed-fps 60 --path . --script res://tests/endless_road_play_path_smoke_test.gd
```

The editable GLB remains in `assets/neon-cab`. Its 196 rigid mesh parts become one shared ArrayMesh with 14 material surfaces and generated levels of detail. Rebuild the resource after changing the source. Independently moving or breakable parts need separate meshes. The Crown Victoria keeps its own runtime model.

```powershell
godot --headless --path . --script res://tools/bake_neon_cab.gd
godot --headless --path . --script res://tests/neon_cab_model_smoke_test.gd
```

## Continuous six-rival drive

The previous straight-line trial could stall behind traffic. The new driver uses the same steering inputs as the player, changing lanes according to nearby traffic. It starts the measuring clock after the sixth rival spawns and the warmup ends. Each interval records the drawn frame count, elapsed wall time, draw and physics phases, runtime compilation, managed pauses, chunk construction, music changes and the number of live rivals on the streamed road. A temporarily stunned rival still simulates and recovers. The `wrecks` column counts these separately. A pursuer falling behind the road now rejoins in an unoccupied lane behind the camera.

During five 60-second trials the first rival wreck coincided with a 19.51–40.15 ms frame. Later collisions were typically inexpensive. Preparing the reward glyphs up front and driving the same pop, rise and fade from a single clock also prevents old callbacks from dismissing a new score. Reusing input names reduced managed allocation on the main thread from about 73 KB/s to under 4 KB/s. The second song loads in the background. Some earlier spikes occurred entirely outside chunk creation, including long draw calls. Windows thread cycles help distinguish CPU work from elapsed time, but do not identify a particular driver or scheduler wait.

For a fresh Neon trial, use a new output folder for each run. GPU timestamps are optional and omitted here to avoid synchronization overhead. The renderer still draws every frame. The strict check rejects headless or incomplete runs, missed draws, short drives, missing rivals, insufficient streaming or any frame above 1000/60 ms. This checks rendering throughput on the test PC. It cannot verify panel presentation, real audio output or other hardware.

```powershell
$out = "artifacts/performance/drive-$(Get-Date -Format yyyyMMdd-HHmmss)"
New-Item -ItemType Directory -Force "$out/profile" | Out-Null
Set-Content "$out/profile/pain_taxi_settings.cfg" -Value @('[video]','pixelation=2','look=1','scanlines=false','crt=false')
godot --path . --rendering-driver opengl3 --disable-vsync --audio-driver Dummy --resolution 1280x720 -- --perf-scenario=endless-six --perf-drive --perf-no-gpu-timestamps --perf-warmup=3 --perf-duration=60 --perf-output=$out
./tools/check-perf-budget.ps1 -SummaryPath $out -RequireEndless60
```

### Results at 1280×720 with Neon selected

These are independent 60-second runs with a fresh process and profile for each. Each had six simulated rivals throughout, 18 streamed chunks, roughly 1,457 metres of actual travel, and no intervals without a draw. The last group adds a nonblocking request to collect loading temporaries during the countdown. It leaves the collector free to run normally during play.

| Run | Frames | First wreck ms | P99 ms | Worst ms | Above 16.67 ms | Full collections |
|---|---:|---:|---:|---:|---:|---:|
| Detailed cars, original popup | 11,081 | 29.68 | 10.80 | 29.68 | 2 | 0 |
| Warmed reward A | 13,618 | 12.22 | 7.67 | 12.22 | 0 | 0 |
| Warmed reward B | 11,036 | 12.76 | 11.27 | 26.82 | 7 | 1 |
| Countdown A | 11,062 | 14.91 | 10.14 | 18.55 | 1 | 0 |
| Countdown B | 11,785 | 16.49 | 9.14 | 16.49 | 0 | 0 |
| Countdown C | 14,763 | 15.40 | 7.12 | 15.40 | 0 | 0 |

The 26.82 ms interval included a 14.06 ms managed pause. Countdown A's only late frame had 16.60 ms between the pre-draw and post-draw callbacks, with no chunk work or managed pause. A short run with no missed intervals does not rule out intermittent draw stalls. The per-frame traces and summaries are in `artifacts/performance/efficiency/lock-*`.

The rendered UI smoke test covers all four presets, native menu resolution and overlapping score rewards. Headless tests also exercised road reuse and city restoration, cab geometry, takedowns, rival wrecks and boost. The lookbook uses a fixed simulation step for comparison shots only.

## Visual checks

The four display presets can be compared on the same paused frame. The separate vehicle shots use a staging camera and fill lights. Each civilian car and the pursuit car uses one mesh surface, 692–764 triangles and two or three generated levels of detail. The mesh bake is only needed after editing the generator.

```powershell
godot --headless --path . --script res://tools/bake_highway_fleet.gd
godot --path . --rendering-driver opengl3 --audio-driver Dummy --fixed-fps 60 --resolution 1280x720 --script res://tools/highway_lookbook.gd
```

## Next measurements

1. Replay a fixed driving route on a low-end phone and an integrated GPU for several minutes. Track 95th and 99th percentile frame times, memory and sustained thermal slowdown.
2. Compare city shadow distance and the two extra headlight spotlights per rival in the same night view. Preserve nearby headlight cues and check for visible popping before changing defaults.
3. Trace cold and warm render stalls separately and correlate them with the first appearance of materials, lights and effects. Compare chunk creation and population costs in the summary against the slowest frame in the CSV.
