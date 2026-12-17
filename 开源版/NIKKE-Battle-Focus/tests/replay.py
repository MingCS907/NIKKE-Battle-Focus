"""Offline check for the original 1920 x 1080 recording. Requires PyAV and Pillow."""
from itertools import groupby
from pathlib import Path
import os
import re
import subprocess
import sys
import tempfile


ROOT = Path(__file__).resolve().parents[1]
WORK = ROOT / ".work"


def sample(video, dest):
    import av

    with av.open(str(video)) as container:
        stream = container.streams.video[0]
        stream.codec_context.thread_type = "AUTO"
        assert (stream.width, stream.height) == (1920, 1080)
        k = 0
        for i, frame in enumerate(container.decode(video=0)):
            if i != int(3.5 + k * 7.5):
                continue
            frame.to_image().crop((1780, 0, 1920, 62)).save(dest / f"{k:04d}.png")
            k += 1


def verify(crops):
    compiler = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    exe = WORK / "Replay.exe"
    subprocess.run([compiler, "/nologo", "/optimize+", f"/out:{exe}",
                    r"/resource:src\digits.bin,digits", r"src\TimerReader.cs",
                    r"tests\Replay.cs"], cwd=ROOT, check=True)
    text = (ROOT / "src/sample.txt").read_text(encoding="utf-8")
    cues = [int(m)*60+int(s) for m, s in re.findall(r"(\d+)[:：](\d\d)", text)]
    assert len(cues) == 22
    for height in (1080, 720, 1440):
        output = subprocess.check_output([exe, crops, str(height)], text=True)
        rows = [line.split() for line in output.splitlines()]
        assert len(rows) == 1813
        timeline = [t for t, _ in groupby(int(row[2]) for row in rows) if t >= 0]
        assert timeline == list(range(179, 37, -1)), timeline
        assert all(timeline.count(t) == 1 for t in cues)
        print(f"{height}p: 142 consecutive timer values, {len(cues)} cue times covered.")


if __name__ == "__main__":
    WORK.mkdir(exist_ok=True)
    path = Path(sys.argv[1]).resolve() if len(sys.argv) > 1 else ROOT / "视频" / "蝎子boss.mp4"
    if path.is_dir():
        verify(path)
    else:
        with tempfile.TemporaryDirectory(dir=WORK) as tmp:
            sample(path, Path(tmp))
            verify(Path(tmp))



