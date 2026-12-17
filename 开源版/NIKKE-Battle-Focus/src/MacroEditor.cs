using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

public partial class MainWindow {
    BurstMacro macro;
    void SetupMacro(){
        if(mode!=Mode.Preview||!Commit())return;
        if(plan.Burst.Count==0){Warn("请先填写爆裂时间或导入方案。");return;}
        bool show=hud.Visible;
        if(show)hud.Hide();
        try{
            using(var dialog=new MacroEditor(plan)){
                if(dialog.ShowDialog(this)!=DialogResult.OK)return;
                for(int i=0;i<plan.Burst.Count;i++)plan.Burst[i].Keys=dialog.Result[i];
                Reload();
                if(Commit())state.Text="已保存按键  ·  勾选自动爆裂后点击开始实战";
            }
        }finally{if(show)hud.Show();}
    }

    void BeginMacro(){
        macro=new BurstMacro(plan,cfg.StrictTiming);
        hud.Automatic=macro;hud.AutoStatus=macro.Status;
        bannerDue=0;
    }
    void ToggleBattle(){
        if(mode==Mode.Game){ChangeMode(Mode.Preview);return;}
        if(mode!=Mode.Preview||!Commit())return;
        if(autoBox.Checked){
            if(plan.Burst.Count==0){Warn("请先填写爆裂时间，或取消勾选「自动爆裂」。");return;}
            int i=plan.Burst.FindIndex(c=>c.Keys.Length==0);
            if(i>=0){
                bursts.CurrentCell=bursts.Rows[i].Cells[4];bursts.Focus();
                Warn("第 "+(i+1)+" 轮（"+Cue.Stamp(plan.Burst[i].At)+"）缺少按键。请填写三个键，如 QQW，或取消勾选「自动爆裂」。");
                return;
            }
            if(!ReserveStopKey()){
                Warn("F8 已被占用，无法注册急停键。请释放 F8 或取消勾选「自动爆裂」。");return;
            }
            boundWindow=IntPtr.Zero;waitUntil=0;
            BeginMacro();
        }
        SetLocked(true);
        ChangeMode(Mode.Game);
        WindowState=FormWindowState.Minimized;
    }
    void StopMacro(string why="已关闭"){
        if(macro==null)return;
        if(fight!=null){
            fight.Event(clock.Time,"自动爆裂"+why);
            if(macro.Current!=null)fight.Rows[plan.Burst.IndexOf(macro.Current)].Result="中断";
        }
        macro=null;hud.Automatic=null;
        ReleaseStopKey();
        pulse.Interval=125;
        hud.AutoStatus="";
        hud.Invalidate();
        autoBox.Checked=false;
        autoBox.Enabled=mode==Mode.Preview;
        state.Text="自动爆裂"+why+"  ·  未发送后续按键";
    }

