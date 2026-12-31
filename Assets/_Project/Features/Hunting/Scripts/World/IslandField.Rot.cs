using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 사체 부패(12-31 플레이테스트). 죽은 뒤 지난 시간으로만 정한다.
    // - 신선(0~5분) → 상해 감(5~10분: 어두워지고 파리, 고기 절반) → 썩음(10~15분: 상한 음식만) → 뼈만 남고 사라짐(15분).
    // - 바닥에 누운 몸도, 허리에 매단 몸도 똑같이 썩는다. 침대에서 자서 건너뛴 밤 시간도 지난 것으로 친다.
    // - 멀티: PC마다 죽은 것을 본 때부터 스스로 센다(죽음은 방장이 모두에게 바로 알림). 늦게 들어온 사람은 방장이 지난 시간을 보내 준다(DeadAge).
    //   바닥의 몸을 뼈로 바꾸는 것은 방장만, 내가 가져간 몸은 내가 한다.
    // 바다의 상어와 게는 썩지 않는다.
    public sealed partial class IslandField
    {
        // 수치는 아직 기획 확정 전이라 임시값.
        const float TurnSeconds = 300, RottenSeconds = 600, BonesSeconds = 900;
        // 색은 단계가 바뀌는 때를 앞뒤로 이만큼(초)에 걸쳐 서서히 바뀐다.
        const float RotBlendSeconds = 40;
        // 파리는 이보다 먼 사체에는 그리지 않는다(너무 작아 보이지 않음).
        const float FlySight = 25;
        // 방장과 참가자가 센 시간이 조금 달라도 장부가 어긋나지 않게 봐 주는 시간(초).
        const float RotGrace = 5;

        // 날이 바뀐 직후로 치는 시간(초). 참가자는 방장 시계를 조금 늦게 받는다.
        const float DawnSeconds = 10;

        enum RotStage { Fresh, Turning, Rotten }

        sealed class RotState
        {
            public Transform Body;
            public CarcassRot Look;
            public float Age, Seed;
            public RotStage Told;
        }

        readonly Dictionary<object, RotState> rotting = new Dictionary<object, RotState>();
        readonly List<object> rotGone = new List<object>(), rotDone = new List<object>();
        CarcassFlies flies;
        int rotDay = int.MinValue;
        float rotTime;

        static Transform BodyOf(object animal) =>
            animal is Hare h ? h.body : animal is FieldRat r ? r.Body : animal is FieldBoar b ? b.Body : animal is FieldWolf w ? w.Body
            : animal is FieldDeer d ? d.Body : animal is FieldWolfPup p ? p.Body
            : animal is PackCritters.Critter sc ? sc.Body : animal is TreeCritters.Critter tc ? tc.Root : null;

        void UpdateRot(float dt)
        {
            float step = RotStep(dt);
            foreach (var h in hares) if (h.state == HareState.Dead) TrackRot(h);
            foreach (var h in carried) TrackRot(h);
            foreach (var r in rats) if (r.Dead) TrackRot(r);
            foreach (var b in boars) if (b.Dead) TrackRot(b);
            foreach (var w in wolves) if (w.Dead) TrackRot(w);
            foreach (var d in deer) if (d.Dead) TrackRot(d);
            foreach (var p in pups) if (p.Dead) TrackRot(p);
            if (critters != null)
                foreach (var c in critters.All) if (c.Dead) TrackRot(c);
            if (rotting.Count == 0)
            {
                flies?.Draw(Quaternion.identity);
                return;
            }

            var eye = cam != null ? cam.View.transform : null;
            foreach (var pair in rotting)
            {
                var rot = pair.Value;
                // 줍는 동안 잠깐 어느 목록에도 없을 수 있어, 목록이 아니라 몸이 사라졌는지로 정리한다.
                if (!rot.Body)
                {
                    rotGone.Add(pair.Key);
                    continue;
                }
                rot.Age += step;
                ShowRot(pair.Key, rot, eye);
                if (rot.Age >= BonesSeconds && MayTurnToBones(pair.Key)) rotDone.Add(pair.Key);
            }
            foreach (var body in rotGone)
            {
                rotting[body].Look?.Dispose();
                rotting.Remove(body);
            }
            rotGone.Clear();
            foreach (var body in rotDone) TurnToBones(body);
            rotDone.Clear();
            if (eye != null) flies?.Draw(eye.rotation);
        }

        // 이번 프레임에 썩은 시간. 밤을 자서 건너뛰면 시계가 다음 날 아침으로 한 번에 넘어가므로 그만큼 더한다.
        // 그 밖에 크게 뛰는 것(되돌리기, 막 들어와 방장 시계에 맞춤)은 세지 않는다.
        float RotStep(float dt)
        {
            int day = WorldClock.Day;
            float time = WorldClock.Time, skipped = 0;
            if (WorldClock.Running && day == rotDay + 1 && time < DawnSeconds) skipped = WorldClock.CycleSeconds - rotTime + time;
            rotDay = day;
            rotTime = time;
            return Mathf.Max(dt, skipped);
        }

        RotState TrackRot(object animal)
        {
            if (rotting.TryGetValue(animal, out var rot)) return rot;
            rot = new RotState { Body = BodyOf(animal), Seed = Random.value * 100 };
            rotting[animal] = rot;
            return rot;
        }

        void ShowRot(object animal, RotState rot, Transform eye)
        {
            float dark = .5f * Mathf.InverseLerp(TurnSeconds - RotBlendSeconds, TurnSeconds + RotBlendSeconds, rot.Age)
                + .5f * Mathf.InverseLerp(RottenSeconds - RotBlendSeconds, RottenSeconds + RotBlendSeconds, rot.Age);
            if (dark > 0) (rot.Look ??= new CarcassRot(rot.Body)).Show(dark);
            var stage = StageAt(rot.Age);
            if (stage > rot.Told)
            {
                rot.Told = stage;
                if (hungOrder.Contains(animal))
                    camp.Notify("허리에 매단 " + CarcassName(animal) + (stage == RotStage.Rotten ? "의 고기가 다 썩었어요" : "의 고기가 상하기 시작했어요"));
            }
            if (stage == RotStage.Fresh || eye == null) return;
            var center = CarcassPoint(animal);
            if ((center - eye.position).sqrMagnitude > FlySight * FlySight) return;
            float size = RemainsSize(animal);
            flies ??= new CarcassFlies();
            flies.Add(center, .3f + .35f * size, Mathf.RoundToInt(Mathf.Lerp(3, 7, size)) + (stage == RotStage.Rotten ? 2 : 0), rot.Seed);
        }

        static RotStage StageAt(float age) => age >= RottenSeconds ? RotStage.Rotten : age >= TurnSeconds ? RotStage.Turning : RotStage.Fresh;

        float RotAge(object animal) => animal != null && rotting.TryGetValue(animal, out var rot) ? rot.Age : 0;

        /// <summary>늦게 들어온 참가자: 방장이 알려 준, 죽은 뒤 지난 시간에서 이어서 센다.</summary>
        void SetRotAge(object animal, float age)
        {
            var rot = TrackRot(animal);
            rot.Age = age;
            rot.Told = StageAt(age);
        }

        // ---- 손질

        // 썩은 정도에 따라 지금 나오는 것.
        (ResourceType Item, int Amount)[] YieldNow(object body) => RottedYield(body, StageAt(RotAge(body)));

        // 상해 가면 고기만 절반(1개짜리는 그대로), 다 썩으면 그 절반이 상한 음식으로 나오고 가죽·깃털은 못 쓴다.
        static (ResourceType Item, int Amount)[] RottedYield(object body, RotStage stage)
        {
            var full = ButcherYield(body);
            if (stage == RotStage.Fresh) return full;
            var left = new List<(ResourceType Item, int Amount)>();
            foreach (var (item, amount) in full)
            {
                bool meat = Spoilage.Spoils(item);
                if (!meat && stage == RotStage.Rotten) continue;
                left.Add((stage == RotStage.Rotten ? Spoilage.After(item) : item, meat ? Mathf.Max(1, amount / 2) : amount));
            }
            return left.ToArray();
        }

        // 방장 장부에 적을 것: 지금 나오는 것에, 들고 다니다 다 썩은 뒤 손질할 때 나올 것까지.
        void AddLedgerYield(object body, List<(ResourceType Type, int Amount)> into)
        {
            var stage = StageAt(RotAge(body) - RotGrace);
            foreach (var (item, amount) in RottedYield(body, stage)) into.Add((item, amount));
            if (stage == RotStage.Rotten) return;
            foreach (var (item, amount) in RottedYield(body, RotStage.Rotten)) into.Add((item, amount));
        }

        // 안내 글에 쓰는 이름. 썩은 정도를 앞에 붙인다.
        string RotName(object body)
        {
            var stage = StageAt(RotAge(body));
            return (stage == RotStage.Rotten ? "썩은 " : stage == RotStage.Turning ? "상해 가는 " : "") + CarcassName(body);
        }

        // ---- 뼈만 남기

        bool MayTurnToBones(object animal)
        {
            if (Picking || butchering && animal == carcass || animal == pendingTake) return false;
            // 허리에서는 맨 나중에 매단 것부터 풀 수 있어, 차례가 될 때까지 썩은 채 매달려 있는다.
            if (hungOrder.Contains(animal)) return hungOrder[hungOrder.Count - 1] == animal && !swimming && !Climbing;
            long id = IdOf(animal);
            return !RemoteWildlife || id == 0 || ownedIds.Contains(id);
        }

        void TurnToBones(object animal)
        {
            bool hung = hungOrder.Contains(animal);
            string name = CarcassName(animal);
            // 앞의 것을 푸는 사이 차례가 바뀌었을 수 있다.
            if (hung && hungOrder[hungOrder.Count - 1] != animal) return;
            if (hung) PutDown();
            // 이미 말라붙은 몸이라 새 피 웅덩이는 남기지 않고, 늑대도 꾀지 않는다.
            LeaveRemains(CarcassPoint(animal), RemainsSize(animal), RemainsKind(animal), true);
            RemoveCarcass(animal);
            if (hung) camp.Notify("허리에 매단 " + name + " 사체가 다 썩어 뼈만 남았어요");
        }

        void DisposeRot()
        {
            foreach (var rot in rotting.Values) rot.Look?.Dispose();
            rotting.Clear();
            flies?.Dispose();
            flies = null;
        }

#if UNITY_EDITOR
        /// <summary>테스트 창: 지금 있는 사체를 모두 이만큼(초) 더 썩힌다. 이 PC에서만 바뀐다.</summary>
        public void DebugRot(float seconds)
        {
            foreach (var rot in rotting.Values) rot.Age += seconds;
        }

        public int DebugCarcasses => rotting.Count;
#endif
    }
}
