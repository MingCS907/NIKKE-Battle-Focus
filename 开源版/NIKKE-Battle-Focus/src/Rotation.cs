using System;
using System.Linq;
using System.Collections.Generic;

public class Cooldown {
    public readonly string Name,Hint;
    readonly int[] values;
    public Cooldown(string name,string hint,params int[] hundredths){
        Name=name;Hint=hint;values=hundredths;
    }
    public int Reduction(int round){return values[Math.Min(round-1,values.Length-1)];}
    public override string ToString(){
        return Name+"    "+(values.Length>1?"逐轮叠加":(values[0]/100m).ToString("0.##")+" 秒");
    }
    public static readonly Cooldown[] All={
        new Cooldown("票索","进入全爆裂时触发，票索无需开Ⅰ。",748),
        new Cooldown("拉毗","按拉毗·小红帽在爆裂Ⅰ形态下计算。",748),
        new Cooldown("小美人鱼","全爆裂结束时触发，按每轮触发一次估计。",748),
        new Cooldown("露姬","每 8 次全蓄力触发，按每轮触发一次估计。",700),
        new Cooldown("人妻D","每 8 次全蓄力触发，按每轮触发一次估计。",700),
        new Cooldown("丽塔","每轮减 2.34、5.04、8.21 秒，第三轮起叠满。",234,504,821),
        new Cooldown("无减 CD","按固定 20 秒的基础冷却时间计算。",0)
    };
}

public class Rotation {
    public string Source="票索";
    public int First=177,Wait;

    public List<int> Generate(){
        if(First<=0||First>180)throw new FormatException("首爆剩余时间应在 0:01 至 3:00 之间。");
        var cd=Cooldown.All.FirstOrDefault(x=>x.Name==Source);
        if(cd==null||Wait<0||Wait>1000)throw new FormatException("请选择有效的减 CD 预设。");
        var times=new List<int>();
        // Keep centiseconds until display, so rounding never accumulates.
        int exact=First*100;
        for(int i=0;exact>=50;i++){
            times.Add((exact+50)/100);
            exact-=2000-cd.Reduction(i+1)+Wait;
        }
        return times;
    }
    public Plan MakePlan(IEnumerable<int> times){
        var result=new Plan{Name=Source+" · 预设 "+Cue.Stamp(First),
            Preset=this,Burst=times.Select(at=>new Cue{At=at}).ToList()};
        result.Check();
        return result;
    }
}
