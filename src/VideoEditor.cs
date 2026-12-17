using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

public partial class MainWindow {
    void FromVideo(){
        if(!Commit())return;
        using(var picker=new OpenFileDialog{
            Title="选择单场录像（16:9 游戏画面，可带固定黑边，最多 15 分钟）",
            Filter="本地录像|*.mp4;*.mkv;*.mov;*.flv;*.m4s;*.webm;*.avi|所有文件|*.*"}){
            string videos=Path.Combine(Application.StartupPath,"视频");
            if(Directory.Exists(videos))picker.InitialDirectory=videos;
            if(picker.ShowDialog(this)!=DialogResult.OK)return;
            bool restore=hud.Visible;
            if(restore)hud.Hide();
            try{
                using(var form=new VideoEditor(picker.FileName,cfg.SkillKeys)){
                    if(form.ShowDialog(this)==DialogResult.OK){
                        if(form.Result.Lineup!=null)cfg.SkillKeys=form.Result.Lineup.Keys;
                        autoBox.Checked=false;slider.Value=0;AddPlan(form.Result);
                    }
                }
            }finally{if(restore)hud.Show();}
        }
    }

    public sealed class VideoEditor:Form {
        readonly CancellationTokenSource stop=new CancellationTokenSource();
        readonly string path;
        readonly Label status,position,advice;
        readonly TrackBar seek;
        readonly Button confirm,export,share,addAction,addBurst,discard;
        readonly CheckBox scorpion;
        readonly PictureBox picture;
        readonly PictureBox[] cuts=new PictureBox[3];
        readonly DataGridView timeline,boss;
        readonly ProgressBar progress;
        readonly TextBox title;
        readonly TextBox[] roleNames=new TextBox[DetectedBurst.RoleCount];
        VideoScan scan;
        readonly Button teamButton;
        readonly string initialKeys;
        Team team;
        int[] mapping;
        bool running,changing;
        public Plan Result;

