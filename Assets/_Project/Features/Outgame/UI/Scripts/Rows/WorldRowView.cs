using System;
using ProjectCE.Core.Api;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectCE.Features.Outgame
{
    /// <summary>방 생성하기의 내 월드 한 줄. 줄을 누르면 고르고, 삭제는 두 번 눌러야 한다(클라우드 저장본까지 지워짐).</summary>
    public sealed class WorldRowView : MonoBehaviour
    {
        [SerializeField] private Button _select;
        [SerializeField] private GameObject _selectedMark;
        [SerializeField] private Text _name;
        [SerializeField] private Text _detail;
        [SerializeField] private Button _delete;

        public void Set(WorldSummary world, bool selected, bool deleteArmed, Action onSelect, Action onDelete)
        {
            if (_name != null)
            {
                _name.text = world.Name;
            }

            if (_detail != null)
            {
                var save = world.Latest == null ? "클라우드 저장 없음" : $"클라우드 저장 #{world.Latest.SaveIndex}";
                _detail.text = $"{world.DaysSurvived}일차 · {save}";
            }

            if (_selectedMark != null)
            {
                _selectedMark.SetActive(selected);
            }

            if (_select != null)
            {
                _select.onClick.RemoveAllListeners();
                _select.onClick.AddListener(() => onSelect());
            }

            if (_delete != null)
            {
                _delete.onClick.RemoveAllListeners();
                _delete.onClick.AddListener(() => onDelete());
                var label = _delete.GetComponentInChildren<Text>(true);
                if (label != null)
                {
                    label.text = deleteArmed ? "정말 삭제" : "삭제";
                }
            }
        }
    }
}
