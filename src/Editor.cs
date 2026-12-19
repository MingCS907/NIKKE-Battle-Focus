using System;
using System.Drawing;
using System.Windows.Forms;

public partial class MainWindow {
    static readonly Color Navy=Color.FromArgb(18,31,48),Teal=Color.FromArgb(0,113,105),
        Muted=Color.FromArgb(80,98,119),Light=Color.FromArgb(232,239,245),Gold=Color.FromArgb(155,84,14);
    Panel editor;
    ComboBox profiles,timing;
    DataGridView bursts,actions;
    Button start,demo,reset,reviewButton;
    Label time,state,sync;
    TrackBar slider;
    CheckBox visibleBox,autoBox,rapidBox;
    static Font Face(int size,bool bold=false){
        return new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
    }
    static T Put<T>(Control parent,T child,int x,int y,int w,int h) where T:Control{
        child.SetBounds(x,y,w,h);parent.Controls.Add(child);return child;
    }
    static Label Caption(Control p,string text,int x,int y,int w,int h,Color c,int size=14,bool bold=false){
        return Put(p,new Label{Text=text,AutoSize=false,ForeColor=c,Font=Face(size,bold),
            TextAlign=ContentAlignment.MiddleLeft,BackColor=Color.Transparent},x,y,w,h);
    }
    static Button Btn(Control p,string title,int x,int y,int width,Action action,bool primary=false,int height=32){
        var b=Put(p,new Button{Text=title,FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,
            BackColor=primary?Teal:Light,ForeColor=primary?Color.White:Navy,Font=Face(14,true)},x,y,width,height);
        b.FlatAppearance.BorderSize=0;b.Click+=(o,e)=>action();return b;
    }
    static CheckBox Check(Control p,string title,int x,int y,int w,bool value){
        return Put(p,new CheckBox{Text=title,Checked=value,ForeColor=Navy,Cursor=Cursors.Hand},x,y,w,28);
    }
    static TrackBar Track(Control p,int x,int y,int width,int min,int max,int val){
        return Put(p,new TrackBar{Minimum=min,Maximum=max,Value=Math.Min(max,Math.Max(min,val)),TickStyle=TickStyle.None,AutoSize=false},x,y,width,30);
    }
    DataGridView Grid(int x,int width,string[] heads,int[] sizes,Color accent){
        var g=Put(editor,new DataGridView{
            AutoGenerateColumns=false,AllowUserToAddRows=true,AllowUserToResizeRows=false,
            RowHeadersVisible=false,MultiSelect=false,BorderStyle=BorderStyle.None,BackgroundColor=Color.White,
            GridColor=Light,CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal,
            ColumnHeadersBorderStyle=DataGridViewHeaderBorderStyle.None,ColumnHeadersHeight=30,
            ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
            EnableHeadersVisualStyles=false,SelectionMode=DataGridViewSelectionMode.CellSelect,
            EditMode=DataGridViewEditMode.EditOnEnter,ScrollBars=ScrollBars.Both},x,114,width,425);
        g.RowTemplate.Height=26;
        g.ColumnHeadersDefaultCellStyle=new DataGridViewCellStyle{Font=Face(13,true),BackColor=Light,
            ForeColor=Muted,Padding=new Padding(5,0,0,0),SelectionBackColor=Light,SelectionForeColor=Muted};
        g.DefaultCellStyle=new DataGridViewCellStyle{Padding=new Padding(5,0,0,0),ForeColor=Navy,Font=Face(14),
            SelectionBackColor=Color.FromArgb(194,234,230),SelectionForeColor=Navy};
        g.AlternatingRowsDefaultCellStyle.BackColor=Color.FromArgb(247,250,252);
        for(int i=0;i<heads.Length;i++){
            int j=g.Columns.Add("c"+i,heads[i]);
            var col=g.Columns[j];
            col.SortMode=DataGridViewColumnSortMode.NotSortable;col.Width=sizes[i];
            if(i==0){col.DefaultCellStyle.ForeColor=accent;col.DefaultCellStyle.Font=Face(14,true);}
            if(i==heads.Length-1)col.AutoSizeMode=DataGridViewAutoSizeColumnMode.Fill;
        }
        g.CellValueChanged+=(o,e)=>Changed();g.RowsRemoved+=(o,e)=>Changed();
        return g;
    }
    static void BindInputFormat(DataGridView grid,int timeColumn,int keyColumn){
        grid.CellParsing+=(o,e)=>{
            if(e.RowIndex<0||e.ColumnIndex<0||(e.ColumnIndex!=timeColumn&&e.ColumnIndex!=keyColumn))return;
            var cell=grid.Rows[e.RowIndex].Cells[e.ColumnIndex];
            string input=Convert.ToString(e.Value);
            try{
                string value=string.IsNullOrWhiteSpace(input)?"":e.ColumnIndex==timeColumn?
                    Cue.Stamp(Cue.Parse(input)):BurstMacro.Normalize(input);
                e.Value=value;e.ParsingApplied=true;
                if(cell.HasStyle&&cell.Style.BackColor==Color.MistyRose)cell.Style.BackColor=Color.Empty;
                cell.ErrorText="";
            }catch(FormatException ex){
                // Keep invalid input editable. ReadEditor also validates on save.
                cell.Style.BackColor=Color.MistyRose;
                cell.ErrorText=ex.Message;
            }
        };
    }
    void RowButtons(DataGridView g,int end){
        Btn(editor,"＋ 添加",end-140,74,74,()=>{
            g.Focus();g.CurrentCell=g.Rows[g.NewRowIndex].Cells[0];g.BeginEdit(true);
        },false,30);
        Btn(editor,"删除",end-60,74,60,()=>{
            var row=g.CurrentRow;
            if(row!=null&&!row.IsNewRow){g.EndEdit();g.Rows.Remove(row);}
        },false,30);
    }
    ContextMenuStrip DropMenu(string title,int x,int width){
        var menu=new ContextMenuStrip{Font=Face(14),ShowImageMargin=false,Padding=new Padding(4)};
        var button=Btn(editor,title+"  ▾",x,15,width,()=>{});
        button.Click+=(o,e)=>menu.Show(button,new Point(0,button.Height+3));
        button.Disposed+=(o,e)=>menu.Dispose();
        return menu;
    }
    static void MenuAction(ContextMenuStrip menu,string title,Action action){
        var item=new ToolStripMenuItem(title){Padding=new Padding(12,6,12,6)};
        item.Click+=(o,e)=>action();
        menu.Items.Add(item);
    }
    void RenamePlan(){
        if(!Commit())return;
        using(var dialog=new Form{Text="重命名方案",StartPosition=FormStartPosition.CenterParent,
            FormBorderStyle=FormBorderStyle.FixedDialog,ClientSize=new Size(380,154),
            MinimizeBox=false,MaximizeBox=false,BackColor=Color.White,Font=Face(14)}){
            Caption(dialog,"方案名称",20,10,325,30,Navy,15,true);
            var input=Put(dialog,new TextBox{Text=plan.Name,MaxLength=80,Font=Face(16)},20,46,340,32);
            dialog.CancelButton=Btn(dialog,"取消",156,100,96,dialog.Close);
            dialog.AcceptButton=Btn(dialog,"保存",264,100,96,()=>{
                string n=input.Text.Trim();
                if(n==""||cfg.Plans.Exists(p=>p!=plan&&p.Name==n)){
                    MessageBox.Show(dialog,"请输入未使用的方案名称。",ProductTitle);return;
                }
                dialog.DialogResult=DialogResult.OK;
            },true);
            if(dialog.ShowDialog(this)==DialogResult.OK){
                plan.Name=input.Text.Trim();Reload();Commit();
            }
        }
    }
    void Build(){
        Text=ProductTitle;Font=Face(14);ForeColor=Navy;BackColor=Color.White;
        StartPosition=FormStartPosition.CenterScreen;AutoScaleMode=AutoScaleMode.None;
        FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;
        ClientSize=new Size(1036,714);AutoScroll=true;
        var top=Put(this,new Panel{BackColor=Navy},0,0,1036,70);
        Caption(top,ProductTitle,20,10,245,50,Color.White,23,true);
        time=Caption(top,"03:00",371,6,130,57,Color.White,33,true);
        time.TextAlign=ContentAlignment.MiddleCenter;
        sync=Caption(top,"",238,18,138,34,Color.FromArgb(96,229,210),14,true);
        sync.TextAlign=ContentAlignment.MiddleRight;
        rapidBox=Check(top,"速点宏",511,21,96,false);
        rapidBox.ForeColor=Color.White;rapidBox.Font=Face(16,true);
        rapidBox.CheckedChanged+=(o,e)=>UpdateRapid();
        autoBox=Check(top,"自动爆裂",611,21,106,false);
        autoBox.ForeColor=Color.White;autoBox.Font=Face(16,true);
        autoBox.CheckedChanged+=(o,e)=>{
            if(!autoBox.Checked)StopMacro();
            autoBox.ForeColor=autoBox.Checked?Color.FromArgb(110,239,213):Color.White;
        };
        timing=Put(top,new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Font=Face(14),AccessibleName="爆裂策略"},723,21,112,32);
        timing.Items.AddRange(new object[]{"有爆就开","严格按轴"});
        timing.SelectedIndex=cfg.StrictTiming?1:0;
        timing.SelectedIndexChanged+=(o,e)=>{cfg.StrictTiming=timing.SelectedIndex==1;
            state.Text=cfg.StrictTiming?"严格按轴 · 保留原定时间，偏离时提醒，重开由你决定":"有爆就开 · 首轮按轴，之后根据全爆裂时间自动顺延";};
        start=Btn(top,"开始实战",848,14,168,ToggleBattle,true,42);
        editor=Put(this,new Panel(),0,70,1036,578);
        Caption(editor,"当前方案",20,15,74,32,Muted,14,true);
        profiles=Put(editor,new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Font=Face(16)},99,17,275,30);
        profiles.SelectedIndexChanged+=(o,e)=>{
            if(editing||profiles.SelectedIndex<0||cfg.Current==profiles.SelectedIndex)return;
            int target=profiles.SelectedIndex;
            if(Commit()){cfg.Current=target;Reload();}
            else{editing=true;profiles.SelectedIndex=cfg.Current;editing=false;}
        };
        var manage=DropMenu("方案管理",386,112);
        MenuAction(manage,"复制分享码",CopyCurrent);
        manage.Items.Add(new ToolStripSeparator());
        MenuAction(manage,"重命名方案",RenamePlan);
        MenuAction(manage,"复制方案",()=>{if(Commit()){var p=ReadEditor();p.Name+=" 副本";AddPlan(p);}});
        manage.Items.Add(new ToolStripSeparator());
        MenuAction(manage,"删除方案",Remove);
        var create=DropMenu("新建与导入",508,124);
        MenuAction(create,"爆裂轴预设",OpenGenerator);
        MenuAction(create,"视频打轴",FromVideo);
        create.Items.Add(new ToolStripSeparator());
        MenuAction(create,"导入分享码",ImportShare);
        MenuAction(create,"导入轴表",Import);
        Btn(editor,"队伍与按键",642,15,125,SetupTeam);
        Btn(editor,"撤销修改",800,15,99,Reload);
        Btn(editor,"保存方案",909,15,107,()=>{if(Commit())state.Text="已保存  ·  "+plan.Name;},true);
        Put(editor,new Panel{BackColor=Light},20,62,996,1);
        Caption(editor,"爆裂顺序",20,70,138,36,Teal,18,true);
        var batch=Btn(editor,"批量按键",354,74,96,SetupMacro,false,30);
        batch.ForeColor=Teal;batch.BackColor=Color.FromArgb(227,247,243);
        Caption(editor,"BOSS 行动",619,70,180,36,Gold,18,true);
        bursts=Grid(20,579,new[]{"剩余","Ⅰ 角色","Ⅱ 角色","Ⅲ 角色","按键"},new[]{73,118,118,118,132},Teal);
        var keyStyle=bursts.Columns[4].DefaultCellStyle;
        keyStyle.ForeColor=Teal;keyStyle.Font=Face(15,true);
        keyStyle.BackColor=Color.FromArgb(227,247,243);
        actions=Grid(619,397,new[]{"剩余","应对提示","播报"},new[]{60,190,128},Gold);
        bursts.CellValueChanged+=(o,e)=>{
            if(editing||plan==null||plan.Lineup==null||e.RowIndex<0||e.ColumnIndex<1||e.ColumnIndex>3)return;
            var cells=bursts.Rows[e.RowIndex].Cells;
            var team=plan.Lineup;
            cells[4].Value=team.Combination(team.Find(Convert.ToString(cells[1].Value)),
                team.Find(Convert.ToString(cells[2].Value)),team.Find(Convert.ToString(cells[3].Value)));
            cells[4].ErrorText="";cells[4].Style.BackColor=Color.Empty;
        };
        BindInputFormat(bursts,0,4);
        BindInputFormat(actions,0,-1);
        RowButtons(bursts,599);RowButtons(actions,1016);
        state=Caption(editor,"",20,539,560,35,Muted,13);
        Caption(editor,"按键按Ⅰ → Ⅱ → Ⅲ填写，如 QQW，仅提示可留空。\nBOSS 行动「播报」留空时自动简化，填写则原样朗读。",619,533,400,40,Muted,13);
        var foot=Put(this,new Panel{BackColor=Color.FromArgb(242,246,250)},0,648,1036,66);
        demo=Btn(foot,"开始演练",20,16,105,()=>{
            if(mode==Mode.Practice)ChangeMode(Mode.Preview);
            else if(Commit())ChangeMode(Mode.Practice);
        },false,34);
        reset=Btn(foot,"重置",134,16,62,()=>{slider.Value=0;ChangeMode(Mode.Preview);},false,34);
        Caption(foot,"03:00",220,17,50,32,Muted,13);
        slider=Track(foot,267,20,296,0,180,0);
        Caption(foot,"00:00",568,17,50,32,Muted,13);
        slider.Scroll+=(o,e)=>{
            if(mode==Mode.Practice){demoStart=slider.Value;elapsed.Restart();}
            else if(dirty){try{hud.Plan=ReadEditor();}catch(FormatException){}}
            RefreshTime(180-slider.Value,mode==Mode.Practice?"演练中":"演练预览",mode==Mode.Practice);
        };
        visibleBox=Check(foot,"显示悬浮窗",649,19,120,false);
        visibleBox.CheckedChanged+=(o,e)=>{if(visibleBox.Checked)hud.Show();else hud.Hide();};
        reviewButton=Btn(foot,"实战复盘",773,16,113,OpenReview,false,34);
        reviewButton.ForeColor=Teal;
        Btn(foot,"界面设置",895,16,121,OpenPreferences,false,34);
        using(var g=CreateGraphics()){
            float scale=Math.Max(1,Math.Min(g.DpiX/96f,Math.Min((Screen.PrimaryScreen.WorkingArea.Height-52)/714f,
                (Screen.PrimaryScreen.WorkingArea.Width-26)/1036f)));
            if(scale>1.05){
                Scale(new SizeF(scale,scale));
                foreach(var grid in new[]{bursts,actions}){
                    grid.RowTemplate.Height=(int)(26*scale);grid.ColumnHeadersHeight=(int)(30*scale);
                    foreach(DataGridViewColumn col in grid.Columns)if(col.AutoSizeMode!=DataGridViewAutoSizeColumnMode.Fill)col.Width=(int)(col.Width*scale);
                }
            }
        }
        var area=Screen.PrimaryScreen.WorkingArea;
        ClientSize=new Size(Math.Min(ClientSize.Width,area.Width-24),Math.Min(ClientSize.Height,area.Height-45));
    }
}
