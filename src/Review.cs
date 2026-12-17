using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Web.Script.Serialization;

public sealed class RoundLog {
    public int Due=-1,Full=-1,Delay;
    public int[] First={-1,-1,-1},Taps=new int[3];
    public long[] Ms={-1,-1,-1};
    public string Result="";
    public void Tap(int phase,int t,long ms){
        int i=phase-1;
        if(Taps[i]++==0){First[i]=t;Ms[i]=ms;}
    }
    public int Suggested(int original){
        // A pre-tap can precede the actual charge by many seconds. Estimate
        // from the confirmed banner, never schedule earlier than the first I.
        return Full>0&&First[0]>=Full?Math.Min(First[0],Full+1):original;
    }
    public int Retries(){return Taps.Sum(n=>Math.Max(0,n-1));}
    public string Detail(Cue cue){
        string[] stage={"Ⅰ","Ⅱ","Ⅲ"};
        long first=Ms.FirstOrDefault(t=>t>=0);
        return string.Join("       ",Enumerable.Range(0,3).Select(i=>{
            string key=cue.Keys.Length==3?" "+cue.Keys[i]:"";
            return stage[i]+key+(First[i]<0?"   —":"   "+Cue.Stamp(First[i])+"  +"+(Ms[i]-first)+" ms  ×"+Taps[i]);
        }));
    }
}

public sealed class FightLog {
    public Plan Source;
    public string Date,Reason,Strategy;
    public int Start,End;
    public List<RoundLog> Rows=new List<RoundLog>();
    public List<string> Events=new List<string>();
    int lastManual=-1;
    long lostAt=-1;
    string interruption;
    public FightLog(){}
    static Plan Copy(Plan p){
        var json=new JavaScriptSerializer();
        return json.Deserialize<Plan>(json.Serialize(p));
    }
    public FightLog(Plan plan,int t,bool auto,bool strict){
        Source=Copy(plan);
        Start=End=t;Date=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
        Strategy=!auto?"仅提示":strict?"严格按轴":"有爆就开";
        foreach(var c in plan.Burst)Rows.Add(new RoundLog());
    }
    public void Event(int t,string msg){
        if(Events.Count<200)Events.Add(Cue.Stamp(t)+"    "+msg);
    }
    public void Clock(int t,bool good,bool frozen,long now,string state){
        End=t;
        if(!good||frozen){
            if(lostAt<0){lostAt=now;interruption=null;}
            if(interruption==null&&(frozen||now-lostAt>=900)){
                interruption=frozen&&good?"倒计时冻结":state=="请切回游戏"?"游戏失焦":"倒计时读数中断";
                Event(t,interruption);
            }
        }else{
            if(interruption!=null)Event(t,"恢复同步");
            lostAt=-1;interruption=null;
        }
    }
    public void ManualFull(int t){
        if(lastManual>=0&&lastManual-t<4)return;
        if(Rows.Any(r=>r.Full>=t&&r.Full-t<4))return;
        Event(t,"检测到全爆裂（仅提示）");lastManual=t;
    }
    public void Resolve(int index,BurstMacro macro,bool confirmed){
        var r=Rows[index];
        if(!confirmed){r.Result="未确认";return;}
        r.Full=macro.LastFull;r.Delay=macro.Delay;
        r.Result=macro.OffTime?"偏离原轴":r.Delay>0?"顺延 "+r.Delay+" 秒":"已确认";
    }
    public void Finish(string why){
        Reason=why;
        for(int i=0;i<Rows.Count;i++){
            var r=Rows[i];int t=Source.Burst[i].At;
            if(r.Result!="")continue;
            if(r.Taps.Sum()>0)r.Result="中断";
            else if(t>Start+2)r.Result="未同步";
            else if(t<End)r.Result="未到";
            else r.Result=Strategy=="仅提示"?"仅提示":"未记录按键";
        }
    }
    public Plan Adjusted(){
        Plan p=Copy(Source);
        p.Name+=" · 复盘";
        // Work backwards so a later unconfirmed round keeps its slot. Do not
        // let a delayed timestamp change the original order of the keys.
        for(int i=p.Burst.Count-1;i>=0;i--){
            int t=Rows[i].Suggested(p.Burst[i].At);
            if(i+1<p.Burst.Count&&t<=p.Burst[i+1].At)continue;
            if(i>0&&t>=p.Burst[i-1].At)continue;
            p.Burst[i].At=t;
        }
        p.Check();return p;
    }
    public override string ToString(){return Date+"    "+Reason+"    "+Source.Name;}
}

internal sealed class ReviewBook {
    readonly string file;
    readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=16*1024*1024};
    public List<FightLog> Items=new List<FightLog>();
    public string Error="";
    bool readFailed;
    public ReviewBook(string path){
        file=path;
        if(!File.Exists(path))return;
        try{
            var saved=json.Deserialize<List<FightLog>>(File.ReadAllText(path));
            foreach(var f in saved.Take(20)){
                f.Source.Check();
                if(f.Rows.Count!=f.Source.Burst.Count||f.Events==null||
                    f.Rows.Any(r=>r.First.Length!=3||r.Taps.Length!=3||r.Ms.Length!=3))throw new InvalidDataException();
                Items.Add(f);
            }
        }catch(Exception){readFailed=true;Error="历史记录读取失败，已保留原文件。新记录仅保存在本次运行中。";}
    }
    public void Add(FightLog log){
        Items.Insert(0,log);
        if(Items.Count>20)Items.RemoveAt(20);
        if(readFailed)return;
        try{
            string tmp=file+".tmp";
            File.WriteAllText(tmp,json.Serialize(Items));
            if(File.Exists(file))File.Replace(tmp,file,null);
            else File.Move(tmp,file);
            Error="";
        }catch(Exception){Error="记录写入失败，最新复盘仅保存在本次运行中。";}
    }
}
