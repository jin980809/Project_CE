using System;
using System.Collections.Generic;
using ProjectCE.Core;
using ProjectCE.Features.Farming;
using UnityEngine;
using Random = UnityEngine.Random;

namespace ProjectCE.Features.Hunting
{
    // 농사·목축에 얽힌 초식동물(12-29): 야생 사슴·토끼·닭이 울타리 없는 작물을 먹으러 오거나 올가미에 잡히고,
    // 내려놓은 동물은 가축이 되어 먹이통의 먹이를 먹고 새끼를 낳는다. 새 동물을 만들지 않고 있던 동물에 목적지(goal)와 가축 표시(tame)만 준다.
    // 생각은 방장(혼자)만 한다. 참가자는 크기와 가축인지만 받는다(LivestockChanged).
    public sealed partial class IslandField : ILivestockYard
    {
        /// <summary>가축 한 마리의 사정. 참가자는 Size만 맞다.</summary>
        internal sealed class Tamed
        {
            public object Animal;
            public ResourceType Kind;
            /// <summary>몸 크기(다 자라면 1).</summary>
            public float Size = 1;
            /// <summary>먹이가 있는 우리에서 지낸 날, 배고픔(1이면 먹이 하나), 우리 밖에서 지낸 날.</summary>
            public float Fed, Hunger, Strayed;
            /// <summary>먹이통에 다녀오는 남은 시간(초).</summary>
            public float Visit;
            /// <summary>마지막으로 우리 안에 있던 자리.</summary>
            public Vector3? Inside;
            public float SentSize;
        }

        // 작물을 먹으러 가는 야생 동물 한 마리.
        sealed class Errand
        {
            public object Animal;
            public long Thing;
            public Vector3 Goal;
            public float Left, Eaten;
        }

        // 작물을 알아채는 거리(m, 사슴·작은 동물).
        const float CropScentDeer = 35, CropScentSmall = 20;
        // 이만큼(초)마다 한 번, 이 확률로 한 마리가 먹으러 나선다. 동시에 나서는 수.
        const float LureEvery = 10, CropChance = .3f;
        const int MostErrands = 3;
        // 먹는 시간, 닿지 못하면 포기하는 시간, 쫓겨난 뒤 그 작물을 다시 노리지 않는 시간(초).
        const float EatSeconds = 6, ErrandSeconds = 120, ShyFor = 20;
        // 올가미로 겨눌 때 보는 방향에서 벗어나도 되는 각(도)과 눈높이(m).
        const float AimAngle = 22f, AimHeight = 1.4f;
        const float LivestockEvery = 1f, VisitChance = .03f, VisitSeconds = 30, TroughStand = 1.1f;

        readonly List<Tamed> livestock = new List<Tamed>();
        readonly List<Errand> errands = new List<Errand>();
        readonly Dictionary<long, float> shyUntil = new Dictionary<long, float>();
        float nextLure, nextLivestock, livestockDays = -1;

        // 가축은 작은 동물도 목책 판자 밑으로 빠져나가지 못한다. 그 가축이 움직이는 동안만 켠다(SmallWallAhead).
        internal static bool PennedStep { get; set; }

        /// <summary>방장: 가축이 되었거나 자랐거나 다시 야생이 되었다(번호, 크기, 가축인지).</summary>
        public event Action<long, float, bool> LivestockChanged;

        // ---- 매 프레임(IslandField.Update)

        void TickLivestock(float dt)
        {
            Livestock.Yard = this;
            if (RemoteWildlife || camp == null) return;
            TickErrands(dt);
            if (Time.time >= nextLure)
            {
                nextLure = Time.time + LureEvery;
                Lure();
            }
            foreach (var t in livestock)
                if (t.Visit > 0 && (t.Visit -= dt) <= 0) SetGoal(t.Animal, null);
            if (Time.time < nextLivestock) return;
            nextLivestock = Time.time + LivestockEvery;
            Rear();
        }

        // ---- 작물

        void Lure()
        {
            if (errands.Count >= MostErrands) return;
            // 아무 데서나 훑기 시작해 먼저 심은 밭만 늘 먹히지 않게 한다.
            int count = FarmThing.All.Count, from = count > 0 ? Random.Range(0, count) : 0;
            for (int i = 0; i < count; i++)
            {
                var thing = FarmThing.All[(from + i) % count];
                if (!thing.Tempting) continue;
                if (shyUntil.TryGetValue(thing.Id, out float until) && Time.time < until || errands.Exists(e => e.Thing == thing.Id)) continue;
                if (Random.value > CropChance || SendGrazer(thing, CropScentDeer, CropScentSmall)) return;
            }
        }

