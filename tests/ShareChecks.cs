using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Web.Script.Serialization;

static class ShareChecks {
    static void Check(bool ok,string text){if(!ok)throw new Exception(text);}
    static void Reject(string code){
        try{ShareCode.Decode(code);throw new Exception("Invalid code accepted");}
        catch(FormatException){}
    }
    // Reflection can return fields in a different order after a collection.
    // Compare content with a fixed order rather than JSON field enumeration.
    static string Snapshot(Plan p){
        return new JavaScriptSerializer().Serialize(new object[]{p.Name,p.Preset,p.Lineup,
            p.Burst.Concat(p.Boss).Select(c=>new object[]{c.At,c.I,c.II,c.III,c.Keys,c.Note,c.Voice}),p.Burst.Count});
    }
    public static void Run(){
        var json=new JavaScriptSerializer();
        var all=new[]{Plan.Sample(),PlanFile.Read("视频轴表/喷子队自动爆裂示例.json"),
            PlanFile.Read("视频轴表/女王个突水莲刀99e展示.json"),new Rotation{Source="丽塔",First=177,Wait=12}.MakePlan(new[]{177,161,142})};
        var boss=new Plan{Name="A-B-C 🎮"};
        boss.Boss.Add(new Cue{At=0,Note=new string('长',310)+"\n中文 🚀"});
        foreach(var p in all.Concat(new[]{boss})){
            string code=ShareCode.Encode(p);
            var restored=ShareCode.Decode(code);
            Check(Snapshot(p)==Snapshot(restored),"Round trip "+p.Name);
            Check(ShareCode.Encode(restored)==code,"Stable share");
            Check(ShareCode.Decode(code.Insert(code.Length-5,"\r\n ")).Name==p.Name,"Wrapped text");
            Reject(code.Substring(0,code.Length-1));
            Reject(code.Substring(0,code.Length-3)+"ABC");
            Reject(code+"Z");
            Console.WriteLine(p.Name+"  "+code.Length+" chars / JSON "+json.Serialize(p).Length);
        }
        Reject("无效");Reject("无效-N2AAAAAA");Reject("无效-N1AAAAAAAA");
        var irregular=new Plan{Name="水晶洞穴-水莲刀",Preset=new Rotation()};
        for(int i=0;i<=180;i++){
            irregular.Burst.Add(new Cue{At=180-i,I="角色"+(i%5),II="II",III="3",Keys=i==15?"QWE":"",Note=i%4==2?"延迟":" "});
            irregular.Boss.Add(new Cue{At=i,Note="行动"+i+"  "+new string((char)(0x4e00+i),80),Voice=i%5==0?"播报"+i:""});
        }
        string coded=ShareCode.Encode(irregular);
        Check(Snapshot(irregular)==Snapshot(ShareCode.Decode(coded)),"Worst case lane lengths");
        var cfg=new Settings();
        cfg.Plans.Add(ShareCode.Decode(coded));cfg.Save();
        Check(Snapshot(irregular)==Snapshot(Settings.Load().Plans[0]),"Large plan persists");
        Console.WriteLine("Dense timeline 181 + 181, "+coded.Length+" chars");
        var random=new Random(127);
        for(int n=0;n<80;n++){
            var custom=new Plan{Name="自定义-"+n};
            string[] names={"", "丽塔", "测试·角色", "约定 🎮", "A1-ｑ", new string('A',128+n)};
            for(int at=180;at>=0;at-=random.Next(1,36)){
                custom.Burst.Add(new Cue{At=at,I=names[random.Next(names.Length)],II="安克",III="角色3",
                    Keys=at%3==0?"qqw":"R２A",Note=names[random.Next(names.Length)]});
                if(at%2==0)custom.Boss.Add(new Cue{At=at,Note="提示"+at+" "+names[random.Next(names.Length)],Voice=random.Next(4)==0?"播"+at:""});
            }
            string value=ShareCode.Encode(custom);
            Check(Snapshot(custom)==Snapshot(ShareCode.Decode(value)),"Custom timing "+n);
        }
        Console.WriteLine("PASS share codes, checksums, cooldown, partial cycles and both lanes");
    }
}
