using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>채집·삽 안내를 그립니다. 제작은 누르면 바로 끝나므로 진행 표시가 없습니다(12-23). 재료 개수·가방 전체와 제작은 InventoryWindow(Tab)가 보여 줍니다.</summary>
    public class InventoryHud : MonoBehaviour
    {
        [SerializeField] private PlayerInventory _inventory;
        [SerializeField] private ResourceGatherer _gatherer;
        private ShovelDigger _digger;

        private void OnGUI()
        {
            if (ProjectCE.Shared.UI.GameUi.Covered) return;
            if (_inventory == null || Event.current.type != EventType.Repaint) return;

            // 12-21: 채집·삽 안내는 사냥 쪽 안내 줄(72%) 바로 아래 알약으로. 일어난 일 알림은 Shared GameNotice가 그 위에 띄운다.
            float centerY = Screen.height * .72f + 34 * ProjectCE.Shared.UI.GameUi.Scale;
            var center = new Vector2(Screen.width * .5f, centerY);
            if (PlayerFocus.CursorWanted) return;
            if (_digger == null) _digger = _gatherer != null ? _gatherer.GetComponent<ShovelDigger>() : GetComponent<ShovelDigger>();
            bool digging = _digger != null && _digger.Digging;
            // 땅을 파는 중이면 삽 안내가 먼저, 아니면 채집 → 제작 → 삽(들고 있을 때) 순서.
            string prompt = digging ? _digger.Prompt : _gatherer != null ? _gatherer.Prompt : null;
            // 12-21 피드백: "[E] 돌 줍기" 같은 줍기 안내는 글자 대신 그 물건 옆에 동그란 E와 짧은 설명을 띄운다.
            if (!digging && _gatherer != null && prompt != null && prompt.StartsWith("[E]")
                && _gatherer.PromptTarget is Transform pick && ProjectCE.Shared.UI.GameUi.WorldKey(pick, label: ProjectCE.Shared.UI.GameUi.KeyLabel(prompt)))
            {
                // 뒤에 붙은 도움말(코코넛은 도끼·돌칼로 깬다)은 글자로 남긴다.
                int tip = prompt.IndexOf("  ·  ", System.StringComparison.Ordinal);
                prompt = tip < 0 ? null : prompt.Substring(tip + 5);
            }
            var tree = _gatherer != null ? _gatherer.Chopping : null;
            // 12-21 피드백: 나무 베기·바위 캐기는 글자 대신 찍을 곳에 마우스 그림(좌클릭 단추만 금색, 길게 누르기 고리),
            // 자르는 중에는 그 자리에 둥근 손질도(찍을 때마다 한 칸)를 띄운다. 화면 밖이면 아무것도 띄우지 않는다(12-23 사용자: 캘 때 아래 막대는 필요 없음).
            if (!digging && tree != null)
            {
                if (_gatherer.ChopMark is Vector3 at) ProjectCE.Shared.UI.GameUi.WorldProgressRing(at + Vector3.up * .15f, _gatherer.ChopProgress, _gatherer.ChopSegments);
                return;
            }
            if (!digging && _gatherer != null && _gatherer.ChopMark is Vector3 mark)
            {
                if (prompt != null && prompt.StartsWith("[좌클릭") && ProjectCE.Shared.UI.GameUi.WorldMouse(mark + Vector3.up * .35f, true, true, ProjectCE.Shared.UI.GameUi.KeyLabel(prompt)))
                    prompt = null;
            }
            if (string.IsNullOrEmpty(prompt) && _digger != null) prompt = _digger.Prompt;
            // 먹기·손질 같은 진행 막대가 바로 위 줄에서 내려와 이 자리를 쓰므로 그동안은 비켜 준다.
            if (!ProjectCE.Shared.UI.GameUi.WorkShown) ProjectCE.Shared.UI.GameUi.HintPrompt("gather", center, prompt);
        }
    }
}
