"""Synthetic layout regression tests, no game files or screen capture."""
from pathlib import Path
import io
import runpy
import struct
import tempfile
import unittest

import av


root = Path(__file__).resolve().parents[1]
decoder = runpy.run_path(str(root / "src" / "decode.py"))


def recording(path, width, height, rect, intro=False):
    with av.open(str(path), "w") as media:
        track = media.add_stream("ffv1", rate=6)
        codec = track.codec_context
        codec.width, codec.height, codec.pix_fmt = width, height, "yuv420p"
        for i in range(60 if intro else 24):
            x, y, w, h = rect if not intro or i < 14 else (0, 0, width, height)
            frame = av.VideoFrame(width, height, "yuv420p")
            for p in frame.planes[1:]:
                p.update(bytes([128]) * p.buffer_size)
            plane = frame.planes[0]
            pixels = memoryview(plane)
            pixels[:] = bytes([16]) * len(pixels)
            for row in range(y, y+h):
                start = row * plane.line_size + x
                pixels[start:start+w] = bytes([144]) * w
            frame.pts = i
            media.mux(track.encode(frame))
        media.mux(track.encode())


class LayoutTests(unittest.TestCase):
    def test_layouts(self):
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp) / "sample.mkv"
            for width, height, x, y in [(640, 360, 0, 0), (640, 400, 0, 20),
                                         (840, 360, 100, 0), (800, 448, 80, 44)]:
                with self.subTest(width=width, height=height):
                    rect = (x, y, 640, 360)
                    recording(path, width, height, rect)
                    self.assertEqual(decoder["viewport"](str(path)), rect if x or y else None)
                    out = io.BytesIO()
                    decoder["decode"](str(path), out)
                    data = out.getvalue()
                    self.assertEqual(struct.unpack_from("<i", data, 8)[0], 0)
                    self.assertGreater(min(data[12:12+64*27]), 80)
                    self.assertEqual(data[-4:], b"\xff"*4)

    def test_reject_unverified_crops(self):
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp) / "sample.mkv"
            for rect in [(0, 0, 840, 360), (20, 0, 640, 360), (0, 0, 0, 0)]:
                recording(path, 840, 360, rect)
                with self.assertRaisesRegex(ValueError, "aspect ratio"):
                    decoder["viewport"](str(path))
            recording(path, 800, 448, (80, 44, 640, 360), intro=True)
            self.assertIsNone(decoder["viewport"](str(path)))


if __name__ == "__main__":
    unittest.main()

