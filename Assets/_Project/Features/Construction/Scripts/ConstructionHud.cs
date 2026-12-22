using ProjectCE.Core;
using ProjectCE.Shared.UI;
using UnityEngine;

namespace ProjectCE.Features.Construction
{
    [RequireComponent(typeof(ConstructionController))]
    public class ConstructionHud : MonoBehaviour
    {

        private const float SlotWidth = 96f;
        private const float SlotStep = 102f;
        private const float SlotHeight = 84f;
        private float BarWidth => SlotStep * _controller.TabCount + SlotWidth;
        private ConstructionController _controller;
        private GUIStyle _label;
        private GUIStyle _slot;
        private GUIStyle _small;
        private GUIStyle _number;
        private readonly string[] _progressLabels = new string[101];
        private static readonly Color DemolishAccent = new Color(.95f, .42f, .34f, 1);
        private static readonly string[] SlotNumbers = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "" };
        private ConstructionSite _cachedSite;
        private int _cachedStage = -1;
        private bool _cachedPaid;
        private bool _cachedDemolishing;
        private string _siteTitle;
        private string _siteDetail;

        private float Scale => Mathf.Min(Mathf.Clamp(Screen.width / 1280f, .6f, 1.5f), Screen.width / (BarWidth + 24f));

        private void Awake()
        {
            _controller = GetComponent<ConstructionController>();

            for (int i = 0; i <= 100; i++) _progressLabels[i] = i + "%";
        }

        public bool IsOverHotbar(Vector2 screenPoint)
        {
            // 설계도 칸은 건설 모드(B)에서만 보인다.
            if (_controller == null || !_controller.BuildMode) return false;
            float s = Scale;
            return _controller.enabled && new Rect(Screen.width * .5f - BarWidth * .5f * s, Bottom(s) - 40 * s, BarWidth * s, (SlotHeight + 48) * s)
                .Contains(new Vector2(screenPoint.x, Screen.height - screenPoint.y));
        }

        // 부품 칸 윗변. 건설 모드가 아닐 때는 안내 줄·진행 상자가 퀵슬롯 위에 오도록 예전 높이를 쓴다.
        private float Bottom(float s) => Screen.height - (_controller.BuildMode ? SlotHeight + 26f : 96f) * s;

