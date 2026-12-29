using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 제작(기획서 5-8). 가방 창에서 제작법을 고르면 시작합니다.
    /// - 시작할 때 재료를 빼고, 만드는 동안 움직이지 못합니다. 이동 키를 누르면 그만두고 재료를 돌려받습니다.
    ///   쓰러지거나 죽어 끊기면 만들던 것은 사라집니다(사망하면 어차피 가방을 잃음).
    /// - 맨손 제작은 어디서나, 작업대 제작은 작업대 가까이에서만 시작할 수 있습니다(시작한 뒤에는 상관없음).
    /// - 완성품이 가방에 다 들어가지 않으면 남는 것을 발밑에 떨어뜨립니다.
    /// 아직 없는 것: 모닥불 빛 안에서만 작업대 제작(빛 시스템이 생기면), 숙련도 재료 절약, 제작 동작.
    /// </summary>
    public class Crafter : MonoBehaviour
    {
        private IResourceStore _store;
        private ICraftWorker _worker;
        private float _elapsed;
        private string _message;
        private float _messageUntil;

        /// <summary>결과가 들어갈 자리가 없어 만들지 않았을 때의 안내. 제작 창이 열려 있어도 화면 알림으로 크게 띄운다(12-28 사용자).</summary>
        public const string BagFull = "가방이 가득 차서 만들 수 없어요";

        // 한 번이라도 만들어 본 제작법(12-15 사용자: 만들어 본 것은 + - 로 여러 개 만들 수 있다). 섬 세이브에 사람마다 남는다.
        private readonly HashSet<string> _known = new HashSet<string>();

        /// <summary>만들어 본 제작법이 늘거나 저장본으로 바뀔 때마다 오른다(방장에게 보고할 때를 안다).</summary>
        public int KnownVersion { get; private set; }

        public bool Knows(CraftingRecipe recipe) => recipe != null && _known.Contains(recipe.Id);

        public string[] CaptureKnown()
        {
            var ids = new string[_known.Count];
            _known.CopyTo(ids);
            return ids;
        }

        /// <summary>저장본의 만들어 본 제작법으로 바꾼다. 표에서 없어진 제작법은 건너뛴다.</summary>
        public void RestoreKnown(string[] ids)
        {
            _known.Clear();
            if (ids != null)
                foreach (string id in ids)
                    if (RecipeDatabase.Get(id) != null) _known.Add(id);
            KnownVersion++;
        }

        private void Learn(CraftingRecipe recipe)
        {
            if (_known.Add(recipe.Id)) KnownVersion++;
        }

        public CraftingRecipe Current { get; private set; }
        public float Progress => Current == null ? 0 : Mathf.Clamp01(_elapsed / Current.Seconds);
        public string Message => Time.unscaledTime < _messageUntil ? _message : null;
        public bool NearWorkbench => Workbench.Near(transform.position);

        // 가장 가까운 작업대 자리. 없으면 바로 앞.
        private Vector3 NearestBench()
        {
            Vector3 best = transform.position + transform.forward;
            float bestGap = float.MaxValue;
            foreach (var bench in Workbench.All)
            {
                float gap = bench.DistanceTo(transform.position);
                if (gap >= bestGap) continue;
                bestGap = gap;
                best = bench.Position;
            }
            return best;
        }

        private void Awake()
        {
            _store = GetComponent<IResourceStore>();
            _worker = GetComponent<ICraftWorker>();
            if (_store == null) Debug.LogError("[Crafter] 같은 오브젝트에 가방(IResourceStore)이 필요합니다.", this);
        }

        /// <summary>지금 이 제작법을 시작할 수 있는지와, 안 되면 그 까닭.</summary>
        public bool CanCraft(CraftingRecipe recipe, out string reason, int count = 1)
        {
            if (!CanStart(recipe, out reason)) return false;
            {
                foreach (var cost in recipe.CostsFor(count))
                    if (_store.Get(cost.Type) < cost.Amount)
                    {
                        reason = "재료가 모자라요";
                        break;
                    }
                // 결과가 들어갈 자리가 없으면 만들지 않고 알리기만 한다(12-23 사용자). 재료를 쓰면 비는 칸도 자리로 친다(12-28).
                if (reason == null && !_store.FitsAfterSpending(recipe.CostsFor(count), recipe.Output, recipe.OutputAmount * count)) reason = BagFull;
            }
            return reason == null;
        }

        /// <summary>재료 말고 나머지(만드는 중인지, 쓰러졌는지, 작업대 가까이인지)만 본다. 조립 창이 재료를 따로 들고 있을 때 쓴다.</summary>
        public bool CanStart(CraftingRecipe recipe, out string reason)
        {
            reason = null;
            if (_store == null) reason = "가방이 없어요";
            else if (Current != null) reason = Current.Name + " 만드는 중";
            else if (_worker != null && (_worker.IsDown || _worker.IsBusy)) reason = "지금은 만들 수 없어요";
            else if (recipe.Where == CraftingRecipe.Place.Workbench && !NearWorkbench) reason = "작업대 가까이에서 만들 수 있어요";
            return reason == null;
        }

        public bool TryStart(CraftingRecipe recipe)
        {
            if (!CanCraft(recipe, out var reason))
            {
                ShowMessage(reason ?? "재료가 모자라요");
                return false;
            }
            // 로컬 멀티 참가자: 방장 사본에 재료가 있는지 먼저 묻는다(방장 판정 C8). 허락이 오면 그때 재료를 빼고 시작한다.
            if (HostAuthority.HostAuthorityClient.RequestCraft(recipe.Id, 1,
                    () =>
                    {
                        if (this == null) return;
                        if (CanCraft(recipe, out var why)) Begin(recipe);
                        else ShowMessage(why);
                    },
                    denied => { if (this != null) ShowMessage(HostAuthority.RejectReasons.Korean(denied)); }))
                return true;
            return Begin(recipe);
        }

        /// <summary>
        /// 바로 만들기(작업대 조립 창의 "만들기", 12-10 사용자 요청): 재료를 다 넣은 뒤 누르면 기다리지 않고 바로 가방에 들어간다.
        /// 멀티 참가자는 TryStart처럼 방장 허락을 먼저 받는다. count는 한 번에 만들 횟수이고, 재료도 그 배수만큼 든다.
        /// </summary>
        public bool TryCraftNow(CraftingRecipe recipe, int count = 1)
        {
            count = Mathf.Clamp(count, 1, CraftingRecipe.MaxBatch);
            if (!CanCraft(recipe, out var reason, count))
            {
                ShowMessage(reason ?? "재료가 모자라요");
                return false;
            }
            if (HostAuthority.HostAuthorityClient.RequestCraft(recipe.Id, count,
                    () =>
                    {
                        if (this == null) return;
                        // 방장 답을 기다리는 사이 가방이 찼을 수도 있다.
                        if (CanCraft(recipe, out var why, count)) CompleteNow(recipe, count);
                        else ShowMessage(why);
                    },
                    denied => { if (this != null) ShowMessage(HostAuthority.RejectReasons.Korean(denied)); }))
                return true;
            return CompleteNow(recipe, count);
        }

        private bool CompleteNow(CraftingRecipe recipe, int count)
        {
            if (!_store.TrySpend(recipe.CostsFor(count), null))
            {
                ShowMessage("재료가 모자라요");
                return false;
            }
            Learn(recipe);
            int amount = recipe.OutputAmount * count;
            string made = count > 1 ? ResourceTypeNames.Korean(recipe.Output) + " " + amount + "개 완성" : recipe.Name + " 완성";
            int left = amount - _store.Add(recipe.Output, amount);
            if (left > 0)
            {
                // 도구처럼 한 칸에 하나인 것이 한 덩어리로 떨어지지 않게, 한 칸에 쌓이는 만큼씩 나눠 놓는다.
                int stack = Mathf.Max(1, ResourceTypeNames.StackLimit(recipe.Output, left));
                for (; left > 0; left -= stack)
                    GroundItem.Spawn(recipe.Output, Mathf.Min(left, stack), transform.position + transform.forward * .4f + Vector3.up, Vector3.up * 2);
                ShowMessage(made + " · 가방이 가득 차 바닥에 놓았어요");
            }
            else ShowMessage(made);
            Crafted?.Invoke(recipe);
            return true;
        }

        /// <summary>바로 만들기가 끝났다(멀티에서는 방장 허락이 온 뒤).</summary>
        public event System.Action<CraftingRecipe> Crafted;

        private bool Begin(CraftingRecipe recipe)
        {
            if (!_store.TrySpend(recipe.Costs, null))
            {
                ShowMessage("재료가 모자라요");
                return false;
            }
            Current = recipe;
            _elapsed = 0;
            // 작업대 제작은 가장 가까운 작업대 쪽을 보고 서서 한다.
            bool atBench = recipe.Where == CraftingRecipe.Place.Workbench;
            _worker?.BeginCraft(atBench ? NearestBench() : transform.position + transform.forward, atBench);
            return true;
        }

        private void Update()
        {
            if (Current == null) return;
            if (_worker != null && _worker.IsDown)
            {
                ShowMessage(Current.Name + " 만들기가 끊겼어요");
                Finish();
                return;
            }
            // 이동 키를 누르면 그만두고 재료를 모두 돌려받는다.
            if (PlayerFocus.CancelWorkRequested)
            {
                Cancel();
                return;
            }
            _elapsed += Time.deltaTime;
            if (_elapsed < Current.Seconds) return;
            var done = Current;
            Finish();
            Learn(done);
            int added = _store.Add(done.Output, done.OutputAmount);
            if (added < done.OutputAmount)
            {
                GroundItem.Spawn(done.Output, done.OutputAmount - added, transform.position + transform.forward * .4f + Vector3.up, Vector3.up * 2);
                ShowMessage(done.Name + " 완성 · 가방이 가득 차 바닥에 놓았어요");
                return;
            }
            ShowMessage(done.Name + " 완성");
        }

        /// <summary>만들던 것을 그만두고 시작할 때 뺀 재료를 돌려준다(가방이 가득 차면 남는 것은 발밑에).</summary>
        public void Cancel()
        {
            if (Current == null) return;
            var recipe = Current;
            Finish();
            foreach (var cost in recipe.Costs)
            {
                int added = _store.Add(cost.Type, cost.Amount);
                if (added < cost.Amount)
                    GroundItem.Spawn(cost.Type, cost.Amount - added, transform.position + transform.forward * .4f + Vector3.up, Vector3.up * 2);
            }
            ShowMessage(recipe.Name + " 만들기를 그만뒀어요 (재료를 돌려받음)");
        }

        private void Finish()
        {
            Current = null;
            _elapsed = 0;
            _worker?.EndCraft();
        }

        /// <summary>안내를 띄운다. 조립 창이 재료를 들고 있어 제작을 시작하기 전에 막힐 때도 쓴다.</summary>
        public void ShowMessage(string message)
        {
            _message = message;
            _messageUntil = Time.unscaledTime + (message == BagFull ? 3f : 2f);
            // 제작 창이 열려 있으면 창 안에 보이고, 닫혀 있으면(걸으면서 만드는 중 등) 화면 알림으로 띄운다.
            if (!PlayerFocus.CursorWanted || message == BagFull) ProjectCE.Shared.UI.GameNotice.Post(message);
        }

        private void OnDisable()
        {
            if (Current != null) Finish();
        }
    }
}
