# Soft UI × Fluent Minimal desktop patch — 2026-11-06

Applied the visual style directly to the existing WPF application. Shared resources now use matte graphite (#2C2E32), soft raised surfaces, restrained outlines, Segoe UI Variable and pale blue/green accents. Embedded runtime tokens and native SVG icons use the same palette. Music, notifications, game panels and settings retain their existing independent models and controls. Existing user colors are preserved except for former default palette values, migrated once to revision 2.

Collapse drift fixes: keep logical resting bounds and dock anchor separate from animated native bounds; suppress geometry-generated hover reopening until actual pointer movement; pause automatic redirects during user dragging. Layout editing updates/restores the same logical bounds.

Motion fixes: commit position and size together with one nonactivating SetWindowPos call per changed physical-pixel rectangle; skip unchanged rectangles and identical targets; keep transition ownership through the final commit. Compact measurement skips hidden expanded content. Interruptions continue from the current visual state.

Targeted verification: --ambient-kit, --motion-stability and --island passed. Includes 20 interrupted expand/collapse cycles, stable top anchor, stationary-pointer suppression, drag suppression, idle generation stability, 10 rapid track changes, five notifications and music-to-main navigation. Native snapshots checked for the shared palette. Prior module-resize check passed with the same motion implementation.

These checks do not measure game frame rate or replace interactive checks across all monitor/DPI combinations.