        // thing을 먹으러 갈 한가한 동물 하나를 골라 보낸다. 없거나 우리 안이라 알아챌 수 없으면 false.
        bool SendGrazer(FarmThing thing, float deerRange, float smallRange)
        {
            var animal = NearestGrazer(thing.Position, deerRange, smallRange);
            if (animal == null) return false;
            // 우리 안의 것은 밖에서 알아채지 못한다. 함께 갇힌 야생 동물은 먹는다.
            var pen = ClosedPenAt(thing.Position + Vector3.up * .05f);
            if (pen != null && !pen.Contains(BodyOf(animal).position)) return false;
            errands.Add(new Errand { Animal = animal, Thing = thing.Id, Goal = thing.Position, Left = ErrandSeconds });
            SetGoal(animal, thing.Position);
            return true;
        }

        object NearestGrazer(Vector3 at, float deerRange, float smallRange)
        {
            object best = null;
            float bestGap = float.MaxValue;
            void Try(object animal, float range)
            {
                float gap = FlatGap(BodyOf(animal).position, at);
                if (gap >= bestGap || gap > range * range || TameOf(animal) != null || !Calm(animal) || errands.Exists(e => e.Animal == animal)) return;
                best = animal;
                bestGap = gap;
            }
            foreach (var d in deer) Try(d, deerRange);
            foreach (var h in hares) Try(h, smallRange);
            foreach (var c in critters.All)
                if (c.chicken) Try(c, smallRange);
            return best;
        }

        void TickErrands(float dt)
        {
            for (int i = errands.Count - 1; i >= 0; i--)
            {
                var e = errands[i];
                var thing = FarmThing.Find(e.Thing);
                bool wanted = thing != null && thing.Tempting;
                bool here = Exists(e.Animal) && !Fleeing(e.Animal);
                if (here && wanted && (e.Left -= dt) > 0)
                {
                    if (!Arrived(e.Animal, e.Goal)) continue;
                    e.Eaten += dt;
                    if (e.Eaten < EatSeconds) continue;
                    FarmField.Eaten(thing);
                }
                else if (wanted) shyUntil[e.Thing] = Time.time + ShyFor;
                SetGoal(e.Animal, null);
                errands.RemoveAt(i);
            }
        }

        // ---- 잡기와 안아 들기

        // 섬에 살아 있는 사슴·토끼·닭을 하나씩.
        void EachGrazer(Action<object> each)
        {
            foreach (var d in deer) if (Exists(d)) each(d);
            foreach (var h in hares) if (Exists(h)) each(h);
            foreach (var c in critters.All) if (c.chicken && Exists(c)) each(c);
        }

        public Transform Aim(Vector3 from, Vector3 look, float reach, out ResourceType kind)
        {
            object best = null;
            float bestAngle = AimAngle;
            var way = Flat(look);
            EachGrazer(animal =>
            {
                var to = Flat(BodyOf(animal).position - from);
                if (TameOf(animal) != null || to.sqrMagnitude > reach * reach) return;
                float angle = Vector3.Angle(way, to);
                if (angle >= bestAngle || Hidden(from + Vector3.up * AimHeight, BodyOf(animal))) return;
                best = animal;
                bestAngle = angle;
            });
            kind = best != null ? KindOf(best) : default;
            return best != null ? BodyOf(best) : null;
        }

        // 땅·나무·바위·벽에 가렸는지.
        static bool Hidden(Vector3 eye, Transform body) =>
            Physics.Linecast(eye, body.position + Vector3.up * .4f, out var hit, (1 << WorldLayers.Ground) | (1 << WorldLayers.Obstacle), QueryTriggerInteraction.Ignore)
            && !hit.transform.IsChildOf(body);

        object NearestOf(Vector3 near, float reach, Predicate<object> fits)
        {
            object best = null;
            float bestGap = reach * reach;
            EachGrazer(animal =>
            {
                float gap = (BodyOf(animal).position - near).sqrMagnitude;
                if (gap > bestGap || !fits(animal)) return;
                best = animal;
                bestGap = gap;
            });
            return best;
        }

