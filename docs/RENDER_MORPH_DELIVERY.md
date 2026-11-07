# HoverHub rendering and content-driven morph delivery

Date: 2026-11-06. Source audit: [RENDER_MORPH_AUDIT.md](RENDER_MORPH_AUDIT.md). No UI framework migration or business-engine replacement.

## Decision and measured evidence

**Keep A for the production capsule. Keep B as an independent experiment.** Both remain WPF/.NET 10/Win32. A provides arbitrary continuously interpolated capsule radii and per-pixel transparent corners. B requests real DWM system backdrop type 2 (Mica) or 3 (Desktop Acrylic), never a WPF blur substitute. On this Windows 11 build 26200 machine both calls succeeded and returned the expected values. B's native corner preference is a system hint, not an arbitrary pill-radius API; native shadow appearance also depends on frame style and system state. No architectural migration is justified by these samples.

The official API distinction and limitations are documented by Microsoft: [system backdrops](https://learn.microsoft.com/en-us/windows/win32/api/dwmapi/ne-dwmapi-dwm_systembackdrop_type), [native corner restrictions for alpha layering/window regions](https://learn.microsoft.com/en-us/windows/apps/desktop/modernize/ui/apply-rounded-corners).

Primary comparable sample set: `artifacts/render-lab/sampled-20261106-200107/` (two sequential runs per profile; source SHA manifest included). Same 420-DIP width, 125% DPI, shared controls/theme/content, finite resize bursts, 8 logical processors. A uses no blur shadow in this set. Values below are observed ranges, not a statistically controlled benchmark or game FPS.

| Window | Active CPU, normalized to 8 processors | WPF callback interval P95 | Private bytes | Idle native rectangle changes | Observed foreground activations |
|---|---:|---:|---:|---:|---:|
| A, per-pixel alpha | 7.96–9.01% | 31.69–32.23 ms | 86.05–88.26 MiB | 0 | 0 |
| B, DWM Mica | 9.20–9.92% | 31.89–32.46 ms | 73.84–74.68 MiB | 0 | 0 |
| B, DWM Acrylic | 7.81–8.94% | 32.29–34.51 ms | 74.12–74.77 MiB | 0 | 0 |

CPU covers the deliberately repeated native resize stress burst. `Rendering` callback intervals are neither GPU-present times nor a claimed 60 FPS guarantee. Other desktop apps and virtual display drivers were active. These results do not demonstrate a performance win for B. Process GPU engine CIM samples were collected successfully, but rounded to zero throughout; this is **not evidence of zero GPU cost**. DWM shared GPU work is not attributed to the lab process.

Two-second idle samples varied from 0 to 828.125 ms of process CPU despite no geometry updates; do not equate an unchanged morph counter with zero process CPU. A separate five-second idle/thread diagnostic in `artifacts/render-lab/A-idle-thread-diagnostic/` observed 0 ms CPU, zero per-thread CPU delta and no native rectangle changes. The source of short-sample outliers has not been established by ETW. No permanent high-frame-rate loop was added.

Additional evidence: dark/light desktop-composited screenshots, shadow/no-shadow prototypes, successful backdrop readback (2/3), and explicit disabled-backdrop fallback with readback 1. See `artifacts/render-lab/B-disabled-system/`, `final-A-light/`, `final-B-light/`. An API success alone does not prove that every material/shadow is visually active under all transparency, remote-display or activation settings. Screenshots use CopyFromScreen; WPF RenderTargetBitmap cannot capture the DWM backdrop.

## Implemented pipeline

`Content -> bind/layout preparation on the same HWND -> Measure/DesiredSize -> HudSizeResolver -> HudMorphCoordinator -> reveal`

- Adaptive notices select width from measured text/icon/control layout, then measure height again at that width. Preview titles/body occupy whole lines; full body and images scroll inside a bounded detail area.
- Music and fixed status templates keep stable widths. Valid progress and control-message visibility affect actual measured height. No valid timeline means no reserved progress area.
- Progressive details grow within the current monitor's work area. Resting widget templates and measured control-centre panels share the size/work-area constraint helpers. Manual dimensions remain a deliberate user preference.
- A hidden zero-sized, noninteractive measure host inherits the actual window font, language and DPI. First measurement explicitly synchronizes bindings. Music synchronizes layout-affecting VM values while preserving live bindings.
- WPF Width excludes Margin; the resolver subtracts the outer margin when assigning content width, preventing right-hand actions from escaping the window.
- Measured content is cached by a typed content/layout key, session identity, image revision, timeline validity and relevant history revision. An unchanged telemetry refresh does not remeasure or restart morphing.
- Only HudMorphCoordinator writes runtime native rectangles. Layout edit/save/cancel, stop and restore submit through it. XAML/bootstrap dimensions before coordinator construction and user-driven OS DragMove are explicit lifecycle exceptions; drag suspends morphing and rebases its anchor afterward.
- One finite WPF progress clock drives bounds/radius/colors. Spring/eased position and inherited velocity are continuous across retargets. A 60-Hz desired clock budget, one native rectangle update per changed pixel rectangle and coalesced shape updates avoid redundant work.
- Window.Opacity changes only when the user changes the global preference. Content crossfades/reveals use element opacity.
- Removed the main capsule's integer Win32 region. A single reused WPF clip protects children; Border paints the rounded background/stroke. Both are updated by the same controller callback, without a native/WPF silhouette swap at rest.
- One-physical-pixel border, Display text formatting, real-DPI transition snapshots, cached native vector icons, matte graphite and existing low-contrast surfaces retain Soft UI × Fluent Minimal. No heavy blur or external shadow was added to a main HWND with no shadow gutter. RenderLab contains a genuine guttered shadow variant; it is not a claim of native shadow on A.

## Follow-up fixes from live user feedback

- Lyric TextBlock was measured/arranged inside a narrow Grid. Its internal layout clip moved with the text, hiding the tail. It now sits on an unconstrained Canvas inside a stationary clipped viewport; only lyrics scroll, and full line width plus trailing pixel padding is preserved. Hidden lyric animations stop while unified content covers the base HUD.
- Real music notifications were rendered before their session binding was registered. Publication is now transactional: bind the media session first, then present the card. The cache also includes session identity so a placeholder cannot mask a real session with otherwise identical metadata.
- Expanded music includes an inline source selector. It invokes the existing media-priority command, controls the selected real session, retains automatic playback fallback and does not start/pause another player. Unchanged source lists are not rebuilt every polling tick. Picker popups use the existing dark WPF templates and bounded item text.

## Checks performed

Commands, from repo root after `. .\Use-HoverDotNet.ps1`:

```powershell
dotnet run --project tests/HoverHub.MorphChecks -- --isolated --content-sizing
dotnet run --project tests/HoverHub.MorphChecks --no-build -- --isolated --motion-stability
dotnet run --project tests/HoverHub.MorphChecks --no-build -- --isolated --island
dotnet run --project tests/HoverHub.MorphChecks --no-build -- --isolated --clipping
dotnet run --project tests/HoverHub.MorphChecks --no-build -- --isolated --lyrics-scroll
dotnet run --project tests/HoverHub.MorphChecks --no-build -- --isolated --ambient-kit
dotnet run --project tests/HoverHub.MorphChecks --no-build -- --isolated --widget-resize
dotnet run --project tests/HoverHub.MediaChecks
```

Coverage includes 5-character/100+ character/multiline/extreme/empty messages, bounded scroll, image notification, no fabricated progress, long/invalid music metadata, 10 rapid tracks/5 messages, continuous reverse/interruption, twenty collapse cycles, hover/pin, 80 unchanged refreshes, single HWND, source switching with two fake sessions, stable initial music target height, transparent corner pixels, no native region, physical pixel size agreement and full lyric tail visibility. No real media transport commands are used by the tests.

## Manual validation and limitations

Only one display (2752×1152 physical, 125%) was connected. Other DPI scales (100/125/150/200/300%), small work areas and negative monitor coordinates were tested as size/anchor policies, **not** physical cross-monitor moves. Check mixed-DPI drag, docking and unplug/replug on actual monitors before declaring them accepted.

No `aces` game process was running during the final environment inspection. Nonactivation hooks and owned-HWND hit testing were checked; this does not constitute an exclusive-fullscreen game focus/mouse-routing or frame-time test. In a real match compare game frame-time graphs with HUD off/on, trigger messages/music, move through transparent corners, use the picker and verify the game retains input. Use existing reduced-motion/low-performance mode if needed; do not assume the CPU burst numbers guarantee no FPS impact.

For RenderLab interactive validation (separate windows; no app settings/services):

```powershell
dotnet run --project experiments/HoverHub.RenderLab -- --mode A --no-shadow --interactive
dotnet run --project experiments/HoverHub.RenderLab -- --mode B --backdrop mica --theme system --interactive
```

The arrow toggles size, the theme button changes this prototype only, and B's material button switches native Mica/Acrylic. Use the × button to close the independent prototype. To collect process GPU samples and repeatable JSON/screenshots, run `experiments/HoverHub.RenderLab/Invoke-RenderAB.ps1 -Repeats 2`.

Real OS theme transitions, reduced transparency, remote sessions, DWM shadow quality, every physical DPI combination and game mouse-through need interactive confirmation. Unsupported DWM attributes fall back to an opaque readable surface; the fallback is reported explicitly. The production theme stays the user's chosen graphite palette and does not silently follow system theme.

## Main changed files

| Files | Purpose |
|---|---|
| `src/HoverHub.App/HudSizeResolver.cs`, `HudMeasuredContent.cs` | Measured strategies, constraints/anchors, cached content, detail layouts |
| `HudMorphCoordinator.cs`, `UnifiedHud.cs`, `UnifiedHudCommands.cs` | One size/shape owner, continuous velocity, opacity semantics, diagnostics |
| `MainWindow.xaml`, `MainWindow.xaml.cs`, `Appearance.cs`, `LayoutEditing.cs`, `HudBaseTransitions.cs` | Text rendering, shared sizing entry points, first measurement and DPI snapshots |
| `MusicCardView.xaml`, `MusicCardView.xaml.cs`, `MusicPresentation.cs`, `MediaSelection.cs`, `MediaSessionViewModel.cs`, `InformationDisplay.cs` | Stable music layout, transactional session binding, source selector, valid-progress visibility |
| `CapsuleWidgetDisplay.cs`, `CapsuleWidgetResize.cs` | Full lyric line rendering, viewport sizing, stop invisible loops |
| `RenderTesting.cs`, `tests/HoverHub.MorphChecks/Program.cs` | Isolated test access and regression cases |
| `experiments/HoverHub.RenderLab/*` | Independent A/B windows, captures, CPU/memory/focus/native diagnostics, GPU sampling script |

The full working tree contains earlier unrelated changes; they were not reset or represented as new work in this delivery.

## Live patch verification

Published app + CLI to `dist/HoverHub-content-morph-20261106/` and replaced the previous running process after backing up layout.json. The running process path was verified. The original seven modules (lyrics, cpu, memory, download, upload, node, delay) remained intact. A real external media session displayed its title, artist, cover, transport capabilities and source selector. Its expanded target remained 146.4 DIP across repeated reads, with no extra measure or geometry work during that held state. Global alpha applications remained zero. Returned to the 56-DIP resting capsule after the check. Desktop capture: `artifacts/render-lab/live-music-expanded.png`.

Live measurements supplement the isolated checks; they do not establish game FPS or full interactive acceptance. The package keeps A; the B prototypes are not used as the main HUD host.