        private void OnGUI()
        {
            if (ProjectCE.Shared.UI.GameUi.Covered) return;
            if (_controller == null || !_controller.enabled) return;
            if (_label == null)
            {
                _label = new GUIStyle(GUI.skin.label) { font = GameUi.Font, alignment = TextAnchor.MiddleCenter, richText = false };
                _label.normal.textColor = Color.white;
                _slot = new GUIStyle(_label) { font = GameUi.BoldFont };
                _small = new GUIStyle(_label);
                _number = new GUIStyle(_slot) { alignment = TextAnchor.MiddleLeft };
                _number.normal.textColor = GameUi.Muted;
            }
            float s = Scale;
            _label.fontSize = Mathf.RoundToInt(17 * s);
            _slot.fontSize = Mathf.RoundToInt(13 * s);
            _small.fontSize = Mathf.RoundToInt(14 * s);
            _number.fontSize = Mathf.RoundToInt(12 * s);
            float left = Screen.width * .5f - BarWidth * .5f * s;
            float bottom = Bottom(s);
            // 부품 칸은 건설 모드(B)에서만 그린다. 평소에는 그 자리에 퀵슬롯이 있다.
            if (_controller.BuildMode)
            {
                if (_controller.HasCampTab)
                {
                    var assembly = new Rect(left, bottom - 40*s, 118*s, 28*s);
                    var camp = new Rect(left + 124*s, bottom - 40*s, 118*s, 28*s);
                    if (GameUi.Tab(assembly, "집 짓기", !_controller.CampTab)) _controller.SetCampTab(false);
                    if (GameUi.Tab(camp, "야영·울타리", _controller.CampTab)) _controller.SetCampTab(true);
                }
                GameUi.Panel(new Rect(left - 8*s, bottom - 8*s, (BarWidth + 16)*s, (SlotHeight + 16)*s));
                for (int i = 0; i <= _controller.TabCount; i++)
                {
                    Rect slot = new Rect(left + i * SlotStep * s, bottom, SlotWidth * s, SlotHeight * s);
                    bool demolishSlot = i == _controller.TabCount;
                    int index = _controller.TabStart + i;
                    bool selected = demolishSlot ? _controller.DemolishMode : _controller.Selection == index;
                    var blueprint = demolishSlot ? null : _controller.Blueprints[index];
                    GameUi.Well(slot, GameUi.Hover(slot), selected);
                    var icon = GameSkin.Get("Build/" + (demolishSlot ? "demolish" : blueprint.Id));
                    if (icon != null && Event.current.type == EventType.Repaint)
                        GameSkin.Draw(new Rect(slot.center.x - 27*s, slot.y + 6*s, 54*s, 54*s), icon, Color.white);
                    GUI.Label(new Rect(slot.x + 8*s, slot.y + 4*s, 24*s, 18*s), demolishSlot ? "X" : SlotNumbers[Mathf.Min(i, SlotNumbers.Length - 1)], _number);
                    GUI.Label(new Rect(slot.x, slot.yMax - 25*s, slot.width, 20*s), demolishSlot ? "철거" : blueprint.DisplayName, _slot);
                    if (!GUI.Button(slot, GUIContent.none, GUIStyle.none)) continue;
                    UiSound.Click();
                    if (demolishSlot) _controller.ToggleDemolishMode();
                    else _controller.SelectBlueprint(index);
                }
            }
            Rect prompt = new Rect(Screen.width * .5f - 430*s, bottom - 67*s, 860*s, 32*s);
            // 안내 줄은 다른 안내와 같은 알약 모양([키]는 키 모양).
            GameUi.Prompt(prompt.center, _controller.Prompt, 12);
            if (Cursor.lockState == CursorLockMode.Locked && (_controller.Selection >= 0 || _controller.DemolishMode))
            {
                Vector2 center = new Vector2(Screen.width * .5f, Screen.height * .5f);
                Draw(new Rect(center.x - 7*s, center.y - s, 14*s, 2*s), Color.white);
                Draw(new Rect(center.x - s, center.y - 7*s, 2*s, 14*s), Color.white);
            }

            var site = _controller.ActiveSite != null ? _controller.ActiveSite : _controller.NearbySite;
            if (site == null || (site.IsComplete && !site.IsDemolishing)) return;
            RefreshSiteText(site);
            bool demolishing = site.IsDemolishing;
            float progress = demolishing ? site.DemolishProgress : site.Progress;
            Rect panel = new Rect(Screen.width * .5f - 190*s, bottom - 160*s, 380*s, 100*s);
            GameUi.Panel(panel);
            GUI.Label(new Rect(panel.x + 10*s, panel.y + 6*s, 360*s, 25*s), _siteTitle, _label);
            var detail = new Rect(panel.x + 10*s, panel.y + 30*s, 360*s, 22*s);
            if (demolishing) GameUi.KeyHint(detail, "C", "취소");
            else GUI.Label(detail, _siteDetail, _small);
            Rect bar = new Rect(panel.x + 16*s, panel.y + 66*s, 296*s, 13*s);
            GameUi.Gauge(bar, GameSkin.Gauge.Progress, progress, demolishing ? DemolishAccent : Color.white);
            GUI.Label(new Rect(panel.x + 316*s, panel.y + 57*s, 54*s, 30*s), _progressLabels[Mathf.Clamp(Mathf.RoundToInt(progress * 100), 0, 100)], _small);
        }

        // 단계·상태가 바뀔 때만 문자열을 다시 만듭니다.
        private void RefreshSiteText(ConstructionSite site)
        {
            if (site == _cachedSite && site.StageIndex == _cachedStage && site.StagePaid == _cachedPaid
                && site.IsDemolishing == _cachedDemolishing && _siteTitle != null) return;
            _cachedSite = site;
            _cachedStage = site.StageIndex;
            _cachedPaid = site.StagePaid;
            _cachedDemolishing = site.IsDemolishing;
            if (site.IsDemolishing)
            {
                _siteTitle = site.Blueprint.DisplayName + " · 철거 중";
                _siteDetail = "";
                return;
            }
            _siteTitle = site.Blueprint.DisplayName + " · " + ConstructionController.StageLabel(site);
            var stage = site.CurrentStage;
            _siteDetail = site.StagePaid ? "재료 투입 완료" : "필요 재료: " + ResourceTypeNames.Format(stage.Costs);
        }

        // 칸은 둥근 모서리로 그린다(Shared GameUi). 큰 상자는 GameUi.Panel을 바로 쓴다.
        private static void Draw(Rect rect, Color color)
        {
            GameUi.WindowFill(rect, color, false, false);
        }
    }
}
