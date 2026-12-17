"""Rebuild the compact 9x8 roster descriptors from labelled 6 Hz HUD frames.
From the project root: video-runtime/python.exe -I -B tests/build_slots.py output.bin
"""
import math
from pathlib import Path
import sys

import av

# Source video, index in decode.py's 6 Hz stream, raised slot, left-to-right labels.
SAMPLES = [
    ("女王个突水莲刀99e展示", 58, 4, "马斯特 黑莲 安克 水母 丽塔"),
    ("水晶洞穴-水莲", 29, 2, "丽塔 安克 水母 黑莲 马斯特"),
    ("喷子队", 50, 3, "托比 格拉维 德雷克 水桃 票索"),
    ("蝎子boss", 21, 3, "拉毗 皇冠 小红帽 海伦 马斯特"),
]


def sample(name, index):
    with av.open(str(Path("视频") / (name + ".mp4"))) as media:
        stream = media.streams.video[0]
        stream.codec_context.thread_type = "AUTO"
        due = 0
        for i, frame in enumerate(media.decode(stream)):
            if i == 0:
                start = frame.time
            ms = round((frame.time - start) * 1000)
            if ms < due:
                continue
            if index == 0:
                return frame.reformat(width=384, height=216, format="bgr24")
            due = (ms * 6 // 1000 + 1) * 1000 // 6 + 1
            index -= 1
    raise ValueError(name)


def descriptor(frame, center, top):
    plane = frame.planes[0]
    stride = plane.line_size
    data = memoryview(plane)
    values = []
    for y in range(top, top + 16, 2):
        for x in range(center - 9, center + 9, 2):
            for channel in range(3):
                pos = y * stride + 3 * x + channel
                values.append(sum(data[pos + off] for off in (0, 3, stride, stride + 3)) / 4)
    mean = sum(values) / len(values)
    mag = math.sqrt(sum((v - mean) ** 2 for v in values))
    return bytes(max(0, min(255, round(128 + 415 * (v - mean) / mag))) for v in values)


if __name__ == "__main__":
    output = bytearray()
    for title, index, raised, labels in SAMPLES:
        image = sample(title, index)
        for i, (x, role) in enumerate(zip((141, 166, 192, 218, 243), labels.split()), 1):
            encoded = role.encode("utf8")
            output.append(len(encoded))
            output.extend(encoded)
            output.extend(descriptor(image, x, 171 if i == raised else 188))
    Path(sys.argv[1]).write_bytes(output)
