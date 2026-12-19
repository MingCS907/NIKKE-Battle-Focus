using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;

class Checks {
    static void Assert(bool ok,string what){
        if(!ok){Console.Error.WriteLine("FAIL "+what);throw new Exception(what);}
    }
    static void Realize(Control c){IntPtr h=c.Handle;foreach(Control k in c.Controls)Realize(k);}
    static void Preview(Form f,string file){
        Realize(f);f.PerformLayout();
        if(file!="hud" && !f.Visible && Environment.GetEnvironmentVariable("TEST_UI")=="1"){
            f.Opacity=0;f.ShowInTaskbar=false;f.Show();Application.DoEvents();
        }
        using(var b=new Bitmap(f.Width,f.Height)){
            f.DrawToBitmap(b,new Rectangle(Point.Empty,b.Size));
            b.Save(".work/"+file+".png",ImageFormat.Png);
        }
    }
    static void TestPresets(Plan parent){
        var ticket=new Rotation();
        var times=ticket.Generate();
        Assert(times.SequenceEqual(new[]{177,164,152,139,127,114,102,89,77,64,52,39,27,14,2}),"ticket reminders");
        var generated=ticket.MakePlan(times);
        Assert(generated.Burst.All(x=>x.Combo==""&&x.Note=="")&&generated.Boss.Count==0,"time only");
        var legacy=new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Plan>(
            @"{""Name"":""旧方案"",""Preset"":{""Video"":true},""Burst"":[{""At"":126}]}");
        legacy.Check();
        Assert(legacy.Burst.Single().At==126&&legacy.Preset.Generate().SequenceEqual(times),"legacy times unchanged, new presets use cooldown");
        Assert(new Rotation{Source="丽塔"}.Generate().Take(5).SequenceEqual(new[]{177,159,144,133,121}),"liter stacking");
        foreach(string name in new[]{"露姬","人妻D","拉毗","小美人鱼","无减 CD"}){
            var model=new Rotation{Source=name};
            int expected=name=="露姬"||name=="人妻D"?1300:name=="无减 CD"?2000:1252;
            Assert(model.Generate().Select((t,i)=>t==(17750-i*expected)/100).All(x=>x),"preset "+name);
        }
        Assert(new Rotation{Wait=48}.Generate()[2]==151,"extra wait");
        Assert(new Rotation{First=1}.Generate().Count==1,"short plan");
        Assert(Cue.Parse("2：57")==177&&Cue.Parse("　２ ：５７ ")==177&&Cue.Stamp(Cue.Parse("2 : 7"))=="02:07","time formats");
        Assert(BurstMacro.Normalize(" ｑQｗ ")=="QQW"&&BurstMacro.Normalize("３aＢ")=="3AB","key formats");
        foreach(var bad in new[]{"0:00","3:01","2:60","13","","２：６０","０：１：２","2:100"}){
            try{new Rotation{First=Cue.Parse(bad)}.Generate();throw new Exception("accepted "+bad);}
            catch(FormatException){}
        }
        var plans=new Settings();plans.Plans.Add(generated);plans.Save();
        var saved=Settings.Load().Plans[0];
        Assert(saved.Preset.First==177&&saved.Burst.All(c=>c.Combo==""),"blank roles after reload");
        using(var hud=new Hud(plans){Plan=saved,Remaining=177,ActiveTime=true,Status="演练中"})Preview(hud,"hud-time");
        using(var form=new MainWindow.Generator(parent)){
            Preview(form,"generator");
            var panel=form.Controls.OfType<Panel>().Single(p=>p.Controls.OfType<ComboBox>().Any());
            Assert(!panel.Controls.OfType<CheckBox>().Any(),"no recording option");
            var combo=panel.Controls.OfType<ComboBox>().Single();
            Assert(form.Text=="爆裂轴预设"&&form.TimeText==string.Join(Environment.NewLine,times.Select(Cue.Stamp)),"plain times only");
            combo.SelectedIndex=5;
            Assert(form.TimeText.Split('\n')[1].Trim()=="02:39","liter preview");
            var first=panel.Controls.OfType<TextBox>().Single();
            first.Text="2：58";
            Assert(form.TimeText.StartsWith("02:58"),"input change");
            first.Text="0:00";
            Assert(form.TimeText==""&&!((Button)form.AcceptButton).Enabled,"invalid input");
            if(form.Visible){
                first.Text="2:57";combo.SelectedIndex=0;
                ((Button)form.AcceptButton).PerformClick();
                Assert(form.Result.Burst.Last().At==2&&form.Result.Boss.Count==0&&form.Result.Burst.All(c=>c.Combo==""),"new time-only plan");
            }
        }
        Console.WriteLine("PASS time-only output, countdown presets, blank roles and save/load.");
    }

