using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Pocket;

// Both native hosts own playback and volume. PartnerSounds builds a single
// bank for the selected partner and delivers PCM only on an actual event.
internal sealed partial class Effects : IDisposable
{
    internal static readonly string[] Names = {
        "meow","chirp","pat","tap","both","rub","drop","roll","fall","purr","sleep",
        "pop","love","tumble","land","cheer"
    };
    internal static readonly string[] Extras = Names[11..];
    public readonly HashSet<string> Tested = new();
    readonly bool testing;
    string previous = "", playing = "";
    double lastPat = -1, lastVoice = -1, lastSleep = -10, sleepStart, lastFoley = -2;
    readonly Dictionary<string,byte[]> players = new();
    readonly object gate = new();
    GCHandle pinned;
    byte[] queued;
    int events, pending;
    internal const int StopFlag=1<<16, WaveFlag=1<<17;
    internal int LastEvents { get; private set; }
    internal int Volume { get; private set; }
    public Effects(bool testing) => this.testing = testing;
    public void SetVolume(int gain)
    {
        int next=gain>0?100:0;
        if (next==Volume) return;
        ResetScene();
        Volume=next;
        if (next==0 || players.Count!=0) return;
        foreach(string name in Names)
        {
            int synth=Array.IndexOf(Extras,name);
            if(synth>=0)players.Add(name,Foley.Synthesize(synth));
            else
            {
#if PAW_SPLIT
                using var stream=MediaStore.Open(name+".wav");
#else
                using var stream=typeof(Effects).Assembly.GetManifestResourceStream(name+".wav")
                    ?? throw new InvalidDataException(name);
#endif
                byte[] bytes=new byte[checked((int)stream.Length)];
                stream.ReadExactly(bytes);
                players.Add(name,bytes);
            }
        }
    }
    void Play(string name)
    {
        if (Volume==0) return;
        if (testing) { Tested.Add(name); return; }
        string key=ResolveClip(name);
        if(!players.TryGetValue(key,out queued))throw new InvalidDataException(key);
        AuditedClip=key;
        int id=Array.IndexOf(Names,name=="wave"?"cheer":name=="dizzy"?"fall":name);
        if(id>=0)events|=1<<id;
        playing = name;
    }
    public void Example(Partner role)
    {
        if (Volume==0) return;
        ChooseVoice(role.Kind, role.Id);
        Play(role.Kind==Partner.Cat?"meow":role.Group?"wave":"pop");
    }
    public void Stop()
    {
        if (playing.Length > 0) pending |= StopFlag;
        queued=null;
        previous = playing = "";
    }
    public void ResetScene()
    {
        Stop();
        pendingStep=false;
        events=0;
        lastPat = lastVoice = lastFoley = lastSleep = -10;
    }
    public void Take(ref DisplayFrame result)
    {
        // The host copies the WAV before the next callback. Pin only the
        // selected array during that interval, never the whole sound bank.
        if(pinned.IsAllocated)pinned.Free();
        result.Sounds=pending;
        result.Wav=0;result.WavLength=0;
        if(queued!=null && Volume>0)
        {
            pinned=GCHandle.Alloc(queued,GCHandleType.Pinned);
            result.Wav=pinned.AddrOfPinnedObject();
            result.WavLength=queued.Length;
            result.Sounds|=WaveFlag;
        }
        LastEvents=events;
        queued=null;
        events=pending=0;
    }
    public void Doll(Cue cue, double now)
    {
        if (cue == Cue.Dizzy) { lastFoley=now; Play("fall"); return; }
        if (cue == Cue.Nap || now - lastFoley < (cue == Cue.None ? .245 : .105)) return;
        lastFoley = now;
        Play(cue switch
        {
            Cue.Love => "love", Cue.Tumble => "tumble", Cue.None => "land",
            Cue.Cheer or Cue.Wave => "cheer", _ => "pop"
        });
    }
    public void Step(string state, double now, bool chirp, int hit, bool voice, string motionCue)
    {
        if (state != previous)
        {
            if (playing == "sleep" || playing == "purr" || playing == "roll")
                Stop();
            if (previous == "stretch" && state != "spinFall")
                Play("drop");
            switch (state)
            {
                case "stretch":
                    Play("rub");
                    break;
                case "spinFall":
                    Play("fall");
                    break;
                case "roll":
                    Play("roll");
                    break;
                case "knead":
                case "purr360":
                case "pet":
                    Play("purr");
                    break;
                case "sleep":
                    sleepStart = now;
                    lastSleep = now - 4;
                    break;
                case "meow":
                    voice = true;
                    break;
            }
            previous = state;
        }
        if (motionCue != null && !voice && hit == 0)
            Play(motionCue);
        if (state == "sleep" && now - lastSleep > 3.5 && now - sleepStart < 14)
        {
            lastSleep = now;
            Play("sleep");
        }
        if (hit > 0 && now - lastPat > .105)
        {
            lastPat = now;
            Play(hit == 3 ? "both" : hit == 2 ? "tap" : "pat");
        }
        if (voice && now - lastVoice > .52)
        {
            lastVoice = now;
            Play(chirp ? "chirp" : "meow");
        }
    }
    public void Dispose()
    {
        Stop();
        if(pinned.IsAllocated)pinned.Free();
    }
}
