using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Farming
{
    /// <summary>섬에 놓인 밭 한 칸·들작물·먹이통 하나. 상태(<see cref="FarmState"/>)를 받아 모습만 맞춘다. 규칙은 <see cref="FarmField"/>.</summary>
    public sealed class FarmThing : MonoBehaviour
    {
        // 자란 모습·마른 땅을 다시 보는 간격(초). 밭마다 어긋나게 해 한 프레임에 몰리지 않게 한다.
        private const float LookEvery = .5f;

        private static readonly List<FarmThing> Things = new List<FarmThing>();
        public static IReadOnlyList<FarmThing> All => Things;

        private GameObject _base, _content;
        private int _shownBase = -1, _shownContent = -1;
        private float _nextLook;

        public FarmState State { get; private set; }
        public long Id => State.Id;
        public FarmKind Kind => State.Kind;
        public Vector3 Position => State.Position;
        /// <summary>먹이통이면 회수·거리 재기를 맡는 부분, 밭이면 null.</summary>
        public FarmFacility Facility { get; private set; }

        public float Grown => State.GrownAt(Livestock.WorldDays);
        public bool Wet => State.Wet(Livestock.WorldDays);
        public bool Ripe => State.Item.HasValue && Grown >= 1;

        /// <summary>초식동물이 와서 먹을 만큼 자란 밭작물. 갓 심은 씨앗은 눈에 띄지 않는다.</summary>
        public bool Tempting => Kind == FarmKind.Plot && State.Item.HasValue && Grown >= .15f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRegistry() => Things.Clear();

        public static FarmThing Find(long id)
        {
            foreach (var thing in Things)
                if (thing.Id == id) return thing;
            return null;
        }

        internal static FarmThing Create(FarmState state)
        {
            var go = new GameObject("Farm " + state.Kind);
            go.transform.SetPositionAndRotation(state.Position, Standing(state));
            var thing = go.AddComponent<FarmThing>();
            thing.State = state;
            if (state.Kind == FarmKind.Trough)
            {
                thing.Facility = go.AddComponent<FarmFacility>();
                thing.Facility.Set(thing);
            }
            thing.Show();
            return thing;
        }

        internal void Apply(FarmState state)
        {
            State = state;
            Show();
        }

        private void OnEnable()
        {
            Things.Add(this);
            _nextLook = Time.time + Random.Range(0, LookEvery);
        }

        private void OnDisable() => Things.Remove(this);

        private void Update()
        {
            if (Kind != FarmKind.Plot || Time.time < _nextLook) return;
            _nextLook = Time.time + LookEvery;
            Show();
        }

        // 밭과 들작물은 비탈에 맞춰 눕힌다. 먹이통은 똑바로 선다.
        private static Quaternion Standing(FarmState state)
        {
            var turn = Quaternion.Euler(0, state.Yaw, 0);
            if (state.Kind == FarmKind.Trough) return turn;
            bool found = Physics.Raycast(state.Position + Vector3.up, Vector3.down, out var hit, 3f, 1 << WorldLayers.Ground, QueryTriggerInteraction.Ignore);
            return found ? Quaternion.FromToRotation(Vector3.up, hit.normal) * turn : turn;
        }

        private void Show()
        {
            var item = State.Item;
            switch (Kind)
            {
                case FarmKind.Plot:
                    if (Change(ref _shownBase, Wet ? 1 : 0)) Swap(ref _base, FarmModels.Plot(transform, Wet));
                    int stage = Ripe ? FarmModels.Stages - 1 : Mathf.Min(FarmModels.Stages - 2, (int)(Grown * (FarmModels.Stages - 1)));
                    if (Change(ref _shownContent, item.HasValue ? (int)item.Value * 10 + stage : 0))
                        Swap(ref _content, item.HasValue ? FarmModels.Crop(transform, item.Value, stage) : null);
                    break;
                case FarmKind.WildCrop:
                    if (item.HasValue && Change(ref _shownContent, (int)item.Value)) Swap(ref _content, FarmModels.Wild(transform, item.Value));
                    break;
                case FarmKind.Trough:
                    if (Change(ref _shownBase, 0)) Swap(ref _base, FarmModels.Trough(transform));
                    if (Change(ref _shownContent, State.Count)) Swap(ref _content, State.Count > 0 ? FarmModels.Feed(transform, State.Count) : null);
                    break;
            }
        }

        private static bool Change(ref int shown, int now)
        {
            if (shown == now) return false;
            shown = now;
            return true;
        }

        private static void Swap(ref GameObject old, GameObject made)
        {
            if (old != null) Destroy(old);
            old = made;
        }
    }
}
