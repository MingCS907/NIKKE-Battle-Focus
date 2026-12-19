using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;

public partial class MainWindow : Form {
    public const string ProductTitle="NIKKE战斗专注辅助";
    readonly Settings cfg;
    readonly Hud hud;
    readonly Game game=new Game();
    BattleClock clock=new BattleClock();
    readonly Stopwatch elapsed=new Stopwatch(),unchanged=new Stopwatch();
    readonly Timer pulse=new Timer{Interval=125};
    enum Mode { Preview, Practice, Game }
    Mode mode;
    int demoStart,misses;
    bool editing,dirty,registered;
    Plan plan;
    readonly ReviewBook reviews=new ReviewBook(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"实战记录.json"));
    FightLog fight;
    long loadingDue,resetNotice,manualDue;
    void FinishFight(string reason){
        if(fight==null)return;
        fight.Finish(reason);
        reviews.Add(fight);fight=null;
        state.Text=reviews.Error==""?"本局已记录  ·  点击「实战复盘」查看":reviews.Error;
    }
    void SyncFight(bool ok,bool frozen,long now){
        if(clock.Restarted){
            FinishFight("重开");
            // Only continue an active, authorized macro on the same window.
            // Never re-arm a stopped macro, including F8 and end of battle.
            if(macro!=null){
                if(BurstInput.Down(Keys.F8))StopBoth();
                else if(!autoBox.Checked||game.Window==IntPtr.Zero||game.Window!=boundWindow)
                    StopMacro("已停止，游戏窗口改变");
                else BeginMacro();
            }
            bannerDue=manualDue=0;
            resetNotice=now+1800;
        }
        if(ok&&clock.Time>0&&fight==null){
            if(macro!=null&&boundWindow==IntPtr.Zero)boundWindow=game.Window;
            fight=new FightLog(plan,clock.Time,macro!=null,cfg.StrictTiming);
        }
        if(fight==null)return;
        fight.Clock(clock.Time,ok,frozen,now,game.State);
        if(ok&&clock.Time==0){FinishFight("倒计时结束");return;}
        if(macro==null&&ok&&!frozen&&now>=manualDue){
            manualDue=now+150;
            if(VideoScan.CaptureFull(game.Client))fight.ManualFull(clock.Time);
        }
    }
    public MainWindow(Settings settings){
        cfg=settings;hud=new Hud(cfg);
        Build();
        Reload();
        pulse.Tick+=(o,e)=>TickClock();
        pulse.Start();
        Shown+=(o,e)=>{
            registered=Native.RegisterHotKey(Handle,1,0x4003,Keys.L);
        };
        FormClosing+=(o,e)=>{
            StopBoth();
            if(!Commit()){e.Cancel=true;return;}
            FinishFight("关闭软件");
            if(registered)Native.UnregisterHotKey(Handle,1);
            pulse.Stop();hud.Close();CloseVoice();
        };
    }
    protected override void WndProc(ref Message m){
        if(m.Msg==0x312&&m.WParam.ToInt32()==2){StopBoth();return;}
        if(m.Msg==0x312&&m.WParam.ToInt32()==1){SetLocked(!cfg.Locked);return;}
        base.WndProc(ref m);
    }
    void Warn(string message){MessageBox.Show(this,message,ProductTitle,MessageBoxButtons.OK,MessageBoxIcon.Information);}
    void Reload(){
        editing=true;
        profiles.Items.Clear();
        foreach(var p in cfg.Plans)profiles.Items.Add(p.Name);
        profiles.SelectedIndex=cfg.Current;
        plan=cfg.Plans[cfg.Current];
        bursts.Rows.Clear();actions.Rows.Clear();
        foreach(var c in plan.Burst){
            int i=bursts.Rows.Add(Cue.Stamp(c.At),c.I,c.II,c.III,c.Keys);
            bursts.Rows[i].Tag=c.Note;
            bursts.Rows[i].Cells[0].ToolTipText=c.Note;
        }
        foreach(var c in plan.Boss)actions.Rows.Add(Cue.Stamp(c.At),c.Note,c.Voice??"");
        bursts.ClearSelection();actions.ClearSelection();
        hud.Plan=plan;dirty=false;editing=false;voiceTracker.Reset();
        state.Text="已载入  "+plan.Burst.Count+" 轮爆裂  /  "+plan.Boss.Count+" 条行动";
        RefreshTime(180-slider.Value,"演练预览",false);
    }
    void Changed(){
        if(editing)return;
        dirty=true;state.Text="有修改，保存后按剩余时间排序";
    }
    Plan ReadEditor(){
        bursts.EndEdit();actions.EndEdit();
        var p=new Plan{Name=plan.Name,Preset=plan.Preset,Lineup=plan.Lineup};
        if(cfg.Plans.Any(q=>q!=plan&&q.Name==p.Name))throw new FormatException("方案名称重复。");
        foreach(var grid in new[]{bursts,actions})foreach(DataGridViewRow row in grid.Rows){
            if(row.IsNewRow)continue;
            string[] values=row.Cells.Cast<DataGridViewCell>().Select(c=>Convert.ToString(c.Value).Trim()).ToArray();
            if(values.All(string.IsNullOrEmpty))continue;
            var c0=new Cue{At=Cue.Parse(values[0])};
            if(grid==bursts){
                c0.I=values[1];c0.II=values[2];c0.III=values[3];
                c0.Note=Convert.ToString(row.Tag);
                try{c0.Keys=BurstMacro.Normalize(values[4]);}
                catch(FormatException e){throw new FormatException(Cue.Stamp(c0.At)+" 的按键格式有误。"+e.Message);}
                p.Burst.Add(c0);
            }else{c0.Note=values[1];c0.Voice=values[2];p.Boss.Add(c0);}
        }
        p.Check();return p;
    }
    bool Commit(){
        try{
            bursts.EndEdit();actions.EndEdit();
            if(dirty){
                var next=ReadEditor();
                cfg.Plans[cfg.Current]=next;Reload();
            }
            cfg.Save();return true;
        }catch(Exception ex){
            Warn(ex.Message+"\n可点击「撤销修改」恢复已载入的方案。");return false;
        }
    }
    void AddPlan(Plan next){
        string n=next.Name;
        for(int i=2;cfg.Plans.Any(q=>q.Name==next.Name);i++)next.Name=n+" "+i;
        cfg.Current=cfg.Plans.Count;cfg.Plans.Add(next);Reload();Commit();
        profiles.Focus();
    }
    void Import(){
        if(!Commit())return;
        using(var dlg=new OpenFileDialog{Filter="时间轴 (*.docx, *.json)|*.docx;*.json"}){
            if(dlg.ShowDialog(this)!=DialogResult.OK)return;
            try{AddPlan(Path.GetExtension(dlg.FileName).Equals(".json",StringComparison.OrdinalIgnoreCase)?PlanFile.Read(dlg.FileName):Plan.Word(dlg.FileName));}catch(Exception ex){Warn(ex.Message);}
        }
    }
    void Remove(){
        if(cfg.Plans.Count<=1){Warn("请至少保留一个方案。");return;}
        if(MessageBox.Show(this,"删除方案「"+plan.Name+"」？","删除方案",MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
        cfg.Plans.RemoveAt(cfg.Current);cfg.Current=0;Reload();Commit();
    }
    void ChangeMode(Mode next){
        SilenceVoice();
        if(next==Mode.Practice||mode==Mode.Game)StopBoth();
        if(mode==Mode.Game)FinishFight("停止同步");
        timing.Enabled=next==Mode.Preview;
        rapidBox.Enabled=next!=Mode.Practice;
        autoBox.Enabled=next==Mode.Preview||macro!=null;
        if(next==Mode.Game&&preferences!=null)preferences.Close();
        mode=next;
        bool idle=mode==Mode.Preview;
        editor.Enabled=reviewButton.Enabled=idle;
        slider.Enabled=mode!=Mode.Game;
        start.Text=mode==Mode.Game?"停止同步":"开始实战";
        demo.Text=mode==Mode.Practice?"暂停演练":"开始演练";
        demo.Enabled=mode!=Mode.Game;
        start.Enabled=mode!=Mode.Practice;
        reset.Enabled=mode!=Mode.Game;
        if(!idle)visibleBox.Checked=true;
        if(mode==Mode.Practice){
            if(slider.Value==180)slider.Value=0;
            demoStart=slider.Value;elapsed.Restart();
            RefreshTime(180-demoStart,"演练中",true);
        }else if(mode==Mode.Game){
            clock=new BattleClock();unchanged.Reset();misses=0;
            resetNotice=manualDue=loadingDue=0;RefreshTime(-1,"等待游戏窗口",false);
        }else RefreshTime(180-slider.Value,"演练预览",false);
    }
    void TickClock(){
        if(mode==Mode.Practice){
            int t=demoStart+(int)elapsed.Elapsed.TotalSeconds;
            slider.Value=Math.Min(t,180);
            RefreshTime(180-slider.Value,"演练中",true);
            if(t>=180)ChangeMode(Mode.Preview);
        }else if(mode==Mode.Game){
            try{
                int v=game.Sample(cfg,clock.Time);
                int last=clock.Time;
                long now=macroWatch.ElapsedMilliseconds;
                if(last>=0&&misses>=2&&now>=loadingDue&&(v<0||game.Dim)&&
                    (game.State=="等待读数"||game.State=="正在校时")){
                    loadingDue=now+125;
                    clock.LoadingSample(game.IsLoading(),now);
                }
                bool ok=clock.ObserveAt(v,now,game.Dim);
                misses=ok?0:misses+1;
                if(ok&&(last!=clock.Time||clock.Restarted))unchanged.Restart();
                bool stopped=unchanged.ElapsedMilliseconds>1900;
                SyncFight(ok,stopped,now);
                if(macro!=null)RunMacro(ok,stopped,v);
                string msg=clock.AwaitingStart?"加载中 · 等待开局":clock.CheckingRestart?"核对新局倒计时":
                    !ok?game.State:stopped?"读数未变 · 已冻结":now<resetNotice?"已重开 · 轴已重置":"游戏同步";
                if(ok||misses>=3||stopped||last<0||msg=="请切回游戏"||msg=="等待游戏窗口")
                    RefreshTime(clock.Time,msg,ok&&!stopped);
            }catch(Exception){StopMacro("截图失败");RefreshTime(clock.Time,"截图失败 · 已冻结",false);}
        }
    }
    void RefreshTime(int t,string msg,bool active){
        bool redraw=hud.Status!=msg || hud.Remaining!=t || hud.ActiveTime!=active;
        hud.Status=msg;hud.Remaining=t;hud.ActiveTime=active;
        time.Text=Cue.Stamp(t);sync.Text=mode==Mode.Preview?"":msg;
        if(redraw||mode==Mode.Preview)hud.Invalidate();
        VoiceTick(t,active);
    }
    void CalibrateGame(){
        StopBoth();
        var h=Game.Locate();
        if(h==IntPtr.Zero){Warn("未找到可见的 nikke.exe 窗口。请先启动游戏并退出最小化。");return;}
        Rectangle r=Game.BoundsOf(h);
        bool show=hud.Visible;pulse.Stop();hud.Hide();Hide();
        using(var pick=new Calibrate(r)){
            if(pick.ShowDialog()==DialogResult.OK){
                Rectangle a=pick.Target;
                cfg.DigitWidth=(double)a.Width/r.Width;
                cfg.AnchorX=(a.X+a.Width*.5)/r.Width;cfg.AnchorY=(a.Y+a.Height*.5)/r.Height;
                state.Text="已自定义倒计时区域";clock=new BattleClock();
            }
        }
        Show();if(show)hud.Show();pulse.Start();
    }
}

static class App {
    [STAThread] public static void Main(){
        Native.SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try{
            using(var mutex=new System.Threading.Mutex(false,"Local\\NikkeTimelineAssistant")){
                if(!mutex.WaitOne(0)){MessageBox.Show(MainWindow.ProductTitle+" 已打开，请从任务栏切回。");return;}
                Application.Run(new MainWindow(Settings.Load()));
            }
        }catch(Exception e){MessageBox.Show(e.Message+"\n如配置损坏，请备份并移走程序旁的报轴设置.json。",MainWindow.ProductTitle);}
    }
}
