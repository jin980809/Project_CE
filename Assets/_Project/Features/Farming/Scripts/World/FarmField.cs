using System;
using System.Collections.Generic;
using ProjectCE.Core;
using ProjectCE.Features.Inventory;
using ProjectCE.Shared.UI;
using UnityEngine;
using Random = UnityEngine.Random;

namespace ProjectCE.Features.Farming
{
    /// <summary>
    /// 농사·목축 물건을 놓고 바꾸는 규칙(12-29). 방장(혼자) PC만 바꾸고, 바뀐 상태를 <see cref="Changed"/>·<see cref="Removed"/>로 알린다.
    /// 참가자는 아이템을 먼저 뺀 뒤 <see cref="RemoteGate"/>로 부탁하고, 거절되면 <see cref="Refund"/>로 돌려받는다.
    /// 거둔 것은 모두 바닥에 떨어뜨려 줍게 한다. 줍기는 이미 방장이 판정하므로 가방 장부를 따로 맞추지 않아도 된다.
    /// </summary>
    public static partial class FarmField
    {
        /// <summary>섬 전체에 둘 수 있는 밭·먹이통 수(너무 많아 느려지지 않게).</summary>
        public const int MaxPlots = 60, MaxTroughs = 6;
        /// <summary>올가미가 닿는 거리(m). 사슴이 놀라 달아나는 거리(12m)보다 조금 멀다.</summary>
        public const float LassoReach = 14f;
        // 부탁한 자리에서 그사이 움직인 동물을 찾는 거리(m).
        private const float AnimalSlack = 4f;
        /// <summary>먹이통 하나에 들어가는 먹이 수.</summary>
        public const int TroughSpace = 10;
        /// <summary>밭 한 칸의 크기(m). 밭은 이 격자에 맞춰 놓여 줄이 맞는다.</summary>
        public const float PlotSize = 1f;
        // 이보다 오래 젖어 있을 밭에는 또 물을 줄 수 없다(일).
        private const float StillWet = .5f;

        private static long _nextId;
        // 방장: 먹이통마다 넣은 먹이(먼저 넣은 것부터 먹는다). 회수하면 남은 것을 돌려준다.
        private static readonly Dictionary<long, List<ResourceType>> Feeds = new Dictionary<long, List<ResourceType>>();

        /// <summary>참가자: 방장에게 부탁을 보낸다. 혼자·방장이면 null.</summary>
        public static Action<FarmRequest> RemoteGate { get; set; }

        /// <summary>방장(혼자): 새로 생겼거나 상태가 바뀌었다.</summary>
        public static event Action<FarmState> Changed;
        public static event Action<long> Removed;
        /// <summary>방장: 내가 효과(흙 튐·물방울 등)가 보이는 일을 했다. 다른 사람 화면에도 보이라고 알린다.</summary>
        public static event Action<FarmOp, Vector3> Worked;

        public static bool IsHost => RemoteGate == null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            RemoteGate = null;
            Changed = null;
            Removed = null;
            Worked = null;
            _nextId = 0;
            Feeds.Clear();
        }

        /// <summary>
        /// 내가 하려는 일. 쓸 아이템을 가방에서 빼고 처리하거나 방장에게 부탁한다. paid: 이미 뺐다(시설 놓기).
        /// </summary>
        public static bool Ask(FarmRequest request, IResourceStore store, bool paid = false)
        {
            string reason = Problem(request);
            if (reason == null && request.Spends && !paid && (store == null || !store.TrySpend(new[] { new ResourceCost(request.Item, 1) }, null)))
                return false;
            if (reason != null)
            {
                if (paid) Give(store, request.Item);
                GameNotice.Post(reason);
                return false;
            }
            if (request.Op == FarmOp.Water) Give(store, WaterVessels.Empty(request.Item));
            if (RemoteGate != null) RemoteGate(request);
            else if (Do(request) is string failed)
            {
                Refund(request, store, failed);
                return false;
            }
            FarmModels.Effect(request);
            if (IsHost && FarmModels.HasEffect(request.Op)) Worked?.Invoke(request.Op, request.Position);
            return true;
        }

        /// <summary>다른 사람이 한 일의 효과를 보인다.</summary>
        public static void ShowEffect(FarmOp op, Vector3 at) => FarmModels.Effect(new FarmRequest { Op = op, Position = at });

        public static bool HasEffect(FarmOp op) => FarmModels.HasEffect(op);

