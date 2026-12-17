using System;
using System.Linq;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;

public sealed partial class VideoScan {
    // Evidence from the five HUD slots. A selected portrait is raised above
    // the SPC key. Test both positions across multiple unobscured frames.
    static readonly int[] Centers={141,166,192,218,243};
    readonly List<byte[]> strips=new List<byte[]>();
    public readonly string[] SlotHints=new string[5];
    public readonly byte[][] Portraits=new byte[5][];
    public readonly int[] SlotByGroup=new int[5];
    public readonly ClipFrame[] GroupCuts=new ClipFrame[5];
    public readonly int[] GroupStages=new int[5];
    public static string Unmapped(int group){return "待定"+(char)('A'+group-1);}
    void CollectStrip(byte[] frame){
        int blue=0;
        for(int x=128;x<256;x++){
            int p=(205*384+x)*3;
            if(frame[p]-frame[p+2]>60&&frame[p]>110)blue++;
        }
        if(blue<40||strips.Count>=600)return;
        var strip=new byte[128*36*3];
        for(int y=0;y<36;y++)Buffer.BlockCopy(frame,((y+170)*384+128)*3,strip,y*384,384);
        strips.Add(strip);
    }
    static float[] Descriptor(byte[] strip,int slot,int top){
        var mean=new byte[9*8*3];
        int j=0;
        for(int y=top;y<top+16;y+=2)for(int x=Centers[slot]-137;x<Centers[slot]-119;x+=2)
            for(int ch=0;ch<3;ch++){
                int p=(128*y+x)*3+ch;
                mean[j++]=(byte)((strip[p]+strip[p+3]+strip[p+384]+strip[p+387]+2)/4);
            }
        return Patch.Normalize(mean);
    }
    static byte[] Portrait(byte[] strip,int slot,int top){
        using(var bmp=new Bitmap(22,19))
        using(var output=new MemoryStream()){
            for(int y=0;y<19;y++)for(int x=0;x<22;x++){
                int p=((Math.Min(35,y+top-1))*128+Centers[slot]-139+x)*3;
                bmp.SetPixel(x,y,Color.FromArgb(strip[p+2],strip[p+1],strip[p]));
            }
            bmp.Save(output,ImageFormat.Png);return output.ToArray();
        }
    }
    void FindSlots(){
        if(strips.Count<3)return;
        var bank=new List<Patch>();
        using(var r=new BinaryReader(typeof(VideoScan).Assembly.GetManifestResourceStream("slots"))){
            while(r.BaseStream.Position<r.BaseStream.Length){
                var e=new Patch(0,0,0,0,1);
                e.Name=Encoding.UTF8.GetString(r.ReadBytes(r.ReadByte()));
                e.Values=Patch.Normalize(r.ReadBytes(216));bank.Add(e);
            }
        }
        for(int s=0;s<5;s++){
            var scores=new Dictionary<string,double>();
            double best=0;
            int bestIndex=0,top=18;
            foreach(int y in new[]{18,1}){
                var features=strips.Select(row=>Descriptor(row,s,y)).ToArray();
                foreach(var entry in bank){
                    var values=features.Select(f=>Dot(f,entry.Values)).ToArray();
                    var ordered=values.OrderBy(x=>x).ToArray();
                    double score=ordered[(int)(.85*(values.Length-1))];
                    if(!scores.ContainsKey(entry.Name)||score>scores[entry.Name])scores[entry.Name]=score;
                    if(score<=best)continue;
                    best=score;bestIndex=Array.IndexOf(values,ordered.Last());top=y;
                }
            }
            var pair=scores.OrderByDescending(k=>k.Value).Take(2).ToArray();
            if(best>=.70&&best-pair[1].Value>=.075)SlotHints[s]=pair[0].Key;
            // An unknown portrait still needs a usable visual reference.
            if(SlotHints[s]==null){
                bestIndex=strips.Count/2;
                int p=(24*128+Centers[s]-128)*3;
                top=strips[bestIndex][p+2]-strips[bestIndex][p]>70?1:18;
            }
            Portraits[s]=Portrait(strips[bestIndex],s,top);
        }
        strips.Clear();
    }
    // For skins outside the template library compare the portraits directly
    // to the illustrated face at several scales. Abstain on close matches.
    internal int MatchPortrait(ClipFrame cut){
        if(cut==null||cut.ImageBytes==null||Portraits.Any(p=>p==null))return 0;
        var features=new float[5][];
        for(int slot=0;slot<5;slot++){
            using(var ms=new MemoryStream(Portraits[slot]))
            using(var image=new Bitmap(ms)){
                var face=new byte[14*11*3];int k=0;
                for(int y=5;y<16;y++)for(int x=4;x<18;x++){
                    var pixel=image.GetPixel(x,y);
                    face[k++]=pixel.R;face[k++]=pixel.G;face[k++]=pixel.B;
                }
                features[slot]=Patch.Normalize(face);
            }
        }
        var best=new double[5];
        var patch=new float[14*11*3];
        using(var image=cut.Picture())foreach(double scale in new[]{1.15,1.4,1.7,2.05,2.4}){
            int w=(int)(384/scale),h=(int)(216/scale);
            var pixels=new byte[w*h*3];
            using(var small=new Bitmap(image,w,h)){
                for(int y=0;y<h;y++)for(int x=0;x<w;x++){
                    var pixel=small.GetPixel(x,y);
                    int k=(y*w+x)*3;pixels[k]=pixel.R;pixels[k+1]=pixel.G;pixels[k+2]=pixel.B;
                }
            }
            for(int y=(int)(42/scale);y<96/scale;y++)for(int x=(int)(126/scale);x<184/scale;x++){
                int k=0;double sum=0,sq=0;
                for(int j=y-5;j<=y+5;j++){
                    int p=(j*w+x-7)*3;
                    for(int n=0;n<42;n++){
                        int v=pixels[p++];patch[k++]=v;sum+=v;sq+=v*v;
                    }
                }
                double mag=Math.Sqrt(Math.Max(1,sq-sum*sum/k));
                if(mag<16*Math.Sqrt(k))continue;
                for(int s=0;s<5;s++)best[s]=Math.Max(best[s],Dot(patch,features[s])/mag);
            }
        }
        var order=Enumerable.Range(0,5).OrderByDescending(i=>best[i]).ToArray();
        int winner=order[0];
        return best[winner]>.82&&best[winner]-best[order[1]]>.08?winner+1:0;
    }
    void MapSlots(){
        FindSlots();
        for(int g=0;g<5;g++){
            int id=g+1;
            var frames=new List<ClipFrame>();
            foreach(var b in Bursts)for(int j=0;j<3;j++)if(b.Groups[j]==id){
                frames.Add(b.Cuts[j]);GroupStages[g]|=1<<j;
            }
            if(frames.Count==0)continue;
            GroupCuts[g]=frames.OrderByDescending(f=>f.Hero+.25*f.Logo).First();
            var votes=frames.Where(f=>f.Hero>=.48&&!string.IsNullOrEmpty(f.Actor))
                .GroupBy(f=>f.Actor).OrderByDescending(x=>x.Count()).FirstOrDefault();
            if(votes==null||votes.Count()*2<=frames.Count||
                (votes.Max(f=>f.Hero)<.76&&votes.Count()<3))continue;
            if(SlotHints.Count(x=>x==votes.Key)==1)SlotByGroup[g]=Array.IndexOf(SlotHints,votes.Key)+1;
        }
        for(int g=0;g<5;g++)if(SlotByGroup[g]==0&&GroupCuts[g]!=null){
            int candidate=MatchPortrait(GroupCuts[g]);
            if(candidate>0&&!SlotByGroup.Contains(candidate))SlotByGroup[g]=candidate;
        }
        // Never silently assign two different cut-in groups to the same slot.
        var duplicates=SlotByGroup.Where(x=>x!=0).GroupBy(x=>x).Where(x=>x.Count()>1).Select(x=>x.Key).ToList();
        for(int g=0;g<5;g++)if(duplicates.Contains(SlotByGroup[g]))SlotByGroup[g]=0;
        foreach(var b in Bursts)for(int j=0;j<3;j++){
            int id=b.Groups[j];if(id==0)continue;
            int slot=SlotByGroup[id-1];
            b.Names[j]=slot==0?Unmapped(id):DetectedBurst.Role(slot);
            if(slot==0)b.Flag="核对站位";

        }
    }
}
