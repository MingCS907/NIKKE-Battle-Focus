using System;
using System.Linq;
using System.Text.RegularExpressions;

// Stage flags are independent: a single character can take more than one role.
public sealed class Team {
    public string[] Names={"","","","",""};
    public int[] Stages=new int[5];
    public string Keys="QWE";
    public static string CleanKeys(string text){
        string keys=Regex.Replace(InputFormat.Narrow(text),@"[\s,、]+","").ToUpperInvariant();
        if(!Regex.IsMatch(keys,@"^[A-Z0-9]{3,5}$")||keys.Distinct().Count()!=keys.Length)
            throw new FormatException("请按游戏设置填写 3 至 5 个不重复的字母或数字，如 QWE、ASD、ZXC。");
        return keys;
    }
    public void Check(){
        if(Names==null||Names.Length!=5||Stages==null||Stages.Length!=5||Stages.Any(m=>m<0||m>7))
            throw new FormatException("队伍需要五个站位和对应的爆裂阶段。");
        Keys=CleanKeys(Keys);
        for(int i=0;i<5;i++)Names[i]=(Names[i]??"").Trim();
        if(Enumerable.Range(1,5).Select(Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=5)
            throw new FormatException("请用不同的名字区分五个角色。");
        for(int stage=0;stage<3;stage++)if(Stages.Count(m=>(m&(1<<stage))!=0)>Keys.Length)
            throw new FormatException("同阶段角色多于已绑定的按键，请添加第 4 或第 5 个键。");
    }
    public string Name(int slot){
        return string.IsNullOrWhiteSpace(Names[slot-1])?DetectedBurst.Role(slot):Names[slot-1].Trim();
    }
    public int Find(string name){
        if(string.IsNullOrWhiteSpace(name))return 0;
        for(int i=1;i<=5;i++)if(string.Equals(Name(i),name.Trim(),StringComparison.OrdinalIgnoreCase))return i;
        return DetectedBurst.RoleId(name);
    }
    public char Key(int slot,int stage){
        int rank=0;
        for(int i=1;i<=5;i++){
            if((Stages[i-1]&(1<<stage))==0)continue;
            if(i==slot)return rank<Keys.Length?Keys[rank]:'\0';
            rank++;
        }
        return '\0';
    }
    public string Combination(int first,int second,int third){
        var keys=new[]{Key(first,0),Key(second,1),Key(third,2)};
        return keys.Contains('\0')?"":new string(keys);
    }
    public bool Map(Cue row,Team before){
        var names=new[]{row.I,row.II,row.III};
        var slots=new int[3];
        for(int i=0;i<3;i++){
            int slot=Find(names[i]);
            if(slot==0&&before!=null)slot=before.Find(names[i]);
            if(slot>0)names[i]=Name(slot);
            slots[i]=slot;
        }
        string combo=Combination(slots[0],slots[1],slots[2]);
        if(combo=="")return false;
        row.I=names[0];row.II=names[1];row.III=names[2];row.Keys=combo;return true;
    }
}
