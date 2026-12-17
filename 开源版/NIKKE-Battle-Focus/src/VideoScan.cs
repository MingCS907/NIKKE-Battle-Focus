using System;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

public sealed class ClipFrame {
    public int Ms,At=-1,Raw=-1;
    public string Actor;
    public double Hero,Logo,Full;
    public byte[] ImageBytes;
    public float[] Face;
    public bool Fresh;
    public string Position {get{return Cue.Stamp(Ms/1000)+"."+((Ms%1000)/100);}}
    public Bitmap Picture(){
        using(var ms=new MemoryStream(ImageBytes))
        using(var b=new Bitmap(ms))return new Bitmap(b);
    }
}
public sealed class DetectedBurst {
    public int At;
    public ClipFrame Start;
    public ClipFrame[] Cuts=new ClipFrame[3];
    public string[] Names=new string[3];
    public int[] Groups=new int[3];
    public string Flag;
    public const int RoleCount=5;
    public static string Role(int id){return "角色"+id;}
    public static int RoleId(string text){
        for(int id=1;id<=RoleCount;id++)if(Role(id)==text)return id;
        return 0;
    }
}
public sealed partial class VideoScan {
    public readonly List<ClipFrame> Film=new List<ClipFrame>();
    public readonly List<DetectedBurst> Bursts=new List<DetectedBurst>();
    public bool Scorpion,Multiple;
    public string CropInfo="";
    public int Timed,Frames;
    readonly List<ClipFrame> hits=new List<ClipFrame>(),flashes=new List<ClipFrame>();
    readonly TimerReader reader=new TimerReader();
    readonly BattleClock clock=new BattleClock();
    class Patch {
        public int X,Y,W,H,Block;
        public string Name;
        public float[] Values;
        public Patch(int x,int y,int w,int h,int b){X=x;Y=y;W=w;H=h;Block=b;}
        public int Size {get{return W*H*3/(Block*Block);}}
        public float[] Extract(byte[] frame){
            byte[] v=new byte[Size];
            int index=0;
            for(int y=Y;y<Y+H;y+=Block)for(int x=X;x<X+W;x+=Block){
                int r=0,g=0,b=0;
                for(int j=y;j<y+Block;j++){
                    int q=(384*j+x)*3;
                    for(int i=0;i<Block;i++){b+=frame[q++];g+=frame[q++];r+=frame[q++];}
                }
                double n=Block*Block;
                v[index++]=(byte)Math.Round(r/n);v[index++]=(byte)Math.Round(g/n);v[index++]=(byte)Math.Round(b/n);
            }
            return Normalize(v);
        }
        public static float[] Normalize(byte[] data){
            double mean=0,sq=0;
            foreach(byte z in data){mean+=z;sq+=z*z;}
            double mag=Math.Sqrt(Math.Max(1,sq-mean*mean/data.Length));
            mean/=data.Length;
            return Array.ConvertAll(data,t=>(float)((t-mean)/mag));
        }
    }
    static readonly Patch[] zones={new Patch(100,44,96,112,4),new Patch(198,86,80,60,2),
        new Patch(112,56,160,100,5),new Patch(171,11,27,4,1),new Patch(126,8,120,96,2)};
    readonly List<Patch>[] library=zones.Select(x=>new List<Patch>()).ToArray();
    public VideoScan(){
        using(var r=new BinaryReader(typeof(VideoScan).Assembly.GetManifestResourceStream("cutins"))){
            while(r.BaseStream.Position<r.BaseStream.Length){
                int k=r.ReadByte();
                var entry=new Patch(0,0,0,0,1);
                entry.Name=Encoding.UTF8.GetString(r.ReadBytes(r.ReadByte()));
                entry.Values=Patch.Normalize(r.ReadBytes(zones[k].Size));
                library[k].Add(entry);
            }
        }
    }
    static double Dot(float[] a,float[] b){
        double sum=0;for(int i=0;i<a.Length;i++)sum+=a[i]*b[i];return sum;
    }
    double Match(int k,byte[] image,ClipFrame f){
        var vector=zones[k].Extract(image);
        double best=0;
        foreach(var p in library[k]){
            double score=Dot(vector,p.Values);
            if(score<=best)continue;
            best=score;if(k==0)f.Actor=p.Name;
        }
        if(k==0)f.Face=vector;
        return best;
    }
    static byte[] Picture(byte[] data){
        using(var b=new Bitmap(384,216,PixelFormat.Format24bppRgb))
        using(var memory=new MemoryStream()){
            var raw=b.LockBits(new Rectangle(0,0,384,216),ImageLockMode.WriteOnly,b.PixelFormat);
            try{Marshal.Copy(data,0,raw.Scan0,data.Length);}finally{b.UnlockBits(raw);}
            b.Save(memory,ImageFormat.Jpeg);return memory.ToArray();
        }
    }
    static void Fill(BinaryReader r,byte[] data){
        int n=0;
        while(n<data.Length){
            int count=r.Read(data,n,data.Length-n);
            if(count==0)throw new EndOfStreamException();
            n+=count;
        }
    }
    public void Read(Stream input,Action<int,int> progress,CancellationToken token){
        var r=new BinaryReader(input);
        long duration=r.ReadInt64();
        int fresh=-10000,last=-1000,scorpion=0;
        var image=new byte[384*216*3];var timer=new byte[64*27];
        while(true){
            token.ThrowIfCancellationRequested();
            int ms=r.ReadInt32();
            if(ms<0)break;
            Fill(r,timer);Fill(r,image);
            Frames++;
            if(Frames%6==1 && progress!=null)progress(ms,(int)Math.Min(int.MaxValue,duration));
            reader.Previous=clock.Time;
            int old=clock.Time,raw=reader.ReadGray(timer);
            bool ok=clock.Observe(raw);
            if(ok){
                if(old>=0&&clock.Time>old+10)Multiple=true;
                Timed++;fresh=ms;
            }
            var f=new ClipFrame{Ms=ms,At=ms-fresh<=1800?clock.Time:-1,Raw=raw,Fresh=ok};
            f.Full=Match(2,image,f);
            f.Logo=Match(1,image,f);
            if(Match(3,image,f)>.90)scorpion++;
            if(RingGroup(image))rings.Add(f);
            if(Match(4,image,f)>.93)arc.Add(f);
            if(f.Logo>.47 || f.At>=0)f.Hero=Match(0,image,f);
            bool cut=f.Logo>.555 || f.Hero>.87;
            bool full=f.Full>.79;
            if(!cut)f.Face=null;
            if(cut||full||ms-last>=480)f.ImageBytes=Picture(image);
            if(ms-last>=480){Film.Add(f);last=ms;if(ok)CollectStrip(image);}
            if(cut)hits.Add(f);
            if(full&&(flashes.Count==0||ms-flashes.Last().Ms>1800))flashes.Add(f);
        }
        Scorpion=scorpion>=12&&scorpion>Frames*.025;
        Group();
        AddActions(rings,"注意六处红圈");
        AddActions(arc,"注意连续判定圈");
        Actions.Sort((a,b)=>b.At.CompareTo(a.At));
    }

