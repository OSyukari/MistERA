import struct
import unittest
import zlib

from png_prompts import embed, extract


def chunk(name, payload):
    return struct.pack(">I", len(payload)) + name + payload + struct.pack(">I", zlib.crc32(name + payload))


HEADER = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", 1, 1, 8, 2, 0, 0, 0))
TEXT = chunk(b"tEXt", b"workflow\0original")
PIXELS = chunk(b"IDAT", zlib.compress(b"\0\xff\0\0")) + chunk(b"IEND", b"")
IMAGE = HEADER + TEXT + PIXELS
RECORD = {"seed": 2**63, "prompts": {"FINAL PROMPT 1": "猫\n🙂", "FINAL PROMPT 2": "a" * 75000}}


class PngPromptsTests(unittest.TestCase):
    def test_round_trip_preserves_other_chunks_and_pixels(self):
        self.assertIsNone(extract(IMAGE))
        result = embed(IMAGE, RECORD)
        self.assertTrue(result.startswith(HEADER + TEXT))
        self.assertTrue(result.endswith(PIXELS))
        self.assertEqual(extract(result), RECORD)
        updated = embed(result, {"seed": 22})
        self.assertEqual(extract(updated), {"seed": 22})
        self.assertEqual(updated.count(b"eXIf"), 1)

    def test_big_endian_preserves_description_and_nested_directory(self):
        # External ASCII at offset 38, empty EXIF subdirectory at 46.
        tiff = (b"MM\0*" + struct.pack(">IH", 8, 2)
                + struct.pack(">HHII", 270, 2, 8, 38)
                + struct.pack(">HHII", 34665, 4, 1, 46)
                + bytes(4) + b"artist!\0" + bytes(6))
        result = embed(HEADER + chunk(b"eXIf", tiff) + PIXELS, RECORD)
        self.assertEqual(extract(result), RECORD)
        start = result.index(b"eXIf") + 4
        self.assertEqual(result[start + 8:start + len(tiff)], tiff[8:])
        directory, = struct.unpack_from(">I", result, start + 4)
        self.assertEqual(result[start + directory + 2:start + directory + 26], tiff[10:34])

    def test_damaged_metadata_is_not_overwritten(self):
        for image in (b"", b"not a PNG", IMAGE[:-1], HEADER + chunk(b"eXIf", b"II*\0") + PIXELS,
                      HEADER + chunk(b"eXIf", b"MM\0*" + bytes(4)) + PIXELS,
                      embed(IMAGE, RECORD).replace(b"FINAL PROMPT", b"OTHER PROMPT")):
            self.assertIsNone(extract(image))
            with self.assertRaises(ValueError):
                embed(image, RECORD)


if __name__ == "__main__":
    unittest.main()
