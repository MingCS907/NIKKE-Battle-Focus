using System;
using System.Collections.Generic;
using System.Speech.Synthesis;
using System.Text.RegularExpressions;

// Short spoken form of a BOSS action. A custom «播报» text wins; otherwise the
// hint is trimmed to what needs to be heard: "瞄准第一波小怪" -> "准备小怪",
// "躲避boss 6连机枪" -> "准备六连机枪", "击破boss属性圈" -> "准备破圈".
public static class SpeechText {
    public static string For(Cue cue){
        if(cue==null)return "";
        string custom=(cue.Voice??"").Trim();
        return custom.Length>0?custom:Simplify(cue.Note);
    }
    public static string Simplify(string note){
        string original=(note??"").Trim();
        if(original.Length==0)return "";
        string s=InputFormat.Narrow(original);
        s=Regex.Replace(s,"boss","",RegexOptions.IgnoreCase);
        s=Regex.Replace(s,"第[0-9零一二两三四五六七八九十]+波","");
        s=Regex.Replace(s,@"\s+","");
        if(s.Length==0)return original;
        bool breakAction=false;
        if(s.StartsWith("击破",StringComparison.Ordinal)){breakAction=true;s=s.Substring(2);}
        else s=Regex.Replace(s,"^(瞄准|躲避|规避|闪避|进入|注意|小心|集火|转火|处理|应对|清理)","");
        if(s.Length==0)return original;
        s=Regex.Replace(s,"[0-9]+",m=>Digits(m.Value));
        s=s.Replace("两次","二连").Replace("二次","二连").Replace("两连","二连");
        s=s.Replace("连续","").Replace("高伤","");
        if(s.Length==0)return original;
        if(breakAction){
            if(s.StartsWith("属性圈",StringComparison.Ordinal))s="破"+s.Substring(2);
            else if(s.StartsWith("护盾",StringComparison.Ordinal))s="破盾"+s.Substring(2);
            else s="破"+s;
        }
        if(s.StartsWith("准备",StringComparison.Ordinal))return s;
        return "准备"+s;
    }
    static string Digits(string value){
        string digits="零一二三四五六七八九";
        int n;
        if(!int.TryParse(value,out n)||n<0||n>99)return value;
        if(n<10)return digits[n].ToString();
        if(n==10)return "十";
        return (n/10==1?"":digits[n/10].ToString())+"十"+(n%10==0?"":digits[n%10].ToString());
    }
}

// Mirrors the HUD lane: the next BOSS hint is the first row whose time has
// been reached. Speak once when it enters the lead window; rewinding the
// timeline (restart or rehearsal slider) makes the same hints eligible again.
public sealed class VoiceTracker {
    readonly HashSet<Cue> spoken=new HashSet<Cue>();
    Plan plan;
    int last=-1;
    public void Reset(){spoken.Clear();last=-1;}
    public Cue Poll(Plan current,int remaining,bool active,int lead){
        if(!ReferenceEquals(current,plan)){plan=current;Reset();}
        if(!active||current==null||remaining<0)return null;
        if(last>=0&&remaining>last)spoken.Clear();
        last=remaining;
        Cue upcoming=null;
        foreach(var c in current.Boss){
            if(c.At<=remaining){upcoming=c;break;}
        }
        if(upcoming==null)return null;
        int wait=remaining-upcoming.At;
        if(wait<0||wait>lead)return null;
        return spoken.Add(upcoming)?upcoming:null;
    }
}

