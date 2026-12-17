using System;
using System.Drawing;
using System.Linq;
using System.IO;
using System.Windows.Forms;

public partial class MainWindow {
    void SetupTeam(){
        if(!Commit())return;
        var draft=ReadEditor();
        using(var f=new TeamEditor(draft.Lineup??new Team{Keys=cfg.SkillKeys},null,null)){
            if(f.ShowDialog(this)!=DialogResult.OK)return;
            int count=0,cleared=0;
            foreach(var row in draft.Burst){
                if(f.Result.Map(row,draft.Lineup))count++;
                else if(row.Combo!=""&&row.Keys!=""){row.Keys="";cleared++;}
            }
            if(cleared>0&&MessageBox.Show(this,cleared+" 轮未匹配到完整的角色和阶段，应用后会清空这些轮次的旧按键。继续吗？",
                "请核对队伍",MessageBoxButtons.OKCancel,MessageBoxIcon.Warning)!=DialogResult.OK)return;
            cfg.SkillKeys=f.Result.Keys;draft.Lineup=f.Result;
            cfg.Plans[cfg.Current]=draft;autoBox.Checked=false;Reload();
            if(Commit())state.Text="已更新队伍  ·  "+count+" / "+draft.Burst.Count+" 轮自动填键，未匹配的轮次请手动核对";
        }
    }
    static void PortraitBox(Control parent,byte[] data,int x,int y,int size){
        var box=Put(parent,new PictureBox{BackColor=Light,SizeMode=PictureBoxSizeMode.Zoom},x,y,size,size);
        if(data!=null)using(var ms=new MemoryStream(data))using(var im=Image.FromStream(ms))box.Image=new Bitmap(im);
        box.Disposed+=(o,e)=>{if(box.Image!=null)box.Image.Dispose();};
    }
    internal sealed class TeamEditor:Form {
        static readonly string[] options={"待设置","Ⅰ","Ⅱ","Ⅰ / Ⅱ","Ⅲ","Ⅰ / Ⅲ","Ⅱ / Ⅲ","Ⅰ / Ⅱ / Ⅲ"};
        readonly TextBox[] names=new TextBox[5];
        readonly ComboBox[] phases=new ComboBox[5],links=new ComboBox[5];
        readonly Label[] ranks=new Label[5];
        readonly ComboBox layout;
        readonly Label hint;
        readonly VideoScan video;
        public Team Result;
        public int[] Mapping;
        public TeamEditor(Team team,VideoScan scan,int[] mapping){
            video=scan;Text="队伍与按键";BackColor=Color.White;ForeColor=Navy;Font=Face(14);
            FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=false;MinimizeBox=false;
            StartPosition=FormStartPosition.CenterParent;AutoScaleMode=AutoScaleMode.None;AutoScroll=true;
            int bottom=scan==null?345:526;
            ClientSize=new Size(840,Math.Min(bottom+75,Screen.PrimaryScreen.WorkingArea.Height-48));
            var head=Put(this,new Panel{BackColor=Navy},0,0,840,65);
            Caption(head,"队伍与按键",20,8,185,48,Color.White,21,true);
            Caption(head,"游戏技能键",410,13,93,37,Light,14);
            layout=Put(head,new ComboBox{DropDownStyle=ComboBoxStyle.DropDown,MaxLength=12,Font=Face(16,true),AccessibleName="自定义技能键"},508,17,130,34);
            layout.Items.AddRange(new object[]{"QWE","ASD","ZXC"});
            layout.Text=team.Keys;
            Caption(head,"可直接输入自定义键位",648,13,182,37,Light,13);
            Caption(this,"按游戏画面从左到右填写，同一阶段的第 1、2、3 位依次使用上方键位。",20,72,625,34,Muted);
            if(scan!=null)Btn(this,"填入识别到的名字",656,75,164,()=>{for(int i=0;i<5;i++)if(!string.IsNullOrEmpty(scan.SlotHints[i]))names[i].Text=scan.SlotHints[i];},false,28);
            for(int i=0;i<5;i++){
                int x=20+i*162;
                var card=Put(this,new Panel{BackColor=Color.FromArgb(237,246,246)},x,115,152,178);
                if(scan!=null)PortraitBox(card,scan.Portraits[i],10,7,41);
                Caption(card,"站位 "+(i+1),scan==null?12:60,8,86,38,Teal,16,true);
                names[i]=Put(card,new TextBox{Text=team.Names[i],MaxLength=50,AccessibleName="站位"+(i+1)+"角色名",Font=Face(15)},11,53,130,30);
                phases[i]=Put(card,new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="站位"+(i+1)+"阶段"},11,92,130,30);
                phases[i].Items.AddRange(options);phases[i].SelectedIndex=team.Stages[i];
                phases[i].SelectedIndexChanged+=(o,e)=>RefreshKeys();
                ranks[i]=Caption(card,"",10,123,138,46,Teal,13,true);
            }
            Caption(this,"多阶段角色可选多个阶段。请标明所有角色的阶段，包括不出场的减 CD 角色。",20,298,795,32,Muted,13);
            if(scan!=null){
                Caption(this,"核对爆裂动画",20,338,135,34,Navy,16,true);
                Caption(this,"把每张动画对应到上方站位，修改后整张轴同步更新。",154,338,464,34,Muted,13);
                Btn(this,"按动画推断阶段",656,339,164,Infer,false,30);
                for(int i=0;i<5;i++){
                    int x=20+162*i;var frame=scan.GroupCuts[i];
                    if(frame==null){Caption(this,"未检测到动画",x+20,402,128,35,Muted,13);continue;}
                    var shot=Put(this,new PictureBox{Image=frame.Picture(),SizeMode=PictureBoxSizeMode.Zoom,BackColor=Navy},x,380,152,84);
                    shot.Disposed+=(o,e)=>shot.Image.Dispose();
                    links[i]=Put(this,new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="动画"+(char)('A'+i)},x,471,152,30);
                    links[i].Items.Add( VideoScan.Unmapped(i+1));
                    for(int n=1;n<=5;n++)links[i].Items.Add("站位 "+n+"   "+options[scan.GroupStages[i]]);
                    links[i].SelectedIndex=mapping[i];
                }
            }
            var foot=Put(this,new Panel{BackColor=Color.FromArgb(242,246,250)},0,bottom,840,75);
            hint=Caption(foot,"",20,5,534,64,Muted,13);
            CancelButton=Btn(foot,"取消",560,17,84,Close,false,40);
            AcceptButton=Btn(foot,scan==null?"应用并重算按键":"应用到视频轴",655,17,165,Apply,true,40);
            layout.TextChanged+=(o,e)=>RefreshKeys();RefreshKeys();
        }
        int[] GetMapping(){return links.Select(c=>c==null?0:c.SelectedIndex).ToArray();}
        void Infer(){
            var masks=new int[5];
            for(int i=0;i<5;i++)if(links[i]!=null&&links[i].SelectedIndex>0)
                masks[links[i].SelectedIndex-1]|=video.GroupStages[i];
            for(int i=0;i<5;i++)if(masks[i]!=0)phases[i].SelectedIndex=masks[i];
        }
        Team Draft(){
            return new Team{Keys=Team.CleanKeys(layout.Text),Names=names.Select(f=>f.Text.Trim()).ToArray(),
                Stages=phases.Select(c=>c.SelectedIndex).ToArray()};
        }
        void RefreshKeys(){
            try{
                var team=Draft();
                for(int i=0;i<5;i++){
                    int slot=i+1;
                    ranks[i].Text=string.Join("  ",Enumerable.Range(0,3).Where(n=>team.Key(slot,n)!=0)
                        .Select(n=>new[]{"Ⅰ","Ⅱ","Ⅲ"}[n]+" "+team.Key(slot,n)));
                }
                hint.ForeColor=Muted;hint.Text=video==null?"应用后会重新计算匹配轮次的按键，原有手填按键可能被替换。":"站位与阶段都核对完成后自动填键。角色名留空时使用站位编号。";
            }catch(FormatException ex){foreach(var rank in ranks)rank.Text="";hint.Text=ex.Message;hint.ForeColor=Gold;}
        }
        void Apply(){
            try{
                var team=Draft();team.Check();
                if(team.Stages.Any(m=>m==0))throw new FormatException("请设置全部五个站位的爆裂阶段，避免遗漏同阶段的角色。");
                Mapping=GetMapping();
                if(video!=null)for(int i=0;i<5;i++)if(links[i]!=null){
                    int pos=Mapping[i];
                    if(pos==0)throw new FormatException("请将动画 "+(char)('A'+i)+" 对应到上方站位。");
                    if((team.Stages[pos-1]&video.GroupStages[i])!=video.GroupStages[i])
                        throw new FormatException("站位 "+pos+" 的爆裂阶段与下方动画不符，请核对。");
                }
                Result=team;DialogResult=DialogResult.OK;
            }catch(FormatException ex){hint.Text=ex.Message;hint.ForeColor=Gold;}
        }
    }
}