    public sealed class MacroEditor : Form {
        public string[] Result;
        readonly DataGridView grid;
        readonly TextBox cycle;
        readonly Label info;
        public MacroEditor(Plan plan){
            Text="批量按键  /  "+plan.Name;Font=Face(14);BackColor=Color.White;ForeColor=Navy;
            FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=false;MinimizeBox=false;
            StartPosition=FormStartPosition.CenterParent;AutoScaleMode=AutoScaleMode.None;
            ClientSize=new Size(762,638);AutoScroll=true;
            var head=Put(this,new Panel{BackColor=Navy},0,0,762,80);
            Caption(head,"批量按键",20,7,150,35,Color.White,22,true);
            Caption(head,plan.Name+"   /   "+plan.Burst.Count+" 轮",165,10,452,33,Color.FromArgb(128,229,212),15,true);
            Caption(head,"F8  急停",646,10,110,32,Color.FromArgb(255,195,113),16,true);
            Caption(head,"按Ⅰ、Ⅱ、Ⅲ顺序填三个键。同阶段从左到右对应游戏快捷键，支持 A–Z、0–9。",21,42,720,28,Color.FromArgb(203,221,235));
            Caption(this,"批量填入",20,91,85,34,Navy,15,true);
            cycle=Put(this,new TextBox{CharacterCasing=CharacterCasing.Upper,Font=Face(16,true)},110,95,288,30);
            Btn(this,"循环填满",410,92,108,FillCycle,true);
            Btn(this,"恢复当前方案",530,92,134,()=>{for(int i=0;i<grid.Rows.Count;i++)grid.Rows[i].Cells[5].Value=plan.Burst[i].Keys;UpdateInfo();});
            Caption(this,"例如 QQQ QQW WQQ 每三轮循环。填完可逐行修改，开小红帽Ⅰ时只需改该轮的第一个键。",20,128,734,30,Muted,13);
            grid=Put(this,new DataGridView{AllowUserToAddRows=false,AllowUserToDeleteRows=false,
                AllowUserToResizeRows=false,RowHeadersVisible=false,MultiSelect=false,BorderStyle=BorderStyle.None,
                BackgroundColor=Color.White,GridColor=Light,CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal,
                ColumnHeadersBorderStyle=DataGridViewHeaderBorderStyle.None,ColumnHeadersHeight=32,
                ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                EnableHeadersVisualStyles=false,EditMode=DataGridViewEditMode.EditOnEnter},20,163,722,347);
            grid.RowTemplate.Height=30;
            grid.ColumnHeadersDefaultCellStyle=new DataGridViewCellStyle{Font=Face(13,true),BackColor=Light,ForeColor=Muted,SelectionBackColor=Light};
            grid.DefaultCellStyle=new DataGridViewCellStyle{Font=Face(14),ForeColor=Navy,SelectionBackColor=Color.FromArgb(197,238,229),
                SelectionForeColor=Navy,Padding=new Padding(5,0,0,0)};
            grid.AlternatingRowsDefaultCellStyle.BackColor=Color.FromArgb(247,250,252);
            string[] headers={"轮次","剩余","Ⅰ 角色","Ⅱ 角色","Ⅲ 角色","按键（可编辑）","执行顺序"};
            int[] widths={52,74,108,108,108,115,128};
            for(int i=0;i<headers.Length;i++){
                var col=new DataGridViewTextBoxColumn{HeaderText=headers[i],ReadOnly=i!=5,Width=widths[i],
                    SortMode=DataGridViewColumnSortMode.NotSortable};
                if(i==5){col.DefaultCellStyle.Font=Face(16,true);col.DefaultCellStyle.BackColor=Color.FromArgb(227,247,243);
                    col.DefaultCellStyle.ForeColor=Teal;}
                if(i==6){col.AutoSizeMode=DataGridViewAutoSizeColumnMode.Fill;col.DefaultCellStyle.ForeColor=Teal;}
                grid.Columns.Add(col);
            }
            foreach(var c in plan.Burst)grid.Rows.Add(grid.Rows.Count+1,Cue.Stamp(c.At),c.I,c.II,c.III,c.Keys,"");
            grid.CurrentCell=grid.Rows[0].Cells[5];
            info=Caption(this,"",20,512,720,32,Teal,14,true);
            grid.CellValueChanged+=(o,e)=>{if(e.ColumnIndex==5)UpdateInfo();};
            BindInputFormat(grid,-1,5);
            Caption(this,"仅前台游戏发键。请关闭游戏内自动爆裂，勿遮挡右上角时间和右侧技能栏。",20,542,720,26,Muted,13);
            Btn(this,"取消",20,580,86,Close,false,38);
            Btn(this,"保存按键",567,580,175,Save,true,38);
            UpdateInfo();
            var area=Screen.PrimaryScreen.WorkingArea;
            ClientSize=new Size(Math.Min(762,area.Width-24),Math.Min(638,area.Height-49));
        }
        void FillCycle(){
            try{
                var list=BurstMacro.Cycle(cycle.Text);
                grid.EndEdit();
                for(int i=0;i<grid.Rows.Count;i++){
                    grid.Rows[i].Cells[5].Value=list[i%list.Length];
                    grid.Rows[i].Cells[5].ErrorText="";
                    grid.Rows[i].Cells[5].Style.BackColor=Color.Empty;
                }
                UpdateInfo();
            }catch(FormatException e){info.Text=e.Message;info.ForeColor=Gold;}
        }
        void UpdateInfo(){
            int count=0,invalid=0;
            foreach(DataGridViewRow row in grid.Rows){
                try{
                    string s=BurstMacro.Normalize(Convert.ToString(row.Cells[5].Value));
                    if(s.Length==3)count++;
                    row.Cells[6].Value=s==""?"待填写":string.Join(" → ",s.ToCharArray());
                }catch(FormatException){invalid++;row.Cells[6].Value="需修改";}
            }
            info.ForeColor=invalid>0?Gold:Teal;
            info.Text=invalid>0?invalid+" 轮格式错误，每轮请填三个字母或数字。":"已配置 "+count+" / "+grid.Rows.Count+" 轮    ·    自动实战前需填完每一轮，演练只显示按键。";
        }
        void Save(){
            grid.EndEdit();
            Result=new string[grid.Rows.Count];
            foreach(DataGridViewRow row in grid.Rows){
                try{
                    string keys=BurstMacro.Normalize(Convert.ToString(row.Cells[5].Value));
                    Result[row.Index]=keys;
                }catch(FormatException e){
                    grid.CurrentCell=row.Cells[5];info.Text="第 "+(row.Index+1)+" 轮    "+e.Message;info.ForeColor=Gold;return;
                }
            }
            DialogResult=DialogResult.OK;
        }
    }
}
