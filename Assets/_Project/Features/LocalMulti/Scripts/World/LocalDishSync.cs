using System.Collections.Generic;
using Mirror;
using ProjectCE.Core;
using ProjectCE.Features.HostAuthority;
using ProjectCE.Features.Hunting;
using UnityEngine;
using Msg = ProjectCE.Features.LocalMulti.LocalDishMessages;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 들어 옮기는 요리의 동기화(12-31). 연료통(LocalEscapeSync)과 같은 방식으로 방장이 판정한다.
    /// - 들기: 먼저 부탁한 한 사람만 든다. 내려놓기: 들고 있는 사람만. 떠먹기: 놓여 있을 때만, 방장이 받은 순서대로.
    /// - 남이 든 요리는 그 사람 아바타가 두 손으로 받쳐 든 것으로 보인다.
    /// - 든 채로 나가면 방장이 마지막으로 있던 자리에 내려놓는다.
    /// </summary>
    // 남의 손에 맞추는 일은 아바타 자세를 다 만든 뒤(모든 LateUpdate 뒤)에 한다.
    [DefaultExecutionOrder(32000)]
    public sealed class LocalDishSync : MonoBehaviour, IFieldDishNet
    {
        private const float OrphanCheckInterval = 1f;

        public static LocalDishSync Instance { get; private set; }

        private readonly Dictionary<NetworkSurvivor, Animator> _animators = new Dictionary<NetworkSurvivor, Animator>();
        private readonly Dictionary<NetworkSurvivor, float> _nextFind = new Dictionary<NetworkSurvivor, float>();
        // 방장만 씀: 자리별 마지막 위치.
        private readonly Dictionary<int, Vector3> _lastSeen = new Dictionary<int, Vector3>();
        private float _nextOrphanCheck;
        private IslandField _field;

        private IWaterMap Water
        {
            get
            {
                if (_field == null) _field = FindFirstObjectByType<IslandField>();
                return _field != null ? _field.WaterMap : null;
            }
        }

        private void Awake()
        {
            Instance = this;
            FieldDishes.LocalSlot = LocalSession.Slot;
            FieldDishes.Net = this;
            FieldDishes.Restored += OnRestored;
        }

        private void OnDestroy()
        {
            FieldDishes.Restored -= OnRestored;
            if (ReferenceEquals(FieldDishes.Net, this)) FieldDishes.Net = null;
            FieldDishes.LocalSlot = 0;
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (!NetworkServer.active) return;
            foreach (var avatar in NetworkSurvivor.All)
                if (avatar != null) _lastSeen[avatar.Slot] = avatar.transform.position;
            if (Time.unscaledTime < _nextOrphanCheck) return;
            _nextOrphanCheck = Time.unscaledTime + OrphanCheckInterval;
            foreach (var dish in FieldDish.All)
                if (dish.Carried && AvatarOf(dish.CarrierSlot) == null) DropAtLastSeen(dish);
        }

        private void LateUpdate()
        {
            foreach (var dish in FieldDish.All)
            {
                if (!dish.Carried || dish.CarrierSlot == FieldDishes.LocalSlot) continue;
                var avatar = AvatarOf(dish.CarrierSlot);
                if (avatar != null) dish.HoldAt(AnimatorOf(avatar), avatar.transform);
            }
        }

        private static NetworkSurvivor AvatarOf(int slot)
        {
            foreach (var avatar in NetworkSurvivor.All)
                if (avatar != null && avatar.Slot == slot) return avatar;
            return null;
        }

        // 아바타 모델은 접속 뒤에 만들어지므로 못 찾았으면 가끔 다시 찾는다.
        private Animator AnimatorOf(NetworkSurvivor avatar)
        {
            if (_animators.TryGetValue(avatar, out var animator) && animator != null) return animator;
            if (_nextFind.TryGetValue(avatar, out float next) && Time.time < next) return null;
            _nextFind[avatar] = Time.time + 1f;
            return _animators[avatar] = avatar.GetComponentInChildren<Animator>();
        }

        // ---- IFieldDishNet: 내 부탁 → 방장 ----

        public void RequestLift(long dish) => Send(new Msg.DishLift { Dish = dish });

        public void RequestLift(ProcessStation station, int side)
        {
            // 막 피운 불은 아직 번호가 없다(0.2초 안에 붙는다).
            if (station != null && station.NetId != 0) Send(new Msg.DishLift { Kind = (byte)station.Kind, Station = station.NetId, Side = side });
        }

        public void RequestPutDown(long dish, Vector3 ground, float yaw, long deckId) =>
            Send(new Msg.DishPut { Dish = dish, Ground = ground, Yaw = yaw, Deck = deckId });

        public void RequestBowl(long dish) => Send(new Msg.DishEat { Dish = dish });

        private static void Send<T>(T message) where T : struct, NetworkMessage
        {
            if (NetworkClient.isConnected) NetworkClient.Send(message);
        }

        // ---- 방장 ----

        private void DropAtLastSeen(FieldDish dish)
        {
            var at = _lastSeen.TryGetValue(dish.CarrierSlot, out var seen) ? seen : dish.Spot;
            FieldDishes.Apply(dish.Id, dish.Contents, -1, FieldDishes.GroundUnder(at, at, Water), dish.Yaw, 0);
            NetworkServer.SendToReady(StateOf(dish));
        }

        private static Msg.DishState StateOf(FieldDish dish)
        {
            var meal = new List<int>();
            dish.Contents.Write(meal);
            // 뗏목에 실린 것은 뗏목 기준 자리로 보낸다(뗏목은 PC마다 조금 늦게 따라가므로).
            var deck = !dish.Carried && dish.Deck != null && dish.Deck.DeckId != 0 ? dish.Deck : null;
            return new Msg.DishState
            {
                Dish = dish.Id, Meal = meal.ToArray(), Slot = dish.CarrierSlot,
                Ground = deck != null ? deck.Deck.InverseTransformPoint(dish.Spot) : dish.Spot,
                Yaw = deck != null ? dish.Yaw - deck.Deck.eulerAngles.y : dish.Yaw,
                Deck = deck != null ? deck.DeckId : 0,
            };
        }

        /// <summary>방장: 막 들어온 참가자에게 옮긴 요리를 모두 보낸다.</summary>
        public void SendSnapshot(NetworkConnectionToClient conn)
        {
            conn.Send(new Msg.DishClear());
            foreach (var dish in FieldDish.All) conn.Send(StateOf(dish));
        }

        private void OnRestored()
        {
            if (!NetworkServer.active) return;
            NetworkServer.SendToReady(new Msg.DishClear());
            foreach (var dish in FieldDish.All) NetworkServer.SendToReady(StateOf(dish));
        }

        public static void RegisterServerHandlers()
        {
            NetworkServer.ReplaceHandler<Msg.DishLift>(OnServerLift);
            NetworkServer.ReplaceHandler<Msg.DishPut>(OnServerPut);
            NetworkServer.ReplaceHandler<Msg.DishEat>(OnServerEat);
        }

        private static void OnServerLift(NetworkConnectionToClient conn, Msg.DishLift msg)
        {
            if (Instance == null) return;
            int slot = LocalWorldSync.SlotOf(conn);
            if (msg.Dish != 0)
            {
                var dish = FieldDishes.Find(msg.Dish);
                if (dish == null || !HostAuthorityServer.InReach(conn, dish.Spot, ReachRule.Dish, "요리 들기") || !FieldDishes.TryLift(dish, slot)) return;
                NetworkServer.SendToReady(StateOf(dish));
                return;
            }
            var station = ProcessStation.Find((ProcessStation.NetKind)msg.Kind, msg.Station);
            if (station == null || !HostAuthorityServer.InReach(conn, station.Position, ReachRule.Dish, "요리 들기")) return;
            var lifted = FieldDishes.TryLift(station, msg.Side, slot);
            if (lifted == null) return;
            NetworkServer.SendToReady(LocalStationSync.ContentsMessage(station));
            NetworkServer.SendToReady(StateOf(lifted));
        }

        private static void OnServerPut(NetworkConnectionToClient conn, Msg.DishPut msg)
        {
            var dish = FieldDishes.Find(msg.Dish);
            if (Instance == null || dish == null || dish.CarrierSlot != LocalWorldSync.SlotOf(conn)) return;
            var deck = MovingDecks.Find(msg.Deck);
            var world = deck != null ? deck.Deck.TransformPoint(msg.Ground) : msg.Ground;
            // 방금 없어진 뗏목이거나 손이 닿지 않는 곳이면 그 사람 발밑에 놓는다. 거절하면 계속 들고 있게 된다.
            if (msg.Deck != 0 && deck == null || !HostAuthorityServer.AllowFuelCan(conn, world, "요리 내려놓기"))
            {
                Instance.DropAtLastSeen(dish);
                return;
            }
            FieldDishes.Apply(dish.Id, dish.Contents, -1, msg.Ground, msg.Yaw, msg.Deck);
            NetworkServer.SendToReady(StateOf(dish));
        }

        private static void OnServerEat(NetworkConnectionToClient conn, Msg.DishEat msg)
        {
            StewBowl bowl = default;
            var dish = FieldDishes.Find(msg.Dish);
            bool ok = dish != null && HostAuthorityServer.InReach(conn, dish.Spot, ReachRule.Dish, "요리 떠먹기") && FieldDishes.TakeBowl(dish, out bowl);
            if (ok) HostAuthorityServer.AteStew(conn, bowl.Hunger, bowl.Thirst, bowl.Heal);
            conn.Send(new LocalStationMessages.MealServed
            {
                Ok = ok, Name = bowl.Name, Hunger = bowl.Hunger, Thirst = bowl.Thirst, Heal = bowl.Heal, PoisonBerry = bowl.PoisonBerry,
            });
            if (ok) NetworkServer.SendToReady(FieldDishes.Find(msg.Dish) is FieldDish left ? StateOf(left) : new Msg.DishState { Dish = msg.Dish, Slot = -1 });
        }

        // ---- 참가자 ----

        public static void RegisterClientHandlers()
        {
            // 방장 화면은 판정하면서 이미 바뀌었다.
            NetworkClient.ReplaceHandler<Msg.DishState>(msg =>
            {
                if (!NetworkServer.active && Instance != null) FieldDishes.Apply(msg.Dish, Meal.Read(msg.Meal), msg.Slot, msg.Ground, msg.Yaw, msg.Deck);
            });
            NetworkClient.ReplaceHandler<Msg.DishClear>(msg =>
            {
                if (!NetworkServer.active && Instance != null) FieldDishes.Clear();
            });
        }
    }
}