        /// <summary>방장이 거절했다: 먼저 뺀 아이템을 돌려받는다.</summary>
        public static void Refund(FarmRequest request, IResourceStore store, string reason)
        {
            if (!string.IsNullOrEmpty(reason)) GameNotice.Post(reason);
            if (!request.Spends) return;
            // 물은 빈 그릇을 이미 받았으므로 그릇과 맞바꾼다. 그사이 그릇을 다른 데 썼으면 물도 돌려주지 않는다.
            if (request.Op == FarmOp.Water && (store == null || !store.TrySpend(new[] { new ResourceCost(WaterVessels.Empty(request.Item), 1) }, null))) return;
            Give(store, request.Item);
        }

        private static void Give(IResourceStore store, ResourceType type)
        {
            if (store != null && store.Add(type, 1) > 0) return;
            var body = InteractFacing.Body;
            if (body != null) GroundItem.Spawn(type, 1, body.position + Vector3.up, Vector3.up * 2);
        }

        /// <summary>지금 할 수 없는 까닭. 할 수 있으면 null. 참가자 화면과 방장이 같은 것을 본다.</summary>
        public static string Problem(FarmRequest request)
        {
            const string Gone = "그사이 사라졌어요";
            var thing = request.Id != 0 ? FarmThing.Find(request.Id) : null;
            switch (request.Op)
            {
                case FarmOp.Till: return TillProblem(request.Position);
                case FarmOp.Untill:
                    if (thing == null || thing.Kind != FarmKind.Plot) return Gone;
                    return thing.Ripe ? "다 자란 작물을 먼저 거두세요" : null;
                case FarmOp.PlaceTrough: return PlacingProblem(request.Position);
                case FarmOp.Plant:
                    if (thing == null || thing.Kind != FarmKind.Plot || !Crops.IsSeed(request.Item)) return Gone;
                    return thing.State.Item.HasValue ? "이미 심은 밭이에요" : null;
                case FarmOp.Water:
                    if (thing == null || thing.Kind != FarmKind.Plot) return Gone;
                    if (!Crops.WatersCrops(request.Item)) return "소금기가 있는 물은 밭에 줄 수 없어요";
                    return StillSoaked(thing) ? "아직 땅이 촉촉해요" : null;
                case FarmOp.Harvest:
                    return thing == null || thing.Kind is not (FarmKind.Plot or FarmKind.WildCrop) ? Gone : thing.Ripe ? null : "아직 다 자라지 않았어요";
                case FarmOp.Feed:
                    if (thing == null || thing.Kind != FarmKind.Trough || !Crops.IsFeed(request.Item)) return Gone;
                    return thing.State.Count >= TroughSpace ? "먹이통이 가득 찼어요" : null;
                case FarmOp.Catch:
                    return Livestock.Yard?.Find(request.Position, AnimalSlack, false, out _) != null ? null : "동물을 놓쳤어요";
                case FarmOp.Lift:
                    return Livestock.Yard?.Find(request.Position, AnimalSlack, true, out _) != null ? null : Gone;
                case FarmOp.Release:
                    if (Livestock.Yard == null || !Crops.IsCaughtAnimal(request.Item)) return "여기에는 풀어 줄 수 없어요";
                    return Livestock.Yard.CanRelease(request.Item, request.Position, out var why) ? null : why;
                default: return Gone;
            }
        }

        public static bool StillSoaked(FarmThing plot) => plot.State.WetUntil - Livestock.WorldDays > StillWet;

