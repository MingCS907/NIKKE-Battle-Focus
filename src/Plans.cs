using System;
using System.IO;
using System.Linq;
using System.IO.Compression;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using System.Web.Script.Serialization;

internal static class InputFormat {
    // Only map full-width ASCII. Leave role names and free-form notes alone.
    public static string Narrow(string value){
        var chars=(value??"").Trim().ToCharArray();
        for(int i=0;i<chars.Length;i++)
            if(chars[i]>='\uFF01'&&chars[i]<='\uFF5E')chars[i]=(char)(chars[i]-0xFEE0);
        return new string(chars);
    }
}

public class Cue {
    public int At;
    public string I="",II="",III="",Note="",Keys="";
    public string Voice="";
    public string Combo {get{return string.Join(" → ",new[]{I,II,III}.Where(n=>!string.IsNullOrWhiteSpace(n)));}}
    public static string Stamp(int t){return t<0?"--:--":string.Format("{0:00}:{1:00}",t/60,t%60);}
    public static int Parse(string s){
        var m=Regex.Match(InputFormat.Narrow(s),@"^([0-9]{1,2})[ \t]*:[ \t]*([0-5]?[0-9])$");
        int min;
        if(!m.Success || !int.TryParse(m.Groups[1].Value,out min) || min>3)
            throw new FormatException("时间请按 2:58 或 02:58 填写。");
        int value=min*60+int.Parse(m.Groups[2].Value);
        if(value>180)throw new FormatException("请填写 0:00 至 3:00 的剩余时间。");
        return value;
    }
}
public class Plan {
    public string Name;
    public Rotation Preset;
    public Team Lineup;
    public List<Cue> Burst=new List<Cue>(), Boss=new List<Cue>();
    public override string ToString(){return Name;}
    public void Check(){
        if(Lineup!=null)Lineup.Check();
        if(string.IsNullOrWhiteSpace(Name))throw new FormatException("请输入方案名称。");
        if(Burst.Count+Boss.Count==0)throw new FormatException("请至少添加一条提示。");
        foreach(var group in new[]{Burst,Boss}){
            group.Sort((a,b)=>b.At.CompareTo(a.At));
            int prev=-1;
            foreach(var c in group){
                if(c.At<0||c.At>180)throw new FormatException("超出 3 分钟范围。");
                if(prev==c.At)throw new FormatException(Cue.Stamp(prev)+" 在同一栏重复，请合并提示。");
                prev=c.At;
                c.Note=c.Note??"";c.Voice=(c.Voice??"").Trim();
                if(group==Burst){
                    c.I=c.I??"";c.II=c.II??"";c.III=c.III??"";
                    c.Keys=BurstMacro.Normalize(c.Keys);
                }
                if(group==Boss && string.IsNullOrWhiteSpace(c.Note))
                    throw new FormatException(Cue.Stamp(prev)+" 请填写行动提示。");
            }
        }
    }
    public static Plan FromText(string name,string text){
        var p=new Plan{Name=name};
        bool boss=false;
        foreach(string raw in text.Split('\n')){
            string line=raw.Trim();
            if(line.Length==0)continue;
            if(line.Contains("注意")||line.Contains("行动轴")){boss=true;continue;}
            if(line.Contains("爆裂") && !char.IsDigit(line[0])){boss=false;continue;}
            var m=Regex.Match(line,@"^(\d{1,2}[:：]\d{2})\s*(.+)$");
            if(!m.Success){
                if(char.IsDigit(line[0]))throw new FormatException("无法解析这一行\n"+line);
                continue;
            }
            var c=new Cue{At=Cue.Parse(m.Groups[1].Value)};
            string body=m.Groups[2].Value.Trim();
            if(boss){
                c.Note=body;p.Boss.Add(c);
            }else{
                int pos=body.IndexOfAny(new[]{'（','('});
                if(pos>=0){c.Note=body.Substring(pos).Trim('（','）','(',')');body=body.Substring(0,pos);}
                var cols=Regex.Split(body.Trim(),@"[\s→]+");
                if(cols.Length!=3)throw new FormatException("每轮爆裂需要三个角色，用空格分隔。\n"+line);
                c.I=cols[0];c.II=cols[1];c.III=cols[2];p.Burst.Add(c);
            }
        }
        p.Check();return p;
    }
    public static Plan Word(string path){
        using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite))
        using(var z=new ZipArchive(f,ZipArchiveMode.Read)){
            var part=z.GetEntry("word/document.xml");
            if(part==null||part.Length>4000000)throw new FormatException("无法读取 Word 正文。");
            using(var stream=part.Open()){
                XNamespace w="http://schemas.openxmlformats.org/wordprocessingml/2006/main";
                var doc=XDocument.Load(stream);
                var lines=doc.Descendants(w+"p").Select(p=>string.Concat(p.Descendants().Select(x=>
                    x.Name==w+"br"||x.Name==w+"cr"?"\n":x.Name==w+"tab"?" ":x.Name==w+"t"?x.Value:"")));
                return FromText(Path.GetFileNameWithoutExtension(path),string.Join("\n",lines));
            }
        }
    }
    public static Plan Sample(){
        using(var r=new StreamReader(typeof(Plan).Assembly.GetManifestResourceStream("sample")))
            return FromText("蝎子 · 拉毗队",r.ReadToEnd());
    }
}

public class Settings {
    public List<Plan> Plans=new List<Plan>();
    public int Current=0,Alpha=92,X=int.MinValue,Y=100,Lead=3,Zoom=100;
    public bool Locked=false,StrictTiming;
    public string SkillKeys="QWE";
    public int RapidButton=0,RapidHold=225,RapidGap=25;
    public bool VoiceOn;
    public string VoicePack="";
    public int VoiceLead=2,VoiceRate=0,VoiceVolume=100;
    public void CheckRapid(){
        if(RapidButton<0||RapidButton>=RapidClick.Names.Length)RapidButton=0;
        RapidHold=Math.Max(1,Math.Min(5000,RapidHold));
        RapidGap=Math.Max(1,Math.Min(5000,RapidGap));
    }
    public void CheckVoice(){
        VoiceLead=Math.Max(0,Math.Min(10,VoiceLead));
        VoiceRate=Math.Max(-10,Math.Min(10,VoiceRate));
        VoiceVolume=Math.Max(0,Math.Min(100,VoiceVolume));
        VoicePack=(VoicePack??"").Trim();
        if(VoicePack.Length>260)VoicePack=VoicePack.Substring(0,260);
    }
    public double AnchorX=0,AnchorY=0,DigitWidth=0;
    static readonly string FileName=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"报轴设置.json");
    public static Settings Load(){
        if(File.Exists(FileName)){
            var s=new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(FileName));
            s.CheckRapid();s.CheckVoice();
            foreach(var p in s.Plans)p.Check();
            if(s.Plans.Count>0 && s.Current>=0 && s.Current<s.Plans.Count)return s;
            throw new FormatException("找不到有效的方案。");
        }
        var v=new Settings();v.Plans.Add(Plan.Sample());return v;
    }
    public void Save(){
        string tmp=FileName+".tmp";
        File.WriteAllText(tmp,new JavaScriptSerializer().Serialize(this));
        if(File.Exists(FileName))File.Replace(tmp,FileName,FileName+".bak");
        else File.Move(tmp,FileName);
    }
}
