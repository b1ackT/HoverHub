"""Bake the CC0 Zuujis F15 GLB into a small, dependency-free WPF mesh resource.

This deliberately supports only this checked-in asset's static triangle primitives.
No model importer, network access or conversion runs in the application.
"""
import hashlib
import json
import pathlib
import struct

root = pathlib.Path(__file__).resolve().parents[1]
folder = root / "src/HoverHub.App/Assets/Aircraft"
raw = (folder / "f15.glb").read_bytes()
magic, version, length = struct.unpack_from("<III", raw)
assert magic == 0x46546C67 and version == 2 and length == len(raw)
size, kind = struct.unpack_from("<II", raw, 12)
assert kind == 0x4E4F534A
doc = json.loads(raw[20:20 + size])
size2, kind2 = struct.unpack_from("<II", raw, 20 + size)
assert kind2 == 0x004E4942
buffer = raw[28 + size:28 + size + size2]


def accessor(index):
    a = doc["accessors"][index]
    view = doc["bufferViews"][a["bufferView"]]
    assert not a.get("sparse") and view.get("buffer", 0) == 0
    formats = {5123: "H", 5125: "I", 5126: "f"}
    count = {"VEC3": 3, "SCALAR": 1}[a["type"]]
    fmt = "<" + formats[a["componentType"]] * count
    stride = view.get("byteStride", struct.calcsize(fmt))
    offset = view.get("byteOffset", 0) + a.get("byteOffset", 0)
    return [struct.unpack_from(fmt, buffer, offset + i * stride) for i in range(a["count"])]


# Author model: +Y up, nose -Z. Existing HoverHub avatar: +Y up, nose +Z.
# Rotate 180 degrees about Y (preserves winding), center longitudinally,
# normalize total length to the previous 2.9 scene units. Gear is omitted;
# this is an attitude avatar, not a claimed telemetry-driven gear animation.
primitives = doc["meshes"][0]["primitives"]
points = [p for prim in primitives for p in accessor(prim["attributes"]["POSITION"])]
zmin, zmax = min(p[2] for p in points), max(p[2] for p in points)
center, scale = (zmin + zmax) / 2, 2.9 / (zmax - zmin)
output = []
for prim in primitives:
    assert prim.get("mode", 4) == 4
    color = doc["materials"][prim["material"]]["name"]
    positions = [[round(-x * scale, 7), round(y * scale, 7), round(-(z - center) * scale, 7)]
                 for x, y, z in accessor(prim["attributes"]["POSITION"])]
    normals = [[round(-x, 7), round(y, 7), round(-z, 7)]
               for x, y, z in accessor(prim["attributes"]["NORMAL"])]
    indices = [i[0] for i in accessor(prim["indices"])]
    assert len(indices) % 3 == 0 and max(indices) < len(positions)
    output.append(dict(color=color, positions=positions, normals=normals, indices=indices))
(folder / "f15.mesh.json").write_text(json.dumps(output, separators=(",", ":")), encoding="utf-8")
print(f"F15: {sum(len(p['indices']) // 3 for p in output)} triangles, {len(output)} materials")
print("Original SHA256:", hashlib.sha256(raw).hexdigest())
