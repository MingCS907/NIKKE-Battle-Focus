using System;
using System.IO;
using System.Reflection;
using System.Drawing;
using System.Drawing.Imaging;
using System.Collections.Generic;
using System.Runtime.InteropServices;

// The timer is a proportional, slanted MM:SS. Match each half separately.
// Normalized correlation removes the tint and most of the brightness changes.
public sealed class TimerReader
{
    const int W=64, H=27, Rows=21;
    class Glyph {
        public int Value;
        public float[] Weights;
        public Glyph(byte[] data,int x,int width,int value){
            Value=value;
            Weights=new float[width*Rows];
            double sum=0,sq=0;
            for(int i=0;i<Weights.Length;i++){
                int p=data[i/width*52+i%width+x];
                Weights[i]=p; sum+=p; sq+=p*p;
            }
            double mag=Math.Sqrt(sq-sum*sum/Weights.Length);
            for(int i=0;i<Weights.Length;i++)
                Weights[i]=(float)((Weights[i]-sum/Weights.Length)/mag);
        }
    }
    readonly List<Glyph> minutes=new List<Glyph>(), seconds=new List<Glyph>();
    readonly float[] pixels=new float[W*H];
    public double Quality;
    public float Peak;
    public int Previous=-1;
    public TimerReader(){
        using(var r=new BinaryReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("digits"))){
            while(r.BaseStream.Position<r.BaseStream.Length){
                int m=r.ReadByte(),s=r.ReadByte();
                byte[] data=r.ReadBytes(52*Rows);
                if(s==59 || s==51 || s==49 || s==44 || s==38 || s==11 || s==20)
                    minutes.Add(new Glyph(data,2,25,m));
                seconds.Add(new Glyph(data,28,23,s));
                // The recording starts at 02:59. Compose 03 from the seconds in 02:03.
                if(m==2 && s==3){
                    byte[] three=(byte[])data.Clone();
                    for(int y=0;y<Rows;y++){
                        int x=24-y/5;
                        Array.Copy(data,y*52+26,three,y*52+2,x-2);
                    }
                    minutes.Add(new Glyph(three,2,25,3));
                }
            }
        }
    }
    int Match(List<Glyph> bank,int x0,int width,int y0,int radius,out int row,out double best){
        int value=-1;
        row=y0;best=0;
        for(int y=y0-radius;y<=y0+radius;y++)
        for(int x=x0-4;x<=x0+4;x++){
            double sum=0,sq=0;
            for(int j=0;j<Rows;j++){
                int p=(y+j)*W+x;
                for(int k=0;k<width;k++){
                    float b=pixels[p+k];sum+=b;sq+=b*b;
                }
            }
            double mag=Math.Sqrt(Math.Max(0,sq-sum*sum/(width*Rows)));
            if(mag<7*Math.Sqrt(width*Rows)) continue;
            foreach(Glyph g in bank){
                double dot=0;
                int t=0;
                for(int j=0;j<Rows;j++){
                    int p=(y+j)*W+x;
                    for(int k=0;k<width;k++) dot+=pixels[p+k]*g.Weights[t++];
                }
                if(bank==seconds && Previous>=0 && dot>.72*mag){
                    int diff=(Previous%60-g.Value+60)%60;
                    if(diff<=1)dot+=mag*.045;
                }
                if(dot>best*mag){
                    best=dot/mag; row=y;value=g.Value;
                }
            }
        }
        return value;
    }
    // Coordinates are relative to the right edge and top of a 1080p client.
    public static Rectangle Area(Rectangle client,double scale){
        return Rectangle.FromLTRB(client.Right-(int)Math.Round(113*scale),
            client.Top+(int)Math.Round(22*scale),
            client.Right-(int)Math.Round(49*scale),client.Top+(int)Math.Round(49*scale));
    }
    public int Read(Bitmap crop){
        Quality=0;
        if(crop.Width<24||crop.Height<10)return -1;
        var data=crop.LockBits(new Rectangle(Point.Empty,crop.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        try{
            byte[] buffer=new byte[data.Stride*crop.Height];
            Marshal.Copy(data.Scan0,buffer,0,buffer.Length);
            for(int y=0;y<H;y++)for(int x=0;x<W;x++){
                double sx=Math.Max(0,(x+.5)*crop.Width/W-.5),sy=Math.Max(0,(y+.5)*crop.Height/H-.5);
                int p=(int)sy*data.Stride+(int)sx*4;
                int dx=(int)sx+1<crop.Width?4:0,dy=(int)sy+1<crop.Height?data.Stride:0;
                double a=sx-(int)sx,b=sy-(int)sy;
                pixels[y*W+x]=(float)((1-b)*((1-a)*Luma(buffer,p)+a*Luma(buffer,p+dx))+
                    b*((1-a)*Luma(buffer,p+dy)+a*Luma(buffer,p+dx+dy)));
            }
        }finally{crop.UnlockBits(data);}
        return Recognize();
    }
    public int ReadGray(byte[] gray){
        Quality=0;
        if(gray.Length!=W*H)throw new ArgumentException("Invalid clock crop");
        for(int i=0;i<gray.Length;i++)pixels[i]=gray[i];
        return Recognize();
    }
    int Recognize(){
        Peak=0;
        foreach(float p in pixels)if(p>Peak)Peak=p;
        int row,unused;double left,right;
        int m=Match(minutes,8,25,3,2,out row,out left);
        if(left<.65)return -1;
        int s=Match(seconds,34,23,row,0,out unused,out right);
        Quality=Math.Min(left,right);
        return right>=.68 && (m<3||s==0)?m*60+s:-1;
    }
    static int Luma(byte[] p,int i){return (p[i]+2*p[i+1]+p[i+2])/4;}
}

// No extrapolation. A single implausible jump cannot move the timeline.
// Reacquire after a lost HUD, a retry or changing battles.
public sealed class BattleClock {
    public int Time=-1;
    int candidate=-1,count;
    long accepted,returnStart,returnLast;
    int returnCount,returnValue,returnFirst;
    bool gapBeforeReturn;
    long loadingAt=-1000,loadingUntil=-1;
    public bool AwaitingStart {get;private set;}
    public void LoadingSample(bool match,long now){
        if(!match||Time<0){loadingAt=-1000;return;}
        if(now-loadingAt<=450){AwaitingStart=true;loadingUntil=now+30000;}
        loadingAt=now;
    }
    public bool Restarted {get;private set;}
    public bool CheckingRestart {get{return returnCount>0;}}
    // Live readings only. Never rewind a running macro on a single OCR match.
    // An early retry needs an interruption, otherwise a 1 s wobble could replay I.
    public bool ObserveAt(int value,long now,bool dim=false){
        Restarted=false;
        if(now>loadingUntil)AwaitingStart=false;
        // On a very early retry both clocks can read 02:59. Only a verified
        // loading screen permits a reset to an equal or lower value.
        if(!dim&&Time>=0&&(value>Time||AwaitingStart)&&value>=175&&value<=180){
            count=0;
            if(returnCount==0||now-returnLast>450||value>returnValue||returnValue-value>1){
                returnCount=0;returnStart=now;returnFirst=value;
                gapBeforeReturn=now-accepted>=500;
            }
            returnLast=now;returnValue=value;returnCount++;
            if(AwaitingStart){
                if(returnCount<2||now-returnStart<60)return false;
            }else{
                if(returnCount<3||now-returnStart<240)return false;
                if(returnFirst-Time<5&&!gapBeforeReturn)return false;
                if(returnFirst<180&&value==returnFirst)return false;
            }
            AwaitingStart=false;loadingAt=-1000;
            Time=value;accepted=now;returnCount=0;Restarted=true;
            return true;
        }
        returnCount=0;
        if(Time>=0&&value>Time)value=-1;
        // During cut-ins a dark 00:10 can match 01:10 for several frames.
        if(dim)value=-1;
        // During rapid sampling a single obscured frame may persist for
        // multiple polls. Never resync faster than the real battle can run.
        if(Time>=0&&value>=0&&Time-value>2+(now-accepted)/1000)value=-1;
        if(!Observe(value))return false;
        AwaitingStart=false;loadingAt=-1000;accepted=now;return true;
    }
    public bool Observe(int value){
        if(value<0){count=0;return false;}
        if(Time>=0 && (Time==value||Time-1==value)){
            Time=value;count=0;return true;
        }
        if(Time>=0 && value>Time && value<175 && value-Time<=10){count=0;return false;}
        count=(candidate==value||candidate-1==value)?count+1:1;
        candidate=value;
        if(count<(Time<0?2:3))return false;
        Time=value;count=0;return true;
    }
}
