"""Store the exact render record in a PNG eXIf chunk without decoding pixels."""
import json
import struct
import zlib


_PNG = b"\x89PNG\r\n\x1a\n"
_DESCRIPTION = 0x010E
_PRIVATE = 0xFDD1  # Leave an existing artist's ImageDescription intact.
_KEY = "MistEra.ImageGenerator"


def _locate(data):
    """Return the eXIf extent, or an insertion point before the first IDAT."""
    if not data.startswith(_PNG):
        raise ValueError("Expected a PNG image")
    pos = len(_PNG)
    exif = first_image = None
    while pos + 12 <= len(data):
        size, kind = struct.unpack_from(">I4s", data, pos)
        end = pos + 12 + size
        if end > len(data) or (pos == len(_PNG) and (kind != b"IHDR" or size != 13)):
            raise ValueError("Invalid PNG chunk")
        if kind == b"eXIf":
            if exif or zlib.crc32(data[pos + 4:end - 4]) != struct.unpack_from(">I", data, end - 4)[0]:
                raise ValueError("Duplicate or damaged PNG EXIF")
            exif = (pos, end, data[pos + 8:end - 4])
        elif kind == b"IDAT" and first_image is None:
            first_image = pos
        elif kind == b"IEND":
            if first_image is None or size:
                raise ValueError("Invalid PNG image")
            return exif or (first_image, first_image, None)
        pos = end
    raise ValueError("Incomplete PNG image")


def _directory(tiff):
    order = {b"II*\0": "<", b"MM\0*": ">"}.get(tiff[:4])
    if not order or len(tiff) < 8:
        raise ValueError("Invalid EXIF header")
    start, = struct.unpack_from(order + "I", tiff, 4)
    if start < 8 or start + 2 > len(tiff):
        raise ValueError("Invalid EXIF directory offset")
    count, = struct.unpack_from(order + "H", tiff, start)
    end = start + 2 + count * 12
    if end + 4 > len(tiff):
        raise ValueError("Truncated EXIF directory")
    entries = {}
    for pos in range(start + 2, end, 12):
        tag, = struct.unpack_from(order + "H", tiff, pos)
        if tag in entries:
            raise ValueError("Duplicate EXIF tag")
        entries[tag] = tiff[pos:pos + 12]
    return order, entries, tiff[end:end + 4]


def _record(tiff, order, entry):
    _, kind, size, offset = struct.unpack(order + "HHII", entry)
    if kind != 2 or size <= 4 or offset + size > len(tiff):
        return None
    raw = tiff[offset:offset + size]
    if not raw.startswith(b'{"MistEra.ImageGenerator":'):
        return None
    value = json.loads(raw.rstrip(b"\0").decode("ascii"))
    return value[_KEY] if isinstance(value, dict) and isinstance(value.get(_KEY), dict) else None


def extract(data: bytes):
    """Return None for legacy images and damaged or unrelated metadata."""
    try:
        _, _, tiff = _locate(data)
        if tiff is not None:
            order, entries, _ = _directory(tiff)
            for tag in (_DESCRIPTION, _PRIVATE):
                if tag in entries:
                    record = _record(tiff, order, entries[tag])
                    if record is not None:
                        return record
    except (ValueError, RecursionError):
        pass
    return None


def embed(data: bytes, record: dict) -> bytes:
    """Write ASCII JSON with escaped Unicode as required by ImageDescription."""
    start, end, tiff = _locate(data)
    if tiff is None:
        tiff, order, entries, following = b"II*\0\0\0\0\0", "<", {}, bytes(4)
    else:
        order, entries, following = _directory(tiff)
    for tag in (_DESCRIPTION, _PRIVATE):
        if tag not in entries or _record(tiff, order, entries[tag]) is not None:
            break
    else:
        raise ValueError("No available EXIF field for prompts")
    # Append a replacement primary directory. Keeping all old offsets intact
    # preserves out-of-line values, nested EXIF/GPS directories and thumbnails.
    payload = json.dumps({_KEY: record}, ensure_ascii=True, allow_nan=False).encode("ascii") + b"\0"
    tiff += bytes(len(tiff) % 2)
    offset = len(tiff)
    count = len(entries) + int(tag not in entries)
    if count > 65535:
        raise ValueError("EXIF directory is full")
    entries[tag] = struct.pack(order + "HHII", tag, 2, len(payload), offset + 6 + 12 * count)
    tiff = (tiff[:4] + struct.pack(order + "I", offset) + tiff[8:] + struct.pack(order + "H", count)
            + b"".join(entries[key] for key in sorted(entries)) + following + payload)
    chunk = b"eXIf" + tiff
    return (data[:start] + struct.pack(">I", len(tiff)) + chunk
            + struct.pack(">I", zlib.crc32(chunk)) + data[end:])
