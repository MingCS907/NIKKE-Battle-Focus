using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Media;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

// Optional voice packs live next to the executable in "语音包". A pack is
// either a folder with pack.json + WAV files, or a zip with the same layout at
// its root. A prompt matches on its spoken text; case and spacing are ignored.
public sealed class VoicePack {
    internal const int MaxEntries=512;
    internal const int MaxClipBytes=8*1024*1024;
    internal const int MaxZipBytes=256*1024*1024;
    internal const int MaxManifestBytes=256*1024;
    readonly bool zipped;
    readonly string source;
    readonly Dictionary<string,string> files=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    public readonly string Id="",Name="",Author="";
    internal VoicePack(string id,string name,string author,bool zipped,string source){
        Id=id;Name=name;Author=author;this.zipped=zipped;this.source=source;
    }
    internal int Count{get{return files.Count;}}
    internal bool Add(string text,string locator){
        if(files.Count>=MaxEntries)return false;
        string key=Key(text);
        if(key.Length==0||locator==null||files.ContainsKey(key))return false;
        files.Add(key,locator);return true;
    }
    internal static string Key(string text){
        string s=InputFormat.Narrow(text??"").Trim();
        return Regex.Replace(s,@"\s+","");
    }
    public bool Contains(string text){
        string key=Key(text);
        return key.Length>0&&files.ContainsKey(key);
    }
    internal string Resolve(string text){
        string key=Key(text),locator;
        return key.Length>0&&files.TryGetValue(key,out locator)?locator:null;
    }
    public byte[] AudioFor(string text){
        string locator=Resolve(text);
        return locator==null?null:Read(locator);
    }
    byte[] Read(string locator){
        try{
            if(!zipped){
                var info=new FileInfo(locator);
                if(!info.Exists||info.Length<=0||info.Length>MaxClipBytes)return null;
                return File.ReadAllBytes(locator);
            }
            using(var stream=new FileStream(source,FileMode.Open,FileAccess.Read,FileShare.Read))
            using(var zip=new ZipArchive(stream,ZipArchiveMode.Read)){
                ZipArchiveEntry hit=null;
                foreach(var entry in zip.Entries){
                    if(string.Equals(Normalize(entry.FullName),locator,StringComparison.OrdinalIgnoreCase)){hit=entry;break;}
                }
                if(hit==null||hit.Length<=0||hit.Length>MaxClipBytes)return null;
                using(var input=hit.Open())
                using(var memory=new MemoryStream()){
                    var buffer=new byte[8192];
                    int read,total=0;
                    while((read=input.Read(buffer,0,buffer.Length))>0){
                        total+=read;
                        if(total>MaxClipBytes)return null;
                        memory.Write(buffer,0,read);
                    }
                    return memory.ToArray();
                }
            }
        }catch(Exception){return null;}
    }
    internal static bool Safe(string relative){
        if(string.IsNullOrWhiteSpace(relative)||Path.IsPathRooted(relative)||relative.IndexOf(':')>=0||
            relative.IndexOfAny(Path.GetInvalidPathChars())>=0)return false;
        foreach(string part in relative.Split(new[]{'/','\\'},StringSplitOptions.RemoveEmptyEntries))
            if(part==".."||part==".")return false;
        return true;
    }
    internal static bool Wav(string relative){
        return (relative??"").EndsWith(".wav",StringComparison.OrdinalIgnoreCase);
    }
    static string Normalize(string path){return (path??"").Replace('\\','/');}
}

// pack.json uses lower-case field names: {"name":"...","author":"...","entries":{"文本":"文件.wav"}}.
sealed class VoicePackJson {
    public string name="",author="";
    public Dictionary<string,string> entries=new Dictionary<string,string>();
    public VoicePackJson(){}
}

