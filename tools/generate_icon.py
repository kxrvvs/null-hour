"""Generate the original pixel terminal icon using the Python standard library."""
import struct
import zlib
from pathlib import Path

pattern = ["110000110", "111000110", "111100110", "110110110", "110011110", "110001110", "110000110"]
size = 32
pixels = []
for y in range(size):
    row = bytearray()
    for x in range(size):
        border = (x in (1, 30) and 1 <= y <= 30) or (y in (1, 30) and 1 <= x <= 30)
        gx, gy = (x - 6) // 2, (y - 9) // 2
        lit = 6 <= x < 24 and 9 <= y < 23 and pattern[gy][gx] == "1"
        row.extend((155, 255, 175, 255) if lit or border else (0, 0, 0, 255))
    pixels.append(b"\0" + row)

def chunk(name, data):
    return struct.pack(">I", len(data)) + name + data + struct.pack(">I", zlib.crc32(name + data))

png = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", size, size, 8, 6, 0, 0, 0)) + chunk(b"IDAT", zlib.compress(b"".join(pixels))) + chunk(b"IEND", b"")
destination = Path(__file__).resolve().parents[1] / "assets" / "null-hour.ico"
destination.parent.mkdir(exist_ok=True)
destination.write_bytes(struct.pack("<HHH", 0, 1, 1) + struct.pack("<BBBBHHII", size, size, 0, 0, 1, 32, len(png), 22) + png)
