using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 제작(기획서 5-8). 가방 창에서 제작법을 고르면 시작합니다.
    /// - 시작할 때 재료를 빼고, 만드는 동안 움직이지 못합니다. 이동 키를 누르면 그만두고 재료를 돌려받습니다.
    ///   쓰러지거나 죽어 끊기면 만들던 것은 사라집니다(사망하면 어차피 가방을 잃음).
    /// - 맨손 제작은 어디서나, 작업대 제작은 작업대 가까이에서만 시작할 수 있습니다(시작한 뒤에는 상관없음).
    /// - 완성품이 가방에 다 들어가지 않으면 남는 것을 발밑에 떨어뜨립니다. 작업대는 FacilityPlacement에서 고른 자리에 놓습니다.
    /// 아직 없는 것: 모닥불 빛 안에서만 작업대 제작(빛 시스템이 생기면), 숙련도 재료 절약, 제작 동작.
    /// </summary>
    public class Crafter : MonoBehaviour
    {
        private IResourceStore _store;
        private ICraftWorker _worker;
        private float _elapsed;
        private string _message;
        private float _messageUntil;
        private Vector3 _benchAt;
        private Quaternion _benchTurn;

        public CraftingRecipe Current { get; private set; }
        public float Progress => Current == null ? 0 : Mathf.Clamp01(_elapsed / Current.Seconds);
        public string Message => Time.unscaledTime < _messageUntil ? _message : null;
        public bool NearWorkbench => Workbench.Near(transform.position);

        private void Awake()
        {
            _store = GetComponent<IResourceStore>();
            _worker = GetComponent<ICraftWorker>();
            if (_store == null) Debug.LogError("[Crafter] 같은 오브젝트에 가방(IResourceStore)이 필요합니다.", this);
        }

        /// <summary>지금 이 제작법을 시작할 수 있는지와, 안 되면 그 까닭.</summary>
        public bool CanCraft(CraftingRecipe recipe, out string reason)
        {
            reason = null;
            if (_store == null) reason = "가방이 없어요";
            else if (Current != null) reason = Current.Name + " 만드는 중";
            else if (_worker != null && (_worker.IsDown || _worker.IsBusy)) reason = "지금은 만들 수 없어요";
            else if (recipe.Where == CraftingRecipe.Place.Workbench && !NearWorkbench) reason = "작업대 가까이에서 만들 수 있어요";
            else
            {
                foreach (var cost in recipe.Costs)
                    if (_store.Get(cost.Type) < cost.Amount)
                    {
                        reason = "재료가 모자라요";
                        break;
                    }
            }
            return reason == null;
        }

        /// <summary>제작을 시작합니다. 작업대처럼 놓는 것은 TryStartAt으로 자리를 함께 줘야 합니다.</summary>
        public bool TryStart(CraftingRecipe recipe)
        {
            if (recipe.PlacesWorkbench)
            {
                ShowMessage("놓을 자리를 먼저 골라야 해요");
                return false;
            }
            return Begin(recipe);
        }

        /// <summary>작업대를 position에 놓는 제작을 시작합니다(자리는 FacilityPlacement가 확인한 곳).</summary>
        public bool TryStartAt(CraftingRecipe recipe, Vector3 position, Quaternion rotation)
        {
            _benchAt = position;
            _benchTurn = rotation;
            return Begin(recipe);
        }

        private bool Begin(CraftingRecipe recipe)
        {
            if (!CanCraft(recipe, out var reason) || !_store.TrySpend(recipe.Costs, null))
            {
                ShowMessage(reason ?? "재료가 모자라요");
                return false;
            }
            // 작업대는 고른 자리 쪽을 보며 만든다.
            Current = recipe;
            _elapsed = 0;
            _worker?.BeginCraft(recipe.PlacesWorkbench ? _benchAt : transform.position + transform.forward);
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
            if (done.PlacesWorkbench)
            {
                if (done.Places == FacilityKind.StorageChest) StorageChest.Build(_benchAt, _benchTurn);
                else Workbench.Build(_benchAt, _benchTurn);
                ShowMessage(done.Name + "를 놓았어요");
                return;
            }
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

        private void ShowMessage(string message)
        {
            _message = message;
            _messageUntil = Time.unscaledTime + 2f;
        }

        private void OnDisable()
        {
            if (Current != null) Finish();
        }
    }
}
