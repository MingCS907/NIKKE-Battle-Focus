using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Diagnostics;
class Replay {
    static void Main(string[] args) {
        var r=new TimerReader();
        var clock=new BattleClock();
        var watch=new Stopwatch();
        int ok=0,n=0;
        foreach(var file in Directory.GetFiles(args[0],"????.png").OrderBy(x=>x)){
            if(!Char.IsDigit(Path.GetFileName(file)[0]))continue;
            using(var image=new Bitmap(file)){
                double k=double.Parse(args[1])/1080;
                using(var frame=new Bitmap(image,(int)Math.Round(image.Width*k),(int)Math.Round(image.Height*k)))
                using(var crop=frame.Clone(TimerReader.Area(new Rectangle(Point.Empty,frame.Size),k),PixelFormat.Format32bppArgb)){
                    watch.Start();
                    r.Previous=clock.Time;int t=r.Read(crop);
                    watch.Stop();
                    bool valid=clock.Observe(t);
                    Console.WriteLine("{0} {1} {2} {3:F3} {4}",Path.GetFileNameWithoutExtension(file),t,clock.Time,r.Quality,valid);
                    if(t>=0)ok++;
                    n++;
                }
            }
        }
        Console.Error.WriteLine("{0}/{1} avg {2:F2}ms",ok,n,watch.Elapsed.TotalMilliseconds/n);
    }
}



