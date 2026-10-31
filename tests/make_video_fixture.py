"""Generate a silent, uncompressed AVI locally; no media downloads or dependencies."""
import pathlib
import struct
import sys


def chunk(name, data):
    return name + struct.pack('<I', len(data)) + data + (b'\0' if len(data) % 2 else b'')


def listing(kind, data):
    return chunk(b'LIST', kind + data)


width, height, fps, frames = 160, 90, 10, 100
frame_size = width * height * 3
avih = struct.pack('<14I', 1_000_000 // fps, frame_size * fps, 0, 0x10,
                   frames, 0, 1, frame_size, width, height, 0, 0, 0, 0)
strh = struct.pack('<4s4sIHH8I4h', b'vids', b'DIB ', 0, 0, 0, 0, 1,
                   fps, 0, frames, frame_size, 0xFFFFFFFF, 0, 0, 0, width, height)
strf = struct.pack('<IiiHHIIiiII', 40, width, height, 1, 24, 0, frame_size, 0, 0, 0, 0)
header = listing(b'hdrl', chunk(b'avih', avih) + listing(b'strl', chunk(b'strh', strh) + chunk(b'strf', strf)))
movie, index, offset = [], [], 4
for i in range(frames):
    # Moving green stripe on a dark blue background, stored bottom up.
    pixels = bytearray()
    for y in range(height):
        for x in range(width):
            pixels.extend((90, 220, 65) if abs(x - (i * 3 % width)) < 8 else (38, 22, 14))
    frame = chunk(b'00db', bytes(pixels))
    movie.append(frame)
    index.append(struct.pack('<4sIII', b'00db', 0x10, offset, len(pixels)))
    offset += len(frame)
body = b'AVI ' + header + listing(b'movi', b''.join(movie)) + chunk(b'idx1', b''.join(index))
path = pathlib.Path(sys.argv[1])
path.parent.mkdir(parents=True, exist_ok=True)
path.write_bytes(chunk(b'RIFF', body))
print(path.resolve())
