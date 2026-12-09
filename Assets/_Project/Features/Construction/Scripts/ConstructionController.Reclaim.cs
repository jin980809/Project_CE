using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.Construction
{
    // 근처 건축물 회수(12-09). 건설 모드가 빠져(12-07) 철거할 길이 없어서, 건축물 가까이에 서면 "[B 길게] 회수"를 띄운다.
    // - 대상: 다 지은 구조물(텐트·목책·울타리 판자 등 ConstructionSite)과 다른 기능이 만든 시설(작업대·보관 상자·사다리 등 IDemolishable).
    // - B를 HoldSeconds 동안 누르고 있으면 회수한다(실수로 지우지 않게). 떼거나 멀어지면 처음부터.
    // - 돌려받는 재료는 철거 모드와 같다: 구조물은 DemolitionRefund(다 지은 것은 절반), 시설은 그 시설이 정한 값.
    //   목책을 회수하면 붙은 판자도 같이 회수한다. 위에 다른 부품이 올라간 구조물은 그것부터 회수해야 한다.
    // - 로컬 멀티: 없어진 것을 LocalBuildSync가 훑어서 다른 PC에 알린다.
    public partial class ConstructionController
    {
        private const float HoldSeconds = .8f;
        private ICraftWorker _reclaimer;
        private ConstructionSite _reclaimSite;
        private MonoBehaviour _reclaimOther;
        private float _reclaimHeld;
        private string _reclaimMessage;
        private float _reclaimMessageUntil;
        private GUIStyle _reclaimStyle;

        private void Update()
        {
            if (_worker == null || _resources == null) return;
            if (_reclaimer == null) _reclaimer = _workerBehaviour as ICraftWorker;
            var keyboard = Keyboard.current;
            bool free = keyboard != null && Application.isFocused && !PlayerFocus.CursorWanted && !PlayerFocus.Placing
                && _activeSite == null && (_reclaimer == null || !_reclaimer.IsBusy && !_reclaimer.IsDown);
            ConstructionSite site = null;
            MonoBehaviour other = null;
            if (free) FindReclaimTarget(out site, out other);
            if (site != _reclaimSite || other != _reclaimOther) SetReclaimTarget(site, other);
            if (_reclaimSite == null && _reclaimOther == null || !keyboard.bKey.isPressed)
            {
                if (_reclaimHeld > 0) SetReclaimHighlight(false);
                _reclaimHeld = 0;
                return;
            }
            if (_reclaimHeld <= 0) SetReclaimHighlight(true);
            _reclaimHeld += Time.deltaTime;
            if (_reclaimHeld < HoldSeconds) return;
            _reclaimHeld = 0;
            Reclaim();
        }

        // 가장 가까운(손 닿는) 건축물 하나. 구조물과 시설 중 더 가까운 쪽.
        private void FindReclaimTarget(out ConstructionSite site, out MonoBehaviour other)
        {
            site = null;
            other = null;
            var position = _worker.WorkerTransform.position;
            float best = float.MaxValue;
            foreach (var candidate in ConstructionSite.All)
            {
                if (candidate == null || !candidate.isActiveAndEnabled || !candidate.IsComplete || candidate.IsDemolishing || !InWorkRange(candidate)) continue;
                float gap = candidate.DistanceToWorker(position);
                if (gap >= best) continue;
                best = gap;
                site = candidate;
            }
            foreach (var behaviour in FindDemolishables())
            {
                var demolishable = (IDemolishable)behaviour;
                if (!InWorkRange(demolishable)) continue;
                float gap = demolishable.DistanceTo(position);
                if (gap >= best) continue;
                best = gap;
                site = null;
                other = behaviour;
            }
        }

        // 시설은 기능마다 목록이 따로라 1초마다 씬에서 다시 모은다(시설 수가 적어서 충분).
        private readonly List<MonoBehaviour> _demolishables = new List<MonoBehaviour>();
        private float _demolishablesAt = -10f;

        private List<MonoBehaviour> FindDemolishables()
        {
            if (Time.unscaledTime - _demolishablesAt < 1f)
            {
                _demolishables.RemoveAll(item => item == null || !item.isActiveAndEnabled);
                return _demolishables;
            }
            _demolishablesAt = Time.unscaledTime;
            _demolishables.Clear();
            foreach (var behaviour in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
                if (behaviour is IDemolishable && behaviour.isActiveAndEnabled && behaviour.GetComponent<ConstructionSite>() == null)
                    _demolishables.Add(behaviour);
            return _demolishables;
        }

        private void SetReclaimTarget(ConstructionSite site, MonoBehaviour other)
        {
            SetReclaimHighlight(false);
            _reclaimSite = site;
            _reclaimOther = other;
            _reclaimHeld = 0;
        }

        private void SetReclaimHighlight(bool on)
        {
            if (_reclaimSite != null) _reclaimSite.SetHighlight(on);
            if (_reclaimOther != null) ((IDemolishable)_reclaimOther).SetHighlight(on);
        }

        private void Reclaim()
        {
            if (_reclaimSite != null)
            {
                var site = _reclaimSite;
                if (site.HasDependents)
                {
                    ShowReclaimMessage("위에 연결된 부품을 먼저 회수하세요");
                    return;
                }
                SetReclaimTarget(null, null);
                if (AskHost(site, site.Blueprint.DisplayName)) return;
                ShowReclaimMessage(site.Blueprint.DisplayName + " 회수" + RemoveWithRefund(site));
                return;
            }
            if (_reclaimOther == null) return;
            var other = (IDemolishable)_reclaimOther;
            var target = _reclaimOther;
            SetReclaimTarget(null, null);
            if (AskHost(target, other.DisplayName)) return;
            var refund = other.Demolish();
            foreach (var cost in refund) _resources.Add(cost.Type, cost.Amount);
            ShowReclaimMessage(other.DisplayName + " 회수" + (refund.Count > 0 ? "  ·  돌려받음: " + ResourceTypeNames.Format(refund) : string.Empty));
        }

        // 로컬 멀티 참가자: 직접 지우지 않고 방장에게 묻는다(방장 판정 C3·C4). 방장이 지우면 철거 소식이 따로 오고,
        // 돌려받을 재료는 방장이 정해 보내 준다. 방장 자신·혼자 플레이·사다리는 false(원래대로 회수).
        private bool AskHost(MonoBehaviour target, string name)
        {
            bool asked = HostAuthority.HostAuthorityClient.RequestRemove(target,
                refund =>
                {
                    if (this == null || _resources == null) return;
                    foreach (var cost in refund) _resources.Add(cost.Type, cost.Amount);
                    ShowReclaimMessage(name + " 회수" + RefundText(refund));
                },
                reason =>
                {
                    if (this != null) ShowReclaimMessage(name + " 회수 실패: " + HostAuthority.RejectReasons.Korean(reason));
                });
            if (asked) ShowReclaimMessage(name + " 회수하는 중…");
            return asked;
        }

        private void ShowReclaimMessage(string message)
        {
            _reclaimMessage = message;
            _reclaimMessageUntil = Time.unscaledTime + 3f;
        }

        private string ReclaimName => _reclaimSite != null ? _reclaimSite.Blueprint.DisplayName
            : _reclaimOther != null ? ((IDemolishable)_reclaimOther).DisplayName : null;

        // 상호작용(E) 안내 줄 바로 아래에 한 줄로 띄운다.
        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            string text;
            if (Time.unscaledTime < _reclaimMessageUntil) text = _reclaimMessage;
            else if (ReclaimName == null) return;
            else if (_reclaimHeld > 0) text = ReclaimName + " 회수 중  " + Mathf.RoundToInt(100 * Mathf.Clamp01(_reclaimHeld / HoldSeconds)) + "%";
            else text = "[B 길게] " + ReclaimName + " 회수";
            float unit = Mathf.Max(1, Screen.height / 720f);
            if (_reclaimStyle == null)
            {
                _reclaimStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                if (_hud != null && _hud.Font != null) _reclaimStyle.font = _hud.Font;
            }
            _reclaimStyle.fontSize = Mathf.RoundToInt(17 * unit);
            var rect = new Rect(0, Screen.height * .72f + 34 * unit, Screen.width, 28 * unit);
            _reclaimStyle.normal.textColor = new Color(0, 0, 0, .75f);
            GUI.Label(new Rect(rect.x + 1.5f, rect.y + 1.5f, rect.width, rect.height), text, _reclaimStyle);
            _reclaimStyle.normal.textColor = new Color(1f, .82f, .7f);
            GUI.Label(rect, text, _reclaimStyle);
        }
    }
}
