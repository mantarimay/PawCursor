using System;
using System.IO;
using System.Collections.Generic;
using Pocket;

// Only the active partner owns a sound bank. The audio thread sees a
// finished immutable PCM clip. Animation frames do no synthesis or disk IO.
sealed partial class Effects
{
    int soundProfile=-1;
#if PAW_PACKS
    string voiceDigest;
    internal void FlushPackAudio(){
        ResetScene();soundProfile=-1;voiceDigest=null;
    }
#endif
    string familyVoice,performing="";
    double movedAt=-100,stepAt=-100;
    bool pendingStep;
    internal string AuditedClip {get;private set;}
    const int Hz=24000;

    internal static string Voice(int id){
        var a=AnimalBook.Get(id);
        if(a==null)return AnimalBook.Rig(id)==Cat.RedPanda?"panda":"cat";
        switch(a.Group){
            case "hamster":return "mouse";
            case "shiba":return "dog";
            case "milkfrog":return "milk";
            case "insects":case "mustelid":case "birds":return a.Kind;
            default:return a.Group;
        }
    }
    static byte[] Resource(string key,int volume){
        byte[] pcm;
#if PAW_SPLIT
        pcm=MediaStore.Sound("pal-"+key+".wav");
#else
        using(var input=typeof(Effects).Assembly.GetManifestResourceStream("pal-"+key+".wav")){
            if(input==null)throw new InvalidDataException("Missing sound "+key);
            using(var reader=new BinaryReader(input))pcm=reader.ReadBytes((int)input.Length);
        }
#endif
        if(pcm.Length<128||BitConverter.ToInt32(pcm,24)!=Hz||BitConverter.ToInt32(pcm,40)!=pcm.Length-44||
            BitConverter.ToInt16(pcm,22)!=1||BitConverter.ToInt16(pcm,34)!=16||BitConverter.ToInt16(pcm,20)!=1)
            throw new InvalidDataException("Invalid mono 24 kHz sound "+key);
        for(int i=44;i<pcm.Length;i+=2){
            int x=BitConverter.ToInt16(pcm,i)*volume/100;
            pcm[i]=(byte)x;pcm[i+1]=(byte)(x>>8);
        }
        return pcm;
    }
    struct Layer{
        public byte[] Data;
        public double Rate,Gain,Delay;
        public Layer(byte[] wav,double rate,double gain,double delay){
            Data=wav;Rate=rate*BitConverter.ToInt32(Data,24)/Hz;Gain=gain;Delay=delay;
        }
    }
    static Layer L(byte[] pcm,double speed,double gain){return new Layer(pcm,speed,gain,0);}
    static Layer L(byte[] pcm,double speed,double gain,double wait){return new Layer(pcm,speed,gain,wait);}
    static byte[] RenderLayers(params Layer[] clips){
        int count=0;
        foreach(var clip in clips){
            int n=(int)Math.Ceiling(((clip.Data.Length-44)/2-1)/clip.Rate);
            count=Math.Max(count,(int)(clip.Delay*Hz)+n+1);
        }
        double[] work=new double[count];
        foreach(var clip in clips){
            int head=(int)(clip.Delay*Hz);
            double phase=0;
            int end=(clip.Data.Length-44)/2-1;
            byte[] w=clip.Data;
            for(int i=head;i<count&&phase<end;i++,phase+=clip.Rate){
                int idx=(int)phase,offset=44+2*idx;
                int a=(short)(w[offset]|w[offset+1]<<8),b=(short)(w[offset+2]|w[offset+3]<<8);
                work[i]+=(a+(b-a)*(phase-idx))*clip.Gain;
            }
        }
        byte[] pcm=new byte[44+count*2];
        Array.Copy(clips[0].Data,pcm,44);
        Buffer.BlockCopy(BitConverter.GetBytes(pcm.Length-8),0,pcm,4,4);
        Buffer.BlockCopy(BitConverter.GetBytes(Hz),0,pcm,24,4);
        Buffer.BlockCopy(BitConverter.GetBytes(Hz*2),0,pcm,28,4);
        Buffer.BlockCopy(BitConverter.GetBytes(count*2),0,pcm,40,4);
        double top=1;
        for(int i=0;i<count;i++)top=Math.Max(top,Math.Abs(work[i]));
        double norm=Math.Min(1,28200/top);
        for(int j=0,i=44;j<count;j++,i+=2){
            double ramp=Math.Min(1,Math.Min(j,count-1-j)/54.0);
            int v=(int)(work[j]*norm*ramp);
            pcm[i]=(byte)v;pcm[i+1]=(byte)(v>>8);
        }
        return pcm;
    }
    void Mix(string key,params Layer[] rows){players["@"+key]=RenderLayers(rows);}
    void ChooseVoice(int family,int id){
        if(Volume==0)return;
        int profile=(family<<16)|id;
#if PAW_PACKS
        var item=family==0?PawCatalog.Get(id):null;
        string digest=item==null?null:item.Digest;
        if(soundProfile==profile&&voiceDigest==digest)return;
        voiceDigest=digest;
#else
        if(soundProfile==profile)return;
#endif
        ResetScene();
        performing="";pendingStep=false;stepAt=movedAt=-100;AuditedClip=null;
        familyVoice=family==0?Voice(id):family==1?"bubu":family==2?"balls":"pair";
        lock(gate){
            var evict=new List<string>();
            foreach(string key in players.Keys)if(key[0]=='@')evict.Add(key);
            foreach(string key in evict)players.Remove(key);
            if(family==0)AnimalBank(id);
            else DollBank(family,id);
            soundProfile=profile;
        }
    }
    // Main colour changes do not change a partner's instrument. Stock
    // variations have individual formants, body sizes and foot pressures.
    void AnimalBank(int id){
        var spec=AnimalBook.Get(id);
        string name=familyVoice;
        int voiceSeed=id;
#if PAW_PACKS
        var pack=PawCatalog.Get(id);
        if(pack!=null)voiceSeed=pack.Seed;
#endif
        double shape=1+.009*((voiceSeed*7)%17-8);
        if(spec!=null&&spec.Ham!=null){
            if(spec.Ham.Line=="campbell")shape*=1.046;
            if(spec.Ham.Line=="chinese")shape*=.972;
        }
        if(spec!=null&&spec.Ham!=null)shape*=spec.Ham.Size==HamSize.Large?.892:spec.Ham.Size==HamSize.Medium?1:1.142;
        bool cat=name=="cat",milk=name=="milk",mouse=name=="mouse";
        bool wings=name=="bee"||name=="butterfly"||name=="ladybird";
        bool wet=name=="frog",soft=name=="rabbit"||name=="snake"||name=="butterfly";
        double feet=mouse?1.43:milk?.69:wet?1.24:wings?1.47:name=="dog"?.88:name=="panda"?.93:1.09;
        double note=shape*(name=="chick"?.95:name=="panda"?.89:name=="snake"?.83:1);
        double gain=name=="bee"?.67:name=="snake"?.48:name=="chick"||name=="panda"?.63:milk?1.067:.94;
        string source=Recording(id);
        var texture=SurfaceSound.Of(source);
        byte[] call;
#if PAW_PACKS
        if(pack!=null&&pack.Call!=null){
            call=(byte[])pack.Call.Clone();
            for(int j=44;j<call.Length;j+=2){
                int sample=BitConverter.ToInt16(call,j)*Volume/100;
                call[j]=(byte)sample;call[j+1]=(byte)(sample>>8);
            }
            texture=new SurfaceSound(217+voiceSeed,texture.Pitch/pack.Scale,texture.Decay*pack.Scale,
                texture.Air,texture.Interval*pack.Scale);
        }else
#endif
        call=cat?players[Cat.UsesChirp(id)?"chirp":"meow"]:Resource(source,Volume);
        double gap=texture.Interval;
        byte[] brief=milk?Resource("hmm",Volume):call;
        byte[] laugh=milk?Resource("laugh",Volume):call;
        byte[] impact=cat?players["tap"]:texture.Make(0,Volume);
        byte[] landing=cat?players["drop"]:texture.Make(1,Volume);
        byte[] brush=cat?players["rub"]:texture.Make(2,Volume);
        byte[] movement=cat?players["tumble"]:texture.Make(3,Volume);
        bool glides=wings||name=="snake";
        byte[] motion=glides?call:movement;
        // Only a Syrian hamster uses the original crunchy seed sample.
        // The smaller species have shorter, individually textured bites.
        byte[] seed=source=="mouse"?Resource("seed",Volume):brush;
        double m=shape*(cat?feet:1);
        double breath=milk?.98:mouse?1.22:.92;
        Mix("reply",L(call,note,gain));
        Mix("rise",L(brief,note*(milk?1.035:1.099),.72*gain));
        Mix("left",L(impact,m,.87),L(brush,m,.28,.014));
        Mix("right",L(impact,m*.919,.97),L(landing,m,.43,.022));
        Mix("double",L(impact,m,.92),L(impact,m*.87,.84,Math.Min(.11,gap)),L(landing,m,.49,.116));
        if(glides)
            Mix("step",L(motion,note*1.09,gain*.46),L(brush,m*1.1,.39,.071));
        else
            Mix("step",L(movement,m*1.12,.33),L(impact,m,.41,.011),L(impact,m*1.109,.37,.011+gap),L(impact,m*1.08,.22,.026+gap*2));
        Mix("land",L(landing,m,.86),L(impact,m*.818,.47,.018),L(brush,m,.39,.043));
        Mix("wash",L(brush,shape*(soft?.84:1.13),.71),L(movement,m*1.123,.55,.128),L(brush,m*1.03,.41,.314));
        Mix("over",L(motion,m,.63*gain),L(landing,1.21*m,.7,.285),L(movement,m*.91,.7,.123));
        Mix("dizzy",L(movement,m*.76,.81),L(brush,m,.56,.14),L(landing,m,.684,.32),L(impact,m*.85,.36,.44));
        Mix("rub",L(mouse?seed:motion,m*.943,.75*gain),L(impact,m*1.064,.59,.174),L(impact,m*.944,.64,.402),
            L(impact,m*1.064,.48,.632),L(impact,m*.941,.43,.856));
        if(mouse&&source!="mouse")
            Mix("rub",L(brush,1.08*m,.7),L(impact,1.55*m,.46,gap),L(brush,1.23*m,.77,2.04*gap),L(impact,1.45*m,.49,3*gap),L(brush,m,.75,4.4*gap),L(seed,1.35*m,.49,7.5*gap));
        if(name=="chick")Mix("rub",L(impact,1.27*m,.91),L(impact,1.41*m,.82,.255),L(impact,1.32*m,.74,.535));
        if(name=="dog"||name=="fox")Mix("rub",L(brush,.86*m,.81),L(impact,m,.74,.08),L(impact,1.03*m,.59,.137),L(brief,1.07*note,.50*gain,.289));
        if(wet)Mix("rub",L(call,.918*note,.818*gain),L(impact,.92*m,.38,.021));
        if(glides)Mix("rub",L(call,note*.967,.89*gain),L(brush,m,.381,.228));
        Mix("happy",L(laugh,note*(milk?.915:1.036),gain*(milk?.79:.845)),L(movement,m,.36,.086));
        Mix("love",L(brief,note*.95,.69*gain),L(brush,shape,.37,.101));
        Mix("nap",L(movement,shape*.48*breath,.29),L(brush,shape*.34*breath,.23,.60));
        if(name=="duck"){
            Mix("reply",L(call,note,.92),L(call,note*.935,.73,.438));
            Mix("rub",L(brush,.76,.74),L(landing,1.29,.59,.158),L(brush,.914,.78,.395),L(impact,1.49,.48,.58));
        }
        if(name=="parrot"||name=="crow"||name=="sparrow"){
            double wait=name=="sparrow"?.178:.335;
            Mix("rub",L(impact,m,.85),L(impact,m*1.05,.69,wait),L(impact,m*.96,.75,wait*2.32));
            Mix("over",L(brush,m,.93),L(brush,m*.82,.78,.137),L(movement,m,.61,.322));
        }
        if(name=="ferret"||name=="weasel")
            Mix("rub",L(brush,1.28*m,.58),L(impact,1.17*m,.5,.155),L(brief,1.09*note,gain*.52,.25));
        if(cat){
            Mix("dizzy",L(players["fall"],shape*.965,.755),L(landing,m,.684,.426));
            Mix("rub",L(players["purr"],shape,.881));
            Mix("happy",L(players["purr"],shape*1.066,.84),L(call,shape*1.06,.595,.12));
            Mix("love",L(players["purr"],shape*.967,.772));
            Mix("nap",L(players["sleep"],shape,.918));
            Mix("rise",L(players["chirp"],note,.773));
        }
        if(milk){
            Mix("rub",L(brush,.889,.72),L(brief,note*.957,.736,.24),L(brush,.941,.603,.74));
            Mix("nap",L(brief,.823*shape,.43),L(movement,.38,.17,.709));
            Mix("double",L(impact,m,.94),L(impact,m*.93,.87,.108),L(laugh,note*.905,.534,.17));
        }
    }
    void DollBank(int family,int id){
        bool pair=family==Partner.Pair,balls=family==Partner.Balls,group=balls&&id==Shelf.AllFive;
        double k=(balls?1.083:pair?.982:.937)*(1+.021*((id*11)%13-6));
        var texture=SurfaceSound.Of(familyVoice);
        byte[] impact=texture.Make(0,Volume),light=texture.Make(2,Volume);
        byte[] pop=RenderLayers(L(players["pop"],k,.75),L(impact,k,.52)),
            soft=texture.Make(3,Volume),land=texture.Make(1,Volume),
            sweet=RenderLayers(L(players["love"],k,.83),L(light,k,.63,.07)),
            chime=RenderLayers(L(players["cheer"],k,.77),L(impact,k,.83,.075));
        Mix("pop",L(pop,k,.99),L(land,k*.856,.48,.041));
        Mix("love",L(sweet,k,.88),L(pop,k*1.35,.62,.127));
        Mix("over",L(soft,k,.95),L(land,k*.95,.76,.217),L(pop,k,.51,.314));
        Mix("cheer",L(chime,k,.96),L(pop,k*1.387,.79,.136));
        Mix("wave",L(pop,k*.94,.88),L(pop,k*1.124,.95,.126),L(pop,k*1.21,.64,.239));
        Mix("land",L(land,k,.87),L(soft,k*1.873,.44));
        Mix("dizzy",L(soft,k,.82),L(pop,.72*k,.91,.249),L(land,.61*k,.89,.34));
        Mix("nap",L(soft,.46*k,.51),L(pop,.719*k,.47,.375));
        Mix("wow",L(sweet,k*.848,.89),L(chime,k*1.25,.74,.132));
        Mix("grin",L(pop,k*1.25,.83),L(pop,k*1.17,.82,.073));
        Mix("wake",L(chime,k*1.06,.71),L(soft,k,.48));
        if(group){
            Mix("wave",L(pop,1.1,.88),L(pop,1.31,.81,.103),L(pop,1.17,.89,.211),L(pop,1.35,.828,.321),L(pop,1.02,.731,.438));
            Mix("pop",L(pop,k,.95),L(pop,k*.84,.69,.088),L(pop,k*1.13,.604,.182));
        }
        if(pair){
            Mix("pop",L(pop,k,.91),L(players["pat"],1.07,.62,.141));
            Mix("cheer",L(chime,k,.814),L(players["chirp"],1.112,.633,.141));
            Mix("love",L(sweet,k,.9),L(players["purr"],1.053,.62,.147));
            Mix("nap",L(soft,.62,.59),L(players["sleep"],1.086,.53,.32));
            Mix("chase",L(pop,k,.95),L(players["tap"],1.12,.74,.084),L(land,.95,.7,.214),L(players["tap"],.95,.61,.386));
            Mix("settle",L(land,.72,.77),L(players["purr"],1.104,.54,.18));
        }
    }
    string ResolveClip(string name){
        if(soundProfile<0)return name;
        if(soundProfile>=65536)return "@"+name;
        switch(name){
            case "meow":return "@reply";
            case "chirp":return performing=="wake"?"@rise":"@reply";
            case "pat":return "@left";
            case "tap":return "@right";
            case "both":return "@double";
            case "sleep":return "@nap";
            case "purr":return performing=="purr360"?"@happy":performing=="knead"?"@rub":"@love";
            case "roll":return "@over";
            case "fall":return "@dizzy";
            case "drop":return "@land";
            case "rub":return performing=="wake"?"@rise":"@wash";
            default:return "@"+name;
        }
    }
    public void PartnerStep(int id,string state,double now,int hit,bool voice,string motionCue){
        if(Volume==0)return;
        ChooseVoice(Partner.Cat,id);
        performing=state;
        bool walk=state=="walk"||state=="run";
        if(walk&&previous!="walk"&&previous!="run"){
            movedAt=now;pendingStep=now-stepAt>1.65;
        }
        bool fresh=state!=previous;
        Step(state,now,Cat.UsesChirp(id),hit,voice,motionCue);
        if(!walk)pendingStep=false;
        if(hit!=0||voice||motionCue!=null||now-lastVoice<.4||now-lastPat<.22)return;
        if(pendingStep&&now-movedAt>.13){
            Play("step");stepAt=now;pendingStep=false;
        }
        if(fresh&&state=="startle")Play("chirp");
    }
    public void FigureCue(Partner role,Cue cue,double now){
        if(Volume==0)return;
        ChooseVoice(role.Kind,role.Id);
        // A landing must not cut off a just-triggered laugh or duet.
        if(now-lastFoley<(cue==Cue.None?.32:.098))return;
        string name;
        switch(cue){
            case Cue.Nap:name="nap";break;
            case Cue.Love:name="love";break;
            case Cue.Wave:name="wave";break;
            case Cue.Cheer:name="cheer";break;
            case Cue.Tumble:name="over";break;
            case Cue.Dizzy:name="dizzy";break;
            case Cue.None:name="land";break;
            case Cue.Wow:name="wow";break;
            case Cue.Grin:name="grin";break;
            case Cue.Rise:name="wake";break;
            case Cue.Chase:name=role.Duo?"chase":"wave";break;
            case Cue.Settle:name=role.Duo?"settle":"nap";break;
            default:name="pop";break;
        }
        lastFoley=now;
        Play(name);
    }
}
