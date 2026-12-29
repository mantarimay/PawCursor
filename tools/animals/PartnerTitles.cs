// Shared by the live studio, the AppKit and GTK galleries, and offline
// exports. Native adapters preserve the same action indices.
internal static class PartnerTitles
{
    static readonly string[] printsZh={"原花色","白鼻线","耳尖","背鞍","不对称斑","","白手套","小雀斑","眼罩","头顶斑","腮红","围兜","环尾","白腰带","花斑","白眉","魅魔纹","虎斑暹罗"};
    static readonly string[] printsEn={"Original","Blaze","Ear tips","Saddle","Patches","","Socks","Freckles","Mask","Crown","Blush","Bib","Rings","Band","Mottle","Brows","Wing sigil","Lynx Point"};
    static string T(int language,string zh,string en){return language<=1?zh:en;}
    internal static int PrintCount {
        get{
            int count=printsZh.Length;
#if PAW_PACKS
            foreach(var patch in PawCatalog.Current.Stock.Values)
                if(patch.Patterns!=null)foreach(var d in patch.Patterns)
                    count=System.Math.Max(count,(int)d.Code+1);
#endif
            return count;
        }
    }
    internal static string Print(int key,int language){
#if PAW_PACKS
        if(key>=CoatPattern.First){
            var item=CoatPattern.Resolve(CoatPattern.Owner(key),(PrintType)key);
            return item==null?"":language==1?item.Hant:T(language,item.Zh,item.En);
        }
#endif
        if(key==(int)PrintType.LynxPoint && language==1)return "虎斑暹羅";
        return key<0||key>=printsZh.Length?"":T(language,printsZh[key],printsEn[key]);
    }
    internal static string Breed(Creature a,int language){
        if(a.Ham!=null)return T(language,a.Ham.Zh,a.Ham.En);
        switch(a.Kind){
            case "ferret":return T(language,"雪貂","Ferret");
            case "weasel":return T(language,"黄鼠狼","Weasel");
            case "parrot":return T(language,"鹦鹉","Parrot");
            case "sparrow":return T(language,"小麻雀","Sparrow");
            case "crow":return T(language,"乌鸦","Crow");
            case "duck":return T(language,"鸭子","Duck");
            default:return T(language,a.Zh,a.En);
        }
    }
    internal static string Action(int id,int key,int language){
        Locale Loc=Locale.Get(language);
        string source=Effects.Voice(id);
        if(source=="cat")return key==12?Loc.QuickChips[2]:Loc.StudioActions[key];
        var animal=AnimalBook.Get(id);
        if(animal!=null&&animal.Group=="birds"){
            bool duck=source=="duck",parrot=source=="parrot",sparrow=source=="sparrow";
            switch(key){
                case 0:return T(language,"理羽毛","Preen");
                case 1:return duck?T(language,"低头滤食","Dabble"):parrot?T(language,"点头起舞","Head bob"):sparrow?T(language,"跳步啄食","Hop & peck"):T(language,"侧头寻宝","Scout & peck");
                case 2:return T(language,"振翅起飞","Take off");
                case 3:return duck?T(language,"嘎嘎叫","Quack"):parrot?T(language,"啁啾","Whistle"):sparrow?T(language,"叽叽喳喳","Chirp"):T(language,"哑哑叫","Caw");
                case 4:return T(language,"左翼轻拍","Left wing");
                case 5:return T(language,"右翼轻拍","Right wing");
                case 6:return T(language,"双翼拍击","Both wings");
                case 7:return duck?T(language,"摇尾戏水","Tail wag"):sparrow?T(language,"抖羽沙浴","Dust bath"):T(language,"松松羽毛","Ruffle");
                case 8:return duck?T(language,"展翅摇摆","Wing wiggle"):parrot?T(language,"歪头招手","Tilt & wave"):sparrow?T(language,"雀跃欢跳","Hop about"):T(language,"神气踱步","Strut");
                case 9:return T(language,"转晕蹲下","Dizzy crouch");
                case 10:return T(language,"藏喙小憩","Tuck & nap");
                case 11:return T(language,"舒展双翼","Stretch wings");
                case 12:return T(language,"拍翅三连","Triple flap");
            }
        }
        if(animal!=null&&animal.Group=="mustelid"){
            switch(key){
                case 0:return T(language,"擦擦脸","Groom");
                case 1:return T(language,"直立探头","Stand & sniff");
                case 2:return T(language,"跃起扑击","Leap & pounce");
                case 3:return source=="ferret"?T(language,"咯咯叫","Dook"):T(language,"短啾","Chitter");
                case 7:return T(language,"扭身蹭蹭","Wriggle");
                case 8:return source=="ferret"?T(language,"拱背蹦跳","Bounce"):T(language,"探头小跳","Peek & hop");
                case 9:return T(language,"晕乎乎","Dizzy");
            }
        }
        if(source=="penguin"||source=="chick"){
            bool chick=source=="chick";
            switch(key){
                case 1:return chick?T(language,"低头啄食","Peck"):T(language,"踏步拍翅","Waddle & flap");
                case 2:return T(language,"振翅小跳","Hop");
                case 7:return chick?T(language,"抖抖绒毛","Fluff up"):T(language,"俯身滑行","Belly slide");
                case 8:return T(language,"摇摆起舞","Waddle dance");
                case 9:return T(language,"晕乎乎","Dizzy");
                case 11:return T(language,"醒来展翅","Wake & stretch");
                case 12:return T(language,"拍翅三连","Triple flap");
            }
        }
        bool tiny=source=="bee"||source=="butterfly"||source=="ladybird";
        if(tiny||source=="snake"||source=="gecko"||source=="frog"){
            bool snake=source=="snake",gecko=source=="gecko";
            switch(key){
                case 0:if(gecko)return T(language,"擦擦嘴角","Clean snout");if(source=="frog")return T(language,"前足擦眼","Wipe eyes");break;
                case 1:if(gecko)return T(language,"摆头探路","Look around");break;
                case 2:return tiny?T(language,"振翅掠过","Fly by"):snake?T(language,"贴地突进","Dart forward"):gecko?T(language,"贴地快跑","Scurry"):T(language,"蓄力一跳","Leap");
                case 7:return tiny?T(language,"轻展双翼","Fan wings"):snake?T(language,"收盘探头","Coil & peek"):gecko?T(language,"摆尾扭身","Tail sway"):T(language,"蹲伏鼓腮","Crouch & puff");
                case 8:return tiny?T(language,"欢快盘飞","Flutter"):snake?T(language,"探头摇摆","Head sway"):gecko?T(language,"追着摆尾","Sway"):T(language,"连蹦两下","Double hop");
                case 9:return T(language,"晕乎乎","Dizzy");
                case 11:return T(language,"打盹醒来","Wake up");
                case 12:if(snake)return T(language,"连点三下","Triple tap");break;
            }
        }
        if(source=="mouse"||source=="rabbit"||source=="raccoon"){
            switch(key){
                case 1:if(source!="mouse")return source=="rabbit"?T(language,"刨刨地","Dig"):T(language,"搓搓手","Rub paws");break;
                case 2:if(source=="mouse")return T(language,"快步窜出","Scamper");break;
                case 7:return source=="rabbit"?T(language,"甩甩耳朵","Ear flick"):T(language,"扭身蹭蹭","Wriggle");
                case 8:return source=="rabbit"?T(language,"腾空蹦跳","Binky"):T(language,"站起探头","Stand & sniff");
                case 9:return T(language,"晕乎乎","Dizzy");
            }
        }
        if(source=="dog"||source=="fox"){
            if(key==0)return T(language,"甩甩毛","Shake off");
            if(key==1)return T(language,"趴低邀玩","Play bow");
        }
        if(source=="milk"){
            if(key==2)return T(language,"蹲身小跳","Hop");
            if(key==7)return T(language,"晃晃肚子","Wiggle");
            if(key==9)return T(language,"转晕坐下","Dizzy sit");
        }
        if(key==3){
            switch(source){
                case "mouse":return T(language,"吱一声","Squeak");
                case "dog":return T(language,"汪一声","Bark");
                case "fox":return T(language,"嘤一声","Yip");
                case "penguin":return T(language,"叫一声","Honk");
                case "rabbit":return T(language,"嗅一嗅","Sniff");
                case "snake":return T(language,"吐信嘶嘶","Hiss");
                case "gecko":return T(language,"轻声哒哒","Click");
                case "frog":return animal.Layout==SurfaceLayout.Dart?T(language,"颤音鸣叫","Trill"):T(language,"呱呱叫","Croak");
                case "chick":return T(language,"叽叽叫","Peep");
                case "milk":return T(language,"低哼一声","Deep hum");
                case "bee":return T(language,"嗡嗡叫","Buzz");
                case "butterfly":return T(language,"轻轻振翅","Flutter");
                case "ladybird":return T(language,"轻弹鞘翅","Wing clicks");
                case "raccoon":return T(language,"咕噜一声","Trill");
                default:return new Words(language).Chirp;
            }
        }
        if(source=="panda"&&key==8)return new Words(language).TailHug;
        if(key==0){
            if(source=="snake")return T(language,"低头探路","Scan");
            if(source=="bee"||source=="butterfly"||source=="ladybird")return T(language,"整理触角","Preen");
            if(source=="chick"||source=="penguin")return T(language,"理羽毛","Preen");
        }
        if(key==1){
            switch(source){
                case "milk":return T(language,"揉肚子","Belly rub");
                case "mouse":return T(language,"捧着吃","Nibble");
                case "snake":return T(language,"吐信探路","Taste air");
                case "frog":return T(language,"鼓鼓腮","Puff up");
                case "bee":case "butterfly":case "ladybird":return T(language,"展开翅膀","Spread wings");
                default:return T(language,"踏踏脚","Patter");
            }
        }
        if(source=="milk"&&key==8)return T(language,"坏笑转圈","Spin & laugh");
        if(key>=4&&key<=6){
            if(source=="snake")return key==4?T(language,"向左轻点","Tap left"):key==5?T(language,"向右轻点","Tap right"):T(language,"探头轻点","Nose tap");
            if(source=="milk")return key==4?T(language,"左手拍击","Left hand"):key==5?T(language,"右手拍击","Right hand"):T(language,"双手拍击","Both hands");
            if(source=="bee"||source=="butterfly"||source=="ladybird"||source=="penguin"||source=="chick")
                return key==4?T(language,"左侧轻拍","Tap left"):key==5?T(language,"右侧轻拍","Tap right"):T(language,"双侧轻拍","Tap both");
        }
        return key==12?Loc.QuickChips[2]:Loc.StudioActions[key];
    }
}