    // A badge remains visible for several frames. Collapse it before assigning
    // the three stages. Full Burst is a boundary, never the assumed start time.
    void Group(){
        var blocks=new List<List<ClipFrame>>();
        foreach(var f in hits){
            if(blocks.Count==0 || f.Ms-blocks.Last().Last().Ms>260)
                blocks.Add(new List<ClipFrame>());
            blocks.Last().Add(f);
        }
        var groups=blocks.Where(g=>g.Max(x=>x.Logo)>.72||g.Max(x=>x.Hero)>.78||
            g.Count(x=>x.Logo>.57)>=3||g.Any(x=>x.Hero>.61&&x.Logo>.65)).ToList();
        int previous=-1;
        foreach(var flash in flashes){
            var nearby=groups.Where(g=>g[0].Ms>previous&&flash.Ms-g[0].Ms>=0&&flash.Ms-g[0].Ms<8200).ToList();
            foreach(var g in nearby)groups.Remove(g);
            Add(nearby,flash);
            previous=flash.Ms;
        }
        // Some recordings suppress the final transition.
        while(groups.Count>0){
            var first=groups[0];
            var set=groups.TakeWhile(g=>g[0].Ms-first[0].Ms<6800).ToList();
            groups.RemoveRange(0,set.Count);
            if(set.Count>=3 && set.Count(g=>g.Max(x=>x.Logo)>.70)>=2)Add(set,null);
        }
        Bursts.Sort((a,b)=>a.Start.Ms.CompareTo(b.Start.Ms));
        NumberRoles();MapSlots();
        for(int i=1;i<Bursts.Count;i++)
            if(Bursts[i].At>=0&&Bursts[i].At>=Bursts[i-1].At && Bursts[i-1].At>=0)Multiple=true;
    }
    // Template matches and visually grouped unknowns are private identity
    // hints. Number the entire team only after sorting all detected rounds.
    void NumberRoles(){
        var ids=new Dictionary<string,int>();
        foreach(var burst in Bursts)for(int stage=0;stage<3;stage++){
            if(burst.Cuts[stage]==null)continue;
            string identity=burst.Names[stage];
            int id;
            if(!ids.TryGetValue(identity,out id)){
                if(ids.Count==DetectedBurst.RoleCount){
                    burst.Names[stage]="待确认";
                    if(burst.Flag=="")burst.Flag="核对角色";
                    continue;
                }
                id=ids.Count+1;ids.Add(identity,id);
                if(burst.Cuts[stage].Hero<.76&&burst.Flag=="")burst.Flag="核对角色";
            }
            burst.Groups[stage]=id;
        }
    }
    readonly List<List<ClipFrame>> unknown=new List<List<ClipFrame>>();
    string Identity(ClipFrame f,List<ClipFrame> group){
        if(f.Hero>=.76)return f.Actor;
        int id=unknown.FindIndex(others=>group.Any(x=>others.Any(y=>Dot(x.Face,y.Face)>.85)));
        if(id<0){id=unknown.Count;unknown.Add(group);}
        return "#"+id;
    }
    void Add(List<List<ClipFrame>> groups,ClipFrame flash){
        if(groups.Count>3)groups=groups.OrderByDescending(g=>g.Max(x=>x.Logo+Math.Max(.65,x.Hero))+.05*Math.Min(g.Count,4))
            .Take(3).OrderBy(g=>g[0].Ms).ToList();
        bool complete=groups.Count==3;
        var start=groups.Count==0?flash:groups[0][0];
        var row=new DetectedBurst{At=start.At,Start=start,Flag=""};
        // Use only a very short look-ahead when the cut-in covers the HUD.
        if(!start.Fresh){
            var valid=groups.SelectMany(g=>g).FirstOrDefault(f=>f.Fresh&&f.Ms-start.Ms<850);
            if(valid!=null)row.At=valid.At;
            row.Flag="核对起手";
        }
        for(int j=0;j<3;j++){
            if(j>=groups.Count){row.Names[j]="待确认";continue;}
            var group=groups[j];
            var best=group.OrderByDescending(f=>f.Hero+.25*f.Logo).First();
            row.Cuts[j]=best;row.Names[j]=Identity(best,group);
            if(group.Count<2 || best.Logo<.50)row.Flag="核对角色";
        }
        if(!complete)row.Flag=groups.Count==0?"仅全爆裂":"缺段·核对顺序";
        if(row.At<=0)row.Flag="核对时间";
        if(flash==null)row.Flag="未见全爆裂";
        Bursts.Add(row);
    }

