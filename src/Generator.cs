using System;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;

public partial class MainWindow {
    void OpenGenerator(){
        bool restore=hud.Visible;
        if(restore)hud.Hide();
        try{
            using(var dialog=new Generator(plan)){
                if(dialog.ShowDialog(this)==DialogResult.OK && Commit()){
                    slider.Value=0;
                    AddPlan(dialog.Result);
                }
            }
        }finally{if(restore)hud.Show();}
    }

    public sealed class Generator : Form {
        readonly ComboBox source;
        readonly TextBox first;
        readonly NumericUpDown wait;
        readonly Label hint,summary,detail;
        readonly ListBox times;
        readonly Button apply,copy;
        Rotation recipe;
        List<int> seconds;
        public Plan Result;
        public string TimeText {get{return string.Join(Environment.NewLine,times.Items.Cast<string>());}}

        public Generator(Plan current){
            var saved=current.Preset??new Rotation();
            Text="爆裂轴预设";Font=Face(14);ForeColor=Navy;BackColor=Color.White;
            FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=false;MinimizeBox=false;
            AutoScaleMode=AutoScaleMode.None;StartPosition=FormStartPosition.CenterParent;
            ClientSize=new Size(534,456);AutoScroll=true;
            var head=Put(this,new Panel{BackColor=Navy},0,0,534,60);
            Caption(head,Text,20,6,190,46,Color.White,22,true);
            Caption(head,"按游戏内剩余时间计算",352,10,176,40,Light,14);
            var left=Put(this,new Panel{BackColor=Color.FromArgb(244,248,251)},0,60,344,396);
            Caption(left,"减 CD 预设",20,16,180,26,Muted,14,true);
            Caption(left,"首爆时间",222,16,105,26,Muted,14,true);
            source=Put(left,new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Font=Face(15)},20,48,190,32);
            source.Items.AddRange(Cooldown.All);
            source.SelectedItem=Cooldown.All.FirstOrDefault(x=>x.Name==saved.Source)??Cooldown.All[0];
            first=Put(left,new TextBox{Text=Cue.Stamp(saved.First),Font=Face(15,true),MaxLength=5,
                TextAlign=HorizontalAlignment.Center},222,48,102,30);
            Caption(left,"首爆填第一次按下爆裂Ⅰ的时间，例如 2:57。",20,82,312,26,Muted,13);
            hint=Caption(left,"",20,112,307,44,Muted,13);
            Caption(left,"每轮额外等待（秒）",20,168,194,30,Navy);
            wait=Put(left,new NumericUpDown{Minimum=0,Maximum=10,DecimalPlaces=2,Increment=.1m,
                Value=Math.Max(0,Math.Min(1000,saved.Wait))/100m},222,170,102,30);
            detail=Caption(left,"",20,231,307,63,Muted,14);
            copy=Btn(left,"复制时间",20,337,137,CopyTimes,false,38);
            apply=Btn(left,"新建时间轴",169,337,155,()=>{
                if(seconds==null)return;
                Result=recipe.MakePlan(seconds);
                DialogResult=DialogResult.OK;
            },true,38);
            summary=Caption(this,"",371,74,150,29,Teal,15,true);
            times=Put(this,new ListBox{BorderStyle=BorderStyle.None,BackColor=Color.White,ForeColor=Navy,
                IntegralHeight=false,Font=Face(16,true)},373,110,142,336);
            AcceptButton=apply;
            source.SelectedIndexChanged+=(o,e)=>Rebuild();
            first.TextChanged+=(o,e)=>Rebuild();
            wait.ValueChanged+=(o,e)=>Rebuild();
            Shown+=(o,e)=>{first.Focus();first.SelectAll();};
            KeyPreview=true;
            KeyDown+=(o,e)=>{if(e.KeyCode==Keys.Escape)Close();};
            Rebuild();
        }
        void CopyTimes(){
            if(seconds==null)return;
            try{
                Clipboard.SetText(TimeText);
                copy.Text="已复制";
            }catch(System.Runtime.InteropServices.ExternalException){
                MessageBox.Show(this,"剪贴板正忙，请稍后再试。");
            }
        }
        void Rebuild(){
            var cd=(Cooldown)source.SelectedItem;
            hint.Text=cd.Hint;
            copy.Text="复制时间";
            times.Items.Clear();
            try{
                recipe=new Rotation{Source=cd.Name,First=Cue.Parse(first.Text),
                    Wait=(int)Math.Round(wait.Value*100)};
                seconds=recipe.Generate();
                foreach(int at in seconds)times.Items.Add(Cue.Stamp(at));
                copy.Enabled=apply.Enabled=true;summary.ForeColor=Teal;
                summary.Text="剩余时间  ·  "+seconds.Count+" 轮";
                detail.Text="复制时每行一个时间。新建时间轴只填时间，角色和按键可以留空。原方案保留。";
            }catch(FormatException e){
                seconds=null;copy.Enabled=apply.Enabled=false;
                summary.ForeColor=Gold;summary.Text="请检查时间";detail.Text=e.Message;
            }
        }
    }
}
