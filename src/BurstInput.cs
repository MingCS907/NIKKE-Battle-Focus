using System;
using System.Drawing;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Port of mouse/macros.py macro_burst: send a scan-code down/up pair.
// Repetition belongs to BurstMacro so each tap requires a new screen sample.
internal static class BurstInput {
    // x64 INPUT contains an aligned 32-byte union, including MOUSEINPUT.
    [StructLayout(LayoutKind.Explicit,Size=40)]
    struct Input {
        [FieldOffset(0)] public uint type;
        [FieldOffset(10)] public ushort scan;
        [FieldOffset(12)] public uint flags;
    }
    [DllImport("user32.dll",SetLastError=true)]
    static extern uint SendInput(uint count,ref Input data,int size);
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint key,uint map);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    public static bool Down(Keys key){return GetAsyncKeyState((int)key)<0;}
    public static bool Ready(IntPtr window){
        return window!=IntPtr.Zero&&window==Native.GetForegroundWindow()&&!Native.IsIconic(window)
            &&!Down(Keys.ControlKey)&&!Down(Keys.Menu)&&!Down(Keys.ShiftKey)&&!Down(Keys.LWin)&&!Down(Keys.RWin)
            &&!Down(Keys.F8)&&!Down(Keys.Escape);
    }
    public static bool Tap(IntPtr window,char key){
        ushort scan=(ushort)MapVirtualKey(key,0);
        if(scan==0||!Ready(window)||Down((Keys)key))return false;
        var data=new Input{type=1,scan=scan,flags=8};
        if(SendInput(1,ref data,40)!=1)return false;
        uint released;
        try{System.Threading.Thread.Sleep(20);}
        finally{
            data.flags=10;
            released=SendInput(1,ref data,40);
            if(released==0)released=SendInput(1,ref data,40);
        }
        return released==1;
    }
}

public partial class MainWindow {
    readonly Stopwatch macroWatch=Stopwatch.StartNew();
    IntPtr boundWindow;
    long waitUntil,bannerDue;
    void RunMacro(bool ok,bool frozen,int value){
        long now=macroWatch.ElapsedMilliseconds;
        if(BurstInput.Down(Keys.F8)){StopBoth();return;}
        if(BurstInput.Down(Keys.Escape))waitUntil=now+500;
        if(boundWindow!=IntPtr.Zero&&game.Window!=IntPtr.Zero&&game.Window!=boundWindow){
            StopMacro("已停止，游戏窗口改变");return;
        }
        if(clock.CheckingRestart||clock.AwaitingStart){
            pulse.Interval=75;hud.AutoStatus="自动 · 等待开局";return;
        }
        if(ok&&clock.Time==0){StopMacro("已结束");return;}
        bool near=macro.Near(clock.Time);
        pulse.Interval=near?15:75;
        string status="自动 · 等待同步";
        if((value>=0||game.State=="等待读数")&&near&&now>=waitUntil&&BurstInput.Ready(game.Window)){
            boundWindow=game.Window;
            var stage=BurstReader.Capture(game.Client);
            if(macro.CheckFull&&now>=bannerDue){
                stage.Full=VideoScan.CaptureFull(game.Client);
                bannerDue=now+55;
            }
            if(macroWatch.ElapsedMilliseconds-now>100||!BurstInput.Ready(game.Window))return;
            Cue before=macro.Current;
            int confirmed=macro.Confirmed;
            char key=macro.Sample(clock.Time,ok,value<clock.Time,game.Dim,frozen,stage,now);
            if(before!=null&&macro.Current!=before&&fight!=null)
                fight.Resolve(plan.Burst.IndexOf(before),macro,macro.Confirmed!=confirmed);
            if(key!=0&&!BurstInput.Down((Keys)key)){
                long sent=macroWatch.ElapsedMilliseconds;
                if(!BurstInput.Tap(boundWindow,key)){
                    StopMacro("已停止，按键发送失败");
                    RefreshTime(clock.Time,"自动已停 · 发键失败",false);
                    return;
                }
                if(fight!=null){
                    var row=fight.Rows[plan.Burst.IndexOf(macro.Current)];
                    row.Due=macro.Scheduled(macro.Current);
                    row.Tap(macro.Phase,clock.Time,sent);
                }
            }
            status=macro.Status;
        }else if(ok)status=near?"自动 · 暂停":macro.HasNotice(now)?macro.Status:"自动 · 等待节点";
        if(hud.AutoStatus!=status){hud.AutoStatus=status;hud.Invalidate();}
    }
}
