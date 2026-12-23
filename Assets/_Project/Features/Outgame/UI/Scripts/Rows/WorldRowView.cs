using System;
using ProjectCE.Core.Api;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectCE.Features.Outgame
{
    /// <summary>
    /// 로비 생성하기 팝업의 내 섬 한 칸(와이어프레임 4p). 섬이 있으면 카드에 지도, 아래에 "섬 1 / 날짜 시각 / 최대 N일 버팀"과 X(삭제),
    /// 탈출에 성공한 섬은 마지막 줄이 "탈출함 · N일 버팀",
    /// 비어 있으면 "+ 새 섬"(누르면 만든다). 칸을 누르면 고르고, X는 두 번 눌러야 지운다(클라우드 저장본까지 지워짐).
    /// </summary>
    public sealed class WorldRowView : MonoBehaviour
    {
        [SerializeField] private Button _select;
        [SerializeField] private GameObject _selectedMark;
        [SerializeField] private GameObject _filled;
        [SerializeField] private GameObject _empty;
        [SerializeField] private Text _name;
        [SerializeField] private Text _detail;
        [SerializeField] private Button _delete;
        [SerializeField] private WaitingRoomMap _map;

        /// <summary>섬이 있는 칸.</summary>
        public void Set(WorldSummary world, WaitingMap map, bool selected, bool deleteArmed, Action onSelect, Action onDelete)
        {
            Show(true);
            if (_selectedMark != null)
            {
                _selectedMark.SetActive(selected);
            }

            // 마지막 저장 시각(없으면 만든 시각)
            var at = (world.Latest?.SavedAt ?? world.CreatedAt).ToLocalTime();
            Write(_name, world.Name);
            Write(_detail, deleteArmed
                ? "X를 한 번 더 누르면 삭제돼요\n(클라우드 저장본도 지워져요)"
                : $"{at:yyyy.MM.dd HH:mm}\n{(world.Escaped ? "탈출함 ·" : "최대")} {world.DaysSurvived}일 버팀");
            if (_detail != null)
            {
                // 카드 아래 글자는 양피지 위라 짙은 갈색(빌더 OutgameSceneBuilder의 Ink).
                _detail.color = deleteArmed ? new Color(.72f, .16f, .1f, 1f) : new Color(.24f, .16f, .08f, 1f);
            }

            if (_map != null)
            {
                _map.Show(map);
            }

            Listen(_select, onSelect);
            Listen(_delete, onDelete);
        }

        /// <summary>빈 칸. 누르면 새 섬을 만든다. 더 만들 수 없으면(3개) 이 칸은 나오지 않는다.</summary>
        public void SetEmpty(Action onCreate)
        {
            Show(false);
            if (_selectedMark != null)
            {
                _selectedMark.SetActive(false);
            }

            Listen(_select, onCreate);
        }

        private void Show(bool filled)
        {
            if (_filled != null)
            {
                _filled.SetActive(filled);
            }

            if (_empty != null)
            {
                _empty.SetActive(!filled);
            }

            if (_map != null)
            {
                _map.gameObject.SetActive(filled);
            }

            if (_delete != null)
            {
                _delete.gameObject.SetActive(filled);
            }
        }

        private static void Listen(Button button, Action action)
        {
            if (button == null)
            {
                return;
            }

            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(() => action());
        }

        private static void Write(Text label, string text)
        {
            if (label != null)
            {
                label.text = text;
            }
        }
    }
}