        /// <summary>방장(혼자): 일을 한다. 못 하면 까닭, 했으면 null.</summary>
        public static string Do(FarmRequest request)
        {
            string reason = Problem(request);
            if (reason != null) return reason;
            float now = Livestock.WorldDays;
            var thing = request.Id != 0 ? FarmThing.Find(request.Id) : null;
            var state = thing != null ? thing.State : default;
            switch (request.Op)
            {
                case FarmOp.Till:
                    var at = Snap(request.Position);
                    if (!GroundUnder(at, out var hit)) return "여기는 밭을 갈 수 없어요";
                    Add(FarmKind.Plot, hit.point, 0, null);
                    break;
                case FarmOp.PlaceTrough:
                    Add(FarmKind.Trough, request.Position, request.Yaw, null);
                    break;
                case FarmOp.Untill:
                    // 자라던 것은 씨앗 하나로 돌려준다.
                    if (state.Item.HasValue) Drop(Crops.SeedOf(state.Item.Value), 1, state.Position);
                    Remove(thing);
                    break;
                case FarmOp.Plant:
                    state.Item = Crops.CropOf(request.Item);
                    state.Grown = 0;
                    state.Since = now;
                    Update(thing, state);
                    break;
                case FarmOp.Water:
                    state.Settle(now);
                    state.WetUntil = now + 1;
                    state.Pure = WaterVessels.Water(request.Item) == ResourceType.PureWater;
                    Update(thing, state);
                    break;
                case FarmOp.Harvest:
                    var crop = state.Item.Value;
                    Drop(crop, thing.Kind == FarmKind.Plot ? Random.Range(2, 4) : 1, state.Position);
                    Drop(Crops.SeedOf(crop), Random.Range(1, 3), state.Position);
                    if (thing.Kind == FarmKind.WildCrop) Remove(thing);
                    else ClearCrop(thing);
                    break;
                case FarmOp.Feed:
                    FeedOf(state.Id).Add(request.Item);
                    state.Count++;
                    Update(thing, state);
                    break;
                case FarmOp.Catch:
                case FarmOp.Lift:
                    if (!Livestock.Yard.Take(request.Position, AnimalSlack, request.Op == FarmOp.Lift, out var caught, out var spot)) return "동물을 놓쳤어요";
                    GroundItem.Spawn(caught, 1, spot + Vector3.up * .35f, Vector3.up * 1.5f);
                    break;
                case FarmOp.Release:
                    if (!Livestock.Yard.Release(request.Item, request.Position)) return "동물을 내려놓을 자리가 좁아요";
                    break;
            }
            return null;
        }

        // ---- 동물이 하는 일(사냥 쪽 방장이 부른다)

        /// <summary>동물이 밭작물을 다 먹었다. 밭은 남는다.</summary>
        public static void Eaten(FarmThing plot)
        {
            if (IsHost && plot != null && plot.State.Item.HasValue) ClearCrop(plot);
        }

        /// <summary>가축이 먹이통에서 먹이 하나를 먹었다.</summary>
        public static bool EatFeed(FarmThing trough)
        {
            if (!IsHost || trough == null || trough.State.Count <= 0) return false;
            var feed = FeedOf(trough.Id);
            if (feed.Count > 0) feed.RemoveAt(0);
            var state = trough.State;
            state.Count--;
            Update(trough, state);
            return true;
        }

        // ---- 놓기·치우기

        /// <summary>가까운 격자 가운데(높이는 그대로).</summary>
        public static Vector3 Snap(Vector3 at) => new Vector3(Mathf.Round(at.x / PlotSize) * PlotSize, at.y, Mathf.Round(at.z / PlotSize) * PlotSize);

        internal static bool GroundUnder(Vector3 at, out RaycastHit hit) =>
            Physics.Raycast(at + Vector3.up * 2f, Vector3.down, out hit, 5f, 1 << WorldLayers.Ground, QueryTriggerInteraction.Ignore);

        /// <summary>at이 든 칸에 밭을 갈 수 없는 까닭. 갈 수 있으면 null.</summary>
        public static string TillProblem(Vector3 at)
        {
            at = Snap(at);
            if (Count(FarmKind.Plot) >= MaxPlots) return "섬에 밭은 " + MaxPlots + "칸까지만 만들 수 있어요";
            if (!GroundUnder(at, out var hit)) return "여기는 밭을 갈 수 없어요";
            if (hit.normal.y < .92f) return "땅이 너무 비탈졌어요";
            foreach (var thing in FarmThing.All)
                if (Flat(thing.Position, hit.point) < (thing.Kind == FarmKind.Plot ? PlotSize * .5f : .9f))
                    return thing.Kind == FarmKind.Plot ? "이미 간 밭이에요" : thing.Kind == FarmKind.WildCrop ? "작물을 먼저 캐 주세요" : "다른 물건이 있어요";
            var digger = TerrainDig.Current;
            if (digger != null && !digger.CanFarm(hit.point, out var why)) return why;
            // 바닥 바로 위만 본다. 지붕이나 나뭇가지 아래에서는 갈 수 있다.
            int mask = 1 | (1 << WorldLayers.Obstacle);
            foreach (var c in Physics.OverlapBox(hit.point + Vector3.up * .35f, new Vector3(.4f, .2f, .4f), Quaternion.identity, mask, QueryTriggerInteraction.Ignore))
                if ((1 << c.gameObject.layer & 1 << WorldLayers.Obstacle) != 0 || Shelter.IsBuilt(c)) return "다른 물체가 있어요";
            return null;
        }

