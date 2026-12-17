using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// Compare the centre banner with the same FULL BURST samples used for video.
// Only capture this larger area while the third skill is being resolved.
public sealed partial class VideoScan {
    static readonly Lazy<VideoScan> bannerTemplates=new Lazy<VideoScan>(()=>new VideoScan());
    public static bool IsFull(byte[] bgr,int width,int height,int pitch){
        var samples=new byte[32*20*3];
        int i=0;
        for(int y=0;y<20;y++)for(int x=0;x<32;x++){
            int left=x*width/32,right=(x+1)*width/32,top=y*height/20,bottom=(y+1)*height/20;
            int r=0,g=0,b=0,count=0;
            int step=Math.Max(1,width/200);
            for(int yy=top;yy<bottom;yy+=step)for(int xx=left;xx<right;xx+=step){
                int p=yy*pitch+xx*3;
                b+=bgr[p];g+=bgr[p+1];r+=bgr[p+2];count++;
            }
            samples[i++]=(byte)(r/count);samples[i++]=(byte)(g/count);samples[i++]=(byte)(b/count);
        }
        var values=Patch.Normalize(samples);
        foreach(var sample in bannerTemplates.Value.library[2])if(Dot(values,sample.Values)>.79)return true;
        return false;
    }
    public static bool CaptureFull(Rectangle client){
        double scale=Math.Min(client.Width/1920.0,client.Height/1080.0);
        int w=(int)Math.Round(800*scale),h=(int)Math.Round(500*scale);
        if(w<160||h<100)return false;
        using(var bmp=new Bitmap(w,h,PixelFormat.Format24bppRgb)){
            using(var g=Graphics.FromImage(bmp))
                g.CopyFromScreen(client.Left+(client.Width-w)/2,client.Top+(client.Height-h)/2,0,0,bmp.Size);
            var bits=bmp.LockBits(new Rectangle(Point.Empty,bmp.Size),ImageLockMode.ReadOnly,bmp.PixelFormat);
            try{
                var bytes=new byte[bits.Stride*h];Marshal.Copy(bits.Scan0,bytes,0,bytes.Length);
                return IsFull(bytes,w,h,bits.Stride);
            }finally{bmp.UnlockBits(bits);}
        }
    }
}
