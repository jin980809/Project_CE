using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.Construction
{
    // 건축물 회수(12-09, 12-10 바뀜). 도끼를 들고 건축물을 바라본 채 우클릭을 누르고 있으면 회수한다.
    // (처음엔 가까이 서서 B 길게였는데, 집처럼 부품이 빽빽하면 어느 것이 잡힐지 몰라 불편해서 바라보는 것으로 바꿨다)
    // - 대상: 다 지은 구조물(목책·울타리 판자 등 ConstructionSite)과 다른 기능이 만든 시설(작업대·보관 상자·통나무 묶음·문·모닥불 등 IDemolishable).
    //   화면 가운데(커서가 보이면 커서)가 가리키는 첫 물체의 부모에서 찾고, 손이 닿는 거리(InWorkRange)여야 한다. 노리는 것은 빨간 아웃라인으로 보인다(12-23 사용자, 다른 대상의 흰 선과 구분).
    // - 우클릭을 HoldSeconds 동안 누르고 있으면 회수한다(실수로 지우지 않게). 떼거나 다른 곳을 보면 처음부터.
    // - 돌려받는 재료는 철거 모드와 같다: 구조물은 DemolitionRefund(다 지은 것도 전부), 시설은 만들 때 든 재료 전부(Salvage).
    //   재료는 가방에 바로 들어오지 않고 바닥에 떨어져, 다른 바닥 재료처럼 주워서 얻는다(12-23 사용자).
    //   목책을 회수하면 붙은 판자도 같이 회수한다. 위에 다른 부품이 올라간 구조물은 그것부터 회수해야 한다.
    // - 로컬 멀티: 없어진 것을 LocalBuildSync가 훑어서 다른 PC에 알린다.
    public partial class ConstructionController
    {
        private const float HoldSeconds = .5f;
        // 통나무 묶음·문을 회수하는 거리(m). 놓는 거리와 같고, 방장 판정(ReachRule.Remove 6m)보다 짧아야 한다.
        private const float BoardReach = 4.5f;
        // 카메라에서 이만큼(m)까지 본다(3인칭 카메라 거리 + 손 닿는 거리 넉넉히).
        private const float LookDistance = 25f;
        private ICraftWorker _reclaimer;
        private IHeldItem _held;
        private ConstructionSite _reclaimSite;
        private MonoBehaviour _reclaimOther;
        private float _reclaimHeld;
        private bool _reclaimFar;
        private readonly RaycastHit[] _lookHits = new RaycastHit[16];
        // 조준선이 낮은 시설 위로 이만큼(m)까지 지나가면 그 시설을 보는 것으로 친다.
        private const float OverLook = .8f;
        private readonly Collider[] _nearFacilities = new Collider[64];
        private readonly OutlineMarker _reclaimOutline = new OutlineMarker();
        // 해체할 대상의 윤곽 색.
        private static readonly Color RemoveLine = new Color(1f, .16f, .1f, .95f);

        private void Update()
        {
            if (_worker == null || _resources == null) return;
            if (_reclaimer == null) _reclaimer = _workerBehaviour as ICraftWorker;
            if (_held == null) _held = FindHeld();
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            bool free = keyboard != null && Application.isFocused && !PlayerFocus.CursorWanted && !PlayerFocus.Placing && !PlayerFocus.Typing
                && _activeSite == null && (_reclaimer == null || !_reclaimer.IsBusy && !_reclaimer.IsDown);
            if (keyboard != null) UpdateDoor(keyboard, free);
            else _doorOutline.Clear();
            ConstructionSite site = null;
            MonoBehaviour other = null;
            _reclaimFar = false;
            if (free && mouse != null && AxeHeld()) FindLookTarget(mouse, out site, out other);
            if (site != _reclaimSite || other != _reclaimOther) SetReclaimTarget(site, other);
            if (_reclaimSite == null && _reclaimOther == null || _reclaimFar || !mouse.rightButton.isPressed)
            {
                _reclaimHeld = 0;
                return;
            }
            _reclaimHeld += Time.deltaTime;
            if (_reclaimHeld < HoldSeconds) return;
            _reclaimHeld = 0;
            Reclaim();
        }

        // 회수를 끝낸 도끼를 걸린 시간만큼 닳게 한다. 참가자는 방장이 허락한 뒤에 부른다.
        private void WearAxe(ResourceType axe)
        {
            if (_held is Component held && held != null) held.GetComponent<IHeldWear>()?.Wear(axe, HoldSeconds * ItemDurability.WorkPerSecond);
        }

        private IHeldItem FindHeld()
        {
            var held = GetComponent<IHeldItem>();
            if (held is Object found && found != null) return held;
            held = _worker.WorkerTransform.GetComponent<IHeldItem>();
            return held is Object other && other != null ? held : null;
        }

        private bool Passes(Collider hit, Transform me) =>
            hit.transform.IsChildOf(me) || hit.transform.IsChildOf(transform) || me.IsChildOf(hit.transform) || hit is CharacterController
            || (hit.attachedRigidbody != null && !hit.attachedRigidbody.isKinematic) || hit.GetComponentInParent<Animator>() != null;

        private bool AxeHeld() => _held != null && _held.TryGetHeld(out var type) && ResourceTypeNames.IsAxe(type);

        // 화면 가운데(3인칭은 커서가 잠겨 조준점이 가운데)가 가리키는 건축물. 손이 닿지 않으면 _reclaimFar.
        private void FindLookTarget(Mouse mouse, out ConstructionSite site, out MonoBehaviour other)
        {
            site = null;
            other = null;
            _reclaimFar = false;
            if (_camera == null) _camera = Camera.main;
            if (_camera == null) return;
            var pointer = Cursor.lockState == CursorLockMode.Locked
                ? new Vector2(Screen.width * .5f, Screen.height * .5f)
                : mouse.position.ReadValue();
            var ray = _camera.ScreenPointToRay(pointer);
            int count = Physics.RaycastNonAlloc(ray, _lookHits, LookDistance, ~(1 << 2), QueryTriggerInteraction.Ignore);
            var me = _worker.WorkerTransform;
            float best = float.MaxValue;
            Collider first = null;
            for (int i = 0; i < count; i++)
            {
                var hit = _lookHits[i];
                // 내 몸(조준선이 몸을 지나갈 때가 많음)·사람·동물·떨어진 물건은 건너뛰고 그 뒤를 본다.
                if (hit.distance >= best || Passes(hit.collider, me)) continue;
                best = hit.distance;
                first = hit.collider;
            }
            // 충돌체가 없는 모닥불은 조준선이 다른 것에 막히기 전에 지나가는지로 본다.
            other = LookedAt(ray, best, 0f);
            if (other != null) return;
            FindHit(first, out site, out other);
            // 지붕 아래에서는 시점이 낮고 내려다보는 각도가 묶여, 조준선이 작업대·상자 위로 지나가 뒤 벽을 가리킨다(12-22 사용자: 회수 안 됨).
            // 커서로 직접 가리킬 때는 보정하지 않는다.
            if (Cursor.lockState != CursorLockMode.Locked) return;
            bool reachable = (site != null || other != null) && !_reclaimFar;
            if (reachable && other != null && !(other is PlacedBoard)) return;
            float limit = reachable ? best : float.MaxValue;
            var low = FacilityUnder(ray, limit);
            if (low == null) low = LookedAt(ray, limit, OverLook);
            if (low == null) return;
            site = null;
            other = low;
            _reclaimFar = false;
        }

        // 조준선이 limit(m) 안에서 지나가는, 손 닿는 곳의 충돌체 없는 시설(모닥불). above: 시설 위로 이만큼(m) 지나가도 노린 것으로 친다.
        private MonoBehaviour LookedAt(Ray ray, float limit, float above)
        {
            MonoBehaviour best = null;
            foreach (var target in LookDemolishables.All)
            {
                if (!(target is MonoBehaviour facility) || !facility.isActiveAndEnabled || !InWorkRange(target)) continue;
                var box = target.LookBounds;
                box.max += Vector3.up * above;
                if (!box.IntersectRay(ray, out float distance) || distance >= limit) continue;
                limit = distance;
                best = facility;
            }
            return best;
        }

        // 조준선 바로 아래, 손 닿는 곳에 있는 시설 중 가장 가까운 것. limit: 조준선이 닿은 곳까지의 거리(그 뒤의 것은 고르지 않음).
        private MonoBehaviour FacilityUnder(Ray ray, float limit)
        {
            var me = _worker.WorkerTransform.position;
            var flat = new Vector3(ray.direction.x, 0f, ray.direction.z);
            float pace = flat.magnitude;
            if (pace < .05f) return null;
            flat /= pace;
            MonoBehaviour best = null;
            float nearest = float.MaxValue;
            int count = Physics.OverlapSphereNonAlloc(me + Vector3.up * .8f, _workRange + 1.5f, _nearFacilities, ~(1 << 2), QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var hit = _nearFacilities[i];
                if (!(hit.GetComponentInParent<IDemolishable>() is MonoBehaviour facility) || facility is PlacedBoard || !facility.isActiveAndEnabled) continue;
                var bounds = hit.bounds;
                // 내 몸에서 조준선 쪽으로 수평으로 뻗어 시설에 닿는 곳.
                if (!hit.Raycast(new Ray(new Vector3(me.x, bounds.center.y, me.z), flat), out var touch, _workRange + 1.5f) || touch.distance >= nearest) continue;
                float along = Vector3.Dot(touch.point - ray.origin, flat) / pace;
                if (along > limit || ray.GetPoint(along).y - bounds.max.y > OverLook || !InWorkRange((IDemolishable)facility)) continue;
                nearest = touch.distance;
                best = facility;
            }
            return best;
        }

        // 조준선이 닿은 물체가 회수할 수 있는 것이면 담는다.
        private void FindHit(Collider first, out ConstructionSite site, out MonoBehaviour other)
        {
            site = null;
            other = null;
            if (first == null) return;
            var found = first.GetComponentInParent<ConstructionSite>();
            if (found != null)
            {
                if (!found.isActiveAndEnabled || !found.IsComplete || found.IsDemolishing) return;
                site = found;
                _reclaimFar = !InWorkRange(found);
                return;
            }
            foreach (var behaviour in first.GetComponentsInParent<MonoBehaviour>())
            {
                if (!(behaviour is IDemolishable demolishable) || !behaviour.isActiveAndEnabled) continue;
                other = behaviour;
                _reclaimFar = !InWorkRange(demolishable);
                return;
            }
        }

        private void SetReclaimTarget(ConstructionSite site, MonoBehaviour other)
        {
            SetReclaimHighlight(false);
            _reclaimSite = site;
            _reclaimOther = other;
            _reclaimHeld = 0;
            // 도끼로 노리는 동안 빨간 아웃라인으로 무엇이 회수될지 보이게(12-23 사용자).
            SetReclaimHighlight(true);
        }

        private void SetReclaimHighlight(bool on)
        {
            var target = _reclaimSite != null ? _reclaimSite.gameObject : _reclaimOther != null ? _reclaimOther.gameObject : null;
            _reclaimOutline.Set(on ? target : null);
            // 떼면 색도 풀리므로 붙일 때마다 다시 준다.
            if (on && target != null) _reclaimOutline.Tint(RemoveLine);
        }

        private void Reclaim()
        {
            if (_held == null || !_held.TryGetHeld(out var axe)) return;
            if (_reclaimSite != null)
            {
                var site = _reclaimSite;
                if (site.HasDependents)
                {
                    ShowReclaimMessage("위에 연결된 부품을 먼저 챙기세요");
                    return;
                }
                SetReclaimTarget(null, null);
                if (AskHost(site, site.Blueprint.DisplayName, axe)) return;
                var at = site.transform.position;
                var costs = RemoveAndCollect(site, out int planks);
                DropReclaimed(costs, at);
                ShowReclaimMessage(site.Blueprint.DisplayName + " 회수" + (planks > 0 ? "  ·  판자 " + planks + "개 함께 회수" : string.Empty) + DroppedText(costs));
                WearAxe(axe);
                return;
            }
            if (_reclaimOther == null) return;
            var other = (IDemolishable)_reclaimOther;
            var target = _reclaimOther;
            if (target is PlacedBoard board && board.HasPosts)
            {
                ShowReclaimMessage("위에 세운 목책을 먼저 챙기세요");
                return;
            }
            SetReclaimTarget(null, null);
            if (AskHost(target, other.DisplayName, axe)) return;
            var spot = other.Position;
            var refund = other.Demolish();
            DropReclaimed(refund, spot);
            ShowReclaimMessage(other.DisplayName + " 회수" + DroppedText(refund));
            WearAxe(axe);
        }

        // 로컬 멀티 참가자: 직접 지우지 않고 방장에게 묻는다(방장 판정 C3·C4). 방장이 지우면 철거 소식이 따로 오고,
        // 돌려받을 재료도 방장이 바닥에 떨어뜨린다. 방장 자신·혼자 플레이는 false(원래대로 회수).
        private bool AskHost(MonoBehaviour target, string name, ResourceType axe)
        {
            bool asked = HostAuthority.HostAuthorityClient.RequestRemove(target,
                refund =>
                {
                    if (this == null) return;
                    // 재료는 방장이 바닥에 떨어뜨렸다. 여기서 또 만들면 두 배가 된다.
                    ShowReclaimMessage(name + " 회수" + DroppedText(refund));
                    WearAxe(axe);
                },
                reason =>
                {
                    if (this != null) ShowReclaimMessage(name + " 회수 실패: " + HostAuthority.RejectReasons.Korean(reason));
                });
            if (asked) ShowReclaimMessage(name + " 챙기는 중…");
            return asked;
        }

        // 회수한 재료를 바닥에 떨어뜨린다(12-23 사용자). 줍는 기능이 없는 씬에서만 가방에 바로 넣는다.
        private void DropReclaimed(IReadOnlyList<ResourceCost> costs, Vector3 at)
        {
            if (GroundDrops.TryScatter(costs, at, _worker.WorkerTransform.position)) return;
            foreach (var cost in costs) _resources.Add(cost.Type, cost.Amount);
        }

        private static string DroppedText(IReadOnlyList<ResourceCost> costs) =>
            costs.Count > 0 ? "  ·  바닥에 떨어짐: " + ResourceTypeNames.Format(costs) : string.Empty;

        // 다른 알림과 같은 자리·모양(Shared GameNotice). 같은 회수의 "챙기는 중…"은 결과로 바뀐다.
        private static void ShowReclaimMessage(string message) => ProjectCE.Shared.UI.GameNotice.Post(message, 3f, "reclaim");

        private string ReclaimName => _reclaimSite != null ? _reclaimSite.Blueprint.DisplayName
            : _reclaimOther != null ? ((IDemolishable)_reclaimOther).DisplayName : null;

        // 상호작용(E) 안내 줄 바로 아래에 다른 안내와 같은 알약으로 띄운다. 0.5초면 끝나므로 진행 막대는 띄우지 않는다(12-23 사용자).
        private void OnGUI()
        {
            if (ProjectCE.Shared.UI.GameUi.Covered) return;
            if (Event.current.type != EventType.Repaint) return;
            var center = new Vector2(Screen.width * .5f, Screen.height * .72f + 48 * Mathf.Max(1, Screen.height / 720f));
            // 12-21 피드백: "[E] 문 열기" 글자 대신 문 옆에 동그란 E와 짧은 설명을 띄운다(그릴 수 없으면 예전처럼 글자).
            string door = DoorHint;
            if (door != null && !PlayerFocus.CursorWanted && ProjectCE.Shared.UI.GameUi.WorldKey(_nearDoor.transform, label: ProjectCE.Shared.UI.GameUi.KeyLabel(door))) door = null;
            string text = door;
            if (ReclaimName != null)
                text = (door != null ? door + "  ·  " : string.Empty)
                    + (_reclaimFar ? "더 가까이 가면 " + ReclaimName + " 챙기기" : "[우클릭 길게] " + ReclaimName + " 챙기기");
            if (!ProjectCE.Shared.UI.GameUi.WorkShown) ProjectCE.Shared.UI.GameUi.HintPrompt("reclaim", center, text);
        }
    }
}
