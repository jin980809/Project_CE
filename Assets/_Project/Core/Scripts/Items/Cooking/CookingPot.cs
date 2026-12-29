using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 모닥불에 단 냄비(GDD 5-2 냄비 요리, 12-28). 물·재료·소금을 넣고 끓여, 다 되면 한 그릇씩 떠먹는다.
    /// 냄비는 아이템이 아니라 모닥불에 붙은 상태다(<see cref="ProcessStation.Pot"/>). 시간은 불이 붙어 있는 동안만 흐른다.
    /// 모닥불 창에서 고른 물·재료·소금을 한 번에 넣고, 물과 재료가 모두 들어가면 저절로 끓기 시작한다. 끓는 중에도 빈 칸만큼 더 넣을 수 있고, 재료를 더 넣으면 처음부터 다시 끓는다.
    /// 물은 붓는 순간 그릇을 돌려받으므로 도로 꺼낼 수 없고, 재료는 끓기 전에 비우면 돌려받는다.
    /// 프라이팬(12-29)도 같은 자리에 올린다. 물 칸을 쓰지 않고, 재료와 소금이 대표 요리 조합을 이루면 굽기 시작한다(<see cref="Tool"/>).
    /// 멀티: 방장만 아래 동작을 하고, 참가자는 <see cref="State"/>를 받아 <see cref="Apply"/>한다. 저장도 같은 값을 담는다.
    /// </summary>
    public sealed class CookingPot
    {
        /// <summary>칸: 0 물, 1~3 재료, 4 소금.</summary>
        public const int WaterSlot = 0, FirstIngredient = 1, Ingredients = 3, SaltSlot = 4, SlotCount = 5;

        /// <summary>냄비에 하는 일. 멀티에서 번호로 보내므로 순서를 바꾸지 않는다.</summary>
        public enum Act : byte { Install, Put, Eat, Dump, Remove, SetAside, Rehang }

        public enum Phase { None, Filling, Cooking, Done }

        /// <summary>냄비 상태 그대로(동기화·저장). Items는 칸마다 아이템 번호, 빈 칸은 -1.</summary>
        public struct State
        {
            public bool Installed;
            /// <summary>불 옆에 내려놓았으면 그 쪽(0~7), 아니면 -1.</summary>
            public int Side;
            public int[] Items;
            public float Elapsed;
            public int Left;
            /// <summary>올린 것의 종류(돌 냄비·양철 냄비·프라이팬).</summary>
            public ResourceType Kind;
        }

        private readonly ResourceType?[] _items = new ResourceType?[SlotCount];
        private readonly List<ResourceType> _ingredients = new List<ResourceType>(Ingredients);
        private bool _installed;
        public const int Sides = 8;
        private int _side = -1;
        private float _elapsed;
        private bool Started => Pan ? Dish != null : _items[WaterSlot].HasValue && _ingredients.Count > 0;
        private float CookSeconds => StewRules.CookSeconds(Tool);

        /// <summary>내용이 바뀌었다(시간이 흐르는 것은 알리지 않음).</summary>
        public event Action Changed;

        /// <summary>단 냄비의 종류. 내리거나 챙기면 이것으로 돌려받는다.</summary>
        public ResourceType Kind { get; private set; } = ResourceType.StonePot;
        public bool Pan => Kind == ResourceType.FryingPan;
        public SignatureDishes.Tool Tool => Pan ? SignatureDishes.Tool.Pan : SignatureDishes.Tool.Pot;
        /// <summary>지금 든 재료로 되는 대표 요리. 아니면 null.</summary>
        public SignatureDishes.Dish Dish { get; private set; }

        /// <summary>안내 글에 쓰는 이름과 조사: Word("를", "을") → "냄비를", "프라이팬을".</summary>
        public string Word(string pot = "", string pan = "") => Word(Kind, pot, pan);

        public static string Word(ResourceType kind, string pot, string pan) =>
            kind == ResourceType.FryingPan ? SignatureDishes.ToolName(SignatureDishes.Tool.Pan) + pan : SignatureDishes.ToolName(SignatureDishes.Tool.Pot) + pot;

        /// <summary>불 위에 걸려 있는지.</summary>
        public bool Installed => _installed;
        /// <summary>불 옆 땅에 내려놓았는지(다 된 요리나 빈 냄비). 그동안 불에는 다시 구울 수 있다.</summary>
        public bool Aside => _side >= 0;
        /// <summary>내려놓은 쪽: 북쪽(z)에서 오른쪽으로 45도씩 0~7. 안 내려놓았으면 -1.</summary>
        public int Side => _side;
        /// <summary>남은 그릇 수(끓이는 중에는 나올 그릇 수).</summary>
        public int Left { get; private set; }
        public int Bowls => StewRules.Bowls(_ingredients.Count, Tool);
        public Phase Now => !_installed && !Aside ? Phase.None : !Started ? Phase.Filling : _elapsed < CookSeconds ? Phase.Cooking : Phase.Done;
        public float Progress => Started ? Mathf.Clamp01(_elapsed / CookSeconds) : 0f;
        public string Name => StewRules.Name(_ingredients, Dish);
        public float Heal => StewRules.Heal(Dish);
        public bool HasPoisonBerry => _ingredients.Contains(ResourceType.PoisonBerry);

        public ResourceType? Item(int slot) => _items[slot];

        /// <summary>무엇이든 들어 있는지(비울 것이 있는지).</summary>
        public bool HasContents
        {
            get
            {
                foreach (var item in _items)
                    if (item.HasValue) return true;
                return false;
            }
        }

        public void Tick(float dt)
        {
            if (Now != Phase.Cooking) return;
            _elapsed += dt;
            if (Now == Phase.Done) Changed?.Invoke();
        }

        public bool Install(ResourceType kind)
        {
            // 옆에 내려놓은 냄비가 있으면 그것부터 치운다(모닥불 하나에 냄비 하나).
            if (_installed || Aside || !ResourceTypeNames.IsPot(kind)) return false;
            _installed = true;
            Kind = kind;
            Changed?.Invoke();
            return true;
        }

        /// <summary>다 된 냄비를 불 옆 side 쪽에 내려놓는다.</summary>
        public bool SetAside(int side)
        {
            if (!_installed || Now != Phase.Done || side < 0 || side >= Sides) return false;
            _installed = false;
            _side = side;
            Changed?.Invoke();
            return true;
        }

        /// <summary>옆에 둔 빈 냄비를 다시 건다.</summary>
        public bool Rehang()
        {
            if (!Aside || HasContents) return false;
            _side = -1;
            _installed = true;
            Changed?.Invoke();
            return true;
        }

        /// <summary>빈 냄비를 챙긴다(<see cref="Kind"/>로 돌려받음). 무엇이 들어 있으면 챙기지 못한다.</summary>
        public bool Remove()
        {
            if (!_installed && !Aside || HasContents) return false;
            _installed = false;
            _side = -1;
            Changed?.Invoke();
            return true;
        }

        /// <summary>냄비에 넣을 수 있는 종류인지(빈 칸이 있는지는 <see cref="SlotFor"/>). 물은 프라이팬에는 못 넣는다.</summary>
        public static bool Accepts(ResourceType type) => type == ResourceType.Salt || StewRules.IsWater(type) || StewRules.IsIngredient(type);

        /// <summary>type이 들어갈 빈 칸. 없으면 -1.</summary>
        public int SlotFor(ResourceType type)
        {
            if (!_installed || Now != Phase.Filling && Now != Phase.Cooking) return -1;
            if (type == ResourceType.Salt) return _items[SaltSlot].HasValue ? -1 : SaltSlot;
            if (StewRules.IsWater(type)) return Pan || _items[WaterSlot].HasValue ? -1 : WaterSlot;
            // 굽는 중인 요리에 다른 재료를 섞으면 요리가 아니게 되므로 받지 않는다.
            if (StewRules.IsIngredient(type) && !(Pan && Started && !KeepsDish(type)))
                for (int i = FirstIngredient; i < FirstIngredient + Ingredients; i++)
                    if (!_items[i].HasValue) return i;
            return -1;
        }

        // 하나 더 넣어도 같은 프라이팬 요리인지.
        private bool KeepsDish(ResourceType more)
        {
            foreach (var need in Dish.Needs)
                if (SignatureDishes.Counts(more, need.Type)) return true;
            return false;
        }

        /// <summary>하나 넣는다. vessel은 물을 붓고 남은 빈 그릇(넣은 사람이 돌려받음), 물이 아니면 null.</summary>
        public bool Put(ResourceType type, out ResourceType? vessel)
        {
            vessel = null;
            int slot = SlotFor(type);
            if (slot < 0) return false;
            _items[slot] = type;
            if (slot == WaterSlot) vessel = WaterVessels.Empty(type);
            Collect();
            // 막 끓기 시작했거나 재료를 더 넣었으면 처음부터 끓인다. 소금은 다 익은 것에 간만 더하므로 그대로 둔다.
            if (slot != SaltSlot) _elapsed = 0f;
            Left = Started ? Bowls : 0;
            Changed?.Invoke();
            return true;
        }

        /// <summary>다 된 요리를 한 그릇 뜬다. 마지막 그릇이면 냄비가 빈다.</summary>
        public bool TakeBowl(out StewBowl bowl)
        {
            bowl = default;
            if (Now != Phase.Done || Left <= 0) return false;
            PerBowl(out float hunger, out float thirst);
            bowl = new StewBowl { Name = Name, Hunger = hunger, Thirst = thirst, Heal = Heal, PoisonBerry = HasPoisonBerry };
            if (--Left <= 0) Empty();
            Changed?.Invoke();
            return true;
        }

        public void PerBowl(out float hunger, out float thirst)
        {
            hunger = thirst = 0f;
            if (Started) StewRules.PerBowl(_ingredients, _items[WaterSlot], _items[SaltSlot].HasValue, Tool, Dish, out hunger, out thirst);
        }

        /// <summary>냄비를 비운다. 아직 끓지 않은 재료·소금은 back에 담아 돌려주고, 부은 물과 끓인 요리는 버린다.</summary>
        public bool Dump(List<ResourceCost> back)
        {
            if (!HasContents) return false;
            if (!Started)
                for (int i = FirstIngredient; i < SlotCount; i++)
                    if (_items[i].HasValue) back.Add(new ResourceCost(_items[i].Value, 1));
            Empty();
            Changed?.Invoke();
            return true;
        }

        /// <summary>모닥불을 회수한다: 끓지 않은 재료와 돌 일부(기념품점에서 산 것은 다시 만들 수 없어 그대로)를 돌려주고 냄비를 없앤다. 끓인 요리는 사라진다.</summary>
        public void Dismantle(List<ResourceCost> staged, List<ResourceCost> refund)
        {
            if (!_installed && !Aside) return;
            Dump(staged);
            refund.Add(Kind == ResourceType.StonePot ? new ResourceCost(ResourceType.Stone, StewRules.StoneRefund) : new ResourceCost(Kind, 1));
            _installed = false;
            _side = -1;
            Changed?.Invoke();
        }

        public State Read()
        {
            var items = new int[SlotCount];
            for (int i = 0; i < SlotCount; i++) items[i] = _items[i].HasValue ? (int)_items[i].Value : -1;
            return new State { Installed = _installed, Side = _side, Items = items, Elapsed = _elapsed, Left = Left, Kind = Kind };
        }

        /// <summary>방장·저장본의 상태로 통째로 바꾼다. 그 칸에 들어갈 수 없는 것은 비운다.</summary>
        public void Apply(State state)
        {
            _installed = state.Installed;
            Kind = ResourceTypeNames.IsPot(state.Kind) ? state.Kind : ResourceType.StonePot;
            _side = !_installed && state.Side >= 0 && state.Side < Sides ? state.Side : -1;
            for (int i = 0; i < SlotCount; i++)
            {
                int raw = (_installed || Aside) && state.Items != null && i < state.Items.Length ? state.Items[i] : -1;
                _items[i] = raw >= 0 && Fits(i, (ResourceType)raw) ? (ResourceType)raw : (ResourceType?)null;
            }
            Collect();
            _elapsed = Started && !float.IsNaN(state.Elapsed) ? Mathf.Clamp(state.Elapsed, 0f, CookSeconds) : 0f;
            // 옆에 둔 냄비에는 다 된 요리만 있다.
            if (Aside && Started) _elapsed = CookSeconds;
            Left = Started ? Mathf.Clamp(state.Left, 1, Bowls) : 0;
            Changed?.Invoke();
        }

        private bool Fits(int slot, ResourceType type) =>
            slot == WaterSlot ? !Pan && StewRules.IsWater(type) : slot == SaltSlot ? type == ResourceType.Salt : StewRules.IsIngredient(type);

        private void Collect()
        {
            _ingredients.Clear();
            for (int i = FirstIngredient; i < FirstIngredient + Ingredients; i++)
                if (_items[i].HasValue) _ingredients.Add(_items[i].Value);
            Dish = SignatureDishes.Find(_ingredients, _items[SaltSlot].HasValue, Tool);
        }

        private void Empty()
        {
            Array.Clear(_items, 0, _items.Length);
            _ingredients.Clear();
            Dish = null;
            _elapsed = 0f;
            Left = 0;
        }

        // ---- 떠먹기: 동기화(로컬 멀티)가 생존 수치(사냥)를 몰라도 되게 잇는다.

        /// <summary>이 PC의 사람이 한 그릇을 떴다.</summary>
        public static event Action<StewBowl> Served;

        public static void Serve(StewBowl bowl) => Served?.Invoke(bowl);

        /// <summary>모닥불 창에서 다 된 냄비를 내려놓으라고 했다. 놓을 자리는 땅을 아는 쪽(사냥)이 고른다.</summary>
        public static event Action<ProcessStation> SetAsideAsked;

        public static void AskSetAside(ProcessStation station) => SetAsideAsked?.Invoke(station);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetHooks()
        {
            Served = null;
            SetAsideAsked = null;
        }
    }
}
