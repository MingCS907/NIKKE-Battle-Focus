using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Threading;
using System.Threading.Tasks;

static class VideoChecks {
    static void Check(bool ok,string info){if(!ok)throw new Exception(info);}
    static void Verify(VideoScan scan,string id){
        var q=scan.Draft(id,false);q.Check();
        if(id=="d"){
            Check(q.Burst.Count==14&&scan.SlotHints.SequenceEqual(new[]{"丽塔","安克","水母","黑莲","马斯特"}),"independent cave recording");
            for(int i=0;i<14;i++)Check(q.Burst[i].Combo==(i%2==0?"角色1 → 角色2 → 角色3":"角色1 → 角色5 → 角色4"),"second cave slots");
        }else if(id=="c"){
            Check(q.Burst.Select(x=>x.At).SequenceEqual(new[]{178,161,146,133,121,109,97,86,73,61,49,37,25,12}),"Cave timer");
            for(int i=0;i<14;i++)Check(q.Burst[i].Combo==(i%2==0?"角色1 → 角色2 → 角色3":"角色1 → 角色5 → 角色4"),"Cave grouping");
        }else if(id=="q"){
            Check(q.Burst.Select(x=>x.At).SequenceEqual(new[]{176,159,144,132,119,107,95,83,71,58,46,33,21,8}),"Queen timer");
            for(int i=0;i<14;i++)Check(q.Burst[i].Combo==(i%2==0?"角色5 → 角色1 → 角色2":"角色5 → 角色3 → 角色4"),"Queen rotation");
            Check(q.Boss.Select(x=>x.At).SequenceEqual(new[]{151,105,78,28,12}),"Queen ring cues");
        }else if(id=="a"){
            Check(scan.Scorpion,"Scorpion title");
            var sample=Plan.Sample();
            Check(q.Burst.Select(b=>b.At).SequenceEqual(sample.Burst.Select(b=>b.At)),"Scorpion time");
            var roles=new[]{"拉毗","皇冠","小红帽","海伦","马斯特"};
            foreach(var b in q.Burst){
                string combo=string.Join(" → ",new[]{b.I,b.II,b.III}.Select(s=>roles[DetectedBurst.RoleId(s)-1]));
                Check(sample.Burst.Single(c=>c.At==b.At).Combo==combo,"Scorpion rotation");
            }
        }else{
            var expected=new[]{164,152,139,126,114,101,89,76,64,51,38,26,13,1};
            Check(q.Burst.Select(b=>b.At).SequenceEqual(expected),"Shotgun times");
            for(int i=0;i<q.Burst.Count;i++)Check(q.Burst[i].Combo==(i%2==0?"角色1 → 角色2 → 角色4":"角色1 → 角色2 → 角色3"),"Shotgun rotation");
        }
        Console.WriteLine("PASS "+id+"  bursts="+q.Burst.Count+"  circles="+q.Boss.Count+"  valid="+scan.Timed+"/"+scan.Frames);
    }
    static void CheckNames(VideoScan scan,string video){
        using(var form=new MainWindow.VideoEditor(video)){
            form.LoadScan(scan);
            var grid=form.Controls.OfType<DataGridView>().Single(t=>t.Columns.Count==7);
            var fields=form.Controls["roles"].Controls.OfType<TextBox>().OrderBy(t=>t.Left).ToArray();
            Check(fields.Length==5&&fields.All(t=>t.Text==""),"five blank names");
            var names=new[]{"第一位","安克","水母","黑莲","马斯特"};
            for(int i=0;i<5;i++)fields[i].Text=names[i];
            var p=form.ReadPlan();
            for(int i=0;i<p.Burst.Count;i++)Check(p.Burst[i].Combo==(i%2==0?"第一位 → 安克 → 水母":"第一位 → 马斯特 → 黑莲"),"mapped roles");
            fields[4].Text="安克";
            fields[1].Text="新安克";
            Check((string)grid.Rows[1].Cells[3].Value=="安克","same name, separate ids");
            fields[4].Text="马斯特";
            grid.Rows[0].Cells[3].Value="单格修正";
            grid.Rows[2].Cells[3].Value="角色5";
            fields[4].Text="新马斯特";fields[1].Clear();
            p=form.ReadPlan();
            Check(p.Burst[0].II=="单格修正"&&p.Burst[2].II=="新马斯特"&&p.Burst[4].II=="角色2","manual overrides, reassign and clear");
            PlanFile.Write(".work/mapped.json",p);
            Check(PlanFile.Read(".work/mapped.json").Burst[1].Combo=="第一位 → 新马斯特 → 黑莲","export/import");
            Check(scan.Bursts[0].Names[1]=="角色2","original groups unchanged");
            var team=new Team{Names=new[]{"丽塔","安克","水母","黑莲","马斯特"},Stages=new[]{1,2,4,4,2},Keys="ZXC"};
            form.ApplyTeam(team,scan.SlotByGroup);
            var typed=form.ReadPlan();
            Check(typed.Burst[0].II=="单格修正"&&typed.Burst[0].Keys==""&&typed.Burst[2].Keys=="ZXZ","manual overrides after team");
            grid.Rows[0].Cells[3].Value="角色2";
            Check(form.ReadPlan().Burst[0].Keys=="ZZZ","rebind manual slot");
            Console.WriteLine("PASS five names, repeated updates, per-cell correction and mapped export");
        }
    }
    [STAThread] public static void Main(string[] args){
        try{Run(args);}catch(Exception e){Console.Error.WriteLine(e.GetType()+" "+e.Message+" "+e.StackTrace);Environment.ExitCode=1;}
    }
    static void Run(string[] args){
        Native.SetProcessDPIAware();Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        if(args.Contains("liveui")){
            using(var dialog=new MainWindow.VideoEditor(Path.GetFullPath("视频\\女王个突水莲刀99e展示.mp4"))){
                dialog.Opacity=0;dialog.ShowInTaskbar=false;
                var trigger=dialog.Controls.OfType<Button>().Single(b=>b.Text=="导入为新方案");
                int ticks=0;
                using(var t=new System.Windows.Forms.Timer{Interval=500}){
                    t.Tick+=(o,e)=>{
                        if(++ticks>240){dialog.Close();return;}
                        if(!trigger.Enabled)return;
                        using(var b=new Bitmap(dialog.Width,dialog.Height)){
                            dialog.DrawToBitmap(b,new Rectangle(Point.Empty,b.Size));
                            b.Save(".work/video-ui.png",System.Drawing.Imaging.ImageFormat.Png);
                        }
                        trigger.PerformClick();
                    };
                    t.Start();
                    Check(dialog.ShowDialog()==DialogResult.OK,"analysis and import");
                    Check(dialog.Result.Burst.Count==14 && dialog.Result.Boss.Count==5,"live UI");
                    Console.WriteLine("PASS full analysis and import");
                }
            }
            return;
        }
        var files=new[]{"女王个突水莲刀99e展示","蝎子boss","喷子队","水晶洞穴-水莲","水晶洞穴-水莲刀-实战"};
        for(int i=0;i<files.Length;i++){
            string id=new[]{"q","a","b","c","d"}[i],video=Path.Combine("视频",files[i]+".mp4");
            if((id=="c"||id=="d")&&!File.Exists(video))continue;
            if(args.Contains("queen")&&i!=0)continue;
            if(args.Contains("cave")&&id!="c")continue;
            VideoScan scan=new VideoScan();
            if(args.Contains("cached")){
                using(var stream=File.OpenRead(".work/"+id+".bin"))scan.Read(stream,null,CancellationToken.None);
            }else scan=VideoScan.Analyze(video,null,CancellationToken.None);
            Verify(scan,id);
            if(id=="b"){
                Check(scan.SlotHints[4]=="票索","non-burst fifth member");
                Check(scan.MatchPortrait(scan.GroupCuts[1])==2,"direct matching without actor name");
                var team=new Team{Names=scan.SlotHints,Stages=new[]{1,2,4,4,1},Keys="QWE"};
                using(var f=new MainWindow.VideoEditor(video)){
                    f.LoadScan(scan);f.ApplyTeam(team,scan.SlotByGroup);var mapped=f.ReadPlan();
                    Check(mapped.Burst[0].Keys=="QQW"&&mapped.Burst[1].Keys=="QQQ","shotgun real slots");
                    var reverse=new Team{Names=new[]{"托比","格拉维","水桃","德雷克","票索"},Stages=team.Stages};
                    Check(reverse.Map(mapped.Burst[0],team)&&mapped.Burst[0].Keys=="QQQ","reorder shotgun slots");
                }
            }
            if(id=="c")CheckNames(scan,video);
            string dest=Path.Combine(".work",files[i]+".json");
            PlanFile.Write(dest,scan.Draft(files[i],i==1));
            var imported=PlanFile.Read(dest);
            Check(imported.Burst.Count==scan.Bursts.Count,"file round trip");
            if(args.Contains("ui")&&(i==0||id=="c")){
                using(var f=new MainWindow.VideoEditor(video)){
                    f.LoadScan(scan);
                    f.Opacity=0;f.ShowInTaskbar=false;f.Show();Application.DoEvents();
                    var team=new Team{Names=(string[])scan.SlotHints.Clone(),Stages=id=="c"?new[]{1,2,4,4,2}:new[]{2,4,2,4,1},Keys="ASD"};
                    using(var setup=new MainWindow.TeamEditor(team,scan,scan.SlotByGroup)){
                        setup.Opacity=0;setup.ShowInTaskbar=false;setup.Show();Application.DoEvents();
                        using(var bmp=new Bitmap(setup.Width,setup.Height)){
                            setup.DrawToBitmap(bmp,new Rectangle(Point.Empty,bmp.Size));bmp.Save(".work/team-"+id+".png",System.Drawing.Imaging.ImageFormat.Png);
                        }
                        ((Button)setup.AcceptButton).PerformClick();
                        Check(setup.Result!=null,"team accepted");
                        f.ApplyTeam(setup.Result,setup.Mapping);
                    }
                    Application.DoEvents();
                    var result=f.ReadPlan();
                    Check(result.Burst[0].Keys=="AAA"&&result.Burst[1].Keys=="ASS","autofill ASD");
                    PlanFile.Write(".work/combo.json",result);
                    Check(PlanFile.Read(".work/combo.json").Lineup.Keys=="ASD","export team");
                    using(var bitmap=new Bitmap(f.Width,f.Height)){
                        f.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));
                        bitmap.Save(".work/video-"+id+".png",System.Drawing.Imaging.ImageFormat.Png);
                    }
                    if(id=="c"){
                        var fields=f.Controls["roles"].Controls.OfType<TextBox>().OrderBy(t=>t.Left).ToArray();
                        fields[1].Text="安克";fields[2].Text="水母";fields[4].Text="马斯特";fields[3].Text="黑莲";
                    }
                    f.Controls.OfType<Button>().Single(b=>b.Text=="导入为新方案").PerformClick();
                    if(id=="c")Check(f.Result.Burst[0].Combo=="丽塔 → 安克 → 水母"&&f.Result.Burst[1].Combo=="丽塔 → 马斯特 → 黑莲","mapped UI import");
                    Check(f.Result.Burst.Count==14&&f.Result.Boss.Count==scan.Actions.Count,"Import button");
                }
            }
        }
    }
}