        /// <summary>at이 든 칸의 밭. 없으면 null.</summary>
        public static FarmThing PlotAt(Vector3 at)
        {
            at = Snap(at);
            foreach (var thing in FarmThing.All)
                if (thing.Kind == FarmKind.Plot && Flat(thing.Position, at) < PlotSize * .5f && Mathf.Abs(thing.Position.y - at.y) < 2f) return thing;
            return null;
        }

        /// <summary>먹이통을 더 놓을 수 없는 까닭. 놓을 수 있으면 null.</summary>
        public static string PlacingProblem(Vector3 at)
        {
            if (Count(FarmKind.Trough) >= MaxTroughs) return "섬에 먹이통은 " + MaxTroughs + "개까지만 놓을 수 있어요";
            foreach (var thing in FarmThing.All)
                if (thing.Kind is FarmKind.Plot or FarmKind.WildCrop && Flat(thing.Position, at) < 1.1f) return "밭과 겹쳐요";
            return null;
        }

        public static int Count(FarmKind kind)
        {
            int count = 0;
            foreach (var thing in FarmThing.All)
                if (thing.Kind == kind) count++;
            return count;
        }

        /// <summary>방장(혼자): 새로 놓는다.</summary>
        internal static FarmThing Add(FarmKind kind, Vector3 position, float yaw, ResourceType? item)
        {
            var state = new FarmState { Id = ++_nextId, Kind = kind, Position = position, Yaw = yaw, Item = item, Since = Livestock.WorldDays };
            var thing = Show(state);
            Changed?.Invoke(state);
            return thing;
        }

        internal static void Update(FarmThing thing, FarmState state)
        {
            thing.Apply(state);
            Changed?.Invoke(state);
        }

        internal static void Remove(FarmThing thing)
        {
            Feeds.Remove(thing.Id);
            Hide(thing);
            Removed?.Invoke(thing.Id);
        }

        private static void ClearCrop(FarmThing plot)
        {
            var state = plot.State;
            state.Item = null;
            state.Grown = 0;
            Update(plot, state);
        }

        // 부순 짐승(대머리 멧돼지 등)도 이 길로 온다. 그때는 돌려준 것을 부른 쪽이 버린다.
        internal static IReadOnlyList<ResourceCost> Demolish(FarmThing thing)
        {
            var parts = new List<ResourceCost> { new ResourceCost(ResourceType.TroughKit, 1) };
            foreach (var feed in FeedOf(thing.Id)) parts.Add(new ResourceCost(feed, 1));
            Remove(thing);
            return Salvage.Breakdown(parts);
        }

        /// <summary>참가자: 방장이 알려 온 상태를 그대로 보인다. 방장도 새것을 놓을 때 쓴다.</summary>
        public static FarmThing Show(FarmState state)
        {
            var thing = FarmThing.Find(state.Id);
            if (thing != null)
            {
                thing.Apply(state);
                return thing;
            }
            if (state.Kind == FarmKind.Plot) TerrainDig.Current?.TrimGrass(state.Position, PlotSize * .5f);
            return FarmThing.Create(state);
        }

        /// <summary>참가자: 방장이 치웠다고 알려 왔다.</summary>
        public static void Hide(long id)
        {
            var thing = FarmThing.Find(id);
            if (thing != null) Hide(thing);
        }

        private static void Hide(FarmThing thing)
        {
            if (thing.Kind == FarmKind.Plot) TerrainDig.Current?.RestoreGrass(thing.Position, PlotSize * .5f);
            // Destroy는 프레임 끝에 일어나므로, 같은 프레임에 또 찾지 않게 먼저 끈다.
            thing.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(thing.gameObject);
        }

        private static List<ResourceType> FeedOf(long id)
        {
            if (!Feeds.TryGetValue(id, out var list)) Feeds[id] = list = new List<ResourceType>();
            return list;
        }

        private static void Drop(ResourceType type, int amount, Vector3 at)
        {
            for (int i = 0; i < amount; i++)
            {
                var side = Random.insideUnitCircle * .9f;
                GroundItem.Spawn(type, 1, at + Vector3.up * .35f, new Vector3(side.x, 2.2f, side.y));
            }
        }

        internal static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;
    }
}
