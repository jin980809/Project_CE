using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Construction
{
    [RequireComponent(typeof(ConstructionController))]
    public class ConstructionHud : MonoBehaviour
    {
        [SerializeField] private Font _font;
        // 설계도 5칸 + X 철거 (건설 모드에서 클릭)
        private const int SlotCount = ConstructionController.BlueprintCount + 1;
        private const int DemolishSlot = SlotCount - 1;
        private const float SlotWidth = 124f;
        private const float SlotStep = 130f;
        private const float BarWidth = SlotStep * SlotCount - (SlotStep - SlotWidth);
        private ConstructionController _controller;
        private GUIStyle _label;
        private GUIStyle _slot;
        private GUIStyle _small;
        private readonly string[] _slotLabels = new string[SlotCount];
        private readonly string[] _progressLabels = new string[101];
        private static readonly Color PanelColor = new Color(.055f, .075f, .075f, .93f);
        private static readonly Color Accent = new Color(.49f, .84f, .67f, 1);
        private static readonly Color DemolishAccent = new Color(.95f, .42f, .34f, 1);
        private ConstructionSite _cachedSite;
        private int _cachedStage = -1;
        private bool _cachedPaid;
        private bool _cachedDemolishing;
        private string _siteTitle;
        private string _siteDetail;

        private float Scale => Mathf.Clamp(Screen.width / 1280f, .6f, 1.5f);

        private void Awake()
        {
            _controller = GetComponent<ConstructionController>();
            for (int i = 0; i < ConstructionController.BlueprintCount; i++)
                _slotLabels[i] = _controller.Blueprints[i].DisplayName;
            _slotLabels[DemolishSlot] = "X  철거";
            for (int i = 0; i <= 100; i++) _progressLabels[i] = i + "%";
        }

        public bool IsOverHotbar(Vector2 screenPoint)
        {
            // 설계도 칸은 건설 모드(B)에서만 보인다.
            if (_controller == null || !_controller.BuildMode) return false;
            float s = Scale;
            return new Rect(Screen.width * .5f - BarWidth * .5f * s, Screen.height - 98 * s, BarWidth * s, 76 * s)
                .Contains(new Vector2(screenPoint.x, Screen.height - screenPoint.y));
        }

        private void OnGUI()
        {
            if (_controller == null || !_controller.enabled) return;
            if (_label == null)
            {
                _label = new GUIStyle(GUI.skin.label) { font = _font, alignment = TextAnchor.MiddleCenter, richText = false };
                _label.normal.textColor = Color.white;
                _slot = new GUIStyle(_label) { fontStyle = FontStyle.Bold };
                _small = new GUIStyle(_label);
            }
            float s = Scale;
            _label.fontSize = Mathf.RoundToInt(17 * s);
            _slot.fontSize = Mathf.RoundToInt(17 * s);
            _small.fontSize = Mathf.RoundToInt(14 * s);
            float left = Screen.width * .5f - BarWidth * .5f * s;
            float bottom = Screen.height - 96 * s;
            // 설계도 칸은 건설 모드(B)에서만 그린다. 평소에는 그 자리에 퀵슬롯이 있다.
            if (_controller.BuildMode)
            {
                Draw(new Rect(left - 8*s, bottom - 8*s, (BarWidth + 16)*s, 78*s), PanelColor);
                for (int i = 0; i < SlotCount; i++)
                {
                    Rect slot = new Rect(left + i * SlotStep * s, bottom, SlotWidth * s, 60 * s);
                    bool demolishSlot = i == DemolishSlot;
                    bool selected = demolishSlot ? _controller.DemolishMode : _controller.Selection == i;
                    Color accent = demolishSlot ? DemolishAccent : Accent;
                    Draw(slot, selected ? accent : new Color(.18f, .23f, .23f, 1));
                    Draw(new Rect(slot.x + 2*s, slot.y + 2*s, slot.width - 4*s, slot.height - 4*s),
                        selected ? (demolishSlot ? new Color(.32f, .12f, .1f, 1) : new Color(.12f, .28f, .24f, 1)) : PanelColor);
                    if (!GUI.Button(slot, _slotLabels[i], _slot)) continue;
                    if (demolishSlot) _controller.ToggleDemolishMode();
                    else _controller.SelectBlueprint(i);
                }
            }
            Rect prompt = new Rect(Screen.width * .5f - 430*s, bottom - 48*s, 860*s, 32*s);
            Draw(prompt, new Color(.03f, .04f, .04f, .78f));
            GUI.Label(prompt, _controller.Prompt, _label);

            var site = _controller.ActiveSite != null ? _controller.ActiveSite : _controller.NearbySite;
            if (site == null || (site.IsComplete && !site.IsDemolishing)) return;
            RefreshSiteText(site);
            bool demolishing = site.IsDemolishing;
            float progress = demolishing ? site.DemolishProgress : site.Progress;
            Rect panel = new Rect(Screen.width * .5f - 190*s, bottom - 160*s, 380*s, 100*s);
            Draw(panel, PanelColor);
            GUI.Label(new Rect(panel.x + 10*s, panel.y + 6*s, 360*s, 25*s), _siteTitle, _label);
            GUI.Label(new Rect(panel.x + 10*s, panel.y + 30*s, 360*s, 22*s), _siteDetail, _small);
            Rect bar = new Rect(panel.x + 16*s, panel.y + 66*s, 296*s, 13*s);
            Draw(bar, new Color(.17f, .21f, .2f, 1));
            Draw(new Rect(bar.x, bar.y, bar.width * progress, bar.height), demolishing ? DemolishAccent : Accent);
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
                _siteDetail = "C 취소";
                return;
            }
            _siteTitle = site.Blueprint.DisplayName + " · " + ConstructionController.StageLabel(site);
            var stage = site.CurrentStage;
            _siteDetail = site.StagePaid ? "재료 투입 완료" : "필요 재료: " + ResourceTypeNames.Format(stage.Costs);
        }

        private static void Draw(Rect rect, Color color)
        {
            Color old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = old;
        }
    }
}
