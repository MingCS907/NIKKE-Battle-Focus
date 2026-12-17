using System;
using System.Linq;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.IO;
using System.Text;
using System.Collections.Generic;

// No Windows keyboard APIs are called. Replays only the recorded pixels.
class BurstReplay {
    // The clip ends during the second intro, before another countdown appears.
    static void Retry(string file,int step){
        var reader=new TimerReader();
        var clock=new BattleClock();
        int frames=0,loads=0,restarts=0,lastScan=-200;
        using(var f=new BinaryReader(File.OpenRead(file)))
        using(var band=new Bitmap(1920,29,PixelFormat.Format32bppArgb)){
            while(f.BaseStream.Position<f.BaseStream.Length){
                int now=f.ReadInt32();
                byte[] timer=f.ReadBytes(64*27*4);
                byte[] pixels=f.ReadBytes(1920*29*4);
                if(frames++%step!=0)continue;
                var gray=new byte[64*27];
                for(int i=0;i<gray.Length;i++)gray[i]=(byte)((timer[i*4]+2*timer[i*4+1]+timer[i*4+2])/4);
                reader.Previous=clock.Time;
                int v=reader.ReadGray(gray);
                bool dim=reader.Peak<95;
                if((dim||v<0)&&clock.Time>0&&now-lastScan>=125){
                    var bits=band.LockBits(new Rectangle(Point.Empty,band.Size),ImageLockMode.WriteOnly,band.PixelFormat);
                    try{Marshal.Copy(pixels,0,bits.Scan0,pixels.Length);}finally{band.UnlockBits(bits);}
                    bool pending=clock.AwaitingStart;
                    clock.LoadingSample(Game.LoadingBar(band),now);
                    if(!pending&&clock.AwaitingStart){loads++;Console.WriteLine("Loading at "+now);}
                    lastScan=now;
                }
                clock.ObserveAt(v,now,dim);
                if(clock.Restarted){
                    if(now<14900||now>15490||clock.Time!=179)throw new Exception("Unexpected restart at "+now);
                    restarts++;Console.WriteLine("Restart at "+now+" ms, remaining "+clock.Time);
                }
            }
        }
        if(loads!=2||restarts!=1||!clock.AwaitingStart)throw new Exception("Retry detection failed "+loads+"/"+restarts);
    }
    // At 31.9 s the warning tint turns I yellow. The failed recording
    // never reaches II, so assert stage and retry timing, not a fake success.
    static void WarningFlash(string file){
        var p=new Plan();
        p.Burst.Add(new Cue{At=139,Keys="QWE"});
        var reader=new TimerReader();
        var clock=new BattleClock();
        var runs=new List<BurstMacro>();
        var strides=new List<int>();
        var offsets=new List<int>();
        for(int step=1;step<=4;step++)for(int offset=0;offset<step;offset++){
            runs.Add(new BurstMacro(p));strides.Add(step);offsets.Add(offset);
        }
        int[] readyTap=new int[runs.Count];
        int n=0,changed=0;
        using(var f=new BinaryReader(File.OpenRead(file))){
            while(f.BaseStream.Position<f.BaseStream.Length){
                int now=f.ReadInt32();
                if(now<30000){f.BaseStream.Position+=64*27*4+160*140*4+160*100*3;continue;}
                var timer=f.ReadBytes(64*27*4);
                var raw=f.ReadBytes(160*140*4);
                f.BaseStream.Position+=160*100*3;
                var gray=new byte[64*27];
                for(int i=0;i<gray.Length;i++)gray[i]=(byte)((timer[i*4]+2*timer[i*4+1]+timer[i*4+2])/4);
                reader.Previous=clock.Time;
                int v=reader.ReadGray(gray),old=clock.Time;
                bool ok=clock.ObserveAt(v,now,reader.Peak<95);
                if(clock.Time!=old)changed=now;
                var signal=BurstReader.Read(raw,160,140);
                for(int i=0;i<runs.Count;i++){
                    var m=runs[i];
                    if(n%strides[i]!=offsets[i]||!m.Near(clock.Time))continue;
                    char key=m.Sample(clock.Time,ok,v<clock.Time,reader.Peak<95,now-changed>1900,signal,now);
                    if(m.Phase>1||key!=0&&key!='Q')throw new Exception("False II on tinted I at "+now);
                    if(key=='Q'&&now>=32135&&readyTap[i]==0)readyTap[i]=now;
                }
                n++;
            }
        }
        if(readyTap.Any(t=>t==0||t>32300))throw new Exception("No I retry after cooldown");
        Console.WriteLine("PASS tinted I, "+runs.Count+" sample schedules, first ready tap "+readyTap.Min()+".."+readyTap.Max()+" ms");
    }
    static void Main(){
        foreach(string file in Directory.GetFiles(".work","*.frames")){
            var name=Path.GetFileNameWithoutExtension(file);
            if(name=="重开示例"){Retry(file,1);Retry(file,4);continue;}
            if(name=="bug待解决"){WarningFlash(file);continue;}
            bool actual=name=="水晶洞穴-水莲刀-实战";
            var p=actual?ShareCode.Decode("水晶洞穴-水莲刀-N2BA6yeUVEU0REBamLjIqOjZicAAAbsRXu"):PlanFile.Read("视频轴表/"+name+".json");
            if(!actual)foreach(var c in p.Burst)c.Keys=name=="喷子队"?(c.III=="德雷克"?"QQW":"QQQ"):"QWE";
            var results=p.Burst.ToDictionary(c=>c,c=>"");
            var reader=new TimerReader();
            var clock=new BattleClock();
            var macro=new BurstMacro(p);
            int changed=0,prevStage=0,bannerDue=0;
            var log=new StringBuilder();
            using(var f=new BinaryReader(File.OpenRead(file))){
                while(f.BaseStream.Position<f.BaseStream.Length){
                    int now=f.ReadInt32();
                    byte[] timer=f.ReadBytes(64*27*4);
                    byte[] raw=f.ReadBytes(160*140*4);
                    var banner=f.ReadBytes(160*100*3);
                    var gray=new byte[64*27];
                    for(int i=0;i<gray.Length;i++)gray[i]=(byte)((timer[i*4]+2*timer[i*4+1]+timer[i*4+2])/4);
                    reader.Previous=clock.Time;
                    int v=reader.ReadGray(gray),old=clock.Time;
                    bool ok=clock.ObserveAt(v,now,reader.Peak<95);
                    if(ok&&old>=0&&clock.Time>old)throw new Exception("False clock reset "+old+" -> "+clock.Time+" at "+now);
                    if(old!=clock.Time)changed=now;
                    var frame=BurstReader.Read(raw,160,140);
                    if(banner.Length!=160*100*3)throw new InvalidDataException("Regenerate the replay crops");
                    if(macro.CheckFull&&now>=bannerDue){
                        frame.Full=VideoScan.IsFull(banner,160,100,480);
                        bannerDue=now+55;
                    }
                    int stage=frame.Card;
                    char key=!macro.Near(clock.Time)?'\0':macro.Sample(clock.Time,ok,v<clock.Time,reader.Peak<95,now-changed>1900,frame,now);
                    if(key!=0){
                        Cue cue=macro.Current;
                        if(key!=cue.Keys[macro.Phase-1]||macro.Phase<results[cue].Length)
                            throw new Exception("Out-of-order action at "+now);
                        if(results[cue].Length<macro.Phase){
                            results[cue]+=key;
                            if(actual&&cue.At<=37){
                                if(cue.At==37&&macro.Phase==2&&now<205200)
                                    {Console.WriteLine("FAIL False stage II during charge or incorrect offset");Environment.ExitCode=1;}
                                if(cue.At==25&&macro.Phase==1&&(clock.Time<23||clock.Time>24))
                                    {Console.WriteLine("FAIL Missed rescheduled pre-tap");Environment.ExitCode=1;}
                                if(cue.At==12&&macro.Phase==2&&now<238000)
                                    {Console.WriteLine("FAIL False final stage II");Environment.ExitCode=1;}
                                Console.WriteLine("Planned {0}  actual {1}  phase {2}  {3}  delay {4}s",cue.At,clock.Time,macro.Phase,key,macro.Delay);
                            }
                        }
                    }
                    if(stage!=0||prevStage!=0||key!=0)
                        log.AppendLine(string.Format("{0} {1} {2} {3} {4} {5}",now,v,clock.Time,stage,key==0?"-":key.ToString(),macro.Status+" "+frame.Badge+" "+frame.Bar));
                    prevStage=stage;
                }
            }
            File.WriteAllText(".work/"+name+".log",log.ToString());
            int complete=results.Count(pair=>pair.Key.Keys==pair.Value);
            Console.WriteLine(name+" "+complete+"/"+results.Count+"  "+string.Join(" ",results.Select(pair=>Cue.Stamp(pair.Key.At)+"="+pair.Value)));
            Console.WriteLine("FULL "+macro.Confirmed+"/"+results.Count);
            if(complete!=results.Count||macro.Confirmed!=results.Count)Environment.ExitCode=1;
        }
    }
}
