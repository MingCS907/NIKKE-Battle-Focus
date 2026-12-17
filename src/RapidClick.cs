using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

// One physical hold owns one game window. Invalidating the target cancels
// the whole hold, so switching back cannot resume without another press.
internal sealed class RapidCycle {
    public enum Edge { None,LeftDown,LeftUp }
    readonly int hold,gap;
    long due;
    bool down,finished;
    public RapidCycle(int holdMs,int gapMs){
        hold=holdMs;gap=gapMs;
    }
    public Edge Next(long now,bool active){
        if(finished)return Edge.None;
        if(!active){
            return Finish(false);
        }
        if(now<due)return Edge.None;
        down=!down;
        due=now+(down?hold:gap);
        return down?Edge.LeftDown:Edge.LeftUp;
    }
    // A physical left press is delivered normally by Windows. On hand-off
    // keep the button held even if the trigger was released during a gap.
    public Edge Finish(bool physicalLeft){
        if(finished)return Edge.None;
        finished=true;
        if(down==physicalLeft)return Edge.None;
        return physicalLeft?Edge.LeftDown:Edge.LeftUp;
    }
    public int Wait(long now){return (int)Math.Max(1,Math.Min(5,due-now));}
}

internal sealed class RapidClick : IDisposable {
    internal static readonly string[] Names={"侧键 X2","侧键 X1","鼠标中键","鼠标右键"};
    static readonly Keys[] Buttons={Keys.XButton2,Keys.XButton1,Keys.MButton,Keys.RButton};
    readonly Keys trigger;
    readonly int hold,gap;
    readonly ManualResetEvent stop=new ManualResetEvent(false);
    readonly Thread worker;
    readonly Action<RapidClick> failed;

    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h,uint flags);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out Point p);
    [DllImport("user32.dll",EntryPoint="PostMessageW")]
    static extern bool PostMessage(IntPtr window,uint message,IntPtr flags,IntPtr coords);
    [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);

    public RapidClick(Settings cfg,Action<RapidClick> onError){
        trigger=Buttons[cfg.RapidButton];hold=cfg.RapidHold;gap=cfg.RapidGap;
        failed=onError;
        worker=new Thread(Run){IsBackground=true,Name="Rapid click"};
        worker.Start();
    }
    public void Dispose(){
        stop.Set();worker.Join();stop.Dispose();
    }
    static bool AcceptsInput(IntPtr target,int pid,ref IntPtr coords){
        Point p;
        int owner;
        if(!BurstInput.Ready(target)||
           Native.GetWindowThreadProcessId(target,out owner)==0||owner!=pid||
           !GetCursorPos(out p)||GetAncestor(WindowFromPoint(p),2)!=target)return false;
        Rectangle client=Game.BoundsOf(target);
        if(!client.Contains(p))return false;
        coords=new IntPtr(((p.Y-client.Top)<<16)|((p.X-client.Left)&0xffff));
        return true;
    }
    // Like mouse's macro_rapid_click, address left button messages only
    // to the selected client, using the cursor's current client coordinates.
    static bool Send(IntPtr target,int pid,IntPtr coords,RapidCycle.Edge edge){
        int owner;
        if(Native.GetWindowThreadProcessId(target,out owner)==0||owner!=pid)return false;
        bool press=edge==RapidCycle.Edge.LeftDown;
        return PostMessage(target,press?0x201u:0x202u,new IntPtr(press?1:0),coords);
    }
    void Run(){
        try{
            bool previous=true;
            while(!stop.WaitOne(8)){
                bool pressed=BurstInput.Down(trigger);
                if(pressed&&!previous)RunPress();
                previous=pressed;
            }
        }catch(Exception){if(!stop.WaitOne(0))failed(this);}
    }
    void RunPress(){
        IntPtr target=Game.Locate(),coords=IntPtr.Zero;
        int pid;
        if(target==IntPtr.Zero||Native.GetWindowThreadProcessId(target,out pid)==0||
           !AcceptsInput(target,pid,ref coords))return;
        var cycle=new RapidCycle(hold,gap);
        bool precise=timeBeginPeriod(1)==0,sent=false;
        var watch=Stopwatch.StartNew();
        try{
            do{
                if(stop.WaitOne(0)||!BurstInput.Down(trigger)||!AcceptsInput(target,pid,ref coords))break;
                var edge=cycle.Next(watch.ElapsedMilliseconds,true);
                if(edge!=RapidCycle.Edge.None){
                    if(!Send(target,pid,coords,edge))throw new InvalidOperationException("速点失败");
                    sent=true;
                }
            }while(!stop.WaitOne(cycle.Wait(watch.ElapsedMilliseconds)));
        }finally{
            if(precise)timeEndPeriod(1);
            bool manual=sent&&!stop.WaitOne(0)&&!BurstInput.Down(trigger)&&
                BurstInput.Down(Keys.LButton)&&AcceptsInput(target,pid,ref coords);
            var edge=cycle.Finish(manual);
            if(edge!=RapidCycle.Edge.None&&!Send(target,pid,coords,edge))
                throw new InvalidOperationException("左键交接失败");
            // A real up may have raced the final posted down.
            if(edge==RapidCycle.Edge.LeftDown&&(!BurstInput.Down(Keys.LButton)||!BurstInput.Ready(target)))
                Send(target,pid,coords,RapidCycle.Edge.LeftUp);
        }
    }
}

public partial class MainWindow {
    RapidClick rapid;
    bool stopRegistered;
    bool ReserveStopKey(){
        if(!stopRegistered)stopRegistered=Native.RegisterHotKey(Handle,2,0x4000,Keys.F8);
        return stopRegistered;
    }
    void ReleaseStopKey(){
        if(stopRegistered&&macro==null&&rapid==null){
            Native.UnregisterHotKey(Handle,2);stopRegistered=false;
        }
    }
    void StopBoth(){
        rapidBox.Checked=false;
        StopMacro();
    }
    void UpdateRapid(){
        if(rapid!=null){rapid.Dispose();rapid=null;}
        if(rapidBox.Checked){
            if(!ReserveStopKey()){
                rapidBox.Checked=false;
                Warn("F8 已被占用，无法启用速点宏。请先释放急停键。");return;
            }
            rapid=new RapidClick(cfg,source=>{
                if(IsDisposed||!IsHandleCreated)return;
                BeginInvoke(new Action(()=>{
                    if(rapid!=source)return;
                    rapidBox.Checked=false;
                    state.Text="速点宏已停止，请检查游戏窗口。";
                }));
            });
            state.Text="速点宏已启用  ·  在游戏内按住"+RapidClick.Names[cfg.RapidButton]+"，松开停止  ·  F8 急停";
        }else{
            ReleaseStopKey();
            state.Text="速点宏已关闭";
        }
        rapidBox.ForeColor=rapidBox.Checked?Color.FromArgb(110,239,213):Color.White;
    }
}