        // 새끼는 자랄 때까지 들 수 없다. 들었다 놓으면 다 자란 것이 되어 버린다.
        static readonly Predicate<object> Wild = animal => TameOf(animal) == null, Liftable = animal => TameOf(animal) is Tamed t && t.Size >= 1,
            AnyTame = animal => TameOf(animal) != null;

        public Transform Find(Vector3 near, float reach, bool tame, out ResourceType kind)
        {
            var animal = NearestOf(near, reach, tame ? Liftable : Wild);
            kind = animal != null ? KindOf(animal) : default;
            return animal != null ? BodyOf(animal) : null;
        }

        public bool Take(Vector3 near, float reach, bool tame, out ResourceType caught, out Vector3 at)
        {
            var animal = RemoteWildlife ? null : NearestOf(near, reach, tame ? Liftable : Wild);
            caught = animal != null ? KindOf(animal) : default;
            at = animal != null ? BodyOf(animal).position : near;
            if (animal == null) return false;
            if (tame) livestock.Remove(TameOf(animal));
            else
            {
                // 섬에서 야생 한 마리가 줄었으므로 사냥한 것과 똑같이 센다. 안 그러면 잡는 족족 새로 나와 끝없이 잡힌다.
                WildKilled?.Invoke(animal);
                if (animal is FieldDeer || animal is Hare) NoteZoneKill(animal);
            }
            RemoveAnimal(animal);
            return true;
        }

        public Transform About(Vector3 near, float reach, out string status)
        {
            status = null;
            var animal = NearestOf(near, reach, AnyTame);
            if (animal == null) return null;
            var t = TameOf(animal);
            status = NameOf(t.Kind);
            // 배고픔과 날수는 방장만 안다.
            if (t.Size < 1) status += " 새끼  ·  " + Mathf.FloorToInt((t.Size - Livestock.BabyScale) / (1 - Livestock.BabyScale) * 100) + "% 자람";
            else if (!RemoteWildlife)
            {
                var pen = ClosedPenAt(BodyOf(animal).position);
                status += pen == null ? "  ·  우리 밖이에요. 목책으로 막지 않으면 야생으로 돌아가요"
                    : TroughIn(pen) == null ? "  ·  우리 안 먹이통에 먹이가 없어요"
                    : t.Fed >= Livestock.BreedDays ? "  ·  같은 종류가 둘 이상이면 새끼를 낳아요"
                    : "  ·  새끼 낳기까지 " + (Livestock.BreedDays - t.Fed).ToString("0.0") + "일";
            }
            return BodyOf(animal);
        }

        public bool InPen(Vector3 at) => FootAt(at, at.y, out var ground) && ClosedPenAt(ground) != null;

        // ---- 가축

        void Rear()
        {
            float now = Livestock.WorldDays, passed = livestockDays < 0 ? 0 : Mathf.Max(0, now - livestockDays);
            livestockDays = now;
            for (int i = livestock.Count - 1; i >= 0; i--)
            {
                var t = livestock[i];
                if (!Exists(t.Animal))
                {
                    livestock.RemoveAt(i);
                    continue;
                }
                if (t.Size < 1) SetSize(t, Mathf.Min(1, t.Size + passed * (1 - Livestock.BabyScale) / Livestock.GrowDays));
                var body = BodyOf(t.Animal);
                var home = t.Inside.HasValue ? ClosedPenAt(t.Inside.Value) : null;
                var pen = home != null && home.Contains(body.position) ? home : ClosedPenAt(body.position);
                if (pen == null && home != null)
                {
                    // 우리는 멀쩡한데 몸만 밖이면 밀리거나 끼여 넘어간 것이다.
                    body.position = t.Inside.Value;
                    pen = home;
                }
                if (pen == null)
                {
                    t.Inside = null;
                    if ((t.Strayed += passed) >= Livestock.StrayDays) SetWild(t);
                    continue;
                }
                t.Inside = body.position;
                t.Strayed = 0;
                var trough = TroughIn(pen);
                if (trough == null) continue;
                t.Fed += passed;
                t.Hunger += passed * Livestock.FeedPerDay;
                if (t.Hunger >= 1 && FarmField.EatFeed(trough)) t.Hunger -= 1;
                if (t.Visit > 0 || Random.value > VisitChance || !Calm(t.Animal)) continue;
                var side = Flat(body.position - trough.Position);
                t.Visit = VisitSeconds;
                SetGoal(t.Animal, trough.Position + (side.sqrMagnitude > .01f ? side.normalized : Vector3.forward) * TroughStand);
            }
            for (int i = 0; i < livestock.Count; i++)
                if (livestock[i].Inside.HasValue && Breeds(livestock[i]) && ClosedPenAt(livestock[i].Inside.Value) is Pen pen) TryBirth(livestock[i], pen, false);
        }