    static void TestLateCharge(){
        var clock=new BattleClock();
        clock.ObserveAt(10,0);clock.ObserveAt(10,50);
        for(int i=0;i<15;i++)Assert(!clock.ObserveAt(70,100+i*33,true)&&clock.Time==10,"ignore dim reset");
        Assert(clock.ObserveAt(10,650),"resume on real clock");
        var p=new Plan{Name="充能延迟"};
        p.Burst.Add(new Cue{At=37,Keys="QWW"});
        p.Burst.Add(new Cue{At=25,Keys="QQQ"});
        p.Burst.Add(new Cue{At=12,Keys="QWE"});
        p.Boss.Add(new Cue{At=25,Note="保持原时刻"});
        var m=new BurstMacro(p);
        var empty=new BurstSignal();
        Assert(m.Step(37,false,0,0)=='Q',"start at original time");
        m.Sample(37,true,false,false,false,new BurstSignal{Card=2},233);
        Assert(m.Phase==1&&m.Waiting,"unconfirmed yellow card cannot replace I");
        for(int n=5;n<=48;n++)
            Assert(m.Step(37-n/20,false,0,n*50)=='Q',"continue pre-tap beyond 1.6 seconds");
        Assert(m.Step(35,true,0,5000)==0&&m.Sample(35,false,false,false,false,empty,5100)==0,"silence during freeze or loss");
        Assert(m.Step(35,false,1,12000)=='Q'&&m.Delay==0,"resume pending opener after pause");
        Assert(m.Step(35,false,2,13000)=='W'&&m.Delay==0,"no shift from II alone");
        Assert(m.Step(35,true,3,14200)=='W'&&p.Burst[1].At==25&&p.Boss[0].At==25,"late chain leaves plan intact");
        var full=new BurstSignal{Full=true};
        Assert(m.Sample(35,true,false,false,true,full,15500)==0&&m.Delay==1&&m.Confirmed==1&&m.Scheduled(p.Burst[1])==24,"shift only on full");
        Assert(m.Sample(35,true,false,false,false,full,15600)==0&&m.Confirmed==1,"no duplicate confirmation");
        var viewPlan=ShareCode.Decode("水晶洞穴-水莲刀-N2BA6yeUVEU0REBamLjIqOjZicAAAbsRXu");
        var viewMacro=new BurstMacro(viewPlan);
        viewMacro.Step(37,false,0,0);viewMacro.Step(36,false,1,1200);
        viewMacro.Step(35,false,2,3500);viewMacro.Step(35,false,3,4900);
        viewMacro.Sample(35,true,false,false,true,full,5900);
        viewMacro.Step(24,false,0,17000);viewMacro.Step(23,false,0,18000);
        using(var hud=new Hud(new Settings()){Plan=viewPlan,Automatic=viewMacro,AutoStatus=viewMacro.Status,
            Remaining=23,ActiveTime=true,Status="游戏同步"})Preview(hud,"late-charge");
        Assert(m.Step(25,false,0,25000)==0&&m.Step(24,false,0,26000)=='Q',"hold original node while still charging");
        Assert(m.Near(23)&&m.Step(23,false,0,27000)=='Q',"shifted pre-tap");
        Assert(m.Step(23,false,1,27300)=='Q'&&m.Step(23,false,2,28400)=='Q'&&m.Delay==1,"avoid double-counting delay");
        m.Step(23,false,3,29500);
        m.Sample(23,true,false,false,true,full,30500);
        Assert(m.Sample(13,true,false,false,false,new BurstSignal{Badge=1,Card=1},40000)=='Q',"early I when ready");
        m.Step(12,false,2,42300);m.Step(12,false,3,43500);
        m.Sample(12,true,false,false,true,full,44500);
        Assert(m.Delay==0&&m.Confirmed==3,"recover original schedule");
        var hold=new BurstMacro(p);
        hold.Step(37,false,0,0);
        Assert(hold.Step(29,false,0,8000)==0&&hold.Current==p.Burst[0]&&hold.Step(24,false,1,13000)=='Q',"stop blind taps but retain the delayed round");
        hold.Step(24,false,2,14200);hold.Step(24,false,3,15700);
        hold.Sample(24,true,false,false,true,full,17000);
        Assert(hold.Confirmed==1&&hold.Scheduled(p.Burst[1])==13,"charge spanning another planned node");
        var missing=new BurstMacro(p);
        missing.Step(37,false,1,0);missing.Step(35,false,2,2100);missing.Step(35,false,3,3300);
        missing.Sample(34,true,false,false,false,empty,7900);
        Assert(missing.Confirmed==0&&missing.Delay==0&&missing.Current==null,"no forecast from absent banner");
        var flash=new BurstMacro(p);
        flash.Sample(37,true,false,false,false,new BurstSignal{Badge=2,Card=2},0);
        Assert(flash.Near(37)&&flash.Step(37,false,1,100)=='Q'&&flash.Step(36,false,0,900)=='Q',"false II and transient I recover");
        var fixedAxis=new BurstMacro(p,true);
        fixedAxis.Step(37,false,1,0);fixedAxis.Step(35,false,2,2100);fixedAxis.Step(35,false,3,3500);
        fixedAxis.Sample(35,true,false,false,true,full,4900);
        Assert(fixedAxis.OffTime&&fixedAxis.Delay==0&&!fixedAxis.Near(27),"strict mode never reschedules");
        var timeout=new BurstMacro(p,true);
        timeout.Step(37,false,0,0);
        Assert(timeout.Step(30,false,0,7000)==0&&timeout.Current==null&&timeout.Delay==0,"bound empty gauge retries");
        Assert(timeout.Step(25,false,0,12000)=='Q'&&timeout.Current==p.Burst[1],"continue after timeout");
        Console.WriteLine("PASS delayed charge, false II, pause, capped retries, reschedule and recovery.");
    }
    static void TestTeam(){
        var team=new Team{Names=new[]{"托比","格拉维","水桃","德雷克","票索"},Stages=new[]{1,2,4,4,1}};
        var p=new Plan{Name="测试",Lineup=team};
        var row=new Cue{I="托比",II="格拉维",III="德雷克",At=177};
        p.Burst.Add(row);
        Assert(team.Map(row,null)&&row.Keys=="QQW"&&team.Combination(1,2,3)=="QQQ","shotgun bindings");
        team.Keys="ａ s ｄ";team.Check();
        Assert(team.Combination(1,2,4)=="AAS"&&team.Combination(5,2,3)=="SAA","custom keys and cooldown slot");
        var cfg=new Settings();cfg.Plans.Add(p);cfg.Save();
        Assert(Settings.Load().Plans[0].Lineup.Combination(1,2,4)=="AAS","team persists");
        team.Stages[2]=7;team.Keys="ZXC";
        Assert(team.Combination(3,2,3)=="XZZ"&&team.Combination(5,3,4)=="CXX","multi-stage character");
        try{Team.CleanKeys("QQW");throw new Exception("duplicate bindings");}catch(FormatException){}
        Console.WriteLine("PASS team keys, multiple stages and save/load");
    }
    static void TestMacro(){
        var example=PlanFile.Read("视频轴表/喷子队自动爆裂示例.json");
        Assert(example.Burst.Count==15&&example.Burst[0].At==177&&example.Burst.All(x=>x.Keys==(x.III=="德雷克"?"QQW":"QQQ")),"import example");
        var gate=new BattleClock();
        gate.ObserveAt(95,0);gate.ObserveAt(95,35);
        for(int i=1;i<=16;i++)Assert(!gate.ObserveAt(75,40*i)&&gate.Time==95,"impossible time jump");
        TestLateCharge();TestTeam();
        var guard=new BurstMacro(example);
        Assert(guard.Sample(177,false,true,false,false,new BurstSignal{Card=0},0)==0&&guard.Sample(177,true,false,true,false,new BurstSignal{Card=0},50)==0,"no blind start");
        Assert(guard.Sample(177,true,false,false,false,new BurstSignal{Card=0},100)=='Q',"start on clock");
        Assert(guard.Sample(177,true,false,false,false,new BurstSignal{Card=3},200)==0&&guard.Sample(177,true,false,false,false,new BurstSignal{Card=0},240)=='Q',"false III does not block I");
        Assert(guard.Sample(177,false,true,false,false,new BurstSignal{Card=2},620)==0,"reject stale timer");
        Assert(guard.Sample(177,true,false,false,false,new BurstSignal{Card=2,Badge=2},800)=='Q'&&guard.Sample(177,true,false,false,false,new BurstSignal{Card=1},1100)==0,"reject earlier stage");
        Assert(guard.Sample(177,false,true,false,false,new BurstSignal{Card=3},1300)=='W',"advance during brief flash");
        var warning=new BurstMacro(new Plan{Burst={new Cue{At=139,Keys="QWE"}}});
        var glare=new BurstSignal{Badge=2,Card=2,WashedOut=true};
        Assert(warning.Sample(139,true,false,false,false,new BurstSignal(),0)=='Q',"pre-tap before warning");
        warning.Sample(139,true,false,false,false,glare,400);
        Assert(warning.Phase==1&&warning.Sample(139,true,false,false,false,new BurstSignal{Badge=1,Card=1},650)=='Q',"tinted I retries on cooldown");
        Assert(warning.Sample(139,true,false,false,false,glare,700)==0&&warning.Phase==1,"glare while confirmed I");
        Assert(warning.Sample(139,true,false,false,false,new BurstSignal{Badge=2,Bar=2},850)=='W',"advance immediately on actual II");
        Assert(warning.Sample(139,true,false,false,false,glare,910)=='W',"no delay on confirmed II");
        var fast=new BurstMacro(example);
        var green=new BurstSignal{Badge=1};
        var yellow=new BurstSignal{Badge=2,Bar=2};
        var red=new BurstSignal{Badge=3,Bar=3};
        fast.Sample(177,true,false,false,false,green,0);
        for(int ms=300;ms<=900;ms+=50)Assert(fast.Sample(177,true,false,true,false,green,ms)==0,"no input in dim cut-in");
        Assert(fast.Sample(177,true,false,false,false,green,950)==0,"wait for cut-in recovery");
        Assert(fast.Sample(177,true,false,false,false,green,1100)=='Q',"early II");
        Assert(fast.Sample(177,true,false,false,true,yellow,1150)=='Q',"retry on changed bar");
        Assert(fast.Sample(177,false,true,false,true,new BurstSignal{Card=3},1290)==0,"reject red flash during II");
        Assert(fast.Sample(177,true,false,false,true,red,2450)=='W',"early III on bar");
        Assert(fast.Sample(177,true,false,false,true,new BurstSignal{Card=3},2550)=='W',"confirm III on keycap");
        var p=PlanFile.Read("视频轴表/喷子队.json");
        var cycle=BurstMacro.Cycle("qqq，QQW wqe");
        Assert(cycle.SequenceEqual(new[]{"QQQ","QQW","WQE"}),"custom cycle");
        Assert(p.Burst.All(c=>c.Keys==""),"old plan keys default off");
        for(int i=0;i<p.Burst.Count;i++)p.Burst[i].Keys=cycle[i%cycle.Length];
        p.Burst[3].Keys="E12";
        var cfg=new Settings();cfg.Plans.Add(p);cfg.Save();
        p=Settings.Load().Plans[0];
        Assert(p.Burst[3].Keys=="E12"&&p.Burst[4].Keys=="QQW","per-round override retained");
        var m=new BurstMacro(p);
        Assert(m.Step(165,false,1,0)==0&&m.Step(164,true,0,10)==0,"no early or frozen start");
        Assert(m.Step(164,false,0,50)=='Q'&&m.Step(164,false,0,70)==0&&m.Step(164,false,0,110)=='Q',"pre-tap without gauge");
        Assert(m.Step(164,false,1,210)=='Q'&&m.Step(164,false,0,300)==0,"stop pre-tap on first badge");
        Assert(m.Step(164,false,3,400)==0&&m.Step(164,false,2,1500)=='Q',"never skip stage II");
        Assert(m.Step(164,true,3,3000)=='Q'&&m.Step(164,true,3,3050)==0,"fresh stage across cut-in");
        Assert(m.Step(164,false,3,4300)==0&&m.Step(163,false,1,4350)==0,"no duplicate after end");
        Assert(m.Step(152,false,0,18000)=='Q'&&m.Step(152,false,2,19600)=='Q'&&m.Step(151,false,3,21100)=='W',"Drake QQW");
        Assert(m.Step(139,false,0,33000)=='W'&&m.Step(139,false,2,34600)=='Q'&&m.Step(139,false,3,36100)=='E',"three round cycle");
        Assert(m.Step(126,false,0,50000)=='E'&&m.Step(126,false,2,60000)==0,"timeout");
        Assert(m.Step(111,false,0,67000)==0,"no late catchup");
        foreach(string invalid in new[]{"QQ","Q Q W","F12*","Q+W","QQQQ","Q中W"}){
            try{BurstMacro.Normalize(invalid);throw new Exception("invalid keys accepted");}
            catch(FormatException){}
        }
        for(int i=0;i<p.Burst.Count;i++)p.Burst[i].Keys=i%2==0?"QQQ":"QQW";
        using(var view=new MainWindow.MacroEditor(p)){
            Preview(view,"macro");
            if(view.Visible){
                var grid=view.Controls.OfType<DataGridView>().Single();
                view.Controls.OfType<TextBox>().Single().Text="QQQ QQW WQQ";
                view.Controls.OfType<Button>().First(b=>b.Text=="循环填满").PerformClick();
                Assert((string)grid.Rows[5].Cells[5].Value=="WQQ","cycle fill");
                grid.Rows[1].Cells[5].Value="eqw";
                view.Controls.OfType<Button>().First(b=>b.Text=="保存按键").PerformClick();
                Assert(view.Result[1]=="EQW"&&view.Result[2]=="WQQ","single row edit and save only");
            }
        }
        using(var hud=new Hud(cfg){Plan=p,Remaining=152,ActiveTime=true,Status="游戏同步",AutoStatus="自动 Ⅲ · W"})Preview(hud,"hud-macro");
        Console.WriteLine("PASS pre-tap, multi-round cycles, ordered stages, per-round override, timeout and replay guard.");
    }
    static void TestRapidClick(){
        var cfg=new Settings();
        Assert(cfg.RapidButton==0&&cfg.RapidHold==225&&cfg.RapidGap==25,"mouse defaults");
        var loop=new RapidCycle(cfg.RapidHold,cfg.RapidGap);
        Assert(loop.Next(0,true)==RapidCycle.Edge.LeftDown,"initial press");
        Assert(loop.Next(224,true)==RapidCycle.Edge.None&&loop.Next(225,true)==RapidCycle.Edge.LeftUp,"hold");
        Assert(loop.Next(249,true)==RapidCycle.Edge.None&&loop.Next(250,true)==RapidCycle.Edge.LeftDown,"gap");
        Assert(loop.Next(252,false)==RapidCycle.Edge.LeftUp,"release during press");
        Assert(loop.Next(253,false)==RapidCycle.Edge.None&&loop.Next(600,true)==RapidCycle.Edge.None,"loss of focus requires new press");
        loop=new RapidCycle(42,8);
        Assert(loop.Next(200,true)==RapidCycle.Edge.LeftDown&&loop.Next(242,true)==RapidCycle.Edge.LeftUp,"custom hold");
        Assert(loop.Next(245,false)==RapidCycle.Edge.None&&loop.Next(250,true)==RapidCycle.Edge.None,"cancel during gap");
        loop=new RapidCycle(225,25);
        loop.Next(0,true);
        Assert(loop.Finish(true)==RapidCycle.Edge.None,"do not release a held physical button");
        loop=new RapidCycle(225,25);
        loop.Next(0,true);loop.Next(225,true);
        Assert(loop.Finish(true)==RapidCycle.Edge.LeftDown&&loop.Finish(true)==RapidCycle.Edge.None,"restore physical hold once during gap");
        cfg.RapidButton=10;cfg.RapidGap=-1;cfg.RapidHold=100000;cfg.CheckRapid();
        Assert(cfg.RapidButton==0&&cfg.RapidGap==1&&cfg.RapidHold==5000,"invalid profile fallback");
        Console.WriteLine("PASS rapid trigger, hold, gap, cancel and release.");
    }
    static void TestShareDialog(){
        const string legacy="水晶洞穴-水莲刀-N1AA4CEQ8NDAwMCw0MDAwMDQEEwPbL_gIEsLK_ywbC7cu5zNgCBMuuxLgEutrBqwIDUVFRA1FXVwAAlrDwPQ";
        const string compact="水晶洞穴-水莲刀-N2BA6yeUVEU0REBamLjIqOjZicAAAbsRXu";
        var old=ShareCode.Decode(legacy);
        var sample=ShareCode.Encode(old);
        var json=new System.Web.Script.Serialization.JavaScriptSerializer();
        Assert(json.Serialize(ShareCode.Decode(compact))==json.Serialize(old),"N2 compatibility");
        Assert(sample.Length<50&&sample.Contains("-N2"),"short code including title");
        Assert(json.Serialize(old)==json.Serialize(ShareCode.Decode(sample)),"cave round trip");
        Console.WriteLine("Cave "+legacy.Length+" -> "+sample.Length+" chars   "+sample);
        using(var f=new MainWindow.ShareEditor()){
            var confirm=(Button)f.AcceptButton;
            Assert(!confirm.Enabled&&f.Result==null,"empty import");
            f.Code.Text=legacy;
            Assert(confirm.Enabled&&f.Result.Name=="水晶洞穴-水莲刀"&&f.Result.Burst.Count==14,"share dialog preview");
            Assert(f.Result.Burst[0].Combo=="丽塔 → 安克 → 水母"&&f.Result.Burst[1].Keys=="QWW","share dialog content");
            f.Code.Text=sample.Substring(0,sample.Length-2);
            Assert(!confirm.Enabled&&f.Result==null,"truncated share clears preview");
            f.Code.Text=sample;
            Preview(f,"share");
            if(f.Visible){
                confirm.PerformClick();
                Assert(f.DialogResult==DialogResult.OK&&f.Result.Burst.Last().At==12,"share confirm");
            }
        }
    }
    static DataGridViewCell EditCell(DataGridView grid,int column,string input){

        var cell=grid.Rows[0].Cells[column];
        grid.Focus();grid.CurrentCell=cell;grid.BeginEdit(true);
        ((TextBox)grid.EditingControl).Text=input;
        Assert(grid.EndEdit(),"finish editing");
        return cell;
    }
    static void TestReview(){
        var c=new BattleClock();
        c.ObserveAt(179,0);c.ObserveAt(179,120);
        c.ObserveAt(-1,850);c.ObserveAt(179,6700);
        Assert(!c.Restarted&&c.Time==179,"ordinary ESC resume");
        c.LoadingSample(true,7500);c.LoadingSample(false,7630);
        Assert(!c.AwaitingStart,"single loading-like sample");
        c.LoadingSample(true,8000);c.LoadingSample(true,8150);
        Assert(c.AwaitingStart&&!c.ObserveAt(179,14300)&&c.ObserveAt(179,14400)&&c.Restarted,"early retry with identical times");
        Assert(c.ObserveAt(179,14500)&&!c.Restarted,"retry only once");
        c=new BattleClock();
        c.ObserveAt(37,0);c.ObserveAt(37,100);
        for(int i=1;i<=6;i++)Assert(!c.ObserveAt(97,100+100*i)&&!c.Restarted,"reject minute jump");
        Assert(!c.ObserveAt(179,900)&&!c.ObserveAt(179,1100)&&!c.ObserveAt(179,1300),"stale OCR");
        Assert(c.ObserveAt(178,1900)==false&&!c.Restarted,"interrupted evidence");
        c.ObserveAt(178,2050);c.ObserveAt(178,2200);
        Assert(c.ObserveAt(177,2400)&&c.Restarted,"retry if intro was missed");
        Plan p=PlanFile.Read("视频轴表/喷子队自动爆裂示例.json");
        p.Lineup=new Team{Names=new[]{"托比","格拉维","水桃","德雷克","票索"},Stages=new[]{1,2,4,4,1}};
        p.Boss.Add(new Cue{At=40,Note="保留本队策略"});
        var log=new FightLog(p,179,true,false);
        var macro=new BurstMacro(p);
        long ms=500;
        for(int i=0;i<9;i++){
            int t=p.Burst[i].At-(i==5?2:0);
            var r=log.Rows[i];
            macro.Step(t,false,0,ms);
            r.Tap(1,t,ms);r.Due=t;
            if(i==8)break;
            if(i==4||i==5)r.Tap(1,t,ms+60);
            int full=t-(i==4?3:i==5?0:1);
            macro.Step(t,false,1,ms+140);
            macro.Step(full,false,2,ms+540);r.Tap(2,full,ms+540);
            macro.Step(full,false,3,ms+1020);r.Tap(3,full,ms+1020);
            macro.Sample(full,true,false,false,false,new BurstSignal{Full=true},ms+1700);
            Assert(macro.Confirmed==i+1,"review simulates confirmed chains");
            log.Resolve(i,macro,true);ms+=15000;
        }
        log.Clock(77,false,false,ms,"等待读数");
        log.Clock(77,false,false,ms+1200,"等待读数");
        log.Clock(77,true,false,ms+2200,"");
        log.Finish("重开");
        Assert(log.Events.Count==2&&log.Rows[4].Delay==2&&log.Rows[8].Result=="中断","review timing and interruption");
        var next=log.Adjusted();
        Assert(next.Burst[4].At==p.Burst[4].At-2&&next.Burst[8].At==p.Burst[8].At&&next.Burst[4].Keys==p.Burst[4].Keys,"apply confirmed timestamps only");
        next.Lineup.Names[0]="独立";next.Boss.Last().Note="独立";
        Assert(p.Lineup.Names[0]=="托比"&&p.Boss.Last().Note=="保留本队策略"&&log.Source.Lineup.Names[0]=="托比","preserve strategy and names");
        var manual=new FightLog(p,179,false,false);
        manual.ManualFull(176);manual.ManualFull(176);manual.ManualFull(175);
        manual.Finish("停止同步");
        Assert(manual.Events.Count==1&&manual.Rows.All(r=>r.First[0]<0),"no invented manual inputs");
        var path=".work/review-test.json";
        var book=new ReviewBook(path);
        for(int i=0;i<20;i++)book.Add(manual);
        book.Add(log);
        book=new ReviewBook(path);
        Assert(book.Items.Count==20&&book.Items[0].Rows[4].Retries()==1&&book.Error=="","local review retention");
        using(var view=new MainWindow.ReviewEditor(book.Items,book.Error)){
            Preview(view,"review");
            var menu=view.Controls.OfType<Panel>().SelectMany(x=>x.Controls.OfType<ComboBox>()).Single();
            menu.SelectedIndex=1;
            Assert(view.Controls.OfType<ListBox>().Single().Items.Count==1,"manual events");
        }
        using(var view=new MainWindow.ReviewEditor(new System.Collections.Generic.List<FightLog>(),""))Preview(view,"empty-review");
        var settings=new Settings();
        settings.Plans.Add(p);
        using(var w=new MainWindow(settings))w.CheckRetryIntegration();
        log.Rows[4].Full=p.Burst[5].At-3;
        Assert(log.Adjusted().Burst[4].At==p.Burst[4].At,"never reorder an unresolved pair");
        Console.WriteLine("PASS retry guard, review, history, independent plan and timing conflicts.");
    }
    static void TestVoice(){
        Assert(SpeechText.For(new Cue{Note="瞄准第一波小怪"})=="准备小怪","voice aim simplification");
        Assert(SpeechText.For(new Cue{Note="瞄准boss第二波小怪"})=="准备小怪","voice boss and wave removed");
        Assert(SpeechText.For(new Cue{Note="躲避boss 6连机枪"})=="准备六连机枪","voice machine gun");
        Assert(SpeechText.For(new Cue{Note="躲避BOSS两次高伤点名"})=="准备二连点名","voice aimed strikes");
        Assert(SpeechText.For(new Cue{Note="击破boss属性圈"})=="准备破圈","voice break ring");
        Assert(SpeechText.For(new Cue{Note="进入幻境"})=="准备幻境","voice enter realm");
        Assert(SpeechText.For(new Cue{Note="注意连续判定圈"})=="准备判定圈","voice drop filler words");
        Assert(SpeechText.For(new Cue{Note="躲避boss６连机枪"})=="准备六连机枪","voice fullwidth digit");
        Assert(SpeechText.For(new Cue{Note="准备小怪"})=="准备小怪","voice already short");
        Assert(SpeechText.For(new Cue{Note="瞄准第一波小怪",Voice=" 小怪 "})=="小怪","voice custom text");
        Assert(SpeechText.For(new Cue{Note="BOSS"})=="BOSS","voice fallback");
        Assert(SpeechText.For(new Cue{Note=" "})==""&&SpeechText.For(null)=="","voice empty");
        var p=new Plan{Name="voice"};
        var a=new Cue{At=168,Note="瞄准第一波小怪"};var b=new Cue{At=164,Note="躲避boss 6连机枪"};var c=new Cue{At=162,Note="击破boss属性圈"};
        p.Boss.Add(a);p.Boss.Add(b);p.Boss.Add(c);p.Check();
        var tracker=new VoiceTracker();
        Assert(tracker.Poll(p,171,false,2)==null,"voice inactive");
        Assert(tracker.Poll(p,171,true,2)==null,"voice before lead");
        Assert(tracker.Poll(p,170,true,2)==a,"voice announces at lead");
        Assert(tracker.Poll(p,169,true,2)==null&&tracker.Poll(p,168,true,2)==null,"voice announces once");
        Assert(tracker.Poll(p,167,true,2)==null&&tracker.Poll(p,166,true,2)==b,"voice next cue");
        Assert(tracker.Poll(p,163,true,2)==c,"voice short gap");
        Assert(tracker.Poll(p,150,true,2)==null&&tracker.Poll(p,170,true,2)==a,"voice replays after rewind");
        var exact=new VoiceTracker();
        Assert(exact.Poll(p,171,true,0)==null&&exact.Poll(p,168,true,0)==a,"voice zero lead");
        var other=new Plan{Name="voice two"};other.Boss.Add(new Cue{At=50,Note="第二波"});other.Check();
        Assert(tracker.Poll(other,52,true,2)!=null&&tracker.Poll(other,52,true,2)==null,"voice plan change resets");
        var cfg=new Settings();
        Assert(!cfg.VoiceOn&&cfg.VoiceLead==2&&cfg.VoiceRate==0&&cfg.VoiceVolume==100&&cfg.VoicePack=="","voice defaults");
        cfg.VoiceLead=99;cfg.VoiceRate=-99;cfg.VoiceVolume=999;
        cfg.VoicePack="  "+new string('x',300)+"  ";cfg.CheckVoice();
        Assert(cfg.VoiceLead==10&&cfg.VoiceRate==-10&&cfg.VoiceVolume==100&&cfg.VoicePack.Length==260,"voice settings clamp");
        Console.WriteLine("PASS voice text simplification, lead window, dedup and rewind.");
    }
    static void ZipText(System.IO.Compression.ZipArchive zip,string name,string text){
        using(var stream=zip.CreateEntry(name).Open())
        using(var writer=new StreamWriter(stream,new System.Text.UTF8Encoding(false)))writer.Write(text);
    }
    static void ZipBytes(System.IO.Compression.ZipArchive zip,string name,byte[] bytes){
        using(var stream=zip.CreateEntry(name).Open())stream.Write(bytes,0,bytes.Length);
    }
    static void TestVoicePacks(){
        Assert(VoicePack.Key("　准备 小怪 ")=="准备小怪"&&VoicePack.Key("ＢＯＳＳ 技能")=="BOSS技能","voice pack key normalization");
        Assert(VoicePack.Safe("语音/准备.wav")&&!VoicePack.Safe("../x.wav")&&!VoicePack.Safe("a/../b.wav")&&
            !VoicePack.Safe("C:\\x.wav")&&!VoicePack.Safe("/x.wav")&&!VoicePack.Safe(".")&&!VoicePack.Safe(""),"voice pack path safety");
        var root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"vpack-test");
        if(Directory.Exists(root))Directory.Delete(root,true);
        try{
            var dir=Path.Combine(root,"分类","目录包");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir,"pack.json"),
                "{\"name\":\"目录语音\",\"author\":\"测试\",\"entries\":{" +
                "\"准备小怪\":\"语音/准备小怪.wav\"," +
                "\"躲避 Boss　技能\":\"躲避.wav\"," +
                "\"准备 小怪\":\"躲避.wav\"," +
                "\"越界\":\"../escape.wav\"," +
                "\"缺失\":\"missing.wav\"," +
                "\"非WAV\":\"sound.mp3\"," +
                "\"空文件\":\"empty.wav\"," +
                "\"\":\"躲避.wav\"}}",new System.Text.UTF8Encoding(false));
            Directory.CreateDirectory(Path.Combine(dir,"语音"));
            File.WriteAllBytes(Path.Combine(dir,"语音","准备小怪.wav"),new byte[]{1,2,3,4});
            File.WriteAllBytes(Path.Combine(dir,"躲避.wav"),new byte[]{5,6});
            File.WriteAllBytes(Path.Combine(dir,"sound.mp3"),new byte[]{7});
            File.WriteAllBytes(Path.Combine(dir,"empty.wav"),new byte[0]);
            File.WriteAllBytes(Path.Combine(root,"escape.wav"),new byte[]{9});
            var zipPath=Path.Combine(root,"分类","压缩包.zip");
            using(var fs=File.Create(zipPath))
            using(var zip=new System.IO.Compression.ZipArchive(fs,System.IO.Compression.ZipArchiveMode.Create)){
                ZipText(zip,"pack.json","{\"name\":\"压缩语音\",\"author\":\"zip\",\"entries\":{\"准备 小怪\":\"audio/prepare.wav\",\"缺失\":\"nope.wav\",\"越界\":\"../x.wav\",\"非WAV\":\"a.mp3\"}}");
                ZipBytes(zip,"audio/prepare.wav",new byte[]{11,12,13});
                ZipBytes(zip,"a.mp3",new byte[]{14});
            }
            var unnamed=Path.Combine(root,"无名.zip");
            using(var fs=File.Create(unnamed))
            using(var zip=new System.IO.Compression.ZipArchive(fs,System.IO.Compression.ZipArchiveMode.Create)){
                ZipText(zip,"PACK.JSON","{\"entries\":{\"准备小怪\":\"a.wav\"}}");
                ZipBytes(zip,"a.wav",new byte[]{21});
            }
            var noName=Path.Combine(root,"无标题");
            Directory.CreateDirectory(noName);
            File.WriteAllText(Path.Combine(noName,"pack.json"),"{\"entries\":{\"准备小怪\":\"a.wav\"}}",new System.Text.UTF8Encoding(false));
            File.WriteAllBytes(Path.Combine(noName,"a.wav"),new byte[]{22});
            Directory.CreateDirectory(Path.Combine(root,"坏JSON"));
            File.WriteAllText(Path.Combine(root,"坏JSON","pack.json"),"{not json");
            var emptyPack=Path.Combine(root,"无有效条目");
            Directory.CreateDirectory(emptyPack);
            File.WriteAllText(Path.Combine(emptyPack,"pack.json"),"{\"entries\":{\"x\":\"missing.wav\"}}");
            Directory.CreateDirectory(Path.Combine(root,"无清单"));
            File.WriteAllText(Path.Combine(root,"pack.json"),"{\"name\":\"根清单\",\"entries\":{\"x\":\"a.wav\"}}");
            File.WriteAllBytes(Path.Combine(root,"a.wav"),new byte[]{1});
            var packs=VoicePackLibrary.Scan(root);
            Assert(packs.Count==4,"scan voice packs");
            var folder=packs.Single(x=>x.Id==Path.Combine("分类","目录包"));
            Assert(folder.Name=="目录语音"&&folder.Author=="测试"&&folder.Contains("准备小怪")&&
                folder.Contains(" 准备  小怪 ")&&folder.Contains("准备　小怪"),"directory pack scan");
            Assert(folder.Contains("躲避boss技能")&&!folder.Contains("越界")&&!folder.Contains("缺失")&&
                !folder.Contains("非WAV")&&!folder.Contains("空文件")&&!folder.Contains(""),"directory pack entry validation");
            Assert(folder.AudioFor("准备 小怪").SequenceEqual(new byte[]{1,2,3,4}),"directory pack audio and duplicate key");
            Assert(folder.AudioFor("躲避boss技能").SequenceEqual(new byte[]{5,6}),"directory pack case and width");
            Assert(folder.AudioFor("越界")==null&&folder.AudioFor("不存在")==null&&folder.AudioFor("")==null,"directory pack missing audio");
            var zipped=packs.Single(x=>x.Id==Path.Combine("分类","压缩包.zip"));
            Assert(zipped.Name=="压缩语音"&&zipped.Author=="zip"&&zipped.Contains("准备小怪")&&
                !zipped.Contains("越界")&&!zipped.Contains("非WAV")&&!zipped.Contains("缺失"),"zip pack scan");
            Assert(zipped.AudioFor(" 准备 小怪 ").SequenceEqual(new byte[]{11,12,13}),"zip pack audio");
            var unnamedPack=packs.Single(x=>x.Id=="无名.zip");
            Assert(unnamedPack.Name=="无名"&&unnamedPack.AudioFor("准备小怪").SequenceEqual(new byte[]{21}),"zip fallback name");
            var plain=packs.Single(x=>x.Id=="无标题");
            Assert(plain.Name=="无标题"&&plain.AudioFor("准备小怪").SequenceEqual(new byte[]{22}),"folder fallback name");
            Assert(VoicePackLibrary.Scan(Path.Combine(root,"missing")).Count==0,"missing voice pack root");
            var findDir=VoicePackLibrary.Find(root,Path.Combine("分类","目录包"));
            var findZip=VoicePackLibrary.Find(root,Path.Combine("分类","压缩包.zip"));
            Assert(findDir!=null&&findDir.Name=="目录语音"&&findZip!=null&&findZip.Name=="压缩语音","find voice packs by id");
            Assert(VoicePackLibrary.Find(root,"无标题")!=null,"find root-level voice pack");
            Assert(VoicePackLibrary.Find(root,"..\\x")==null&&VoicePackLibrary.Find(root,"分类\\目录包\\..\\目录包")==null&&
                VoicePackLibrary.Find(root,Path.Combine(root,"分类","目录包"))==null&&
                VoicePackLibrary.Find(root,"无清单")==null&&VoicePackLibrary.Find(root,"不存在")==null&&
                VoicePackLibrary.Find(Path.Combine(root,"missing"),"x")==null,"find rejects bad voice pack ids");
        }finally{
            try{if(Directory.Exists(root))Directory.Delete(root,true);}catch(Exception){}
        }
        Console.WriteLine("PASS voice pack scan, key matching, zip, validation and path safety.");
    }
    static void TestMainEditor(){
        var cfg=new Settings();
        var p=PlanFile.Read("视频轴表/喷子队自动爆裂示例.json");
        p.Lineup=new Team{Names=new[]{"托比","格拉维","水桃","德雷克","票索"},Stages=new[]{1,2,4,4,1}};
        cfg.Plans.Add(p);
        var uiPack=Path.Combine(VoicePackLibrary.Root,"测试包");
        try{
        Directory.CreateDirectory(uiPack);
        File.WriteAllText(Path.Combine(uiPack,"pack.json"),
            "{\"name\":\"UI测试包\",\"entries\":{\"准备小怪\":\"a.wav\"}}",new System.Text.UTF8Encoding(false));
        File.WriteAllBytes(Path.Combine(uiPack,"a.wav"),new byte[]{1,2});
        using(var w=new MainWindow(cfg)){
            var items=w.Controls.OfType<Panel>().SelectMany(c=>c.Controls.Cast<Control>()).ToList();
            var check=items.OfType<CheckBox>().Single(c=>c.Text=="自动爆裂");
            var rapid=items.OfType<CheckBox>().Single(c=>c.Text=="速点宏");
            Assert(!rapid.Checked&&rapid.Parent==check.Parent&&rapid.Right<=check.Left,"rapid toggle next to burst");
            var start=items.OfType<Button>().Single(c=>c.Text=="开始实战");
            var save=items.OfType<Button>().Single(c=>c.Text=="保存方案");
            var grid=items.OfType<DataGridView>().Single(g=>g.Columns.Count==5);
            Assert(!check.Checked&&check.Parent==start.Parent&&check.Right<=start.Left,"opt-in next to start");
            Assert(!items.Any(c=>c.Text=="恢复示例"||c.Text=="演练预览"),"removed preview and restore");
            Assert(grid.Columns[4].HeaderText=="按键"&&(string)grid.Rows[0].Cells[4].Value=="QQW","saved keys in grid");
            Assert(grid.Rows[0].Cells[0].ToolTipText==p.Burst[0].Note,"show original notes on hover");
            Assert(w.Text=="NIKKE战斗专注辅助","product name");
            Assert(items.Any(c=>c.Text=="界面设置")&&!items.Any(c=>c.Text=="试听"||c.Text.Contains("语音")||
                c.Text=="框选倒计时"||c.Text=="重置位置"||c.Text=="复制方案"),"reduced primary controls");
            Assert(items.OfType<TrackBar>().Count()==1,"only the rehearsal slider stays on main screen");
            Preview(w,"main-keys");
            using(var settings=new MainWindow.InterfaceSettings(w)){
                Preview(settings,"interface");
                Assert(settings.Text=="界面设置"&&settings.Controls.OfType<TrackBar>().Count()==2,"display sliders");
                var panels=settings.Controls.OfType<Panel>().ToList();
                var rapidPanel=panels.Single(x=>x.Controls.OfType<ComboBox>().Any(c=>c.Items.Contains(RapidClick.Names[0])));
                var durations=rapidPanel.Controls.OfType<NumericUpDown>().OrderBy(x=>x.Left).ToArray();
                rapidPanel.Controls.OfType<ComboBox>().Single().SelectedIndex=1;
                durations[0].Value=230;durations[1].Value=30;
                Assert(cfg.RapidButton==1&&cfg.RapidHold==230&&cfg.RapidGap==30&&!rapid.Checked,"settings do not start rapid clicks");
                settings.Controls.OfType<NumericUpDown>().Single().Value=6;
                settings.Controls.OfType<CheckBox>().Single().Checked=true;
                Assert(cfg.Lead==6&&cfg.Locked,"display settings apply immediately");
                var voicePanel=panels.Single(x=>x.Controls.OfType<CheckBox>().Any(c=>c.Text=="启用语音播报"));
                var voiceOn=voicePanel.Controls.OfType<CheckBox>().Single();
                var voiceLead=voicePanel.Controls.OfType<NumericUpDown>().Single();
                var voiceRate=voicePanel.Controls.OfType<TrackBar>().Single();
                var packPick=voicePanel.Controls.OfType<ComboBox>().Single();
                Assert(packPick.Items.Count>=2&&packPick.Items[0].ToString()=="系统语音（默认）","default system voice option");
                int packIndex=-1;
                for(int i=1;i<packPick.Items.Count;i++)
                    if(packPick.Items[i].ToString().Contains("UI测试包")){packIndex=i;break;}
                Assert(packIndex>0,"voice pack listed in settings");
                packPick.SelectedIndex=packIndex;
                Assert(cfg.VoicePack=="测试包"&&VoicePackLibrary.Find(VoicePackLibrary.Root,cfg.VoicePack)!=null,"voice pack selection applies immediately");
                packPick.SelectedIndex=0;
                Assert(cfg.VoicePack=="","voice pack returns to system voice");
                voiceLead.Value=4;voiceRate.Value=2;voiceOn.Checked=true;
                Assert(cfg.VoiceOn&&cfg.VoiceLead==4&&cfg.VoiceRate==2,"voice settings apply immediately");
                voiceOn.Checked=false;
                Assert(!cfg.VoiceOn,"voice can be turned off");
            }
            if(w.Visible){
                var mode=items.OfType<ComboBox>().Single(b=>b.AccessibleName=="爆裂策略");
                mode.SelectedIndex=1;Assert(cfg.StrictTiming,"strict UI selection");mode.SelectedIndex=0;
                EditCell(grid,3,"水桃");Assert((string)grid.Rows[0].Cells[4].Value=="QQQ","recalculate on manual role change");
                EditCell(grid,3,"德雷克");Assert((string)grid.Rows[0].Cells[4].Value=="QQW","restore team key");
                Assert(EditCell(grid,4,"Ｑw").Style.BackColor==Color.MistyRose,"mark invalid keys");
                var keys=EditCell(grid,4,"ｗQｅ");
                Assert((string)keys.Value=="WQE"&&keys.ErrorText==""&&keys.Style.BackColor==Color.Empty,"normalize inline keys before save");
                Assert((string)EditCell(grid,0,"２：５８").Value=="02:58","normalize burst time");
                var boss=items.OfType<DataGridView>().Single(g=>g.Columns.Count==3);
                Assert(boss.Columns[2].HeaderText=="播报","boss voice column");
                boss.Rows.Add("02:10","演练","准备小怪");
                Assert(EditCell(boss,0,"2:60").Style.BackColor==Color.MistyRose,"mark invalid time");
                var timeCell=EditCell(boss,0,"2 ： 7");
                Assert((string)timeCell.Value=="02:07"&&timeCell.ErrorText==""&&timeCell.Style.BackColor==Color.Empty,"normalize boss time");
                save.PerformClick();
                var copy=Settings.Load().Plans[0];
                Assert(copy.Burst[0].At==178&&copy.Boss[0].At==127&&copy.Boss[0].Voice=="准备小怪","normalized times and voice persist");
                Assert(Settings.Load().RapidButton==1&&Settings.Load().RapidGap==30&&Settings.Load().RapidHold==230,"save rapid settings");
                Assert(Settings.Load().Lead==6&&Settings.Load().Locked,"display preferences retained");
                Assert(copy.Burst[0].Keys=="WQE"&&copy.Burst[0].Note==p.Burst[0].Note,"inline edit and preserve notes");
                grid.Rows[0].Cells[4].Value="";
                save.PerformClick();
                Assert(Settings.Load().Plans[0].Burst[0].Keys=="","clear key for reminder-only");
                check.Checked=true;
                Assert(start.Text=="开始实战"&&grid.Enabled,"checking does not start battle");
                check.Checked=false;
                w.Close();
            }
        }
        }finally{
            try{if(Directory.Exists(uiPack))Directory.Delete(uiPack,true);}catch(Exception){}
            try{
                var packRoot=VoicePackLibrary.Root;
                if(Directory.Exists(packRoot)&&Directory.GetFileSystemEntries(packRoot).Length==0)Directory.Delete(packRoot);
            }catch(Exception){}
        }
        Console.WriteLine("PASS inline keys, notes, opt-in and main editor.");
    }
    [STAThread] public static void Main(){
        try{Run();}catch(Exception e){Console.Error.WriteLine(e.GetType().Name+" "+e.Message+" "+e.StackTrace);Environment.ExitCode=1;}
    }
    static void Run(){
        Native.SetProcessDPIAware();Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        var plan=Plan.Sample();TestVoice();TestVoicePacks();TestPresets(plan);TestMacro();
        var migrated=new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Settings>(
            @"{""Voice"":true,""Alpha"":82,""Zoom"":105,""Plans"":[{""Name"":""旧方案"",""Burst"":[{""At"":177,""Keys"":""QQW""}]}]}");
        migrated.Plans[0].Check();
        Assert(migrated.Alpha==82&&migrated.Zoom==105&&migrated.Plans[0].Burst[0].Keys=="QQW","older settings");
        Assert(!migrated.VoiceOn&&migrated.VoiceLead==2&&migrated.VoicePack=="","legacy voice field is not reused");
        Assert(plan.Burst.Count==11 && plan.Boss.Count==11 && plan.Burst[6].I==plan.Burst[6].III,"sample");
        // Build only the Word XML part that Plan.Word consumes. Never scan the
        // developer's directory for a personal document.
        var path=".work/sample.docx";
        using(var output=File.Create(path))
        using(var zip=new System.IO.Compression.ZipArchive(output,System.IO.Compression.ZipArchiveMode.Create)){
            System.Xml.Linq.XNamespace ns="http://schemas.openxmlformats.org/wordprocessingml/2006/main";
            var body=new System.Xml.Linq.XElement(ns+"body");
            foreach(var line in File.ReadAllLines("src/sample.txt"))
                body.Add(new System.Xml.Linq.XElement(ns+"p",new System.Xml.Linq.XElement(ns+"r",
                    new System.Xml.Linq.XElement(ns+"t",line))));
            using(var xml=zip.CreateEntry("word/document.xml").Open())
                new System.Xml.Linq.XElement(ns+"document",body).Save(xml);
        }
        {
            var doc=Plan.Word(path);
            Assert(doc.Burst.Select(c=>c.At+c.Combo+c.Note).SequenceEqual(plan.Burst.Select(c=>c.At+c.Combo+c.Note)),"word burst");
            Assert(doc.Boss.Select(c=>c.At+c.Note).SequenceEqual(plan.Boss.Select(c=>c.At+c.Note)),"word boss");
        }
        var cfg=new Settings();cfg.Plans.Add(plan);cfg.Plans.Add(Plan.Sample());cfg.Current=1;
        cfg.Plans[1].Name="another";cfg.Plans[1].Burst[0].At=179;
        cfg.Save();cfg.Save();cfg=Settings.Load();
        Assert(cfg.Plans[0].Burst[0].At==178&&cfg.Plans[1].Burst[0].At==179,"separate plans");
        cfg.Current=0;
        var c1=new BattleClock();
        Assert(!c1.Observe(176)&&c1.Observe(176),"acquisition");
        for(int i=0;i<100;i++){c1.Observe(-1);c1.Observe(176);}
        Assert(c1.Time==176&&c1.Observe(175),"pause");
        Assert(!c1.Observe(50)&&c1.Time==175,"reject jump");
        c1.Observe(172);c1.Observe(172);c1.Observe(172);
        Assert(c1.Time==172,"resync");
        c1.Observe(179);c1.Observe(179);c1.Observe(179);
        Assert(c1.Time==179,"retry");
        using(var hud=new Hud(cfg){Remaining=164,Status="游戏同步",Plan=plan,ActiveTime=true}){
            Preview(hud,"hud");
            cfg.Locked=true;hud.UpdateStyle();
            Assert((Native.GetWindowLong(hud.Handle,-20)&0x80020)==0x80020,"click through");
            cfg.Alpha=100;hud.UpdateStyle();
            Assert((Native.GetWindowLong(hud.Handle,-20)&0x80020)==0x80020,"opaque click through");
            cfg.Locked=false;hud.UpdateStyle();
            Assert((Native.GetWindowLong(hud.Handle,-20)&32)==0,"unlock");
        }
        ShareChecks.Run();TestShareDialog();TestRapidClick();TestMainEditor();TestReview();
        using(var window=new MainWindow(cfg))Preview(window,"editor");
        Console.WriteLine("PASS sample, Word, persistence, pause, resume, overlay and editor.");
        var handle=Game.Locate();
        Console.WriteLine("Visible game client: "+Game.BoundsOf(handle));
    }
}

