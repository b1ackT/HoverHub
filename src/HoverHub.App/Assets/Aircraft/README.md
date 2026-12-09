# F-15 avatar

- Author / source: Zuujis, https://github.com/zuujis-cc0/free-game-assets-aircraft
- Pinned upstream commit: `89c8edd14966e587d7dc1fbec628eabcf2a43092`
- Original file: `models/f15/f15.glb` (preserved here without modification)
- Download: https://raw.githubusercontent.com/zuujis-cc0/free-game-assets-aircraft/89c8edd14966e587d7dc1fbec628eabcf2a43092/models/f15/f15.glb
- License: CC0 1.0 Universal; original legal text is in `LICENSE.txt`.
- Downloaded: 2026-12-09 (Hong Kong date).
- Original SHA256: `558d4148401a43a53e6ee2c7fb6ea213f6abb865bf0249940c1e3d8d87c9f24a`

The runtime embeds `f15.mesh.json`, generated reproducibly with
`python tools/convert_f15.py`. This contains 1,176 triangles in five material
groups. The conversion keeps the airframe and omits the separate static gear
mesh. It rotates the original 180 degrees about Y to match HoverHub's existing
+Z avatar nose convention, centers longitudinally and normalizes length to 2.9
scene units. Material colors and normals are retained; WPF uses diffuse shading
rather than glTF PBR. There are no textures or runtime download/import dependencies.

This is a low-poly F-15 visual avatar, not a dimensional aircraft simulation.
Both the independent attitude view and landing route view use the same frozen
mesh template, with independent instance transforms. Animation and navigation
remain driven by the existing read-only telemetry interfaces. Geometry is not
regenerated per telemetry update. The avatar is not automatically selected by
the currently flown vehicle, and gear movement is not represented.
