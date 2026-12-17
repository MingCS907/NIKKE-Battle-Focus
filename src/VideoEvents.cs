using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

public sealed partial class VideoScan {
    public readonly List<Cue> Actions=new List<Cue>();
    readonly List<ClipFrame> rings=new List<ClipFrame>(),arc=new List<ClipFrame>();
    static readonly int[] cx={167,207,149,225,166,207},cy={41,41,75,75,109,109};
    static readonly int[] offsets=MakeOffsets();
    static int[] MakeOffsets(){
        var items=new List<int>();
        for(int k=0;k<24;k++){
            double a=Math.PI*k/12;
            foreach(int r in new[]{5,8,9,10,11})
                items.Add(3*((int)Math.Round(r*Math.Cos(a))+384*(int)Math.Round(r*Math.Sin(a))));
        }
        return items.ToArray();
    }
    static bool Orange(byte[] data,int p){
        return data[p+2]>168&&data[p+1]>77&&data[p+2]>data[p+1]+20&&data[p+1]>data[p]+32;
    }
    static bool RingGroup(byte[] frame){
        int found=0;
        for(int n=0;n<cx.Length;n++){
            int origin=3*(cy[n]*384+cx[n]),score=0;
            // Sample the outline and subtract the inner disk to reject flashes.
            for(int i=0;i<offsets.Length;i+=5){
                if(Orange(frame,origin+offsets[i]))score--;
                for(int d=1;d<=4;d++)
                    if(Orange(frame,origin+offsets[i+d])){score++;break;}
            }
            if(score>=13)found++;
        }
        return found>=3;
    }
    void AddActions(List<ClipFrame> hits,string note){
        int last=-20000;
        for(int i=0;i<hits.Count;i++){
            var f=hits[i];
            bool start=f.Ms-last>4400;
            last=f.Ms;
            if(!start||f.At<=0||i+1>=hits.Count||hits[i+1].Ms-f.Ms>680)continue;
            if(Actions.All(x=>x.At!=f.At))Actions.Add(new Cue{At=f.At,Note=note});
        }
    }
    public Plan Draft(string name,bool useScorpion){
        var p=new Plan{Name=name};
        foreach(var b in Bursts)p.Burst.Add(new Cue{
            At=b.At,I=b.Names[0],II=b.Names[1],III=b.Names[2]});
        if(useScorpion&&Scorpion)p.Boss=Plan.Sample().Boss;
        else p.Boss=Actions.Select(x=>new Cue{At=x.At,Note=x.Note}).ToList();
        return p;
    }
}

public static class PlanFile {
    public static void Write(string file,Plan plan){
        plan.Check();
        File.WriteAllText(file,new JavaScriptSerializer().Serialize(plan));
    }
    public static Plan Read(string file){
        if(new FileInfo(file).Length>1024*1024)throw new FormatException("方案文件过大。");
        var p=new JavaScriptSerializer().Deserialize<Plan>(File.ReadAllText(file));
        if(p==null||p.Burst==null||p.Boss==null)throw new FormatException("方案格式不正确。");
        p.Check();return p;
    }
}