        public VideoEditor(string video,string keys="QWE"){
            initialKeys=keys;
            path=video;
            Text="视频打轴  /  "+Path.GetFileName(video);
            Font=Face(14);BackColor=Color.White;ForeColor=Navy;AutoScaleMode=AutoScaleMode.None;
            StartPosition=FormStartPosition.CenterParent;FormBorderStyle=FormBorderStyle.FixedDialog;
            MaximizeBox=false;MinimizeBox=true;ClientSize=new Size(1060,700);AutoScroll=true;
            var head=Put(this,new Panel{BackColor=Navy},0,0,1060,68);
            Caption(head,"视频打轴",20,10,153,46,Color.White,22,true);
            status=Caption(head,"正在本机解码…",173,8,765,50,Light,14);
            discard=Btn(head,"取消",952,17,88,()=>Close());
            progress=Put(this,new ProgressBar(),0,68,1060,5);
            var roles=Put(this,new Panel{Name="roles",BackColor=Color.FromArgb(237,246,246)},0,73,1060,55);
            for(int i=0;i<roleNames.Length;i++){
                int id=i+1,x=20+i*206;
                string label=DetectedBurst.Role(id);
                var link=Caption(roles,label,x+43,11,46,34,Teal,14,true);
                link.Cursor=Cursors.Hand;
                link.Click+=(o,e)=>ShowRole(id);
                var field=Put(roles,new TextBox{AccessibleName=label,Font=Face(15)},x+90,14,108,29);
                roleNames[i]=field;
                field.TextChanged+=(o,e)=>RefreshRole(id);
            }
            Caption(this,"爆裂顺序",20,134,115,32,Teal,18,true);
            Caption(this,"上方按左至右站位编号，点击编号查看动画。",128,135,345,30,Muted,13);
            teamButton=Btn(this,"队伍与按键",481,134,149,ConfigureTeam,true,31);
            timeline=Table(20,171,610,336,new[]{"视频位置","剩余","Ⅰ","Ⅱ","Ⅲ","按键","检查"},new[]{82,63,87,87,87,65,115});
            timeline.Columns[0].ReadOnly=timeline.Columns[5].ReadOnly=timeline.Columns[6].ReadOnly=true;
            timeline.Columns[6].DefaultCellStyle.ForeColor=Gold;
            timeline.Columns[5].DefaultCellStyle.ForeColor=Teal;
            timeline.SelectionChanged+=(o,e)=>SelectBurst();
            timeline.CellValueChanged+=(o,e)=>EditRole(e.RowIndex,e.ColumnIndex);
            Caption(this,"BOSS 行动",20,511,135,34,Gold,17,true);
            scorpion=Check(this,"引用内置蝎子行动轴",184,514,205,false);
            scorpion.Visible=false;
            scorpion.CheckedChanged+=(o,e)=>LoadBoss();
            Btn(this,"删选中爆裂",517,514,113,()=>DeleteRow(timeline),false,28);
            boss=Table(20,549,610,85,new[]{"剩余","应对提示"},new[]{86,500});
            BindInputFormat(timeline,1,-1);
            BindInputFormat(boss,0,-1);
            boss.SelectionChanged+=(o,e)=>{
                if(changing||scan==null||boss.CurrentRow==null)return;
                try{
                    int t=Cue.Parse(Convert.ToString(boss.CurrentRow.Cells[0].Value));
                    int index=scan.Film.FindIndex(x=>x.At==t);
                    if(index>=0)ShowFrame(index);
                }catch(FormatException){}
            };
            position=Caption(this,"画面预览",650,134,400,32,Navy,15,true);
            picture=Put(this,new PictureBox{BackColor=Navy,SizeMode=PictureBoxSizeMode.Zoom},650,171,390,220);
            seek=Track(this,645,397,400,0,1,0);
            seek.Scroll+=(o,e)=>ShowFrame(seek.Value);
            for(int i=0;i<3;i++){
                cuts[i]=Put(this,new PictureBox{BackColor=Light,SizeMode=PictureBoxSizeMode.Zoom},650+i*132,435,125,71);
                int n=i;
                cuts[i].Click+=(o,e)=>{
                    var cut=cuts[n].Tag as ClipFrame;
                    if(cut!=null)Display(cut);
                };
            }
            addBurst=Btn(this,"补记爆裂",650,514,119,()=>Insert(true));
            addAction=Btn(this,"补记行动",782,514,125,()=>Insert(false));
            Btn(this,"删选中行动",920,514,120,()=>DeleteRow(boss));
            advice=Caption(this,"正在识别局内时间与爆裂动画。视频仅在本机处理，完成后可拖动进度条检查画面。",650,551,390,82,Muted,13);
            Caption(this,"方案名",20,647,68,32,Muted);
            string name=Path.GetFileNameWithoutExtension(path);
            title=Put(this,new TextBox{Text=name.Substring(0,Math.Min(name.Length,36)),Font=Face(15)},92,650,370,30);
            share=Btn(this,"复制分享码",513,643,124,()=>{
                var p=ReadPlan();if(p!=null)CopyShare(this,p,status);
            },false,37);
            export=Btn(this,"导出 JSON",650,643,150,SaveFile,false,37);
            confirm=Btn(this,"导入为新方案",811,643,229,()=>{
                var p=ReadPlan();if(p==null)return;
                Result=p;DialogResult=DialogResult.OK;
            },true,37);
            SetEnabled(false);
            var area=Screen.PrimaryScreen.WorkingArea;
            ClientSize=new Size(Math.Min(1060,area.Width-38),Math.Min(700,area.Height-58));
            Shown+=(o,e)=>{if(scan==null)Run();};
            FormClosing+=(o,e)=>{
                if(running){e.Cancel=true;discard.Enabled=false;status.Text="正在停止解码…";stop.Cancel();}
            };
            FormClosed+=(o,e)=>{
                foreach(var p in cuts.Concat(new[]{picture}))if(p.Image!=null)p.Image.Dispose();
                stop.Dispose();
            };
        }
        DataGridView Table(int x,int y,int w,int h,string[] names,int[] widths){
            var g=Put(this,new DataGridView{ReadOnly=false,MultiSelect=false,BorderStyle=BorderStyle.None,
                AllowUserToAddRows=false,AllowUserToResizeRows=false,RowHeadersVisible=false,GridColor=Light,
                CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal,BackgroundColor=Light,
                ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                ColumnHeadersHeight=27,EnableHeadersVisualStyles=false,
                SelectionMode=DataGridViewSelectionMode.FullRowSelect,EditMode=DataGridViewEditMode.EditOnKeystrokeOrF2},x,y,w,h);
            g.ColumnHeadersDefaultCellStyle=new DataGridViewCellStyle{BackColor=Light,ForeColor=Muted,Font=Face(13,true),SelectionBackColor=Light};
            g.DefaultCellStyle=new DataGridViewCellStyle{ForeColor=Navy,SelectionBackColor=Color.FromArgb(197,237,231),
                SelectionForeColor=Navy,Font=Face(14),Padding=new Padding(3,0,0,0)};
            g.AlternatingRowsDefaultCellStyle.BackColor=Color.FromArgb(246,249,251);
            g.RowTemplate.Height=22;
            for(int i=0;i<names.Length;i++){
                var col=g.Columns[g.Columns.Add("v"+i,names[i])];
                col.SortMode=DataGridViewColumnSortMode.NotSortable;col.Width=widths[i];
            }
            g.Columns[names.Length-1].AutoSizeMode=DataGridViewAutoSizeColumnMode.Fill;
            g.Columns[names.Length==2?0:1].DefaultCellStyle.ForeColor=Teal;
            return g;
        }
        void SetEnabled(bool value){
            foreach(var box in roleNames)box.Enabled=value;
            teamButton.Enabled=seek.Enabled=addBurst.Enabled=addAction.Enabled=confirm.Enabled=share.Enabled=export.Enabled=value;
        }
        async void Run(){
            running=true;
            try{
                var result=await Task.Run(()=>VideoScan.Analyze(path,(ms,length)=>{
                    BeginInvoke((Action)(()=>{
                        if(!running||stop.IsCancellationRequested)return;
                        progress.Value=length<=0?0:Math.Min(99,(int)(100L*ms/length));
                        status.Text="本地分析中    "+Cue.Stamp(ms/1000)+"  /  "+(length<=0?"--:--":Cue.Stamp(length/1000))+
                            "      "+progress.Value+"%      正在读取倒计时和三段爆裂";
                    }));
                },stop.Token));
                if(!stop.IsCancellationRequested)LoadScan(result);
            }catch(OperationCanceledException){}
            catch(Exception ex){status.Text="分析未完成";advice.Text=ex.Message;}
            finally{
                running=false;discard.Text="关闭";
                if(stop.IsCancellationRequested)Close();
            }
        }
        public void LoadScan(VideoScan result){
            scan=result;progress.Value=100;discard.Text="关闭";
            if(scan.Film.Count==0){status.Text="未找到视频画面";return;}
            changing=true;
            timeline.Rows.Clear();manual.Clear();
            team=null;mapping=(int[])scan.SlotByGroup.Clone();
            foreach(var box in roleNames)box.Clear();
            var panel=Controls["roles"];
            foreach(var old in panel.Controls.OfType<PictureBox>().ToArray())old.Dispose();
            for(int slot=0;slot<5;slot++)PortraitBox(panel,scan.Portraits[slot],20+206*slot,7,40);
            seek.Maximum=scan.Film.Count-1;
            foreach(var b in scan.Bursts){
                int i=timeline.Rows.Add(b.Start.Position,Cue.Stamp(b.At),b.Names[0],b.Names[1],b.Names[2],"",b.Flag);
                timeline.Rows[i].Tag=b;
                for(int j=0;j<3;j++){
                    int id=DetectedBurst.RoleId(b.Names[j]);
                    if(id!=0)LinkRole(timeline.Rows[i].Cells[j+2],id);
                }
            }
            scorpion.Visible=scan.Scorpion;
            changing=false;LoadBoss();
            status.Text=string.Format("找到 {0} 轮爆裂    ·    {1} 条画面机制提示    ·    {2} 帧读到倒计时",scan.Bursts.Count,scan.Actions.Count,scan.Timed);
            if(scan.CropInfo.Length>0)status.Text+="    ·    "+scan.CropInfo;
            advice.Text=scan.Multiple?"检测到时间回跳。请先检查是否包含多场对局，建议剪成单场后重新分析。":
                scan.Timed==0?"未读到局内时间。请检查右上角倒计时是否清晰，去掉遮挡和不对称边框后重试。":
                scan.Bursts.Count==0?"未找到完整爆裂动画。请检查是否关闭了动画，可以拖动进度条手动补记。":
                "点击「队伍与按键」核对五个站位、爆裂阶段和自定义键位。待定动画请手动指定站位。双击表格可单独修正。";
            SetEnabled(true);ShowFrame(0);
            if(timeline.Rows.Count>0){timeline.CurrentCell=timeline.Rows[0].Cells[1];SelectBurst();}
        }
        void LoadBoss(){
            if(scan==null)return;
            changing=true;boss.Rows.Clear();
            foreach(var c in scorpion.Checked?Plan.Sample().Boss:scan.Actions)boss.Rows.Add(Cue.Stamp(c.At),c.Note);
            boss.ClearSelection();changing=false;
        }
        static void SetImage(PictureBox box,ClipFrame shot){
            var old=box.Image;box.Tag=shot;box.Image=shot==null?null:shot.Picture();
            if(old!=null)old.Dispose();
        }
        void Display(ClipFrame f){
            position.Text="视频 "+f.Position+"      局内 "+Cue.Stamp(f.At);
            SetImage(picture,f);
            int index=scan.Film.FindLastIndex(x=>x.Ms<=f.Ms);
            seek.Value=Math.Max(0,index);
        }
        void ShowFrame(int index){if(scan!=null)Display(scan.Film[index]);}
        void SelectBurst(){
            if(changing||timeline.CurrentRow==null)return;
            var b=timeline.CurrentRow.Tag as DetectedBurst;
            if(b==null)return;
            for(int n=0;n<3;n++)SetImage(cuts[n],b.Cuts[n]);
            Display(b.Start);
        }
        string DisplayName(int id){
            string name=roleNames[id-1].Text.Trim();
            return name.Length==0?DetectedBurst.Role(id):name;
        }
        // Store the group on each cell. Equal names, later renames and
        // individual corrections must not change other members' identity.
        void LinkRole(DataGridViewCell cell,int id){
            cell.Tag=id;
            cell.ToolTipText=DetectedBurst.Role(id);
            cell.Value=DisplayName(id);
        }
        void RefreshRole(int id){
            if(changing)return;
            changing=true;
            try{
                if(team!=null)team.Names[id-1]=roleNames[id-1].Text.Trim();
                foreach(DataGridViewRow row in timeline.Rows){
                    for(int j=2;j<=4;j++)if(Equals(row.Cells[j].Tag,id))
                        row.Cells[j].Value=DisplayName(id);
                    UpdateRow(row);
                }
            }finally{changing=false;}
        }
        void EditRole(int index,int column){
            if(changing||index<0||column<2||column>4)return;
            var cell=timeline.Rows[index].Cells[column];
            string value=Convert.ToString(cell.Value).Trim();
            if(cell.Tag is int&&value==DisplayName((int)cell.Tag))return;
            int id=DetectedBurst.RoleId(value);
            changing=true;
            try{
                if(id!=0)LinkRole(cell,id);
                else{cell.Tag=null;cell.ToolTipText="";}
                var tags=timeline.Rows[index].Tag as DetectedBurst;
                if(tags!=null)manual.Add(cell);
                UpdateRow(timeline.Rows[index]);
            }finally{changing=false;}
        }
        readonly HashSet<DataGridViewCell> manual=new HashSet<DataGridViewCell>();
        void ConfigureTeam(){
            if(scan==null)return;
            timeline.EndEdit();
            var draft=new Team{Keys=team==null?initialKeys:team.Keys,Names=roleNames.Select(box=>box.Text.Trim()).ToArray()};
            if(team!=null)draft.Stages=(int[])team.Stages.Clone();
            else for(int i=0;i<5;i++)if(mapping[i]>0)draft.Stages[mapping[i]-1]|=scan.GroupStages[i];
            using(var form=new TeamEditor(draft,scan,mapping)){
                if(form.ShowDialog(this)==DialogResult.OK)ApplyTeam(form.Result,form.Mapping);
            }
        }
        internal void ApplyTeam(Team value,int[] map){
            team=value;mapping=(int[])map.Clone();changing=true;
            try{
                for(int i=0;i<5;i++)roleNames[i].Text=team.Names[i];
                foreach(DataGridViewRow row in timeline.Rows){
                    var b=row.Tag as DetectedBurst;
                    if(b!=null)for(int j=0;j<3;j++){
                        var cell=row.Cells[j+2];int group=b.Groups[j];
                        if(group>0&&!manual.Contains(cell)&&mapping[group-1]>0)LinkRole(cell,mapping[group-1]);
                    }
                    UpdateRow(row);
                }
            }finally{changing=false;}
            int count=timeline.Rows.Cast<DataGridViewRow>().Count(r=>Convert.ToString(r.Cells[5].Value).Length==3);
            advice.Text="已按 "+team.Keys+" 生成 "+count+" / "+timeline.Rows.Count+" 轮按键。请核对空白行和标记的动画。";
        }
        int Slot(DataGridViewCell cell){
            if(cell.Tag is int)return (int)cell.Tag;
            return team==null?0:team.Find(Convert.ToString(cell.Value));
        }
        void UpdateRow(DataGridViewRow row){
            if(team==null)return;
            string keys=team.Combination(Slot(row.Cells[2]),Slot(row.Cells[3]),Slot(row.Cells[4]));
            row.Cells[5].Value=keys;
            var original=row.Tag as DetectedBurst;
            row.Cells[6].Value=keys==""?"核对阶段":original==null?"手动":original.Flag=="核对站位"?"已分配":original.Flag;
        }
        void ShowRole(int id){
            if(scan==null)return;
            foreach(DataGridViewRow row in timeline.Rows){
                var round=row.Tag as DetectedBurst;
                if(round==null)continue;
                for(int j=0;j<3;j++){
                    var cell=row.Cells[j+2];
                    if(!Equals(cell.Tag,id)||round.Cuts[j]==null)continue;
                    timeline.CurrentCell=cell;
                    SelectBurst();Display(round.Cuts[j]);roleNames[id-1].Focus();return;
                }
            }
            roleNames[id-1].Focus();
        }
        void Insert(bool isBurst){
            var f=picture.Tag as ClipFrame;
            if(f==null)return;
            var g=isBurst?timeline:boss;
            int i=isBurst?g.Rows.Add(f.Position,Cue.Stamp(f.At),"","","","","手动"):g.Rows.Add(Cue.Stamp(f.At),"");
            g.CurrentCell=g.Rows[i].Cells[isBurst?2:1];g.Focus();g.BeginEdit(true);
        }
        static void DeleteRow(DataGridView g){
            if(g.SelectedRows.Count>0)g.Rows.RemoveAt(g.SelectedRows[0].Index);
        }
        internal Plan ReadPlan(){
            try{
                timeline.EndEdit();boss.EndEdit();
                var p=new Plan{Name=title.Text.Trim(),Lineup=team};
                foreach(DataGridViewRow r in timeline.Rows){
                    var cells=r.Cells.Cast<DataGridViewCell>().Select(c=>Convert.ToString(c.Value).Trim()).ToArray();
                    p.Burst.Add(new Cue{At=Cue.Parse(cells[1]),I=cells[2],II=cells[3],III=cells[4],Keys=cells[5]});
                }
                foreach(DataGridViewRow r in boss.Rows)p.Boss.Add(new Cue{At=Cue.Parse(Convert.ToString(r.Cells[0].Value)),Note=Convert.ToString(r.Cells[1].Value).Trim()});
                p.Check();return p;
            }catch(Exception ex){MessageBox.Show(this,ex.Message,"请核对时间轴");return null;}
        }
        void SaveFile(){
            var p=ReadPlan();if(p==null)return;
            using(var dlg=new SaveFileDialog{Filter="报轴方案 (*.json)|*.json",FileName=Path.GetFileNameWithoutExtension(path)+".json"}){
                if(dlg.ShowDialog(this)!=DialogResult.OK)return;
                if(String.Equals(Path.GetFullPath(dlg.FileName),Path.Combine(Application.StartupPath,"报轴设置.json"),StringComparison.OrdinalIgnoreCase)){
                    MessageBox.Show(this,"这是软件设置文件，请换一个方案文件名。");return;
                }
                try{PlanFile.Write(dlg.FileName,p);status.Text="方案已导出，可从「新建与导入」→「导入轴表」打开。";}
                catch(Exception ex){MessageBox.Show(this,ex.Message);}
            }
        }
    }
}