// Zero-dependency SAPI voice. Prefers an installed Chinese voice and falls
// back to the system default when no zh voice pack is present.
internal sealed class VoiceSpeaker : IDisposable {
    readonly SpeechSynthesizer synth;
    public readonly string Name="";
    public VoiceSpeaker(){
        synth=new SpeechSynthesizer();
        try{
            synth.SetOutputToDefaultAudioDevice();
            string fallback=null;
            foreach(var voice in synth.GetInstalledVoices()){
                if(!voice.Enabled)continue;
                if(fallback==null)fallback=voice.VoiceInfo.Name;
                string culture=voice.VoiceInfo.Culture==null?"":voice.VoiceInfo.Culture.Name;
                if(culture.StartsWith("zh",StringComparison.OrdinalIgnoreCase)){
                    synth.SelectVoice(voice.VoiceInfo.Name);Name=voice.VoiceInfo.Name;break;
                }
            }
            if(Name.Length==0){
                if(fallback==null)throw new InvalidOperationException("没有可用的语音引擎。");
                synth.SelectVoice(fallback);Name=fallback;
            }
        }catch{
            synth.Dispose();
            throw;
        }
    }
    public void Say(string text,int rate,int volume){
        if(string.IsNullOrWhiteSpace(text))return;
        synth.Rate=Math.Max(-10,Math.Min(10,rate));
        synth.Volume=Math.Max(0,Math.Min(100,volume));
        synth.SpeakAsyncCancelAll();
        synth.SpeakAsync(text);
    }
    public void Stop(){
        try{synth.SpeakAsyncCancelAll();}
        catch(Exception){}
    }
    public void Dispose(){
        try{synth.Dispose();}
        catch(Exception){}
    }
}

public partial class MainWindow {
    VoiceSpeaker speaker;
    bool speakerFailed;
    readonly VoiceClipPlayer clipPlayer=new VoiceClipPlayer();
    readonly VoiceTracker voiceTracker=new VoiceTracker();
    string packKey;
    VoicePack packCache;
    bool packLoaded;
    VoiceSpeaker EnsureSpeaker(){
        if(speaker==null&&!speakerFailed){
            try{speaker=new VoiceSpeaker();}
            catch(Exception){speakerFailed=true;}
        }
        return speaker;
    }
    VoicePack CurrentVoicePack(){
        string id=(cfg.VoicePack??"").Trim();
        if(id.Length==0){packLoaded=true;packKey="";packCache=null;return null;}
        if(packLoaded&&string.Equals(packKey,id,StringComparison.OrdinalIgnoreCase))return packCache;
        packLoaded=true;packKey=id;packCache=null;
        try{packCache=VoicePackLibrary.Find(VoicePackLibrary.Root,id);}
        catch(Exception){}
        return packCache;
    }
    internal string VoiceEngineName{
        get{
            var s=EnsureSpeaker();
            return s==null?"未检测到可用语音":s.Name;
        }
    }
    void SpeakText(string text){
        if(string.IsNullOrWhiteSpace(text))return;
        VoicePack pack=CurrentVoicePack();
        if(pack!=null){
            byte[] audio=pack.AudioFor(text);
            if(audio!=null){
                StopSpeaker();
                try{clipPlayer.Play(audio);return;}
                catch(Exception){}
            }
        }
        var s=EnsureSpeaker();
        if(s==null)return;
        try{clipPlayer.Stop();s.Say(text,cfg.VoiceRate,cfg.VoiceVolume);}
        catch(Exception){}
    }
    void StopSpeaker(){if(speaker!=null)speaker.Stop();}
    void VoiceTick(int remaining,bool active){
        if(!cfg.VoiceOn||!active)return;
        Cue cue=voiceTracker.Poll(plan,remaining,true,Math.Max(0,Math.Min(10,cfg.VoiceLead)));
        if(cue==null)return;
        SpeakText(SpeechText.For(cue));
    }
    internal void VoicePreview(){
        string text=plan!=null&&plan.Boss.Count>0?SpeechText.For(plan.Boss[0]):"";
        if(string.IsNullOrWhiteSpace(text))text="准备小怪";
        SpeakText(text);
    }
    internal void VoiceSettingChanged(){
        if(!cfg.VoiceOn)SilenceVoice();
    }
    internal void VoicePackChanged(){
        StopSpeaker();
        clipPlayer.Stop();
    }
    void SilenceVoice(){
        StopSpeaker();
        clipPlayer.Stop();
        voiceTracker.Reset();
    }
    void CloseVoice(){
        try{if(speaker!=null)speaker.Dispose();}
        catch(Exception){}
        speaker=null;
        clipPlayer.Dispose();
    }
}
