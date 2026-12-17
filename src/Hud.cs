using System;
using System.Linq;
using System.Drawing;
using System.Drawing.Text;
using System.Windows.Forms;
using System.Collections.Generic;

public class Hud : Form {
    Settings cfg;
    public Plan Plan;
    public BurstMacro Automatic;
    public int Remaining=-1;
    public string AutoStatus="";
    public string Status="预览";
    public bool ActiveTime;
    public float Factor;
    Point grab;
    bool moving;
    static readonly Color Cyan=Color.FromArgb(86,232,207),Amber=Color.FromArgb(255,189,101),
        Dim=Color.FromArgb(175,192,214),Ink=Color.FromArgb(14,22,35);
    public Hud(Settings settings){
        cfg=settings;
        BackColor=Ink;TopMost=true;ShowInTaskbar=false;DoubleBuffered=true;
        FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
        UpdateStyle();
        if(cfg.X!=int.MinValue)Location=new Point(cfg.X,cfg.Y);
        if(cfg.X==int.MinValue||!Screen.AllScreens.Any(s=>s.WorkingArea.IntersectsWith(new Rectangle(Left,Top,60,48))))Home();
        MouseDown+=(o,e)=>{
            if(!cfg.Locked&&e.Button==MouseButtons.Left){moving=true;grab=e.Location;Capture=true;}
        };
        MouseMove+=(o,e)=>{
            if(moving&&!cfg.Locked)Location=new Point(Cursor.Position.X-grab.X,Cursor.Position.Y-grab.Y);
        };
        MouseUp+=(o,e)=>{moving=false;Capture=false;cfg.X=Left;cfg.Y=Top;};
    }
    public void Home(){
        var r=Screen.PrimaryScreen.WorkingArea;
        cfg.X=r.Left+24;cfg.Y=r.Top+r.Height/5;Location=new Point(cfg.X,cfg.Y);
    }
    public void UpdateStyle(){
        Factor=cfg.Zoom/100f;
        Size=new Size((int)Math.Round(406*Factor),(int)Math.Round(245*Factor));
        Opacity=cfg.Alpha/100.0;
        Cursor=cfg.Locked?Cursors.Default:Cursors.SizeAll;
        if(IsHandleCreated){
            int style=Native.GetWindowLong(Handle,-20)|0x80000|0x08000000;
            Native.SetWindowLong(Handle,-20,cfg.Locked?style|32:style&~32);
            Native.SetLayeredWindowAttributes(Handle,0,(byte)Math.Round(Opacity*255),2);
        }
        Invalidate();
    }
    protected override bool ShowWithoutActivation {get{return true;}}
    protected override void OnHandleCreated(EventArgs e){
        base.OnHandleCreated(e);
        if(cfg!=null)UpdateStyle();
    }
    protected override CreateParams CreateParams{
        get{
            var p=base.CreateParams;
            p.ExStyle|=0x08000000|0x80000|0x80;
            if(cfg!=null&&cfg.Locked)p.ExStyle|=0x20;
            return p;
        }
    }
    protected override void WndProc(ref Message m){
        if(cfg!=null&&cfg.Locked&&m.Msg==0x84){m.Result=(IntPtr)(-1);return;}
        base.WndProc(ref m);
    }
    static void TextAt(Graphics g,string text,int x,int y,int w,int h,float size,Color color,bool bold=false,bool center=false){
        using(var font=new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
        using(var brush=new SolidBrush(color))
        using(var format=new StringFormat{LineAlignment=StringAlignment.Center,Alignment=center?StringAlignment.Center:StringAlignment.Near,
            Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap})
            g.DrawString(text,font,brush,new RectangleF(x,y,w,h),format);
    }
    void Lane(Graphics g,int top,List<Cue> events,bool burst){
        Color accent=burst?Cyan:Amber;
        var live=burst?Automatic:null;
        Func<Cue,int> at=c=>live==null?c.At:live.Scheduled(c);
        int index=events.FindIndex(c=>at(c)<=Remaining&&(live==null||at(c)>0));
        // Keep the chain readable while the player presses II and III.
        if(live!=null&&live.Current!=null)index=events.IndexOf(live.Current);
        else if(live!=null&&live.Next!=null)index=events.IndexOf(live.Next);
        else if(burst && Remaining>=0 && (index<0||Remaining-at(events[index])>1)){
            int last=events.FindIndex(c=>at(c)==Remaining+1);
            if(last>=0&&(events[last].Combo.Length>0||events[last].Keys.Length>0))index=last;
        }
        Cue c0=index<0?null:events[index];
        int wait=c0==null?999:Remaining-at(c0);
        bool soon=ActiveTime&&wait<=cfg.Lead;
        using(var brush=new SolidBrush(soon?(burst?Color.FromArgb(23,68,70):Color.FromArgb(81,54,34)):Color.FromArgb(26,38,55)))
            g.FillRectangle(brush,8,top,390,93);
        using(var b=new SolidBrush(accent))g.FillRectangle(b,8,top,3,93);
        TextAt(g,burst?"爆裂"+(index<0?"":"  "+(index+1).ToString("00")):"BOSS 行动",20,top+4,100,24,14,accent,true);
        if(c0==null){
            TextAt(g,Remaining<0?"等待战斗倒计时":events.Count==0?"未设置提醒":"本栏已结束",20,top+29,350,36,18,Dim);
            return;
        }
        bool timeOnly=burst && c0.Combo.Length==0;
        if(!timeOnly)TextAt(g,Cue.Stamp(at(c0)),121,top+4,90,24,15,Dim,true);
        if(burst&&c0.Keys.Length==3)TextAt(g,c0.Keys,201,top+3,75,25,16,accent,true,true);
        string label=live!=null&&live.Waiting&&wait<0?"等充能":wait<0?"爆裂顺序":wait==0?(burst?"现在爆裂":"现在行动"):wait+" 秒后";
        TextAt(g,!ActiveTime&&wait<=0?"待确认":label,276,top+2,114,28,soon?19:16,soon?accent:Color.White,true,true);
        if(timeOnly){
            TextAt(g,Cue.Stamp(at(c0)),18,top+23,260,42,29,Color.White,true);
        }else if(burst){
            string[] names={c0.I,c0.II,c0.III};
            for(int i=0;i<3;i++){
                if(string.IsNullOrWhiteSpace(names[i]))continue;
                int x=19+125*i;
                TextAt(g,new[]{"Ⅰ","Ⅱ","Ⅲ"}[i],x,top+30,21,33,13,accent,true,true);
                TextAt(g,names[i],x+22,top+28,92,35,names[i].Length>4?14:21,Color.White,true);
                if(i<2&&!string.IsNullOrWhiteSpace(names[i+1]))TextAt(g,"›",x+110,top+24,16,38,23,Dim,true);
            }
        }else{
            TextAt(g,c0.Note,19,top+27,372,36,c0.Note.Length>16?16:21,Color.White,true);
        }
        string line=burst?c0.Note:"";
        if(string.IsNullOrEmpty(line)&&index+1<events.Count){
            Cue c=events[index+1];
            if(live==null||at(c)>0)line="下次   "+Cue.Stamp(at(c))+"    "+(burst?c.Combo:c.Note);
        }
        TextAt(g,line,20,top+62,370,25,14,Dim);
    }
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;g.ScaleTransform(Factor,Factor);
        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        TextAt(g,Cue.Stamp(Remaining),10,1,100,38,25,Color.White,true);
        TextAt(g,Status,113,2,170,38,14,ActiveTime?Cyan:Amber,true);
        if(AutoStatus!=""){
            TextAt(g,AutoStatus,264,0,140,22,13,Amber,true,true);
            string shift=Automatic!=null&&Automatic.OffTime?"偏轴可重开 · ":Automatic!=null&&Automatic.Delay>0?"顺延 "+Automatic.Delay+" 秒  ·  ":"";
            TextAt(g,shift+"F8 停止",264,20,140,18,12,Dim,false,true);
        }else TextAt(g,cfg.Locked?"已锁定 · 穿透":"拖动调整位置",287,3,108,36,13,Dim,false,true);
        if(Plan!=null){Lane(g,43,Plan.Burst,true);Lane(g,143,Plan.Boss,false);}
    }
}