public static class VoicePackLibrary {
    public static string Root{
        get{return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"语音包");}
    }
    public static List<VoicePack> Scan(){return Scan(Root);}
    public static List<VoicePack> Scan(string root){
        var result=new List<VoicePack>();
        if(string.IsNullOrWhiteSpace(root))return result;
        string full;
        try{full=Path.GetFullPath(root);}catch(Exception){return result;}
        if(!Directory.Exists(full))return result;
        string rootTrim=full.TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
        foreach(string file in SafeFiles(full,"pack.json")){
            try{
                string dir=Path.GetDirectoryName(file);
                if(string.Equals(dir.TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar),rootTrim,StringComparison.OrdinalIgnoreCase))continue;
                var pack=LoadDirectory(dir,Relative(full,dir));
                if(pack!=null)result.Add(pack);
            }catch(Exception){}
        }
        foreach(string file in SafeFiles(full,"*.zip")){
            try{
                var pack=LoadZip(file,Relative(full,file));
                if(pack!=null)result.Add(pack);
            }catch(Exception){}
        }
        result.Sort((a,b)=>{
            int order=StringComparer.OrdinalIgnoreCase.Compare(a.Name,b.Name);
            return order!=0?order:StringComparer.OrdinalIgnoreCase.Compare(a.Id,b.Id);
        });
        return result;
    }
    static IEnumerable<string> SafeFiles(string root,string pattern){
        try{return Directory.GetFiles(root,pattern,SearchOption.AllDirectories);}
        catch(Exception){return new string[0];}
    }
    public static VoicePack Find(string root,string id){
        if(string.IsNullOrWhiteSpace(root)||string.IsNullOrWhiteSpace(id))return null;
        try{
            string full=Path.GetFullPath(root);
            if(!Directory.Exists(full))return null;
            id=id.Trim();
            if(!VoicePack.Safe(id))return null;
            string target=Path.GetFullPath(Path.Combine(full,id));
            string prefix=full.TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar)+Path.DirectorySeparatorChar;
            if(!target.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))return null;
            string relative=Relative(full,target);
            if(Directory.Exists(target))
                return File.Exists(Path.Combine(target,"pack.json"))?LoadDirectory(target,relative):null;
            if(File.Exists(target)&&target.EndsWith(".zip",StringComparison.OrdinalIgnoreCase))
                return LoadZip(target,relative);
        }catch(Exception){}
        return null;
    }
    static string Relative(string root,string path){
        string prefix=Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar)+Path.DirectorySeparatorChar;
        string full=Path.GetFullPath(path);
        return full.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)?full.Substring(prefix.Length):full;
    }
    static VoicePackJson Parse(string json){
        if(string.IsNullOrWhiteSpace(json))return null;
        return new JavaScriptSerializer().Deserialize<VoicePackJson>(json);
    }
    static string NameOf(VoicePackJson json,string id){
        if(json!=null&&!string.IsNullOrWhiteSpace(json.name))return json.name.Trim();
        string plain=Path.GetFileName(id??"");
        if(string.IsNullOrEmpty(plain))plain=(id??"").Replace('\\','/');
        if(plain.EndsWith(".zip",StringComparison.OrdinalIgnoreCase))plain=plain.Substring(0,plain.Length-4);
        return plain.Length==0?"语音包":plain;
    }
    static VoicePack LoadDirectory(string dir,string id){
        string manifest=Path.Combine(dir,"pack.json");
        var info=new FileInfo(manifest);
        if(!info.Exists||info.Length<=0||info.Length>VoicePack.MaxManifestBytes)return null;
        var json=Parse(File.ReadAllText(manifest,Encoding.UTF8));
        if(json==null||json.entries==null)return null;
        var pack=new VoicePack(id,NameOf(json,id),(json.author??"").Trim(),false,Path.GetFullPath(dir));
        string prefix=Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar)+Path.DirectorySeparatorChar;
        foreach(var pair in json.entries){
            if(pack.Count>=VoicePack.MaxEntries)break;
            string child=(pair.Value??"").Trim();
            if(!VoicePack.Safe(child)||!VoicePack.Wav(child))continue;
            string path;
            try{path=Path.GetFullPath(Path.Combine(dir,child.Replace('/',Path.DirectorySeparatorChar)));}
            catch(Exception){continue;}
            if(!path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))continue;
            var file=new FileInfo(path);
            if(!file.Exists||file.Length<=0||file.Length>VoicePack.MaxClipBytes)continue;
            pack.Add(pair.Key,path);
        }
        return pack.Count>0?pack:null;
    }
    static VoicePack LoadZip(string path,string id){
        var info=new FileInfo(path);
        if(!info.Exists||info.Length<=0||info.Length>VoicePack.MaxZipBytes)return null;
        using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
        using(var zip=new ZipArchive(stream,ZipArchiveMode.Read)){
            ZipArchiveEntry manifest=null;
            foreach(var entry in zip.Entries)
                if(string.Equals(Normalize(entry.FullName),"pack.json",StringComparison.OrdinalIgnoreCase)){manifest=entry;break;}
            if(manifest==null||manifest.Length<=0||manifest.Length>VoicePack.MaxManifestBytes)return null;
            string text;
            using(var input=manifest.Open())
            using(var reader=new StreamReader(input,Encoding.UTF8,true))text=reader.ReadToEnd();
            var json=Parse(text);
            if(json==null||json.entries==null)return null;
            var pack=new VoicePack(id,NameOf(json,id),(json.author??"").Trim(),true,Path.GetFullPath(path));
            var index=new Dictionary<string,ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
            foreach(var entry in zip.Entries)index[Normalize(entry.FullName)]=entry;
            foreach(var pair in json.entries){
                if(pack.Count>=VoicePack.MaxEntries)break;
                string child=Normalize((pair.Value??"").Trim());
                if(!VoicePack.Safe(child)||!VoicePack.Wav(child))continue;
                ZipArchiveEntry audio;
                if(!index.TryGetValue(child,out audio))continue;
                if(audio.Length<=0||audio.Length>VoicePack.MaxClipBytes)continue;
                pack.Add(pair.Key,child);
            }
            return pack.Count>0?pack:null;
        }
    }
    static string Normalize(string path){return (path??"").Replace('\\','/');}
}

// Plays one WAV clip asynchronously via SoundPlayer. Nothing stays loaded
// between clips, so an idle voice pack costs no background CPU or memory.
internal sealed class VoiceClipPlayer : IDisposable {
    SoundPlayer player;
    MemoryStream stream;
    public void Play(byte[] wav){
        Stop();
        var memory=new MemoryStream(wav,false);
        var next=new SoundPlayer(memory);
        try{
            next.Load();
            next.Play();
        }catch{
            try{next.Dispose();}catch(Exception){}
            try{memory.Dispose();}catch(Exception){}
            throw;
        }
        player=next;stream=memory;
    }
    public void Stop(){
        if(player!=null){try{player.Stop();}catch(Exception){}try{player.Dispose();}catch(Exception){}player=null;}
        if(stream!=null){try{stream.Dispose();}catch(Exception){}stream=null;}
    }
    public void Dispose(){Stop();}
}
