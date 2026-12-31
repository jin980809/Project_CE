using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 넣어 두면 시간이 지나 다른 것으로 바뀌는 시설 칸(12-10 사용자 요청: "모닥불은 창고처럼").
    /// - 모닥불: 날음식(고기·작은 고기·날생선)만 넣을 수 있고, 불이 붙어 있는 동안 정해진 시간이 지나면 구운 음식이 된다.
    ///   12-11 사용자: 불이 꺼지면 멈추고(다시 붙으면 이어서), 다 익은 뒤 더 두면 탄 고기가 된다.
    /// - 정제기: 위 항아리에 물을 부으면 아래 그릇에 정제수가 떨어져 모인다(ProcessStation.Still.cs).
    /// 칸 하나에 한 번 넣은 묶음이 들어가고, 시간은 그 칸이 "돌아간" 시간(Elapsed)으로 잰다(Running이 false면 멈춤).
    /// 다 된 칸을 누르면 나온 것을 모두 받고, 아직 안 된 칸을 누르면 넣은 것을 그대로 돌려받는다.
    /// 전용 창은 없다(12-31 사용자). 손에 든 것을 E로 넣고 꺼낸다(모닥불 Camp, 정제기 DistillerUse).
    /// 모닥불(사냥)과 정제기(인벤토리)가 같이 쓰고, 동기화(로컬 멀티)가 종류를 몰라도 되게 Core에 둔다.
    /// 멀티: <see cref="Net"/>이 있으면 넣기·꺼내기를 방장에게 맡기고, 방장이 칸 내용(<see cref="SetSlot"/>)을 모두에게 맞춘다.
    /// 저장: 칸마다 Type·Count·Elapsed만 담으면 된다(<see cref="GetSlot"/>/<see cref="SetSlot"/>).
    /// </summary>
    public sealed partial class ProcessStation : MonoBehaviour
    {
        /// <summary>바꾸는 법 하나: Input을 InputCount개 넣으면 Seconds 뒤 Outputs가 나오고, 그 뒤 BurnSeconds가 더 지나면 Burnt가 나온다.</summary>
        public sealed class Recipe
        {
            public ResourceType Input;
            public int InputCount = 1;
            public float Seconds;
            public ResourceCost[] Outputs;
            /// <summary>다 된 뒤 이만큼 더 두면 탄다(0이면 타지 않음).</summary>
            public float BurnSeconds;
            public ResourceCost[] Burnt;
        }

        /// <summary>칸 상태.</summary>
        public enum Stage { Empty, Working, Done, Burnt }

        /// <summary>시설 모양: 모닥불, 정제기(위 항아리와 아래 그릇).</summary>
        public enum Look { Plain, Fire, Still }

        /// <summary>이 PC의 사람이 조리 화면에서 한 일: 재료 넣기, 꺼내기.</summary>
        public enum Use { Put, Take }

        /// <summary>네트워크 종류 번호(동기화·저장에서 시설을 가릴 때).</summary>
        public enum NetKind : byte { None = 0, Campfire = 1, Distiller = 2 }

        /// <summary>칸 하나. Count는 넣은 개수, Elapsed는 돌아간 시간(초).</summary>
        public struct Slot
        {
            public bool Empty => Count <= 0;
            public ResourceType Type;
            public int Count;
            public float Elapsed;
            public Recipe Recipe;
        }

        private static readonly List<ProcessStation> Stations = new List<ProcessStation>();
        private readonly List<Recipe> _recipes = new List<Recipe>();
        private Slot[] _slots = new Slot[0];
        private readonly List<ResourceCost> _outputs = new List<ResourceCost>();
        private readonly List<ResourceCost> _givenBack = new List<ResourceCost>();

        /// <summary>마지막 <see cref="Put"/>으로 넣은 사람이 바로 돌려받을 것(물을 붓고 남은 빈 그릇, 그릇에 담은 정제수와 소금). 다음 Put까지 유효하다.</summary>
        public IReadOnlyList<ResourceCost> GivenBack => _givenBack;

        /// <summary>지금 섬에 있는 시설 칸 전부(가까운 것 찾기·동기화·저장).</summary>
        public static IReadOnlyList<ProcessStation> All => Stations;

        /// <summary>멀티에서 넣기·꺼내기를 보내는 쪽(로컬 멀티). 없으면(혼자) 바로 넣고 뺀다.</summary>
        public static IProcessStationNet Net { get; set; }

        /// <summary>창 제목(예: "모닥불", "정제기").</summary>
        public string Title { get; set; } = "시설";
        /// <summary>넣을 수 있는 것을 알려 주는 말(예: "날음식만 넣을 수 있어요").</summary>
        public string Accepts { get; set; } = "";
        /// <summary>멈춰 있을 때 창에 보일 말(예: "불이 꺼져 멈췄어요").</summary>
        public string PausedText { get; set; } = "멈춤";
        /// <summary>쓸 수 있는 거리(시설 가운데에서, m).</summary>
        public float UseRange { get; set; } = 1.9f;

        /// <summary>E로 열 수 있을 때 흰 아웃라인을 그릴 모양(12-11). 없으면 이 오브젝트 전체. 모닥불은 불꽃을 빼고 화덕만.</summary>
        public GameObject OutlineBody { get; set; }
        /// <summary>한 칸에 넣을 수 있는 최대 개수. 12-11 사용자: 모닥불·정제기 모두 한 칸에 하나씩.</summary>
        public int SlotStack { get; set; } = 1;
        public int SlotCount => _slots.Length;
        public Look Style { get; set; } = Look.Plain;
        public Vector3 Position => transform.position;
        /// <summary>돌아가는지(모닥불: 불이 붙어 있을 때만). 없으면 늘 돈다.</summary>
        public Func<bool> Running { get; set; }
        public bool IsRunning => Running == null || Running();
        /// <summary>동기화 번호(모든 PC에서 같음). 동기화가 붙인다. 0 = 아직 없음.</summary>
        public long NetId { get; set; }
        public NetKind Kind { get; set; }

        /// <summary>모닥불 옆에 놓인 요리들. 요리할 수 없는 시설은 null.</summary>
        public MealSpots Meals { get; set; }

        /// <summary>칸 내용이 바뀌었다(넣기·꺼내기·맞추기). 시간이 흐르는 것은 따로 알리지 않는다.</summary>
        public event Action Changed;

        /// <summary>이 PC의 사람이 조리 화면에서 넣거나 꺼냈다. 화면(인벤토리)을 모르는 쪽(사냥)이 시설 앞 동작을 트는 데 쓴다.</summary>
        public event Action<Use> Used;

        public void ReportUse(Use use) => Used?.Invoke(use);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRegistry()
        {
            Stations.Clear();
            Net = null;
            Distilled = null;
        }

        private void OnEnable() => Stations.Add(this);
        private void OnDisable() => Stations.Remove(this);

        private void Update()
        {
            if (!IsRunning) return;
            float dt = Time.deltaTime;
            if (IsStill)
            {
                TickStill(dt);
                return;
            }
            bool gone = false;
            for (int i = 0; i < _slots.Length; i++)
            {
                if (_slots[i].Empty) continue;
                _slots[i].Elapsed += dt;
                // 다 졸아 없어지는 것은 꺼내지 않아도 칸을 비운다. 시간으로 정해지므로 방장·참가자가 따로 비워도 같다.
                if (!Vanishes(_slots[i].Recipe) || StageOf(i) != Stage.Burnt) continue;
                _slots[i] = default;
                gone = true;
            }
            if (gone) Changed?.Invoke();
        }

        public void Setup(string title, string accepts, int slots, params Recipe[] recipes)
        {
            Title = title;
            Accepts = accepts;
            _slots = new Slot[Mathf.Max(1, slots)];
            _recipes.Clear();
            _recipes.AddRange(recipes);
        }

        public static Recipe Make(ResourceType input, int inputCount, float seconds, params ResourceCost[] outputs) =>
            new Recipe { Input = input, InputCount = Mathf.Max(1, inputCount), Seconds = seconds, Outputs = outputs };

        /// <summary>다 된 뒤 burnSeconds가 더 지나면 burnt가 나오는 바꾸는 법(모닥불 고기).</summary>
        public static Recipe MakeBurnable(ResourceType input, float seconds, ResourceCost done, float burnSeconds, ResourceCost burnt) =>
            new Recipe { Input = input, InputCount = 1, Seconds = seconds, Outputs = new[] { done }, BurnSeconds = burnSeconds, Burnt = new[] { burnt } };

        /// <summary>다 된 뒤 goneSeconds가 더 지나면 아무것도 남지 않고 칸이 저절로 비는 바꾸는 법(모닥불에 끓인 물이 다 졸아 없어짐, 12-18).</summary>
        public static Recipe MakeVanishing(ResourceType input, float seconds, ResourceCost done, float goneSeconds) =>
            new Recipe { Input = input, InputCount = 1, Seconds = seconds, Outputs = new[] { done }, BurnSeconds = goneSeconds, Burnt = Array.Empty<ResourceCost>() };

        /// <summary>다 지나면 저절로 없어지는 것인지(타서 남는 것이 없음).</summary>
        public static bool Vanishes(Recipe recipe) => recipe != null && recipe.BurnSeconds > 0f && recipe.Burnt != null && recipe.Burnt.Length == 0;

        /// <summary>쓸 수 있는 거리 안에서 E가 향하는 시설(<see cref="InteractPick"/>). 없으면 null.</summary>
        public static ProcessStation Nearest(Vector3 position)
        {
            ProcessStation best = null;
            var pick = new InteractPick();
            foreach (var station in Stations)
            {
                if (!station.isActiveAndEnabled) continue;
                float gap = station.DistanceTo(position);
                if (gap > station.UseRange || !InteractFacing.Faces(position, station.Position, gap)) continue;
                if (pick.Take(station.Position, gap)) best = station;
            }
            return best;
        }

        public static ProcessStation Find(NetKind kind, long id)
        {
            if (id == 0) return null;
            foreach (var station in Stations)
                if (station.Kind == kind && station.NetId == id) return station;
            return null;
        }

        /// <summary>시설 가운데에서 수평 거리. 높이가 2.5m 넘게 다르면 아주 멀다고 본다.</summary>
        public float DistanceTo(Vector3 position)
        {
            var gap = position - transform.position;
            if (Mathf.Abs(gap.y) > 2.5f) return float.MaxValue;
            gap.y = 0f;
            return gap.magnitude;
        }

        public Recipe RecipeFor(ResourceType type)
        {
            foreach (var r in _recipes)
                if (r.Input == type) return r;
            return null;
        }

        public bool CanTake(ResourceType type) => IsStill ? CanPutStill(type) : RecipeFor(type) != null;

        /// <summary>index 칸에 type이 있을 수 있는지(저장본·방장 알림을 되살릴 때).</summary>
        public bool Fits(int index, ResourceType type) => IsStill ? FitsStill(index, type) : RecipeFor(type) != null;

        public Slot GetSlot(int index) => _slots[index];

        /// <summary>칸을 그대로 맞춘다(방장 알림·저장 되살리기). count가 0이면 비운다. 바꾸는 법이 없는 종류면 비운다.</summary>
        public void SetSlot(int index, ResourceType type, int count, float elapsed, bool notify = true)
        {
            if (index < 0 || index >= _slots.Length) return;
            var recipe = count > 0 ? RecipeFor(type) : null;
            _slots[index] = count <= 0 || !Fits(index, type) ? default : new Slot { Type = type, Count = count, Elapsed = Mathf.Max(0f, elapsed), Recipe = recipe };
            if (notify) Changed?.Invoke();
        }

        public Stage StageOf(int index)
        {
            var s = _slots[index];
            if (s.Empty || s.Recipe == null) return Stage.Empty;
            if (s.Elapsed < s.Recipe.Seconds) return Stage.Working;
            if (s.Recipe.BurnSeconds > 0f && s.Recipe.Burnt != null && s.Elapsed >= s.Recipe.Seconds + s.Recipe.BurnSeconds) return Stage.Burnt;
            return Stage.Done;
        }

        /// <summary>칸이 다 됐는지(탄 것 포함).</summary>
        public bool Done(int index) => StageOf(index) >= Stage.Done;

        /// <summary>칸 진행(0~1). 다 된 뒤에는 1.</summary>
        public float Progress(int index)
        {
            var s = _slots[index];
            if (s.Empty || s.Recipe == null) return 0f;
            return Mathf.Clamp01(s.Elapsed / Math.Max(0.01f, s.Recipe.Seconds));
        }

        /// <summary>다 된 뒤 타기까지 진행(0~1). 타지 않는 것은 0.</summary>
        public float BurnProgress(int index)
        {
            var s = _slots[index];
            if (s.Empty || s.Recipe == null || s.Recipe.BurnSeconds <= 0f) return 0f;
            return Mathf.Clamp01((s.Elapsed - s.Recipe.Seconds) / s.Recipe.BurnSeconds);
        }

        /// <summary>다 될 때까지 남은 시간(초). 다 됐으면 타기까지 남은 시간(타지 않으면 0).</summary>
        public float Remaining(int index)
        {
            var s = _slots[index];
            if (s.Empty || s.Recipe == null) return 0f;
            if (s.Elapsed < s.Recipe.Seconds) return s.Recipe.Seconds - s.Elapsed;
            if (s.Recipe.BurnSeconds <= 0f) return 0f;
            return Mathf.Max(0f, s.Recipe.Seconds + s.Recipe.BurnSeconds - s.Elapsed);
        }

        /// <summary>
        /// type을 amount개까지 빈 칸 하나에 넣고 넣은 개수를 돌려준다. 넣을 수 없는 것이거나 빈 칸이 없으면 0.
        /// 묶음 단위(InputCount)로만 넣는다.
        /// </summary>
        public int Put(ResourceType type, int amount)
        {
            _givenBack.Clear();
            if (IsStill) return PutStill(type, amount);
            var recipe = RecipeFor(type);
            if (recipe == null || amount <= 0) return 0;
            int put = Mathf.Min(amount, SlotStack);
            put -= put % recipe.InputCount;
            if (put <= 0) return 0;
            for (int i = 0; i < _slots.Length; i++)
            {
                if (!_slots[i].Empty) continue;
                _slots[i] = new Slot { Type = type, Count = put, Elapsed = 0f, Recipe = recipe };
                Changed?.Invoke();
                return put;
            }
            return 0;
        }

        /// <summary>빈 칸이 있는지.</summary>
        public bool HasFreeSlot()
        {
            foreach (var s in _slots)
                if (s.Empty) return true;
            return false;
        }

        /// <summary>
        /// 칸을 비우고 받을 것을 돌려준다. 다 됐으면 나온 것(탔으면 탄 것), 아직이면 넣은 것 그대로.
        /// 돌려준 목록은 다음 Take까지 유효하다.
        /// </summary>
        public IReadOnlyList<ResourceCost> Take(int index)
        {
            _outputs.Clear();
            if (index < 0 || index >= _slots.Length || _slots[index].Empty) return _outputs;
            // 정제기에 부은 물은 그릇이 없어 꺼낼 수 없다. 정제수는 빈 그릇을 대고 담는다(PutStill).
            if (IsStill && index != StillSalt) return _outputs;
            Collect(index, _outputs);
            _slots[index] = default;
            Changed?.Invoke();
            return _outputs;
        }

        /// <summary>지금 <see cref="Take"/>하면 받을 것 그대로(아직이면 넣은 재료). 칸은 바뀌지 않는다. 가방에 다 들어가는지 먼저 볼 때 쓴다.</summary>
        public void Peek(int index, List<ResourceCost> into)
        {
            into.Clear();
            if (index >= 0 && index < _slots.Length && !_slots[index].Empty) Collect(index, into);
        }

        private void Collect(int index, List<ResourceCost> into)
        {
            var s = _slots[index];
            var stage = StageOf(index);
            if (stage == Stage.Working || s.Recipe == null)
            {
                into.Add(new ResourceCost(s.Type, s.Count));
                return;
            }
            int batches = s.Count / s.Recipe.InputCount;
            var outs = stage == Stage.Burnt ? s.Recipe.Burnt : s.Recipe.Outputs;
            foreach (var o in outs) into.Add(new ResourceCost(o.Type, o.Amount * batches));
            int left = s.Count - batches * s.Recipe.InputCount;
            if (left > 0) into.Add(new ResourceCost(s.Type, left));
        }

        /// <summary>지금 꺼내면 받을 것(창에 그릴 때). 아직이면 다 되면 나올 것을 알려 준다.</summary>
        public void Preview(int index, List<ResourceCost> into)
        {
            into.Clear();
            var s = _slots[index];
            if (s.Empty || s.Recipe == null) return;
            int batches = s.Count / s.Recipe.InputCount;
            var outs = StageOf(index) == Stage.Burnt ? s.Recipe.Burnt : s.Recipe.Outputs;
            foreach (var o in outs) into.Add(new ResourceCost(o.Type, o.Amount * batches));
        }

        /// <summary>시설이 없어질 때(철거) 안의 것을 모두 꺼내 돌려준다(다 된 것은 나온 것으로).</summary>
        public List<ResourceCost> TakeAll()
        {
            var all = new List<ResourceCost>();
            for (int i = 0; i < _slots.Length; i++)
                foreach (var c in Take(i)) all.Add(c);
            return all;
        }
    }
}
