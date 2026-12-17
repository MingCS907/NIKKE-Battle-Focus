using System;
using System.Linq;
using System.Drawing;
using System.Collections.Generic;
using System.Windows.Forms;

public partial class MainWindow {
    void OpenReview(){
        if(mode!=Mode.Preview)return;
        bool visible=hud.Visible;
        if(visible)hud.Hide();
        try{
            using(var view=new ReviewEditor(reviews.Items,reviews.Error)){
                if(view.ShowDialog(this)==DialogResult.OK&&Commit()){
                    autoBox.Checked=false;slider.Value=0;AddPlan(view.Result);
                }
            }
        }finally{if(visible)hud.Show();}
    }

    public sealed class ReviewEditor : Form {
        readonly ComboBox history;
        readonly Label summary,detail,help,empty;
        readonly Button save,events;
        readonly DataGridView grid;
        readonly ListBox notes;
        public Plan Result;
        public ReviewEditor(List<FightLog> records,string error){
            Text="实战复盘";Font=Face(14);BackColor=Color.White;ForeColor=Navy;
            FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=false;MinimizeBox=false;
            StartPosition=FormStartPosition.CenterParent;AutoScaleMode=AutoScaleMode.None;
            ClientSize=new Size(980,640);
            var head=Put(this,new Panel{BackColor=Navy},0,0,980,68);
            Caption(head,"实战复盘",20,10,128,48,Color.White,23,true);
            history=Put(head,new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Font=Face(15)},161,20,632,32);
            Caption(head,"本地保留最近 20 局",815,15,159,38,Color.FromArgb(161,226,218),14);
            summary=Caption(this,"",20,77,775,36,Teal,15,true);
            events=Btn(this,"同步记录",807,79,153,()=>ShowEvents(grid.Visible));
            grid=Put(this,new DataGridView{
                ReadOnly=true,MultiSelect=false,RowHeadersVisible=false,ColumnHeadersHeight=32,
                EnableHeadersVisualStyles=false,ColumnHeadersBorderStyle=DataGridViewHeaderBorderStyle.None,
                BorderStyle=BorderStyle.None,AllowUserToAddRows=false,AllowUserToDeleteRows=false,
                AllowUserToResizeRows=false,AllowUserToResizeColumns=false,BackgroundColor=Color.White,
                SelectionMode=DataGridViewSelectionMode.FullRowSelect,GridColor=Light,
                CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal,
                ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing
            },20,122,940,362);
            grid.RowTemplate.Height=30;
            grid.ColumnHeadersDefaultCellStyle=new DataGridViewCellStyle{Font=Face(13,true),BackColor=Light,
                ForeColor=Muted,Alignment=DataGridViewContentAlignment.MiddleCenter,SelectionBackColor=Light};
            grid.DefaultCellStyle=new DataGridViewCellStyle{Alignment=DataGridViewContentAlignment.MiddleCenter,
                Font=Face(14),ForeColor=Navy,SelectionBackColor=Color.FromArgb(208,242,235),SelectionForeColor=Navy};
            grid.AlternatingRowsDefaultCellStyle.BackColor=Color.FromArgb(247,250,252);
            string[] titles={"轮次","爆裂顺序","按键","原计划","首按 Ⅰ","偏移","全爆裂","重试","结果","新方案"};
            int[] widths={55,205,73,84,79,70,84,62,119,88};
            for(int i=0;i<titles.Length;i++){
                var col=grid.Columns[grid.Columns.Add("c"+i,titles[i])];
                col.Width=widths[i];col.SortMode=DataGridViewColumnSortMode.NotSortable;
            }
            grid.Columns[1].DefaultCellStyle.Alignment=DataGridViewContentAlignment.MiddleLeft;
            grid.Columns[9].DefaultCellStyle.ForeColor=Teal;
            grid.Columns[9].DefaultCellStyle.Font=Face(14,true);
            notes=Put(this,new ListBox{BorderStyle=BorderStyle.None,Visible=false,Font=Face(15),
                BackColor=Color.FromArgb(247,250,252),ForeColor=Navy,IntegralHeight=false},20,122,940,362);
            empty=Caption(this,"暂无实战记录。开始实战并同步到倒计时后，重开、归零或停止同步都会保存本局。",20,224,940,92,Muted,16);
            empty.TextAlign=ContentAlignment.MiddleCenter;
            empty.Visible=records.Count==0;
            if(empty.Visible)empty.BringToFront();
            detail=Caption(this,"",20,492,940,31,Navy,14,true);
            help=Caption(this,"",20,522,940,29,Muted,13);
            var foot=Put(this,new Panel{BackColor=Color.FromArgb(242,246,250)},0,562,980,78);
            Caption(foot,error!=""?error:"新方案按全爆裂前 1 秒估算，最早取首按时间。未确认或冲突的轮次保留原时间。",20,6,634,36,error!=""?Gold:Muted,13);
            Caption(foot,"沿用本局的队伍、按键和 BOSS 行动，原方案保持不变。",20,34,630,28,Muted,13);
            CancelButton=Btn(foot,"关闭",665,20,96,Close,false,38);
            save=Btn(foot,"根据本局新建方案",773,20,187,()=>{DialogResult=DialogResult.OK;},true,38);
            grid.SelectionChanged+=(o,e)=>ShowDetail();
            history.SelectedIndexChanged+=(o,e)=>LoadFight();
            foreach(var r in records)history.Items.Add(r);
            if(records.Count!=0)history.SelectedIndex=0;
            else history.Enabled=events.Enabled=save.Enabled=false;
        }
        FightLog Selected{get{return (FightLog)history.SelectedItem;}}
        void ShowEvents(bool open){
            grid.Visible=!open;notes.Visible=open;
            events.Text=open?"返回轮次明细":"同步记录  ("+Selected.Events.Count+")";
            if(open){
                detail.Text="按发生顺序显示，左侧是游戏剩余时间。";
                help.Text="仅提示模式记录识别到的全爆裂，不推测手动按键或角色。";
            }else ShowDetail();
        }
        void ShowDetail(){
            if(notes.Visible||grid.CurrentRow==null||Selected==null)return;
            int i=grid.CurrentRow.Index;
            if(i>=Selected.Rows.Count)return;
            var row=Selected.Rows[i];
            detail.Text="第 "+(i+1)+" 轮     "+row.Detail(Selected.Source.Burst[i]);
            help.Text="偏移按首按 Ⅰ 与原计划计算。上方的毫秒数从本轮首次发键算起，× 表示发送次数。";
        }
        static string Stamp(int t){return t<0?"—":Cue.Stamp(t);}
        void LoadFight(){
            var f=Selected;
            grid.Rows.Clear();notes.Items.Clear();help.Text=detail.Text="";
            Result=f.Adjusted();
            int confirmed=f.Rows.Count(r=>r.Full>=0);
            int attempted=f.Rows.Count(r=>r.Taps.Sum()>0||r.Full>=0);
            string stats=attempted==0?"未记录自动按键":string.Format("已确认 {0} / {1} 轮   ({2:0}%)",confirmed,attempted,100.0*confirmed/attempted);
            summary.Text=f.Strategy+"     "+Stamp(f.Start)+" → "+Stamp(f.End)+"        "+stats+"        重试 "+f.Rows.Sum(r=>r.Retries())+" 次";
            for(int i=0;i<f.Rows.Count;i++){
                Cue c=f.Source.Burst[i];var r=f.Rows[i];
                int diff=c.At-r.First[0];
                string offset=r.First[0]<0?"—":diff==0?"准时":diff>0?"晚 "+diff+" 秒":"早 "+(-diff)+" 秒";
                int at=Result.Burst[i].At;
                int n=grid.Rows.Add(i+1,c.Combo,c.Keys,Stamp(c.At),Stamp(r.First[0]),offset,Stamp(r.Full),
                    r.Retries(),r.Result,Stamp(at));
                var cells=grid.Rows[n].Cells;
                cells[8].Style.ForeColor=r.Full<0&&r.Retries()==0?Muted:r.Result=="已确认"?Teal:Gold;
                if(at!=c.At)cells[9].Style.BackColor=Color.FromArgb(227,247,243);
                if(r.Suggested(c.At)!=at)cells[9].ToolTipText="修正后与其他轮次冲突，保留原时间";
                if(r.Due>=0)cells[3].ToolTipText="本轮执行节点  "+Stamp(r.Due);
            }
            foreach(string msg in f.Events)notes.Items.Add(msg);
            if(notes.Items.Count==0)notes.Items.Add("本局没有额外同步事件。");
            save.Enabled=f.Rows.Any(r=>r.Full>0&&r.First[0]>=0);
            ShowEvents(f.Strategy=="仅提示"||f.Rows.Count==0);
            if(grid.Rows.Count>0)grid.CurrentCell=grid.Rows[0].Cells[0];
        }
    }
}
