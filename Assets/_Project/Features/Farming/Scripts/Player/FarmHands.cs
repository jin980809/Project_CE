using System;
using ProjectCE.Core;
using ProjectCE.Features.Inventory;
using ProjectCE.Shared.UI;
using UnityEngine;

namespace ProjectCE.Features.Farming
{
    /// <summary>
    /// 농사·목축에서 손으로 하는 일(12-29).
    /// - 들고 좌클릭: 씨앗 심기, 물 주기, 잡은 동물 내려놓기.
    /// - E: 거두기, 들작물 캐기, 손에 든 작물·열매를 먹이통에 넣기, 가축 안아 들기.
    /// 앞의 밭이 얼마나 자랐고 말랐는지도 보여 준다. Quickbar가 붙인다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FarmHands : MonoBehaviour, IHeldItemUse
    {
        private const float PlotReach = 1.9f, FacilityReach = 1.4f, AnimalReach = 1.8f;
        // 밭 위에 서 있으면 방향과 상관없이 그 밭을 고른다(m).
        private const float Underfoot = .6f;
        private const float HintHeight = .72f;

        private readonly InteractOffer _cropOffer = new InteractOffer(InteractKind.Bush), _facilityOffer = new InteractOffer(InteractKind.Facility, true),
            _animalOffer = new InteractOffer(InteractKind.Bush);
        private Quickbar _quickbar;
        private IResourceStore _store;
        private IGatherWorker _worker;
        private string _label, _status;
        private Vector3 _labelAt;
        // 동작을 트는 중이라 손이 닿기를 기다리는 일. 그때 아이템을 쓰고 효과를 준다.
        private FarmRequest _pending;
        private float _doAt = -1;

        /// <summary>내 생존자의 가방. 방장이 거절한 일의 아이템을 돌려받을 때 쓴다.</summary>
        public static IResourceStore Mine { get; private set; }

        private void Awake()
        {
            _quickbar = GetComponent<Quickbar>();
            _store = GetComponent<IResourceStore>();
        }

        private void OnEnable() => Mine = _store;

        private void OnDisable()
        {
            if (Mine == _store) Mine = null;
            _doAt = -1;
            _label = _status = null;
        }

        private void Update()
        {
            if (_worker == null) _worker = GetComponent<IGatherWorker>();
            _label = _status = null;
            if (_doAt >= 0)
            {
                // 손이 닿기 전에 쓰러지면 하지 않은 것이다. 아직 아무것도 쓰지 않았다.
                if (_worker is ICraftWorker { IsDown: true }) _doAt = -1;
                else if (Time.time >= _doAt)
                {
                    _doAt = -1;
                    FarmField.Ask(_pending, _store);
                }
                return;
            }
            if (!Free()) return;
            var target = Nearest(Anything);
            if (target != null)
            {
                string label = ActionFor(target, out var action);
                if (label == null) _status = StatusOf(target);
                else if (Offer(target.Kind is FarmKind.Plot or FarmKind.WildCrop ? _cropOffer : _facilityOffer, target.Position, .5f, label, action)) return;
            }
            var yard = Livestock.Yard;
            var animal = yard?.About(transform.position, AnimalReach, out _status) is Transform near && InteractFacing.Faces(transform.position, near.position) ? near : null;
            if (animal == null)
            {
                _status = target != null && ActionFor(target, out _) == null ? StatusOf(target) : null;
                return;
            }
            if (yard.Find(animal.position, .1f, true, out var kind) == null) return;
            Offer(_animalOffer, animal.position, .7f, ResourceTypeNames.Korean(kind).Replace("잡은 ", "") + " 안아 들기", new FarmRequest { Op = FarmOp.Lift, Position = animal.position });
        }

        // 이 E를 후보로 내고, 골라졌으면 안내를 띄우고 눌렀을 때 한다. 골라지지 않았으면 false.
        private bool Offer(InteractOffer offer, Vector3 at, float height, string label, FarmRequest action)
        {
            offer.Show(at);
            if (!offer.Wins) return false;
            _label = label;
            _labelAt = at + Vector3.up * height;
            if (!GameKeys.Pressed(GameAction.Interact)) return true;
            Perform(action, at);
            return true;
        }

        // 동작을 틀고, 손이 닿을 때 한다. 지금 할 수 없는 일이면 동작 없이 까닭만 알린다.
        private void Perform(FarmRequest request, Vector3 at)
        {
            if (FarmField.Problem(request) is string reason)
            {
                GameNotice.Post(reason);
                return;
            }
            FarmMotion? motion = request.Op switch
            {
                FarmOp.Plant => FarmMotion.Plant,
                FarmOp.Water => FarmMotion.Water,
                FarmOp.Harvest => FarmMotion.Harvest,
                FarmOp.Feed => FarmMotion.Feed,
                FarmOp.Release => FarmMotion.Release,
                _ => null,
            };
            if (_worker == null || !motion.HasValue)
            {
                _worker?.PlayPickup(at);
                FarmField.Ask(request, _store);
                return;
            }
            _pending = request;
            _doAt = Time.time + _worker.PlayFarm(motion.Value, at);
        }

        private bool Free() => _doAt < 0 && !PlayerFocus.CursorWanted && !PlayerFocus.HandsFull && !PlayerFocus.InteractTaken
            && (_worker == null || !_worker.IsBusy);

        private string ActionFor(FarmThing thing, out FarmRequest action)
        {
            action = new FarmRequest { Id = thing.Id, Position = thing.Position };
            var feed = _quickbar != null && _quickbar.TryGetHeld(out var held) && Crops.IsFeed(held) ? held : (ResourceType?)null;
            switch (thing.Kind)
            {
                case FarmKind.Plot when thing.Ripe:
                    action.Op = FarmOp.Harvest;
                    return ResourceTypeNames.Korean(thing.State.Item.Value) + " 거두기";
                case FarmKind.WildCrop:
                    action.Op = FarmOp.Harvest;
                    return ResourceTypeNames.Korean(thing.State.Item.Value) + " 캐기";
                case FarmKind.Trough when feed.HasValue && thing.State.Count < FarmField.TroughSpace:
                    action.Op = FarmOp.Feed;
                    action.Item = feed.Value;
                    return ResourceTypeNames.Korean(feed.Value) + " 넣기 (" + thing.State.Count + "/" + FarmField.TroughSpace + ")";
                default: return null;
            }
        }

        private static string StatusOf(FarmThing thing)
        {
            switch (thing.Kind)
            {
                case FarmKind.Plot:
                    if (!thing.State.Item.HasValue) return thing.Wet ? "촉촉한 밭  ·  씨앗을 들고 심으세요" : "빈 밭  ·  씨앗을 들고 심으세요";
                    string grown = ResourceTypeNames.Korean(thing.State.Item.Value) + " " + Mathf.FloorToInt(thing.Grown * 100) + "%";
                    return grown + (thing.Wet ? "  ·  자라는 중" : "  ·  땅이 말라 멈췄어요. 물을 주세요");
                case FarmKind.Trough:
                    return "먹이통 " + thing.State.Count + "/" + FarmField.TroughSpace + (thing.State.Count == 0 ? "  ·  작물이나 열매를 들고 넣으세요" : "");
                default: return null;
            }
        }

        private FarmThing Nearest(Predicate<FarmThing> fits)
        {
            var from = transform.position;
            FarmThing best = null;
            var pick = new InteractPick();
            foreach (var thing in FarmThing.All)
            {
                bool facility = thing.Kind == FarmKind.Trough;
                if (Mathf.Abs(thing.Position.y - from.y) > 1.5f) continue;
                float gap = facility ? thing.Facility.DistanceTo(from) : FarmField.Flat(thing.Position, from);
                if (gap > (facility ? FacilityReach : PlotReach) || !fits(thing)) continue;
                bool under = !facility && gap < Underfoot;
                if (!under && !InteractFacing.Faces(from, thing.Position)) continue;
                if (pick.Take(under ? 0 : InteractFacing.AngleTo(thing.Position), gap)) best = thing;
            }
            return best;
        }

        // ---- 들고 좌클릭

        public bool CanUseHeld(ResourceType type, out string hint)
        {
            hint = null;
            if (_doAt >= 0 || _worker != null && _worker.IsBusy || PlayerFocus.HandsFull || PlayerFocus.Swimming) return false;
            if (Crops.IsCaughtAnimal(type)) hint = Livestock.Yard != null && Livestock.Yard.InPen(TerrainDig.FrontOf(transform))
                ? "[좌클릭] 우리 안에 풀어 주기" : "[좌클릭] 내려놓기  ·  하루 안에 목책으로 막지 않으면 야생으로 돌아가요";
            else if (Crops.IsSeed(type)) hint = Nearest(EmptyPlot) != null ? "[좌클릭] 심기" : null;
            else if (Crops.WatersCrops(type)) hint = Nearest(ThirstyPlot) != null ? "[좌클릭] 밭에 물 주기" : null;
            return hint != null;
        }

        public bool UseHeld(ResourceType type)
        {
            if (!CanUseHeld(type, out _)) return false;
            var request = new FarmRequest { Item = type };
            if (Crops.IsCaughtAnimal(type))
            {
                request.Op = FarmOp.Release;
                request.Position = TerrainDig.FrontOf(transform);
            }
            else
            {
                bool seed = Crops.IsSeed(type);
                var plot = Nearest(seed ? EmptyPlot : ThirstyPlot);
                request.Op = seed ? FarmOp.Plant : FarmOp.Water;
                request.Id = plot.Id;
                request.Position = plot.Position;
            }
            Perform(request, request.Position);
            // 안 됐어도 이 클릭은 쓴 것이다. 안 그러면 물을 주려다 마시게 된다.
            return true;
        }

        private static readonly Predicate<FarmThing> Anything = _ => true;
        private static readonly Predicate<FarmThing> EmptyPlot = thing => thing.Kind == FarmKind.Plot && !thing.State.Item.HasValue;
        private static readonly Predicate<FarmThing> ThirstyPlot = thing => thing.Kind == FarmKind.Plot && !thing.Ripe && !FarmField.StillSoaked(thing);

        private void OnGUI()
        {
            if (GameUi.Covered || Event.current.type != EventType.Repaint) return;
            if (_label != null) GameUi.WorldKey(_labelAt, "E", false, _label);
            if (_status != null) GameUi.HintPrompt("farm", new Vector2(Screen.width * .5f, Screen.height * HintHeight), _status);
        }
    }
}