    public static VideoScan Analyze(string path,Action<int,int> progress,CancellationToken token){
        string dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"video-runtime");
        string exe=Path.Combine(dir,"python.exe");
        if(!File.Exists(exe)||!File.Exists(Path.Combine(dir,"decode.py")))
            throw new IOException("请把 video-runtime 文件夹与 NIKKE战斗专注辅助.exe 放在一起。");
        var start=new ProcessStartInfo(exe,"-I -B decode.py \""+Path.GetFullPath(path)+"\""){
            WorkingDirectory=dir,UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardOutput=true,RedirectStandardError=true};
        using(var proc=Process.Start(start)){
            var errors=proc.StandardError.ReadToEndAsync();
            using(token.Register(()=>{try{if(!proc.HasExited)proc.Kill();}catch(InvalidOperationException){}})){
                var result=new VideoScan();
                try{
                    bool eof=false;
                    try{result.Read(proc.StandardOutput.BaseStream,progress,token);}catch(EndOfStreamException){eof=true;}
                    proc.WaitForExit();token.ThrowIfCancellationRequested();
                    if(eof||proc.ExitCode!=0){
                        string err=errors.Result;
                        if(err.Contains("aspect ratio"))throw new IOException("未找到稳定的 16:9 游戏画面。支持固定对称黑边，原生超宽屏、竖屏或自定义布局请改用 16:9 原始录像。");
                        if(err.Contains("too long"))throw new IOException("请先裁出单场战斗，视频最长 15 分钟。");
                        throw new IOException("无法解码视频，请检查文件是否完整、包含画面轨道，并确认 video-runtime 文件夹完整。");
                    }
                    var view=System.Text.RegularExpressions.Regex.Match(errors.Result,@"NIKKE_VIEW (\d+x\d+) -> (\d+x\d+)");
                    if(view.Success)result.CropInfo="已去黑边  "+view.Groups[1].Value+" → "+view.Groups[2].Value;
                    return result;
                }finally{if(!proc.HasExited)proc.Kill();}
            }
        }
    }
}
