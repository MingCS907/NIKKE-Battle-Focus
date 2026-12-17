using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

public partial class MainWindow {
    void CopyCurrent(){
        if(!Commit())return;
        CopyShare(this,plan,state);
    }
    static void CopyShare(Form owner,Plan p,Label feedback){
        try{
            string code=ShareCode.Encode(p);
            try{
                Clipboard.SetText(code);
                feedback.Text="分享码已复制  ·  "+code.Length+" 个字符，直接粘贴到聊天里即可";
            }catch(System.Runtime.InteropServices.ExternalException){
                using(var f=new Form{Text="请手动复制分享码",StartPosition=FormStartPosition.CenterParent,
                    ClientSize=new Size(524,195),Font=Face(14),BackColor=Color.White,
                    FormBorderStyle=FormBorderStyle.FixedDialog,MinimizeBox=false,MaximizeBox=false}){
                    Caption(f,"剪贴板正忙，请按 Ctrl + C 复制下方内容。",18,8,488,36,Navy);
                    var box=Put(f,new TextBox{Multiline=true,ReadOnly=true,Text=code,ScrollBars=ScrollBars.Vertical},18,50,488,120);
                    f.Shown+=(o,e)=>{box.Focus();box.SelectAll();};
                    f.ShowDialog(owner);
                }
            }
        }catch(Exception ex){MessageBox.Show(owner,ex.Message,"未能复制分享码");}
    }
    void ImportShare(){
        using(var dialog=new ShareEditor()){
            if(dialog.ShowDialog(this)!=DialogResult.OK||!Commit())return;
            autoBox.Checked=false;
            slider.Value=0;AddPlan(dialog.Result);
        }
    }
    internal sealed class ShareEditor:Form {
        internal readonly TextBox Code;
        internal Plan Result;
        readonly Label summary,detail;
        readonly Button add;
        public ShareEditor(){
            Text="导入分享码";Font=Face(14);ForeColor=Navy;BackColor=Color.White;
            StartPosition=FormStartPosition.CenterParent;AutoScaleMode=AutoScaleMode.None;
            FormBorderStyle=FormBorderStyle.FixedDialog;MinimizeBox=false;MaximizeBox=false;
            ClientSize=new Size(574,378);
            var head=Put(this,new Panel{BackColor=Navy},0,0,574,58);
            Caption(head,"导入分享码",20,5,327,46,Color.White,20,true);
            Caption(this,"粘贴包含方案名的整行分享码",20,69,364,32,Navy,15,true);
            Btn(this,"从剪贴板粘贴",416,69,138,()=>{
                try{Code.Text=Clipboard.GetText();}
                catch(System.Runtime.InteropServices.ExternalException){Code.Clear();summary.Text="剪贴板正忙，请手动粘贴。";}
            });
            Code=Put(this,new TextBox{Multiline=true,ScrollBars=ScrollBars.Vertical,MaxLength=1500000,
                Font=Face(15),WordWrap=true},20,111,534,95);
            summary=Caption(this,"",20,216,534,31,Teal,15,true);
            detail=Caption(this,"",20,247,534,57,Muted,14);
            var foot=Put(this,new Panel{BackColor=Color.FromArgb(242,246,250)},0,312,574,66);
            CancelButton=Btn(foot,"取消",274,15,100,Close,false,36);
            add=Btn(foot,"导入为新方案",384,15,170,()=>{if(Result!=null)DialogResult=DialogResult.OK;},true,36);
            AcceptButton=add;
            Code.TextChanged+=(o,e)=>Review();
            Review();
        }
        void Review(){
            Result=null;add.Enabled=false;summary.ForeColor=Muted;
            summary.Text="等待分享码";
            detail.Text="导入时保留现有方案，同名方案会自动加上序号。";
            if(string.IsNullOrWhiteSpace(Code.Text))return;
            try{
                var p=ShareCode.Decode(Code.Text.Trim());
                var first=p.Burst.FirstOrDefault();
                summary.Text=p.Name+"   ·   "+p.Burst.Count+" 轮爆裂   /   "+p.Boss.Count+" 条 BOSS 行动";
                summary.ForeColor=Teal;
                detail.Text=first==null?"仅包含 BOSS 行动。":
                    "首轮   "+Cue.Stamp(first.At)+"    "+first.Combo+"    "+first.Keys;
                detail.Text+="\n导入为独立方案，自动爆裂默认关闭。";
                Result=p;add.Enabled=true;
            }catch(FormatException e){summary.ForeColor=Gold;summary.Text=e.Message;}
        }
    }
}
