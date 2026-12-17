using System;
using System.Linq;
using System.Drawing;
using System.Drawing.Imaging;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

// The badge returns before the bar changes, and the keycap slides in last.
public struct BurstSignal {
    public int Badge,Bar,Card;
    public bool Full,WashedOut;
}
public static class BurstReader {
    public static Rectangle Area(Rectangle client){
        double k=Math.Min(client.Width/1920.0,client.Height/1080.0);
        return new Rectangle(client.Right-(int)Math.Round(190*k),client.Top+client.Height/2-(int)Math.Round(142*k),
            (int)Math.Round(160*k),(int)Math.Round(140*k));
    }
    public static BurstSignal Capture(Rectangle client){
        Rectangle r=Area(client);
        if(r.Width<80||!client.Contains(r))return new BurstSignal();
        using(var b=new Bitmap(r.Width,r.Height,PixelFormat.Format32bppRgb)){
            using(var g=Graphics.FromImage(b))g.CopyFromScreen(r.Location,Point.Empty,r.Size);
            var d=b.LockBits(new Rectangle(Point.Empty,b.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
            try{
                var raw=new byte[d.Stride*b.Height];
                Marshal.Copy(d.Scan0,raw,0,raw.Length);
                return Read(raw,b.Width,b.Height);
            }finally{b.UnlockBits(d);}
        }
    }
    static int BarColor(byte[] raw,int width,int height){
        int yellow=0,red=0;
        for(int y=43;y<48;y++)for(int x=64;x<114;x+=2){
            int p=((2*y+1)*height/280*width+(2*x+1)*width/320)*4;
            int r=raw[p+2],g=raw[p+1],b=raw[p];
            if(r>177&&g>107&&r-g>14&&g-b>67)yellow++;
            if(r>162&&g<94&&b<77&&r-g>92)red++;
        }
        return yellow>=86?2:red>=86?3:0;
    }
    public static BurstSignal Read(byte[] raw,int width,int height){
        var signal=new BurstSignal();
        int[] votes=new int[4];
        for(int y=31;y<53;y++)for(int x=23;x<52;x++){
            int p=((2*y+1)*height/280*width+(2*x+1)*width/320)*4;
            int r=raw[p+2],g=raw[p+1],b=raw[p];
            if(g>=110&&g-r>22&&g-b>17)votes[1]++;
            if(r>=170&&r-g>31&&r-g>1.3*(g-b)&&r-b>45)votes[3]++;
            if(r>=170&&g>=110&&g-b>31&&r>=g-8&&r-g<=1.3*(g-b))votes[2]++;
        }
        int best=Array.IndexOf(votes,votes.Max());
        if(votes[best]<105)return signal;
        if(votes[best]>=235)signal.Badge=best;
        if(best>=2&&signal.Badge==best&&BarColor(raw,width,height)==best)signal.Bar=best;
        if(FindKeycap(raw,width,height)){
            signal.Card=best;
            // The red warning overlay can turn the green I badge yellow
            // while its card is sliding in. The keycap belongs to both stages.
            if(best==2&&signal.Bar==0){
                int numeral=ReadNumeral(raw,width,height);
                if(numeral==1)signal.Badge=signal.Card=1;
                else if(numeral==0)signal.WashedOut=true;
            }
        }
        return signal;
    }
    static int ReadNumeral(byte[] raw,int width,int height){
        // Sample the vertical strokes away from the shared top/bottom serifs.
        // I is bright down the middle. II has two bright sides and a dark gap.
        int left=0,center=0,right=0;
        for(int y=39;y<=44;y++)for(int x=34;x<=35;x++){
            int line=(2*y+1)*height/280*width;
            left+=Light(raw,line+(2*x+1)*width/320);
            center+=Light(raw,line+(2*(x+3)+1)*width/320);
            right+=Light(raw,line+(2*(x+6)+1)*width/320);
        }
        if(center-Math.Max(left,right)>=12*12)return 1;
        if(Math.Min(left,right)-center>=12*12)return 2;
        return 0;
    }
    static int Light(byte[] raw,int pixel){
        int p=4*pixel;
        return (raw[p]+2*raw[p+1]+raw[p+2])/4;
    }
    static bool FindKeycap(byte[] raw,int width,int height){
        // During the slide-in the keycap moves horizontally. Find both
        // horizontal edges and dark padding inside, independent of the letter.
        int[,] light=new int[38,115];
        for(int y=93;y<131;y++)for(int x=23;x<115;x++){
            int p=((2*y+1)*height/280*width+(2*x+1)*width/320)*4;
            light[y-93,x]=(raw[p]+2*raw[p+1]+raw[p+2])/4;
        }
        for(int cy=16;cy<=22;cy++)for(int cx=47;cx<=90;cx++){
            int top=0,bottom=0,inside=0,left=0,right=0;
            for(int i=-6;i<=6;i++){
                top+=Math.Max(light[cy-13,cx+i],light[cy-12,cx+i]);
                bottom+=Math.Max(light[cy+13,cx+i],light[cy+12,cx+i]);
                left+=Math.Max(light[cy+i,cx-13],light[cy+i,cx-12]);
                right+=Math.Max(light[cy+i,cx+12],light[cy+i,cx+13]);
                inside+=light[cy-8,cx+i]+light[cy+8,cx+i];
            }
            int edge=Math.Min(Math.Min(top,bottom),Math.Min(left,right));
            if(edge>=13*156&&edge-inside/2>=13*22)return true;
        }
        return false;
    }
}

// Pure state machine shared by live capture and offline replay. The clock
// selects a row, never the character. A later stage needs fresh visual proof.
public sealed class BurstMacro {
    readonly List<Cue> rows;
    readonly HashSet<Cue> used=new HashSet<Cue>();
    Cue current;
    int phase,tries;
    const int MaxChargeWait=6;
    int due;
    readonly bool strict;
    Cue next;
    long lastGreen=-1;
    public int Confirmed {get;private set;}
    public int LastFull {get;private set;}
    public bool CheckFull {get{return current!=null&&phase==3;}}
    public Cue Next {get{return next;}}
    long noticeUntil;
    public bool HasNotice(long now){return now<noticeUntil;}
    public bool OffTime {get;private set;}
    public int Delay {get;private set;}
    public int Scheduled(Cue row){return row==current?due:Math.Max(1,row.At-Delay);}
    public bool Waiting {get{return current!=null&&phase==1&&!badge;}}
    long started,lastTap,seen,phaseStart,readAt=-10000;
    bool badge;
    long darkSince=-1,lastDark=-1,brightSince=-1;
    int evidence;
    public int Phase {get{return phase;}}
    public Cue Current {get{return current;}}
    public string Status="自动 · 等待同步";
    public static string Normalize(string text){
        string s=InputFormat.Narrow(text);
        if(s!=""&&!Regex.IsMatch(s,"^[A-Za-z0-9]{3}$"))throw new FormatException("每轮填写三个字母或数字，如 QQW。");
        return s.ToUpperInvariant();
    }
    public static string[] Cycle(string text){
        string[] list=Regex.Split(InputFormat.Narrow(text),@"[\s,，、/；;]+");
        if(list.Any(s=>s==""))throw new FormatException("请输入循环按键，例如 QQQ QQW WQE。");
        return list.Select(Normalize).ToArray();
    }
    public BurstMacro(Plan plan,bool fixedTimes=false){rows=plan.Burst;strict=fixedTimes;LastFull=-1;}
    void Complete(int t,long now){
        LastFull=t;Confirmed++;
        // The countdown is normally frozen during the cut-ins. Use the actual
        // full-burst clock, never elapsed wall time or an accumulated offset.
        // Pre-tap up to one game second before the projected full-burst
        // boundary, because the last animation can cross a timer tick.
        Delay=strict?0:Math.Max(0,current.At-t-1);
        OffTime=strict&&current.At-t>1;
        int i=rows.IndexOf(current)+1;
        next=!strict&&i<rows.Count?rows[i]:null;
        current=null;
        noticeUntil=now+1200;
        Status=OffTime?"偏离原轴":"全爆裂已确认";
    }
    public bool Near(int t){
        if(t<=0)return false;
        if(current==null&&next!=null)return LastFull-t>=3||Scheduled(next)>=t;
        return current!=null||rows.Any(c=>c.At>=t&&c.At-t<=Delay+2&&!used.Contains(c)&&c.Keys.Length==3);
    }
    public void CancelRound(){
        current=next=null;Status="自动 · 暂停";
    }
    public char Sample(int t,bool ok,bool obscured,bool dim,bool frozen,BurstSignal frame,long now){
        if(ok)readAt=now;
        if(CheckFull&&frame.Full&&now-phaseStart<=4500&&t>0&&(ok||now-readAt<1800)){
            Complete(t,now);return '\0';
        }
        // A cut-in may outlast the third key. Do not repeat III on residual
        // red visual effects while waiting for the central banner.
        if(CheckFull&&now-phaseStart>4500){
            OffTime=strict;
            current=null;next=null;noticeUntil=now+2000;Status="未确认全爆裂";
        }
        int stage=frame.Card;
        // A white flash erases both strokes. Keep the pre-tap on I unless
        // the cut-in already ran. Never hold up retries on an established II.
        if(stage==2&&frame.WashedOut&&(current==null||phase==1)&&
           !(current!=null&&darkSince>=0&&lastDark-darkSince>=300&&now-lastDark<=500))
            stage=0;
        // Isolated key-shaped flashes appear on the empty gauge. They
        // cannot prove that I was accepted or that the opener was missed.
        if((current==null||Waiting)&&stage>=2&&frame.Badge!=stage){
            if(current!=null)return '\0';
            stage=0;
        }
        if(current==null&&next!=null&&t>Scheduled(next)&&stage==1&&
           (frame.Badge!=1||LastFull-t<3))stage=0;
        int proof=3; // 1 = cut-in ending, 2 = changed bar, 3 = visible keycap.
        if(current!=null&&phase<3){
            if(dim){
                if(darkSince<0||now-lastDark>120)darkSince=now;
                lastDark=now;brightSince=-1;
                return '\0';
            }
            // The previous icon stays on screen during the cut-in. Only
            // use its return after sustained darkness, with no old card.
            if(darkSince>=0&&lastDark-darkSince>=300&&now-lastDark<=300&&stage==0&&frame.Badge==phase){
                if(brightSince<0&&now-lastDark<=100)brightSince=now;
                if(ok&&brightSince>=0&&now-brightSince>=145){
                    stage=phase+1;proof=1;
                }else return '\0';
            }
        }
        if(current!=null&&stage==0&&frame.Bar>=2&&frame.Bar>=phase&&(!Waiting||frame.Card==frame.Bar)){
            stage=frame.Bar;proof=2;
        }
        // A bright cut-in can briefly wash out the timer. Only a distinct
        // next card may continue an existing chain in that short gap.
        bool freshCard=stage==phase&&phase>=2&&proof==3&&evidence<3;
        if(!ok&&(!obscured||now-readAt>350||current==null||(stage!=phase+1&&!freshCard)))return '\0';
        if(dim)return '\0';
        return Step(t,frozen,stage,now,proof);
    }
    public char Step(int t,bool frozen,int stage,long now,int proof=3){
        if(t<=0){CancelRound();return '\0';}
        // Waiting for charge uses the game clock, so a pause cannot exhaust
        // the chain's animation budget. Bound retries even if charge never comes.
        bool staleStage=phase==1&&now-seen>8500&&stage>1;
        bool expired=phase==1?(strict&&due-t>MaxChargeWait)||staleStage:
            now-started>8500||(phase==3&&now-phaseStart>4500);
        if(current!=null&&(t>due||expired)){
            current=null;next=null;OffTime=strict;
            Status=phase==3?"未确认全爆裂":"自动 · 本轮超时";
        }
        if(current==null){
            var c=next??rows.LastOrDefault(x=>x.At>=t&&Scheduled(x)>=t);
            if(c==null||used.Contains(c)||c.Keys.Length!=3||
               (next==null&&Scheduled(c)-t>2)||(next!=null&&t>Scheduled(c)&&stage!=1)){
                if(now>=noticeUntil&&!Status.Contains("超时"))Status="自动 · 等待节点";
                return '\0';
            }
            if(frozen)return '\0';
            if(stage>1){Status="自动 · 核对起手";return '\0';}
            used.Add(c);next=null;
            due=Math.Max(Scheduled(c),t);
            current=c;lastGreen=-1;
            started=now;phase=0;badge=false;
        }
        // A cut-in can freeze the battle timer for the whole chain. Only
        // a newly visible next stage may progress it while the time is static.
        // Charging can jump straight from empty to ready. Start at the
        // scheduled second, without waiting for any gauge threshold.
        if(phase==1&&stage==0&&badge&&now-lastGreen>400&&(lastDark<0||now-lastDark>400))badge=false;
        if(stage==0&&!badge){
            if(due-t>MaxChargeWait){Status="等充能 · 保留本轮";return '\0';}
            stage=1;
        }
        else{
            if(stage==0||stage<phase||stage>phase+1)return '\0';
            if(stage==1)lastGreen=now;
            if(stage==phase+1&&phase>0&&now-phaseStart<(phase==2?300:150))return '\0';
            badge=true;
        }
        if(stage==phase+1){
            if(stage==2)started=now;
            phase=stage;tries=0;phaseStart=now;evidence=0;
            darkSince=lastDark=brightSince=-1;
        }
        else if(phase>1&&now-seen>230&&!(evidence==1&&proof>1&&now-seen<=1800))return '\0';
        seen=now;
        // A pre-tap can land just before the game accepts the next key.
        // Retry on stronger evidence even if the timer is frozen mid-animation.
        bool confirmed=phase>1&&proof>evidence;
        if(tries>0&&((frozen&&!confirmed)||now-lastTap<(confirmed?32:48)||(phase>1&&tries>=10)))return '\0';
        evidence=Math.Max(evidence,proof);
        lastTap=now;tries++;
        Status="自动 "+(badge?new[]{"Ⅰ","Ⅱ","Ⅲ"}[phase-1]:t<due?"等充能":"预按")+" · "+current.Keys[phase-1];
        return current.Keys[phase-1];
    }
}
