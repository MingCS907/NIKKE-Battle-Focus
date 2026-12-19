using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

public partial class MainWindow {
    InterfaceSettings preferences;
    void SetLocked(bool value){
        cfg.Locked=value;
        hud.UpdateStyle();
        if(preferences!=null)preferences.SyncLock(value);
    }
    void SaveDisplay(){
        try{cfg.Save();}
        catch(Exception e){Warn("界面设置未能保存。\n"+e.Message);}
    }
    void OpenPreferences(){
        if(preferences!=null){preferences.Activate();return;}
        var panel=new InterfaceSettings(this);
        preferences=panel;
        panel.FormClosed+=(o,e)=>{preferences=null;SaveDisplay();};
        // Keep the HUD interactive so the player can drag it while adjusting settings.
        panel.Show(this);
    }

    internal sealed class InterfaceSettings:Form {
        readonly CheckBox locked;
        public void SyncLock(bool value){locked.Checked=value;}
        public InterfaceSettings(MainWindow main){
            var cfg=main.cfg;
            Text="界面设置";BackColor=Color.White;Font=Face(14);ForeColor=Navy;
            ShowInTaskbar=false;FormBorderStyle=FormBorderStyle.FixedDialog;
            MinimizeBox=false;MaximizeBox=false;AutoScaleMode=AutoScaleMode.None;
            StartPosition=FormStartPosition.Manual;ClientSize=new Size(476,867);AutoScroll=true;
            var area=Screen.FromControl(main).WorkingArea;
            ClientSize=new Size(476,Math.Min(867,area.Height-56));
            Location=new Point(Math.Max(area.Left,Math.Min(main.Right-Width-22,area.Right-Width)),
                Math.Max(area.Top,Math.Min(main.Top+(main.Height-Height)/2,area.Bottom-Height)));
            var head=Put(this,new Panel{BackColor=Navy},0,0,476,60);
            Caption(head,"界面设置",21,10,165,40,Color.White,21,true);
            Caption(head,"调整后即时生效",341,13,128,34,Color.FromArgb(159,222,213),13);
            Caption(this,"悬浮窗",22,74,130,32,Teal,17,true);
            locked=Check(this,"锁定并穿透",334,76,130,cfg.Locked);
            locked.CheckedChanged+=(o,e)=>main.SetLocked(locked.Checked);
            Caption(this,"不透明度",22,115,85,32,Navy);
            var alpha=Track(this,111,118,272,20,100,cfg.Alpha);
            var opacity=Caption(this,alpha.Value+"%",387,115,66,32,Teal,15,true);
            opacity.TextAlign=ContentAlignment.MiddleRight;
            Caption(this,"缩放",22,154,85,32,Navy);
            var zoom=Track(this,111,157,272,65,175,cfg.Zoom);
            var size=Caption(this,zoom.Value+"%",387,154,66,32,Teal,15,true);
            size.TextAlign=ContentAlignment.MiddleRight;
            alpha.ValueChanged+=(o,e)=>{
                cfg.Alpha=alpha.Value;opacity.Text=cfg.Alpha+"%";
                main.hud.UpdateStyle();main.visibleBox.Checked=true;
            };
            zoom.ValueChanged+=(o,e)=>{
                cfg.Zoom=zoom.Value;size.Text=cfg.Zoom+"%";
                main.hud.UpdateStyle();main.visibleBox.Checked=true;
            };
            Btn(this,"拖动调整位置",22,199,135,()=>{
                main.SetLocked(false);main.visibleBox.Checked=true;
            });
            Btn(this,"重置位置",167,199,108,()=>{main.hud.Home();main.visibleBox.Checked=true;});
            Caption(this,main.registered?"Ctrl + Alt + L 切换锁定":"锁定热键已被占用",296,199,177,32,Muted,13);
            Caption(this,"解锁后可直接拖动悬浮窗。开始实战时自动锁定。",22,236,438,28,Muted,13);
            Put(this,new Panel{BackColor=Light},22,274,432,1);
            Caption(this,"时间提示",22,286,125,32,Teal,17,true);
            Caption(this,"提前高亮",22,326,89,32,Navy);
            var lead=Put(this,new NumericUpDown{Minimum=0,Maximum=10,
                Value=Math.Max(0,Math.Min(10,cfg.Lead)),Font=Face(15)},127,329,69,28);
            lead.ValueChanged+=(o,e)=>{cfg.Lead=(int)lead.Value;main.hud.Invalidate();};
            Caption(this,"秒",205,326,32,32,Navy);
            Caption(this,"倒计时识别",22,368,104,32,Navy);
            var pick=Btn(this,"框选倒计时",127,368,131,()=>{
                Close();main.CalibrateGame();main.SaveDisplay();
            });
            var defaults=Btn(this,"还原识别区域",268,368,137,()=>{
                cfg.DigitWidth=0;main.clock=new BattleClock();main.state.Text="已还原默认识别区域";
                Close();
            });
            pick.Enabled=defaults.Enabled=main.mode!=Mode.Game;
            Caption(this,main.mode==Mode.Game?"停止同步后可调整识别区域。":
                "识别不准时，框选游戏右上角的倒计时数字。",22,402,438,30,Muted,13);
            Put(this,new Panel{BackColor=Light},22,437,432,1);
            Caption(this,"语音播报",22,447,108,31,Teal,17,true);
            var engine=Caption(this,"语音："+main.VoiceEngineName,137,448,314,30,Muted,12,true);
            engine.TextAlign=ContentAlignment.MiddleRight;
            var packs=VoicePackLibrary.Scan();
            if(cfg.VoicePack.Length>0&&!packs.Any(p=>string.Equals(p.Id,cfg.VoicePack,StringComparison.OrdinalIgnoreCase)))
                cfg.VoicePack="";
            var voicePanel=Put(this,new Panel(),22,482,432,172);
            var voiceOn=Check(voicePanel,"启用语音播报",0,0,148,cfg.VoiceOn);
            Caption(voicePanel,"提前",154,0,40,28,Navy);
            var voiceLead=Put(voicePanel,new NumericUpDown{Minimum=0,Maximum=10,
                Value=Math.Max(0,Math.Min(10,cfg.VoiceLead)),Font=Face(15)},194,2,60,28);
            Caption(voicePanel,"秒",260,0,26,28,Navy);
            Btn(voicePanel,"试听",314,0,112,()=>main.VoicePreview(),false,32);
            Caption(voicePanel,"语音包",0,38,48,28,Muted,13);
            var packPick=Put(voicePanel,new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Font=Face(13)},52,38,378,30);
            packPick.Items.Add("系统语音（默认）");
            var counts=packs.GroupBy(p=>p.Name,StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g=>g.Key,g=>g.Count(),StringComparer.OrdinalIgnoreCase);
            foreach(var pack in packs)
                packPick.Items.Add(counts[pack.Name]>1?pack.Name+"  ["+pack.Id+"]":pack.Name);
            packPick.SelectedIndex=0;
            for(int i=0;i<packs.Count;i++)
                if(string.Equals(packs[i].Id,cfg.VoicePack,StringComparison.OrdinalIgnoreCase)){packPick.SelectedIndex=i+1;break;}
            packPick.SelectedIndexChanged+=(o,e)=>{
                cfg.VoicePack=packPick.SelectedIndex<=0?"":packs[packPick.SelectedIndex-1].Id;
                main.VoicePackChanged();
            };
            Caption(voicePanel,"语速",0,76,42,30,Muted,13);
            var voiceRate=Track(voicePanel,46,78,232,-10,10,cfg.VoiceRate);
            var rateText=Caption(voicePanel,voiceRate.Value.ToString(),284,76,42,30,Teal,15,true);
            Caption(voicePanel,"-10 慢   +10 快",330,76,102,30,Muted,12);
            Caption(voicePanel,"语音包按「播报」文本匹配 WAV，未收录时回退系统语音。\n「播报」留空自动精简为「准备+核心词」，填写则原样朗读。\n语速仅对系统语音生效；演练与实战同步时生效。",0,112,432,56,Muted,12);
            voiceOn.CheckedChanged+=(o,e)=>{cfg.VoiceOn=voiceOn.Checked;main.VoiceSettingChanged();};
            voiceLead.ValueChanged+=(o,e)=>{cfg.VoiceLead=(int)voiceLead.Value;};
            voiceRate.ValueChanged+=(o,e)=>{cfg.VoiceRate=voiceRate.Value;rateText.Text=voiceRate.Value.ToString();};
            Put(this,new Panel{BackColor=Light},22,662,432,1);
            Caption(this,"速点宏",22,672,108,31,Teal,17,true);
            Caption(this,"按住触发键连续左击，松开停止",137,673,314,30,Muted,13);
            var rapidPanel=Put(this,new Panel(),22,707,432,93);
            Caption(rapidPanel,"触发键",0,0,108,25,Muted,13);
            Caption(rapidPanel,"按压时间（毫秒）",158,0,137,25,Muted,13);
            Caption(rapidPanel,"间隔（毫秒）",307,0,125,25,Muted,13);
            var trigger=Put(rapidPanel,new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList},0,27,135,30);
            trigger.Items.AddRange(RapidClick.Names);trigger.SelectedIndex=cfg.RapidButton;
            var hold=Put(rapidPanel,new NumericUpDown{Minimum=1,Maximum=5000,Value=cfg.RapidHold},158,27,122,30);
            var gap=Put(rapidPanel,new NumericUpDown{Minimum=1,Maximum=5000,Value=cfg.RapidGap},307,27,122,30);
            EventHandler refresh=(o,e)=>{
                cfg.RapidButton=trigger.SelectedIndex;cfg.RapidHold=(int)hold.Value;cfg.RapidGap=(int)gap.Value;
                if(main.rapidBox.Checked)main.UpdateRapid();
            };
            trigger.SelectedIndexChanged+=refresh;hold.ValueChanged+=refresh;gap.ValueChanged+=refresh;
            Caption(rapidPanel,"在主界面勾选「速点宏」后生效。可独立于自动爆裂使用。",0,60,431,28,Muted,13);
            var foot=Put(this,new Panel{BackColor=Color.FromArgb(242,246,250)},0,810,476,57);
            Caption(foot,"F8  停止速点宏和自动爆裂",22,12,285,32,Muted,13);
            CancelButton=Btn(foot,"完成",345,12,109,Close,true,33);
        }
    }
}
