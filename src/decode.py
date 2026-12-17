"""Read a local recording, streaming presentation times, timer crops and previews."""
import struct
import sys
import av


def borders(frame):
    # Measure all four edges on the luma plane. A dark transition or a
    # partially lit loading screen is not enough to establish a viewport.
    if frame.format.name not in ("yuv420p", "yuvj420p", "nv12", "gray"):
        frame = frame.reformat(format="gray")
    w, h = frame.width, frame.height
    plane = frame.planes[0]
    pixels, pitch = memoryview(plane), plane.line_size
    if pitch <= 0:
        return None
    xs = [w * i // 20 for i in range(2, 19)]
    ys = [h * i // 20 * pitch for i in range(2, 19)]
    if sum(pixels[x+y] > 48 for x in xs for y in ys) < 20:
        return None

    def edge(start, step, offsets, length):
        for n in range(length // 3):
            if sum(pixels[start+p] > 27 for p in offsets) >= 2:
                return n
            start += step
        return length

    return (edge(0, 1, ys, w), edge(w-1, -1, ys, w),
            edge(0, pitch, xs, h), edge((h-1)*pitch, -pitch, xs, h))


def viewport(path):
    # Probe independently so the decoder never drops the first burst or
    # buffers a sequence of full-sized 4K frames. Leave normal recordings alone.
    with av.open(path, options={"protocol_whitelist": "file"}) as media:
        if not media.streams.video:
            raise ValueError("no video track")
        stream = media.streams.video[0]
        w, h = stream.codec_context.width, stream.codec_context.height
        normal = 1.71 <= w / max(h, 1) <= 1.84
        samples = []
        for i, frame in enumerate(media.decode(stream)):
            if i > 90:
                break
            if i % 6:
                continue
            edges = borders(frame)
            if edges is None:
                continue
            if normal and max(edges) < 4:
                return None
            samples.append(edges)
            if len(samples) == 6:
                break
        # A bordered title card can precede an unbordered battle. Check two
        # later keyframes before applying one crop to the whole recording.
        if (media.duration or 0) > 6000000:
            for fraction in (1/3, 2/3):
                try:
                    media.seek((media.start_time or 0) + int(media.duration * fraction))
                    for i, frame in enumerate(media.decode(stream)):
                        edges = borders(frame)
                        if edges is not None:
                            samples.append(edges)
                            break
                        if i >= 4:
                            break
                except (av.FFmpegError, OSError):
                    break  # Some local containers have no seek index.
        if len(samples) >= 3:
            left, right, top, bottom = (min(side) for side in zip(*samples))
            # Even offsets preserve chroma alignment. Reject asymmetric
            # layouts and crops that would trim a native widescreen HUD.
            x, y = min(left, right) & ~1, min(top, bottom) & ~1
            if x < 4:
                x = 0
            if y < 4:
                y = 0
            cw, ch = w - 2*x, h - 2*y
            if (max(x, y) >= 4 and cw >= 320 and ch >= 180
                    and abs(left-right) <= 4 and abs(top-bottom) <= 4
                    and abs(cw/ch - 16/9) < .018
                    and sum(max(abs(a-b) for a, b in zip(row, (x,x,y,y))) <= 4
                            for row in samples) >= 3):
                return x, y, cw, ch
        if not normal:
            raise ValueError("aspect ratio")
        return None


def decode(path, out):
    # Only local media containers, no playlists or external network protocols.
    crop = viewport(path)
    graph = None
    with av.open(path, options={"protocol_whitelist": "file"}) as media:
        if not media.streams.video:
            raise ValueError("no video track")
        stream = media.streams.video[0]
        stream.codec_context.thread_type = "AUTO"
        duration = int((media.duration or 0) / 1000)
        out.write(struct.pack("<q", duration))
        start = None
        due = 0
        for i, frame in enumerate(media.decode(stream)):
            pts = frame.time if frame.time is not None else i / float(stream.average_rate or 30)
            if start is None:
                start = pts
            ms = round((pts - start) * 1000)
            if ms < due:
                continue
            due = (ms * 6 // 1000 + 1) * 1000 // 6 + 1
            if ms > 900000:
                raise ValueError("too long")
            if crop:
                x, y, w, h = crop
                if (frame.width, frame.height) != (w+2*x, h+2*y):
                    raise ValueError("aspect ratio")
                if graph is None:
                    graph = av.filter.Graph()
                    source = graph.add_buffer(template=frame)
                    region = graph.add("crop", f"{w}:{h}:{x}:{y}")
                    source.link_to(region)
                    region.link_to(graph.add("buffersink"))
                    graph.configure()
                    print(f"NIKKE_VIEW {frame.width}x{frame.height} -> {w}x{h}", file=sys.stderr)
                graph.push(frame)
                frame = graph.pull()
            out.write(struct.pack("<i", ms))
            full = frame
            if (frame.width, frame.height) != (1920, 1080) or frame.format.name not in ("yuv420p","yuvj420p"):
                full = frame.reformat(width=1920, height=1080, format="gray")
            plane = full.planes[0]
            view = memoryview(plane)
            for y in range(22,49):
                offset = y * plane.line_size + 1807
                out.write(view[offset:offset+64])
            small = frame.reformat(width=384, height=216, format="bgr24")
            pixels = small.planes[0]
            view = memoryview(pixels)
            if pixels.line_size == 1152:
                out.write(view[:1152*216])
            else:
                for y in range(216):
                    out.write(view[y*pixels.line_size:y*pixels.line_size+1152])
        out.write(struct.pack("<i", -1))


if __name__ == "__main__":
    try:
        if len(sys.argv) == 3:
            with open(sys.argv[2], "wb") as output:
                decode(sys.argv[1], output)
        else:
            decode(sys.argv[1], sys.stdout.buffer)
    except BrokenPipeError:
        pass


