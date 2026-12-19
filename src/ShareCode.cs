using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Collections.Generic;

// N1/N2: name + '-' + version + filename/chat-safe Base64, with no '-' in
// the payload. Four digest bytes detect copy errors, not authenticity.
internal static class ShareCode {
    const int MaxBytes=1024*1024,MaxCode=1500000;
    // N2 wire dictionary. Do not reorder or extend it in this version:
    // subsequent slots are assigned to new literals in first-use order.
    static List<string> Tokens(){
        var t=new List<string>{
            "角色1","角色2","角色3","角色4","角色5","待确认",
            "拉毗","皇冠","小红帽","海伦","马斯特","丽塔","安克","黑莲","水母",
            "托比","格拉维","水桃","德雷克","票索","露姬","人妻D","小美人鱼","无减 CD"
        };
        foreach(char a in "QWE")foreach(char b in "QWE")foreach(char c in "QWE")
            t.Add(new string(new[]{a,b,c}));
        return t;
    }
    static readonly Encoding TextEncoding=Encoding.GetEncoding(54936,
        EncoderFallback.ExceptionFallback,DecoderFallback.ExceptionFallback);
    static FormatException Invalid(){return new FormatException("分享码不完整或已损坏，请重新复制整行。");}

    // Use the shortest repeating prefix, including a partial last cycle.
    // An empty column takes one byte. Irregular columns are stored in full.
    static int Period(string[] values){
        int n=0;
        if(values.Any(x=>!string.IsNullOrEmpty(x))){
            for(n=1;n<values.Length;n++){
                int i=n;
                while(i<values.Length&&values[i]==values[i%n])i++;
                if(i==values.Length)break;
            }
        }
        return n;
    }
    static void WriteText(BinaryWriter w,string text,List<string> table){
        if(table!=null&&!string.IsNullOrEmpty(text)){
            int slot=table.IndexOf(text);
            if(slot>=0){w.Write((byte)(128+slot));return;}
            if(table.Count<127)table.Add(text);
        }
        byte[] bytes=TextEncoding.GetBytes(text??"");
        if(bytes.Length>MaxBytes)throw new FormatException("轴表太长，请改用 JSON 文件。");
        if(bytes.Length<(table==null?255:128))w.Write((byte)bytes.Length);
        else{w.Write((byte)255);w.Write(bytes.Length);}
        w.Write(bytes);
    }
    static string ReadText(BinaryReader r,List<string> table){
        int n=r.ReadByte();
        if(table!=null&&n>=128&&n<255){
            if(n-128>=table.Count)throw Invalid();
            return table[n-128];
        }
        if(n==255)n=r.ReadInt32();
        if(n<0||n>r.BaseStream.Length-r.BaseStream.Position)throw Invalid();
        string value=TextEncoding.GetString(r.ReadBytes(n));
        if(table!=null&&table.Count<127&&value.Length>0)table.Add(value);
        return value;
    }
    // Two typical 8..22 second gaps per byte. A 15 nibble escapes to
    // an exact byte, so long waits and single-second steps stay lossless.
    static int GapCode(int gap){return gap>=8&&gap<=22?gap-8:15;}
    static void WriteTimes(BinaryWriter w,List<Cue> rows,bool compact){
        if(!compact){
            int last=180;
            foreach(var c in rows){w.Write((byte)(last-c.At));last=c.At;}
            return;
        }
        w.Write((byte)rows[0].At);
        for(int i=1;i<rows.Count;i+=2){
            int a=rows[i-1].At-rows[i].At,b=i+1<rows.Count?rows[i].At-rows[i+1].At:8;
            w.Write((byte)(GapCode(a)|(GapCode(b)<<4)));
            if(GapCode(a)==15)w.Write((byte)a);
            if(GapCode(b)==15)w.Write((byte)b);
        }
    }
    static void WriteLane(BinaryWriter w,List<Cue> rows,bool burst,List<string> table){
        w.Write((byte)rows.Count);
        if(rows.Count==0)return;
        WriteTimes(w,rows,table!=null);
        var columns=new List<string[]>();
        if(burst){
            columns.Add(rows.Select(x=>x.I).ToArray());
            columns.Add(rows.Select(x=>x.II).ToArray());
            columns.Add(rows.Select(x=>x.III).ToArray());
            columns.Add(rows.Select(x=>x.Keys).ToArray());
        }
        columns.Add(rows.Select(x=>x.Note).ToArray());
        var periods=columns.Select(Period).ToArray();
        // Four two-bit period lengths (empty, constant, alternating, extended).
        if(table!=null&&burst){
            int header=0;
            for(int i=0;i<4;i++)header|=Math.Min(3,periods[i])<<(2*i);
            w.Write((byte)header);
        }
        for(int col=0;col<columns.Count;col++){
            int n=periods[col];
            if(table==null||!burst||col==4||n>=3)w.Write((byte)n);
            for(int i=0;i<n;i++)WriteText(w,columns[col][i],table);
        }
    }
    static void ReadLane(BinaryReader r,List<Cue> rows,bool burst,ref int budget,List<string> table){
        int count=r.ReadByte(),at=180,pair=0;
        if(count==0)return;
        if(count>181)throw Invalid();
        for(int i=0;i<count;i++){
            if(table==null)at-=r.ReadByte();
            else if(i==0)at=r.ReadByte();
            else{
                if(i%2==1)pair=r.ReadByte();
                int code=i%2==1?pair&15:pair>>4;
                at-=code==15?r.ReadByte():code+8;
            }
            if(at<0||at>180)throw Invalid();
            rows.Add(new Cue{At=at});
        }
        int header=table!=null&&burst?r.ReadByte():255;
        for(int col=burst?0:4;col<=4;col++){
            int n=col==4?3:(header>>(2*col))&3;
            if(n==3)n=r.ReadByte();
            if(n==0)continue;
            if(n>count)throw Invalid();
            var pattern=new string[n];
            for(int j=0;j<n;j++)pattern[j]=ReadText(r,table);
            for(int j=0;j<count;j++){
                string text=pattern[j%n];
                budget-=text.Length;
                if(budget<0||text.IndexOf('\0')>=0)throw Invalid();
                var c=rows[j];
                switch(col){
                    case 0:c.I=text;break;
                    case 1:c.II=text;break;
                    case 2:c.III=text;break;
                    case 3:c.Keys=text;break;
                    case 4:c.Note=text;break;
                }
            }
        }
    }
    static void WriteVoices(BinaryWriter w,List<Cue> rows,List<string> table){
        var values=rows.Select(x=>x.Voice??"").ToArray();
        int n=Period(values);
        w.Write((byte)n);
        for(int i=0;i<n;i++)WriteText(w,values[i],table);
    }
    static void ReadVoices(BinaryReader r,List<Cue> rows,ref int budget,List<string> table){
        int n=r.ReadByte();
        if(n==0)return;
        if(n<0||n>rows.Count)throw Invalid();
        var pattern=new string[n];
        for(int j=0;j<n;j++)pattern[j]=ReadText(r,table);
        for(int j=0;j<rows.Count;j++){
            string text=pattern[j%n];
            budget-=text.Length;
            if(budget<0||text.IndexOf('\0')>=0)throw Invalid();
            rows[j].Voice=text;
        }
    }
    static byte[] Pack(Plan p,bool compact,bool voices){
        var table=compact?Tokens():null;
        using(var data=new MemoryStream())
        using(var w=new BinaryWriter(data)){
            if(p.Preset!=null){
                p.Preset.Generate();
                WriteText(w,p.Preset.Source,table);w.Write((byte)p.Preset.First);w.Write((ushort)p.Preset.Wait);
            }
            WriteLane(w,p.Burst,true,table);WriteLane(w,p.Boss,false,table);
            if(voices)WriteVoices(w,p.Boss,table);
            return data.ToArray();
        }
    }
    static byte[] Digest(byte[] bytes,int count){
        using(var hash=SHA256.Create())return hash.ComputeHash(bytes,0,count);
    }
    public static string Encode(Plan p){
        p.Check();
        string name=p.Name.Trim();
        if(name.Length>1024||name.Any(char.IsControl))throw new FormatException("请缩短方案名称，并去掉换行符。");
        long size=p.Burst.Sum(c=>(long)c.I.Length+c.II.Length+c.III.Length+c.Note.Length+c.Keys.Length)
            +p.Boss.Sum(c=>(long)c.Note.Length+(c.Voice??"").Length);
        if(size>MaxBytes)throw new FormatException("轴表太长，请改用 JSON 文件。");
        bool voices=p.Boss.Any(c=>!string.IsNullOrWhiteSpace(c.Voice));
        var v1=EncodePayload(p,false,voices);
        var v2=EncodePayload(p,true,voices);
        bool compact=v2!=null&&(v1==null||v2.Length<v1.Length);
        var bytes=compact?v2:v1;
        if(bytes==null)throw new FormatException("轴表太长，请改用 JSON 文件。");
        return name+(compact?"-N2":"-N1")+Convert.ToBase64String(bytes).TrimEnd('=').Replace('+','.').Replace('/','_');
    }
    static byte[] EncodePayload(Plan p,bool compact,bool voices){
        var body=Pack(p,compact,voices);
        if(body.Length>MaxBytes)return null;
        int flags=(p.Preset==null?0:1)|(compact?4:0)|(voices?8:0);
        using(var buffer=new MemoryStream()){
            using(var zip=new DeflateStream(buffer,CompressionMode.Compress,true))zip.Write(body,0,body.Length);
            if(buffer.Length<body.Length){body=buffer.ToArray();flags|=2;}
        }
        var bytes=new byte[1+body.Length+4];
        bytes[0]=(byte)flags;
        Buffer.BlockCopy(body,0,bytes,1,body.Length);
        Buffer.BlockCopy(Digest(bytes,bytes.Length-4),0,bytes,bytes.Length-4,4);
        return bytes;
    }
    public static Plan Decode(string input){
        if(string.IsNullOrWhiteSpace(input)||input.Length>MaxCode)throw Invalid();
        int sep=input.LastIndexOf('-');
        if(sep<1||sep>1024)throw Invalid();
        string name=input.Substring(0,sep).Trim();
        if(name.Length==0||name.Any(char.IsControl))throw Invalid();
        string s=new string(input.Skip(sep+1).Where(c=>!char.IsWhiteSpace(c)).ToArray());
        bool compact=s.StartsWith("N2",StringComparison.Ordinal);
        if(!compact&&!s.StartsWith("N1",StringComparison.Ordinal))throw new FormatException("未识别的分享码，请复制包含方案名的完整分享码。");
        s=s.Substring(2);
        if(s.Length<8||s.Length%4==1||s.IndexOfAny(new[]{'+','/','='})>=0)throw Invalid();
        s=s.Replace('.','+').Replace('_','/');
        byte[] data;
        try{data=Convert.FromBase64String(s.PadRight((s.Length+3)/4*4,'='));}
        catch(FormatException){throw Invalid();}
        int end=data.Length-4;
        if(data[0]>15||((data[0]&4)!=0)!=compact||end>MaxBytes+1||Convert.ToBase64String(data).TrimEnd('=')!=s)throw Invalid();
        var hash=Digest(data,end);
        for(int i=0;i<4;i++)if(data[end+i]!=hash[i])throw Invalid();
        try{
            using(var source=new MemoryStream(data,1,end-1,false))
            using(var raw=new MemoryStream()){
                if((data[0]&2)==0)source.CopyTo(raw);
                else using(var zip=new DeflateStream(source,CompressionMode.Decompress)){
                    byte[] chunk=new byte[8192];
                    int n;
                    while((n=zip.Read(chunk,0,chunk.Length))>0){
                        if(raw.Length+n>MaxBytes)throw Invalid();
                        raw.Write(chunk,0,n);
                    }
                }
                raw.Position=0;
                using(var r=new BinaryReader(raw)){
                    var p=new Plan{Name=name};
                    var table=compact?Tokens():null;
                    if((data[0]&1)!=0){
                        p.Preset=new Rotation{Source=ReadText(r,table),First=r.ReadByte(),Wait=r.ReadUInt16()};
                        p.Preset.Generate();
                    }
                    int budget=MaxBytes;
                    ReadLane(r,p.Burst,true,ref budget,table);ReadLane(r,p.Boss,false,ref budget,table);
                    if((data[0]&8)!=0)ReadVoices(r,p.Boss,ref budget,table);
                    if(raw.Position!=raw.Length)throw Invalid();
                    p.Check();return p;
                }
            }
        }catch(IOException){throw Invalid();}
        catch(InvalidDataException){throw Invalid();}
        catch(ArgumentException){throw Invalid();}
    }
}
