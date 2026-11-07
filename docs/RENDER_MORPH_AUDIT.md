# Render and morph source audit (2026-11-06, before this change)

This audit describes executable source, not the design kits. Existing unrelated working-tree changes are retained.

## Rendering chain

1. `src/HoverHub.App/HoverHub.App.csproj`: .NET 10 Windows, `UseWPF=true`; WebView2 is a dependency for separate web content, not the capsule.
2. `App.xaml.cs:29–33`: constructs `MainWindow` and calls `Show`. `MainWindow.xaml.cs:14,81–87`: WPF Window -> WindowInteropHelper HWND -> HwndSource message hook, NOACTIVATE and TOOLWINDOW. Mouse activation returns MA_NOACTIVATE.
3. `MainWindow.xaml:1–9`: borderless, per-pixel transparent window. Shell -> opaque Surface Border -> faint highlight -> clipped inner Grid. No external shadow gutter; an external WPF blur shadow here would be clipped by the HWND/outer clip.
4. `UnifiedHud.cs:34–37`: clones Surface/Outline brushes and assigns them to ShellBorder. `App.xaml:5–16`: matte graphite palette. No native backdrop requested for this main HWND.
5. `Appearance.cs:184–195`: every shape update assigns Shell.Clip and Border.CornerRadius; after animation also creates and applies an integer-pixel round window region. `HudMorphCoordinator.cs:35`: removes that region during animation. Native region vs antialiased WPF clip can differ at fractional DPI and switches between animation and rest.
6. `AmbientDesign.cs:20–43`: SVG -> GeometryDrawing/DrawingImage, Freeze + cache. Text is WPF TextBlock with Segoe UI Variable fallback. Layout rounding and pixel snapping are enabled, but explicit text formatting/rendering policy is missing. No evidence from source alone establishes current GPU execution mode.

## Content-to-size chain

`ObserveMusicInformation` / information events -> `RefreshUnifiedHud` -> BuildHudCard/BuildMusicCard -> target rectangle -> HudMorphCoordinator.Redirect -> WPF progress clock -> one SetWindowPos per changed pixel rectangle -> SizeChanged/VisualCorner callback -> clip and content crossfade.

At the audit boundary, UnifiedHud.cs used fixed preview heights (68/76) and detail height (360 for nonmusic). Only music was measured with Measure/DesiredSize. Detail ScrollViewer's maximum was derived from the fixed target; there was no general size resolver. Music had stable width, while ordinary notices inherited the rest width regardless of content. MaxHeight and manual-layout work area initially used the primary monitor, unlike unified notices which queried the HWND's monitor.

## Competing writes / root causes

| Source entry | Actual write or work | Implication |
|---|---|---|
| HudMorphCoordinator.Redirect / Finish / ApplyBounds | HWND bounds, corner DP, brushes, whole Window.Opacity | Existing central controller can be reused, but opacity affects text/icons too. Retarget restarts normalized spring at zero speed. |
| Appearance.SetView | ShellBorder.CornerRadius immediately | Logical state briefly overrides the in-flight visual radius. |
| Appearance.StopMotion | directly assigns Width/Height | Bypasses controller and can commit a stale appearance target. |
| LayoutEditing.ApplyLayout / cancel | direct Width/Height/Left/Top | Separate size owner, primary-monitor clamping. |
| MainWindow.RestorePosition | direct Left/Top | Initialization is legitimate; loaded display changes should submit through controller. |
| MainWindow.DragHeader -> DragMove | OS moves HWND interactively | Must explicitly suspend controller and rebase after drag; already partly guarded. |
| UnifiedHud.RefreshUnifiedHud | rebuilds on unread count/metadata/detail/width/height; measures some music | Crossfade and measurement interleaved with rendering; nonmusic content was built after size chosen. |
| HudBaseTransitions / UnifiedHud.CaptureHudFrame | RenderTargetBitmap at fixed 96 DPI | Snapshot crossfades can soften on 125%/150% displays; bound snapshots to visible area and use actual DPI. |
| AppearanceSizeChanged + VisualCorner callback + Settled | repeated UpdateWindowShape | Native regions recreated at rest; clip objects should be reused, shape owned by coordinator, avoid duplicate writes. |
| PreferredLayout / WidgetNaturalHeight | stable configurable telemetry layout | Keep stable sizing; do not make every telemetry value trigger natural-width reflow. |

No custom permanent CompositionTarget.Rendering loop exists in the audited morph controller. It uses a WPF animation clock. There is still a one-second business refresh, and independent lyric/progress timers; these must not restart an unchanged morph.

Full source write search was saved to `artifacts/size-write-audit.txt`. Other windows (minimap, web media, diagnostics, pulse) have their own legitimate window properties; the single-owner requirement in this patch concerns MainWindow.

## Experiment contract

Independent RenderLab A keeps per-pixel alpha and uses one antialiased content clip. B uses a normal HWND, DWM system backdrop attributes (Mica=2, Desktop Acrylic=3), native corners and frame extension. HRESULT/readback, extended styles, theme choice, frame interval samples, process CPU/memory, idle and foreground checks are recorded. A successful DWM attribute call alone is not proof of a visible material or shadow; desktop-composited captures and explicit manual checks are required. WPF RenderTargetBitmap cannot capture a DWM backdrop.

References: [DWM backdrops](https://learn.microsoft.com/en-us/windows/win32/api/dwmapi/ne-dwmapi-dwm_systembackdrop_type), [DWM corner restrictions](https://learn.microsoft.com/en-us/windows/apps/desktop/modernize/ui/apply-rounded-corners), [WPF transparency](https://learn.microsoft.com/en-us/dotnet/api/system.windows.window.allowstransparency?view=windowsdesktop-10.0).
