"""Create local test crops at ~30 Hz for the 1080p recordings. No screenshots or input."""
from pathlib import Path
import struct
import av

Path('.work').mkdir(exist_ok=True)
for name in ['喷子队','女王个突水莲刀99e展示','蝎子boss','水晶洞穴-水莲刀-实战','重开示例','bug待解决']:
    if name in ('重开示例','bug待解决') and not Path('视频', name+'.mp4').exists():
        continue
    with av.open('视频/'+name+'.mp4') as v, open('.work/'+name+'.frames','wb') as output:
        stream = v.streams.video[0]
        stream.codec_context.thread_type = 'AUTO'
        assert stream.codec_context.height == 1080
        # Keep every frame of the short red flash on the stage I icon.
        step = 1 if name == 'bug待解决' else max(1, round(float(stream.average_rate)/30))
        for i, frame in enumerate(v.decode(video=0)):
            if i % step:
                continue
            im = frame.reformat(format='bgra')
            plane = im.planes[0]
            data = memoryview(plane)
            output.write(struct.pack('<i',round(frame.time*1000)))
            regions = [(113,22,64,27),(190,398,160,140)]
            if name == '重开示例':
                regions = [(113,22,64,27),(im.width,987,im.width,29)]
            for x,y,w,h in regions:
                offset = (im.width-x)*4
                for row in range(y,y+h):
                    start = row*plane.line_size+offset
                    output.write(data[start:start+w*4])
            if name == '重开示例':
                continue
            # Keep the central FULL BURST banner as well as the badge.
            small = frame.reformat(width=384,height=216,format='bgr24')
            plane = small.planes[0]
            data = memoryview(plane)
            for y in range(56,156):
                start=y*plane.line_size+112*3
                output.write(data[start:start+160*3])
        print(name, 'done', flush=True)
