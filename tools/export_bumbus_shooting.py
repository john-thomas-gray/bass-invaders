"""Export Bumbus's supplied Aseprite poses into tintable sprite pieces."""
import json
import hashlib
import struct
import uuid
import zlib
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
SOURCE = ROOT / "Assets/Art/Bumbus.aseprite"
OUTPUT = ROOT / "Assets/Resources/BumbusShooting"


def png(width, height, pixels):
    def chunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))
    rows = b"".join(b"\0" + bytes(pixels[y * width * 4:(y + 1) * width * 4]) for y in range(height))
    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0)) +
            chunk(b"IDAT", zlib.compress(rows)) + chunk(b"IEND", b""))


def export():
    data = SOURCE.read_bytes()
    count, width, height, depth = struct.unpack_from("<HHHH", data, 6)
    assert (width, height, depth) == (32, 32, 32) and count >= 3
    OUTPUT.mkdir(parents=True, exist_ok=True)
    template = (ROOT / "Assets/Art/BumbusBody.png.meta").read_text()
    frames = []
    outputs = {}
    cels = []
    offset = 128
    for frame in range(count):
        size, _, chunks, duration = struct.unpack_from("<IHHH", data, offset)
        layers = {}
        pos = offset + 16
        for _ in range(chunks):
            length, kind = struct.unpack_from("<IH", data, pos)
            if kind == 0x2005:
                layer, x, y, opacity, encoding = struct.unpack_from("<HhhBH", data, pos + 6)
                assert opacity == 255
                if encoding == 1:
                    layers[layer] = cels[struct.unpack_from("<H", data, pos + 22)[0]][layer]
                else:
                    w, h = struct.unpack_from("<HH", data, pos + 22)
                    raw = data[pos + 26:pos + length]
                    raw = zlib.decompress(raw) if encoding == 2 else raw
                    canvas = [(0, 0, 0, 0)] * (width * height)
                    for v in range(h):
                        for u in range(w):
                            canvas[(v + y) * width + u + x] = tuple(raw[(v * w + u) * 4:(v * w + u + 1) * 4])
                    layers[layer] = canvas
            pos += length
        cels.append(layers)
        offset += size
        if frame == 0:
            continue  # The existing resting sprites remain the neutral artwork.
        composite = [(0, 0, 0, 0)] * (width * height)
        for layer in sorted(layers):
            composite = [top if top[3] else under for under, top in zip(composite, layers[layer])]
        masks = [[] for _ in range(5)]
        for i, color in enumerate(composite):
            assert color in ((0, 0, 0, 0), (223, 223, 223, 255), (255, 255, 255, 255), (0, 0, 0, 255))
            side = 0 if i % width < width // 2 else 1
            for piece in range(5):
                solid = color[3] and (piece == 0 and color[0] == 223 or
                    piece == 1 + side and color[0] in (0, 255) or piece == 3 + side and color[0] == 0)
                masks[piece].append((255, 255, 255, 255) if solid else (0, 0, 0, 0))
        entry = {"duration": duration / 1000, "pieces": []}
        for part, mask in enumerate(masks):
            occupied = [i for i, pixel in enumerate(mask) if pixel[3]]
            x0, x1 = min(i % width for i in occupied), max(i % width for i in occupied) + 1
            y0, y1 = min(i // width for i in occupied), max(i // width for i in occupied) + 1
            name = f"Shot{frame}_{part}"
            pixels = [channel for y in range(y0, y1) for x in range(x0, x1) for channel in mask[y * width + x]]
            path = OUTPUT / (name + ".png")
            outputs[path] = png(x1 - x0, y1 - y0, pixels)
            meta = path.with_suffix(".png.meta")
            if not meta.exists():
                outputs[meta] = template.replace("e7e9d91a34a845fe91f0520930107592", uuid.uuid4().hex).encode()
            entry["pieces"].append({"name": name, "position": {"x": ((x0 + x1) / 2 - 16) / 50,
                "y": -.23 + (32 - (y0 + y1) / 2) / 50}})
        # Recombining the masks must reproduce every supplied color, including details on the pupil layer.
        for i, color in enumerate(composite):
            actual = (0, 0, 0, 255) if masks[3][i][3] or masks[4][i][3] else (
                (255, 255, 255, 255) if masks[1][i][3] or masks[2][i][3] else (
                    (223, 223, 223, 255) if masks[0][i][3] else (0, 0, 0, 0)))
            assert actual == color, (frame, i, color, actual)
        frames.append(entry)
    outputs[OUTPUT / "Frames.json"] = (json.dumps({"sourceSha256": hashlib.sha256(data).hexdigest(),
        "frames": frames}, indent=2) + "\n").encode()
    # Validate the complete source before publishing any output. Preserve unchanged asset files and identifiers.
    for path, content in outputs.items():
        if not path.exists() or path.read_bytes() != content:
            temporary = path.with_name(path.name + ".tmp")
            temporary.write_bytes(content)
            temporary.replace(path)
    print(f"Exported {len(frames)} shooting poses. Every pixel matches the Aseprite composite.")


if __name__ == "__main__":
    export()
