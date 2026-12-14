"""Read the Unity 6 MDPro3 texture bundle for Import-DuelArt.ps1.

Only the named card frames and default back are candidates. No bundle path
becomes a filesystem path. With no --output this only lists matching names.
"""
import argparse
import io
import lzma
from pathlib import Path
import re
import struct
import sys

from PIL import Image


def require(valid):
    if not valid:
        raise ValueError("unsupported or truncated texture bundle")


def unpack(stream, fmt):
    return struct.unpack(fmt, stream.read(struct.calcsize(fmt)))


def cstring(stream):
    value = bytearray()
    while len(value) < 512:
        c = stream.read(1)
        require(c)
        if c == b"\0":
            return value
        value.extend(c)
    raise ValueError("invalid bundle name")


def lz4(src, expected):
    """Raw LZ4 block used for the UnityFS directory."""
    output = bytearray()
    i = 0

    def length(n):
        nonlocal i
        if n == 15:
            while True:
                extra = src[i]
                i += 1
                n += extra
                if extra != 255:
                    break
        return n

    while i < len(src):
        token = src[i]
        i += 1
        count = length(token >> 4)
        require(i + count <= len(src) and len(output) + count <= expected)
        output.extend(src[i:i + count])
        i += count
        if i == len(src):
            break
        offset, = struct.unpack_from("<H", src, i)
        i += 2
        count = length(token & 15) + 4
        require(0 < offset <= len(output) and len(output) + count <= expected)
        start = len(output) - offset
        chunk = output[start:start + count]
        output.extend((chunk * ((count + offset - 1) // offset))[:count])
    return output


def inflate(stream, packed, size, flags):
    require(0 < packed <= 256 << 20 and 0 < size <= 256 << 20)
    src = stream.read(packed)
    require(len(src) == packed)
    compression = flags & 63
    if compression == 0:
        out = src
    elif compression in (2, 3):
        out = lz4(src, size)
    elif compression == 1:
        prop, dictionary = struct.unpack_from("<BI", src)
        require(dictionary <= 64 << 20)
        params = dict(id=lzma.FILTER_LZMA1, dict_size=dictionary, lc=prop % 9,
                      lp=prop // 9 % 5, pb=prop // 45)
        decoder = lzma.LZMADecompressor(lzma.FORMAT_RAW, filters=[params])
        out = decoder.decompress(src[5:], max_length=size)
    else:
        raise ValueError("unsupported UnityFS compression")
    require(len(out) == size)
    return out


def read_bundle(path):
    with path.open("rb") as stream:
        require(cstring(stream) == b"UnityFS" and unpack(stream, ">I")[0] in (7, 8))
        cstring(stream)
        require(cstring(stream).startswith(b"6000."))
        total, packed, size, flags = unpack(stream, ">QIII")
        require(total == path.stat().st_size and size < 1 << 20)
        start = (stream.tell() + 15) & ~15
        stream.seek(total - packed if flags & 128 else start)
        index = io.BytesIO(inflate(stream, packed, size, flags))
        index.seek(16)
        count, = unpack(index, ">I")
        require(0 < count < 8192)
        blocks = [unpack(index, ">IIH") for _ in range(count)]
        require(sum(block[0] for block in blocks) <= 256 << 20)
        require(unpack(index, ">I")[0] == 2)
        files = {}
        for _ in range(2):
            offset, length, _ = unpack(index, ">QQI")
            files[bytes(cstring(index))] = (offset, length)
        if not flags & 128:
            start += packed
        stream.seek((start + 15) & ~15 if flags & 512 else start)
        blob = b"".join(inflate(stream, packed, size, mode) for size, packed, mode in blocks)
        for key, (offset, length) in files.items():
            if key + b".resS" in files:
                pos, span = files[key + b".resS"]
                require(offset + length <= pos and pos + span <= len(blob))
                return blob[offset:offset + length], memoryview(blob)[pos:pos + span]
        raise ValueError("missing streamed textures")


def textures(path):
    assets, pixels = read_bundle(path)
    # SerializedFile v22 Texture2D with an empty mip limit group name and a
    # streamed first mip. Reject Sprite records and catalog strings by checking
    # the length prefix, dimensions, format, byte count and resource pointer.
    require(struct.unpack_from(">I", assets, 8)[0] == 22)
    formats = {10: (1, "DXT1"), 12: (3, "DXT5"), 25: (7, "BC7")}
    for item in re.finditer(rb"card_frame[01][0-9]|DefaultProtector", assets):
        name = item.group()
        if item.start() < 4 or struct.unpack_from("<I", assets, item.start() - 4)[0] != len(name):
            continue
        i = item.end()
        _, w, h, length, _, fmt, mipmaps = struct.unpack_from("<7I", assets, i)
        if (w, h) != (480, 700) or fmt not in formats or mipmaps != 1:
            continue
        offset, size = struct.unpack_from("<QI", assets, i + 92)
        require(size == length == w * h // (2 if fmt == 10 else 1))
        require(offset + size <= len(pixels) and assets.startswith(b"archive:/", i + 108))
        yield name.decode("ascii"), (w, h), formats[fmt], pixels[offset:offset + size]


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("bundle", type=Path)
    parser.add_argument("mapping", nargs="+")
    parser.add_argument("--output", type=Path)
    args = parser.parse_args()
    mapping = dict(pair.split("=") for pair in args.mapping)
    for name, dimensions, codec, data in textures(args.bundle):
        key = mapping.pop(name, None)
        if key is None:
            continue
        require(re.fullmatch("[A-Za-z]+", key))
        if args.output:
            image = Image.frombytes("RGBA", dimensions, data.tobytes(), "bcn", codec)
            upright = image.transpose(Image.Transpose.FLIP_TOP_BOTTOM)
            with (args.output / (key + ".png")).open("xb") as target:
                upright.save(target, "PNG")
        print(key)


if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError, IndexError, struct.error, lzma.LZMAError) as error:
        sys.exit(str(error))