        static bool Breeds(Tamed t) => t.Size >= 1 && t.Fed >= Livestock.BreedDays;

        // 같은 우리의 짝이 있고 자리가 남았으면 새끼 한 마리. 낳은 종류는 모두 다시 처음부터 날을 센다.
        bool TryBirth(Tamed parent, Pen pen, bool atOnce)
        {
            int adults = 0, inside = 0;
            foreach (var t in livestock)
            {
                if (!Exists(t.Animal) || !pen.Contains(BodyOf(t.Animal).position)) continue;
                inside++;
                if (t.Kind == parent.Kind && t.Size >= 1 && (atOnce || Breeds(t))) adults++;
            }
            if (adults < 2 || inside >= Livestock.PerPen || livestock.Count >= Livestock.PerIsland) return false;
            if (AddLivestock(parent.Kind, BodyOf(parent.Animal).position, Livestock.BabyScale) == null) return false;
            foreach (var t in livestock)
                if (t.Kind == parent.Kind && Exists(t.Animal) && pen.Contains(BodyOf(t.Animal).position)) t.Fed = 0;
            camp.Notify("우리에서 " + NameOf(parent.Kind) + " 새끼가 태어났어요");
            return true;
        }

        static FarmThing TroughIn(Pen pen)
        {
            foreach (var thing in FarmThing.All)
                if (thing.Kind == FarmKind.Trough && thing.State.Count > 0 && pen.Contains(thing.Position + Vector3.up * .05f)) return thing;
            return null;
        }

        Tamed AddLivestock(ResourceType kind, Vector3 at, float size)
        {
            if (!FootAt(at, at.y, out var ground)) return null;
            var turn = Quaternion.Euler(0, Random.Range(0f, 360f), 0);
            object animal = null;
            if (kind == ResourceType.CaughtDeer) animal = AddDeerAt(ground, turn);
            else if (kind == ResourceType.CaughtRabbit) animal = SpawnHareAt(ground, turn);
            else if (critters.AddChicken(ground, ground)) animal = critters.All[critters.All.Count - 1];
            if (animal == null) return null;
            var t = Tame(animal, kind);
            t.Inside = ground;
            SetSize(t, size);
            return t;
        }

        Tamed Tame(object animal, ResourceType kind)
        {
            var t = new Tamed { Animal = animal, Kind = kind, SentSize = -1 };
            livestock.Add(t);
            SetTame(animal, t);
            return t;
        }

        void SetSize(Tamed t, float size)
        {
            t.Size = size;
            BodyOf(t.Animal).localScale = Vector3.one * (size * FullScale(t.Animal));
            // 조금씩 자라는 것을 매초 보내지 않는다.
            if (Mathf.Abs(size - t.SentSize) < .05f && (size < 1 || t.SentSize >= 1)) return;
            t.SentSize = size;
            if (IdOf(t.Animal) is long id && id != 0) LivestockChanged?.Invoke(id, size, true);
        }

        void SetWild(Tamed t)
        {
            livestock.Remove(t);
            SetTame(t.Animal, null);
            SetGoal(t.Animal, null);
            if (IdOf(t.Animal) is long id && id != 0) LivestockChanged?.Invoke(id, t.Size, false);
        }

        /// <summary>참가자: 방장이 알려 온 가축의 크기와 표시. 그 동물이 아직 없으면 false.</summary>
        public bool ApplyLivestock(long id, float size, bool tame)
        {
            if (!netAnimals.TryGetValue(id, out var animal) || !Exists(animal)) return false;
            var t = TameOf(animal);
            if (tame && t == null) t = Tame(animal, KindOf(animal));
            if (t != null) t.Size = size;
            BodyOf(animal).localScale = Vector3.one * (size * FullScale(animal));
            if (tame || t == null) return true;
            livestock.Remove(t);
            SetTame(animal, null);
            return true;
        }

        /// <summary>방장: 늦게 들어온 사람에게 지금 가축을 하나씩 알린다.</summary>
        public void CollectLivestock(Action<long, float, bool> each)
        {
            foreach (var t in livestock)
                if (Exists(t.Animal) && IdOf(t.Animal) is long id && id != 0) each(id, t.Size, true);
        }

        // ---- ILivestockYard

