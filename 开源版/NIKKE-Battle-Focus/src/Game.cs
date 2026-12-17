using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal static class Native {
    public delegate bool Visitor(IntPtr window,IntPtr state);
    [DllImport("user32.dll")] public static extern bool EnumWindows(Visitor callback,IntPtr state);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr window,out int pid);
    [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr window,out Rectangle rect);
    [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr window,ref Point pt);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h,int key);
    [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h,int key,int value);
    [DllImport("user32.dll")] public static extern bool SetLayeredWindowAttributes(IntPtr h,uint key,byte opacity,uint flags);
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h,int id,uint mods,Keys key);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h,int id);
}

public class Game {
    public IntPtr Window;
    public Rectangle Client;
    public string State;
    public bool Dim {get{return reader.Peak<95;}}
    readonly TimerReader reader=new TimerReader();
    readonly Stopwatch search=Stopwatch.StartNew();
    bool searched;
    public static Rectangle BoundsOf(IntPtr h){
        Rectangle r;
        var origin=Point.Empty;
        if(!Native.GetClientRect(h,out r)||!Native.ClientToScreen(h,ref origin))return Rectangle.Empty;
        return new Rectangle(origin,r.Size);
    }
    // Match all nikke.exe PIDs, then prefer foreground and largest visible client.
    public static IntPtr Locate(){
        var ids=new HashSet<int>();
        foreach(Process p in Process.GetProcessesByName("nikke"))using(p)ids.Add(p.Id);
        IntPtr found=IntPtr.Zero,front=Native.GetForegroundWindow();
        long size=0;
        Native.EnumWindows(delegate(IntPtr h,IntPtr state){
            int pid;Native.GetWindowThreadProcessId(h,out pid);
            if(!ids.Contains(pid)||!Native.IsWindowVisible(h)||Native.IsIconic(h))return true;
            Rectangle r=BoundsOf(h);
            if(r.Width<320||r.Height<200)return true;
            long area=(long)r.Width*r.Height;
            if(h==front||area>size){found=h;size=area;}
            return h!=front;
        },IntPtr.Zero);
        return found;
    }
    public static Rectangle Area(Rectangle client,Settings s){
        if(s.DigitWidth<=0)
            return TimerReader.Area(client,Math.Min(client.Width/1920.0,client.Height/1080.0));
        double k=client.Width*s.DigitWidth/44;
        int x=client.Left+(int)Math.Round(client.Width*s.AnchorX);
        int y=client.Top+(int)Math.Round(client.Height*s.AnchorY);
        return new Rectangle(x-(int)Math.Round(32*k),y-(int)Math.Round(13.5*k),
            (int)Math.Round(64*k),(int)Math.Round(27*k));
    }
    // A short, bright loading bar on black, running almost edge to edge.
    // Sample a narrow strip only after the battle clock has disappeared.
    public static bool LoadingBar(Bitmap band){
        int y=band.Height/2,w=band.Width;
        if(w<320||y<2)return false;
        for(int i=0;i<=10;i++){
            int x=w*(3+94*i/10)/100;
            Color line=band.GetPixel(x,y);
            int level=line.G;
            if(Math.Abs(line.R-level)>18||Math.Abs(line.B-level)>18)return false;
            if(i==0||i==10){
                if(level>32)return false;
            }else if(level<35||level>95&&level<160)return false;
            if(band.GetPixel(x,1).G>34||band.GetPixel(x,band.Height-2).G>34)return false;
        }
        return band.GetPixel(w/16,y).G>=160;
    }
    public bool IsLoading(){
        int h=Math.Max(4,(int)Math.Round(Client.Height*14.0/1080));
        int y=Client.Top+(int)Math.Round(Client.Height*1001.0/1080);
        using(var band=new Bitmap(Client.Width,2*h+1)){
            using(var g=Graphics.FromImage(band))g.CopyFromScreen(Client.Left,y-h,0,0,band.Size);
            return LoadingBar(band);
        }
    }
    public int Sample(Settings s,int previous){
        if(!searched||search.ElapsedMilliseconds>1000){
            searched=true;search.Restart();Window=Locate();
        }
        if(Window==IntPtr.Zero){State="等待游戏窗口";return -1;}
        if(Window!=Native.GetForegroundWindow()||Native.IsIconic(Window)){
            State="请切回游戏";return -1;
        }
        Client=BoundsOf(Window);
        var rect=Area(Client,s);
        if(!Client.Contains(rect)||rect.Width<24 || rect.Width>800 || rect.Height<10){
            State="请校准时间区";return -1;
        }
        using(var bmp=new Bitmap(rect.Width,rect.Height,PixelFormat.Format32bppArgb)){
            using(var g=Graphics.FromImage(bmp))g.CopyFromScreen(rect.Location,Point.Empty,rect.Size);
            reader.Previous=previous;
            int value=reader.Read(bmp);
            State=value<0?"等待读数":"正在校时";return value;
        }
    }
}

public sealed class Calibrate : Form {
    Point start;
    public Rectangle Target;
    bool down;
    public Calibrate(Rectangle client){
        StartPosition=FormStartPosition.Manual;FormBorderStyle=FormBorderStyle.None;
        TopMost=true;ShowInTaskbar=false;Bounds=client;BackColor=Color.Black;Opacity=.4;
        Cursor=Cursors.Cross;DoubleBuffered=true;
        KeyDown+=(o,e)=>{if(e.KeyCode==Keys.Escape)Close();};
        MouseDown+=(o,e)=>{down=true;start=e.Location;};
        MouseMove+=(o,e)=>{
            if(!down)return;
            Target=Rectangle.FromLTRB(Math.Min(start.X,e.X),Math.Min(start.Y,e.Y),
                Math.Max(start.X,e.X),Math.Max(start.Y,e.Y));Invalidate();
        };
        MouseUp+=(o,e)=>{
            down=false;
            if(Target.Width>=17&&Target.Height>=6 && ClientRectangle.Contains(Target)){
                DialogResult=DialogResult.OK;Close();
            }
        };
    }
    protected override void OnPaint(PaintEventArgs e){
        using(var f=new Font("Microsoft YaHei UI",16,FontStyle.Bold))
            e.Graphics.DrawString("紧贴右上角 02:59 数字边缘拖框，排除时钟和暂停图标。Esc 取消",f,Brushes.White,24,Height/2);
        using(var pen=new Pen(Color.Cyan,2))e.Graphics.DrawRectangle(pen,Target);
    }
}
