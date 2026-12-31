using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace ProjectCE.Features.Hunting
{
    // 농사·목축 동작(12-31): 밭 갈기·심기·물 주기·거두기·먹이 주기·올가미 던지기·내려놓기와, 잡은 동물을 두 팔로 안은 자세.
    // 클립(Resources/CEFarm/Animations)은 허리와 팔만 움직인다. 클립에 없는 근육은 0(팔을 옆으로 벌린 자세)이 되므로 쓰는 부위만 덮고,
    // 다리는 아래 층에 맡긴다. 땅에 손을 대는 동작은 쪼그린 자세를 섞어 무릎을 굽힌다.
    public sealed partial class SurvivorMotion
    {
        const int FarmLayer = 8;
        const float FarmIn = .12f, FarmOut = .2f, FarmCross = .15f;
        // 밭을 가는 동안 괭이 손잡이를 아래로 미는 거리(m). 왼손이 오른손 아래쪽을 쥘 자리가 생긴다.
        const float TillSlide = .3f;
        // 되풀이하는 동작에서 찍기 앞뒤로 무릎을 굽혔다 펴는 시간(초).
        const float LoopBend = .35f;
        const string FarmClips = "CEFarm/Animations", FarmKey = "Farm/";

        struct FarmAct
        {
            public Activity activity;
            public string clip;
            // 하는 데 걸리는 시간과 손이 닿는 때(초). 되풀이하는 것은 seconds가 한 바퀴다.
            public float seconds, touch;
            // 클립에서 트기 시작하는 때(초).
            public float from;
            // 손이 닿을 때 무릎을 굽히는 정도(0~1).
            public float crouch;
            public bool loop, bothArms;
        }

        // 닿는 때는 클립의 팔 곡선에서 허리를 가장 숙인 때(올가미는 팔을 앞으로 뻗기 직전)로 쟀다.
        // 밭 갈기는 2초(HoeTiller)에 딱 두 번 찍게 한 바퀴를 1초로 맞췄다.
        static readonly FarmAct[] FarmActs =
        {
            new FarmAct { activity = Activity.Till, clip = "Till", seconds = 1f, touch = .61f, crouch = .4f, loop = true, bothArms = true },
            new FarmAct { activity = Activity.Plant, clip = "Plant", seconds = .8f, touch = .5f, crouch = 1f },
            new FarmAct { activity = Activity.WaterCrop, clip = "Water", seconds = 1.16f, touch = .72f },
            new FarmAct { activity = Activity.Harvest, clip = "Harvest", seconds = .98f, touch = .61f, crouch = 1f, bothArms = true },
            new FarmAct { activity = Activity.Feed, clip = "Feed", seconds = .85f, touch = .53f },
            new FarmAct { activity = Activity.Lasso, clip = "Catch", seconds = .76f, touch = .4f },
            // 앞부분은 늘어뜨린 팔을 들어 올리는 동작이라, 이미 안고 있는 팔과 이어지게 팔이 앞에 온 때부터 튼다.
            new FarmAct { activity = Activity.Release, clip = "Release", from = .3f, seconds = .75f, touch = .35f, crouch = 1f, bothArms = true },
            // 활동이 아니라 Carrying으로 튼다(걸으면서 안고 있으므로).
            new FarmAct { activity = Activity.None, clip = "Carry", seconds = 1.54f, loop = true, bothArms = true },
        };

        AnimationMixerPlayable farmMixer;
        readonly AnimationClipPlayable[] farmClips = new AnimationClipPlayable[FarmActs.Length];
        // 앞 동작(farmBefore)은 멈춘 자세에서 farmCross(0~1)만큼 새 동작으로 섞여 넘어간다.
        int farmShown = -1, farmBefore = -1;
        float farmTime, farmWeight, farmCross = 1;

        /// <summary>잡은 동물을 두 팔로 안고 있는지. 다른 온몸 동작을 하는 동안은 그 동작이 앞선다.</summary>
        public bool Carrying { get; set; }

        /// <summary>농사 동작을 하는 데 걸리는 시간과 손이 닿는 때(초). 농사 동작이 아니면 false.</summary>
        public static bool TryFarmTimes(Activity activity, out float seconds, out float touch)
        {
            int i = FarmIndex(activity);
            seconds = i >= 0 ? FarmActs[i].seconds : 0;
            touch = i >= 0 ? FarmActs[i].touch : 0;
            return i >= 0;
        }

        static int FarmIndex(Activity activity)
        {
            if (activity == Activity.None) return -1;
            for (int i = 0; i < FarmActs.Length; i++) if (FarmActs[i].activity == activity) return i;
            return -1;
        }

        bool HasFarm(Activity activity) => FarmIndex(activity) is var i && i >= 0 && farmClips[i].IsValid();

        // 괭이를 휘두르는 중. 괭이가 휘두르는 손을 그대로 따라가게 한다.
        bool Tilling => farmShown >= 0 && farmWeight > 0 && FarmActs[farmShown].activity == Activity.Till;

        // 무릎을 굽히는 정도. 손이 닿을 때 가장 깊고, 끝날 때 다 편다.
        float FarmBend
        {
            get
            {
                if (farmShown < 0) return 0;
                var act = FarmActs[farmShown];
                if (act.crouch <= 0) return 0;
                // 되풀이하는 동작은 찍는 때 앞뒤로만 굽힌다(치켜들 때는 편다).
                if (act.loop)
                {
                    float away = Mathf.Abs(Mathf.Repeat(farmTime, act.seconds) - act.touch);
                    return act.crouch * Mathf.SmoothStep(0, 1, 1 - Mathf.Clamp01(away / LoopBend)) * farmWeight;
                }
                float down = Mathf.Clamp01(farmTime / act.touch), up = Mathf.Clamp01((act.seconds - farmTime) / (act.seconds - act.touch));
                return act.crouch * Mathf.SmoothStep(0, 1, Mathf.Min(down, up)) * farmWeight;
            }
        }

        static void LoadFarmClips()
        {
            // 이름이 짧아(Harvest 등) 다른 클립과 겹치지 않게 앞말을 붙인다.
            foreach (var clip in Resources.LoadAll<AnimationClip>(FarmClips)) library[FarmKey + clip.name] = clip;
        }

        void ConnectFarm()
        {
            farmMixer = AnimationMixerPlayable.Create(graph, FarmActs.Length);
            for (int i = 0; i < FarmActs.Length; i++)
            {
                if (!library.TryGetValue(FarmKey + FarmActs[i].clip, out var clip))
                {
                    Debug.LogWarning("SurvivorMotion: 클립 '" + FarmActs[i].clip + "'이(가) 없어 이 농사 동작은 빠집니다.");
                    continue;
                }
                farmClips[i] = LayerClip(clip);
                graph.Connect(farmClips[i], 0, farmMixer, i);
            }
            graph.Connect(farmMixer, 0, layers, FarmLayer);
            layers.SetInputWeight(FarmLayer, 0);
        }

        // 손가락은 빼서 든 것을 쥔 손 모양을 그대로 둔다.
        static AvatarMask FarmMask(bool bothArms)
        {
            var mask = new AvatarMask();
            for (var part = (AvatarMaskBodyPart)0; part < AvatarMaskBodyPart.LastBodyPart; part++) mask.SetHumanoidBodyPartActive(part, false);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Body, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightArm, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftArm, bothArms);
            return mask;
        }

        // 무릎을 굽히는 정도(FarmBend)를 아래 층이 쓰므로, 자세 가중치를 정하기 전에 부른다.
        void TickFarm(float dt)
        {
            int want = FarmIndex(Want);
            if (want < 0 && Carrying && actWeight <= 0) want = FarmActs.Length - 1;
            if (want >= 0 && !farmClips[want].IsValid()) want = -1;
            // 덮는 팔이 같으면(안고 있다가 내려놓기) 바로 겹쳐 넘기고, 다르면 하던 것을 다 뺀 뒤에 바꾼다(부위가 바뀌는 순간 팔이 튀지 않게).
            if (want >= 0 && want != farmShown && (farmWeight <= 0 || FarmActs[want].bothArms == FarmActs[farmShown].bothArms))
            {
                farmBefore = farmWeight > 0 ? farmShown : -1;
                farmCross = farmBefore >= 0 ? 0 : 1;
                if (farmBefore < 0) layers.SetLayerMaskFromAvatarMask(FarmLayer, FarmMask(FarmActs[want].bothArms));
                farmShown = want;
                farmTime = 0;
            }
            if (farmShown < 0) return;
            farmCross = Mathf.MoveTowards(farmCross, 1, dt / FarmCross);
            for (int i = 0; i < FarmActs.Length; i++)
                farmMixer.SetInputWeight(i, i == farmShown ? farmCross : i == farmBefore ? 1 - farmCross : 0);
            var act = FarmActs[farmShown];
            // 한 번 동작은 다 하면 원하는 채로 남아 있어도 뺀다(다른 사람 화면은 끝난 소식이 조금 늦게 온다).
            bool playing = want == farmShown && (act.loop || farmTime < act.seconds);
            farmTime += dt;
            farmWeight = Mathf.MoveTowards(farmWeight, playing ? 1 : 0, dt / (playing ? FarmIn : FarmOut));
            var clip = farmClips[farmShown];
            float length = clip.GetAnimationClip().length;
            clip.SetTime(act.loop ? Mathf.Repeat(farmTime / act.seconds, 1) * length : Mathf.Min(act.from + farmTime, length));
            layers.SetInputWeight(FarmLayer, Mathf.SmoothStep(0, 1, farmWeight));
            if (want != farmShown && farmWeight <= 0) farmShown = farmBefore = -1;
        }
    }
}