// Exercise the actual reset path without invoking RunMacro or sending input.
public partial class MainWindow {
    internal void CheckRetryIntegration(){
        pulse.Stop();
        autoBox.Checked=true;BeginMacro();
        game.Window=new IntPtr(123);
        clock.ObserveAt(179,0);SyncFight(clock.ObserveAt(179,125),false,125);
        var old=macro;
        var round=fight;
        int t=plan.Burst[0].At;
        old.Step(t,false,0,200);old.Step(t,false,1,450);
        old.Step(t-3,false,2,900);old.Step(t-3,false,3,1500);
        old.Sample(t-3,true,false,false,false,new BurstSignal{Full=true},1800);
        if(old.Delay==0)throw new Exception("test needs an existing shift");
        clock.LoadingSample(true,4000);clock.LoadingSample(true,4200);
        clock.ObserveAt(179,8000);SyncFight(clock.ObserveAt(179,8125),false,8125);
        if(macro==null||old==macro||macro.Delay!=0||macro.Confirmed!=0||hud.Automatic!=macro||
            round==fight||round.Reason!="重开"||!macro.Near(t))throw new Exception("reset must clear prior progress and preserve consent");
        StopBoth();
        clock.LoadingSample(true,9000);clock.LoadingSample(true,9200);
        clock.ObserveAt(179,12000);SyncFight(clock.ObserveAt(179,12125),false,12125);
        if(!clock.Restarted||macro!=null||autoBox.Checked||hud.Automatic!=null)throw new Exception("stop key must survive restart");
    }
}
