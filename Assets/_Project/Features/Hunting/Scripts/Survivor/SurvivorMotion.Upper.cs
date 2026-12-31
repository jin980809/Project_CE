using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace ProjectCE.Features.Hunting
{
    // 상체 동작(12-23 사용자): 음식 먹기·물병 마시기·횃불 켜기. 팔·손·머리만 덮어서 다리는 걷기·서기·앉기를 그대로 한다.
    // 손을 내리는 뒷부분은 클립 대신 섞어 빼는 것으로 대신해 짧게 끝낸다.
    public sealed partial class SurvivorMotion
    {
        const int UpperLayer = 4;
        const float UpperIn = .15f, UpperOut = .25f;

        struct UpperAct
        {
            public Activity activity;
            public string clip;
            // 클립에서 트는 시작 시간(초)과 빠르기, 하는 데 걸리는 시간(초).
            public float from, rate, seconds;
        }

        // 구간은 오른팔·왼팔 근육 곡선으로 쟀다: 먹기 1.6초부터 손이 입에, 마시기 1.8~2.9초 병이 입에, 횃불 1.7~4.0초 불을 댐.
        static readonly UpperAct[] UpperActs =
        {
            new UpperAct { activity = Activity.Eat, clip = "IP_eat_standing_01", from = .9f, rate = 1.6f, seconds = 2.5f },
            new UpperAct { activity = Activity.DrinkBottle, clip = "IP_drink_bottle", from = .5f, rate = 1.4f, seconds = 2f },
            new UpperAct { activity = Activity.LightTorch, clip = "IP_turn_on_torch_01", from = .7f, rate = 2.6f, seconds = 1.5f },
        };

        AnimationMixerPlayable upperMixer;
        readonly AnimationClipPlayable[] upperClips = new AnimationClipPlayable[UpperActs.Length];
        int upperShown = -1;
        float upperTime, upperWeight;

        /// <summary>걸으면서 하는 상체 동작. 앉아서 먹을 때처럼 Want와 함께 틀 때 쓴다(Want에 넣어도 된다).</summary>
        public Activity UpperWant { get; set; }

        /// <summary>온몸이 아니라 상체 층에서 트는 동작인지(걸으면서 하는 상체 동작, 농사 동작).</summary>
        public static bool IsUpper(Activity activity) => UpperIndex(activity) >= 0 || FarmIndex(activity) >= 0;

        /// <summary>상체 동작을 하는 데 걸리는 시간(초). 상체 동작이 아니면 0.</summary>
        public static float UpperSeconds(Activity activity) => UpperIndex(activity) is var i && i >= 0 ? UpperActs[i].seconds : 0;

        static int UpperIndex(Activity activity)
        {
            for (int i = 0; i < UpperActs.Length; i++) if (UpperActs[i].activity == activity) return i;
            return -1;
        }

        bool HasUpper(Activity activity) => UpperIndex(activity) is var i && i >= 0 && upperClips[i].IsValid();

        void ConnectUpper()
        {
            upperMixer = AnimationMixerPlayable.Create(graph, UpperActs.Length);
            for (int i = 0; i < UpperActs.Length; i++)
            {
                if (!library.TryGetValue(UpperActs[i].clip, out var clip))
                {
                    Debug.LogWarning("SurvivorMotion: 클립 '" + UpperActs[i].clip + "'이(가) 없어 이 상체 동작은 빠집니다.");
                    continue;
                }
                upperClips[i] = LayerClip(clip);
                graph.Connect(upperClips[i], 0, upperMixer, i);
            }
            graph.Connect(upperMixer, 0, layers, UpperLayer);
            layers.SetLayerMaskFromAvatarMask(UpperLayer, UpperMask());
            layers.SetInputWeight(UpperLayer, 0);
        }

        // 두 팔·손가락·머리만 켠 마스크. 몸통은 빼야 걸음의 흔들림이 살아 있다.
        static AvatarMask UpperMask()
        {
            var mask = new AvatarMask();
            for (var part = (AvatarMaskBodyPart)0; part < AvatarMaskBodyPart.LastBodyPart; part++) mask.SetHumanoidBodyPartActive(part, false);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Head, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftArm, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightArm, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFingers, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFingers, true);
            return mask;
        }

        void TickUpper(float dt)
        {
            int want = UpperIndex(IsUpper(Want) ? Want : UpperWant);
            if (want >= 0 && !upperClips[want].IsValid()) want = -1;
            if (want >= 0 && want != upperShown)
            {
                upperShown = want;
                upperTime = 0;
                for (int i = 0; i < UpperActs.Length; i++) upperMixer.SetInputWeight(i, i == want ? 1 : 0);
            }
            if (upperShown < 0) return;
            var act = UpperActs[upperShown];
            // 그만두거나 다 하면 그 자세에서 섞어 뺀다(다른 사람 화면은 끝난 소식이 조금 늦게 와도 손을 내린다).
            bool playing = want == upperShown && upperTime < act.seconds;
            if (playing) upperTime += dt;
            upperWeight = Mathf.MoveTowards(upperWeight, playing ? 1 : 0, dt / (playing ? UpperIn : UpperOut));
            upperClips[upperShown].SetTime(act.from + upperTime * act.rate);
            layers.SetInputWeight(UpperLayer, Mathf.SmoothStep(0, 1, upperWeight));
            if (want < 0 && upperWeight <= 0) upperShown = -1;
        }
    }
}