        public bool CanRelease(ResourceType caught, Vector3 at, out string reason)
        {
            reason = null;
            livestock.RemoveAll(t => !Exists(t.Animal));
            if (!FootAt(at, at.y, out var ground))
            {
                reason = "여기에는 내려놓을 수 없어요";
                return false;
            }
            var pen = ClosedPenAt(ground, true);
            int inside = 0;
            foreach (var t in livestock)
                if (pen != null && pen.Contains(BodyOf(t.Animal).position)) inside++;
            if (inside >= Livestock.PerPen) reason = "한 우리에는 " + Livestock.PerPen + "마리까지만 기를 수 있어요";
            else if (livestock.Count >= Livestock.PerIsland) reason = "섬 전체에서 " + Livestock.PerIsland + "마리까지만 기를 수 있어요";
            return reason == null;
        }

        public bool Release(ResourceType caught, Vector3 at) => !RemoteWildlife && AddLivestock(caught, at, 1) != null;

        public GameObject Figure(ResourceType caught)
        {
            var root = new GameObject(NameOf(caught) + " 모습");
            if (caught == ResourceType.CaughtRabbit)
            {
                root.transform.localScale = hareScale;
                EnsureModel(root.transform, "FieldRabbit");
                foreach (var renderer in root.GetComponentsInChildren<Renderer>()) renderer.sharedMaterial = paint;
                return root;
            }
            var species = caught == ResourceType.CaughtDeer ? PackSpecies.Deer : PackSpecies.Chicken;
            var prefab = PackModels.Prefab(species);
            if (!prefab)
            {
                Destroy(root);
                return null;
            }
            var model = Instantiate(prefab, root.transform, false);
            if (species == PackSpecies.Deer) PackBodies.FaceForward(root.transform, model.transform, PackBodies.Deer);
            root.transform.localScale = Vector3.one * PackModels.Scale(species);
            return root;
        }

        // ---- 세 동물을 똑같이 다루기

        static string NameOf(ResourceType kind) => kind == ResourceType.CaughtDeer ? "사슴" : kind == ResourceType.CaughtRabbit ? "토끼" : "닭";

        static ResourceType KindOf(object animal) =>
            animal is FieldDeer ? ResourceType.CaughtDeer : animal is Hare ? ResourceType.CaughtRabbit : ResourceType.CaughtChicken;

        // 살아서 섬에 있는지.
        static bool Exists(object animal) => BodyOf(animal)
            && !(animal is FieldDeer d ? d.Dead : animal is Hare h ? h.state == HareState.Dead : animal is TreeCritters.Critter c && (c.Dead || c.carried));

        static bool Fleeing(object animal) =>
            animal is FieldDeer d ? d.Fleeing : animal is Hare h ? h.state == HareState.Run || h.state == HareState.Leap : animal is TreeCritters.Critter c && c.fleeing;

        // 놀라지 않고 한가한지(새로 먹으러 나설 수 있는지).
        static bool Calm(object animal) => Exists(animal) && !Fleeing(animal)
            && (animal is FieldDeer d ? !d.Wary : animal is Hare h ? !h.perched && h.scare <= 0 : animal is TreeCritters.Critter c && c.scare <= 0);

        float FullScale(object animal) =>
            animal is FieldDeer ? DeerScale : animal is Hare ? hareScale.x : PackModels.Scale(PackSpecies.Chicken);

        internal static Tamed TameOf(object animal) =>
            animal is FieldDeer d ? d.Tame : animal is Hare h ? h.tame : animal is TreeCritters.Critter c ? c.tame : null;

        static void SetTame(object animal, Tamed tame)
        {
            if (animal is FieldDeer d) d.Tame = tame;
            else if (animal is Hare h) h.tame = tame;
            else if (animal is TreeCritters.Critter c) c.tame = tame;
        }

        static void SetGoal(object animal, Vector3? goal)
        {
            if (animal is FieldDeer d) d.Goal = goal;
            else if (animal is Hare h) h.goal = goal;
            else if (animal is TreeCritters.Critter c) c.snack = goal;
        }

        /// <summary>먹을 것 앞까지 왔는지. 사슴은 몸이 길어 조금 떨어져 서도 주둥이가 닿는다.</summary>
        internal static bool Arrived(object animal, Vector3 goal)
        {
            float reach = animal is FieldDeer ? .9f : .45f;
            return FlatGap(BodyOf(animal).position, goal) < reach * reach;
        }
    }
}
