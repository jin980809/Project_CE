using System;
using ProjectCE.Core;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectCE.Features.Outgame
{
    /// <summary>옷 고르기 창의 칸 하나: 아이콘과 이름. 입고 있는 옷은 금색 칸.</summary>
    public sealed class CosmeticCell : MonoBehaviour
    {
        private static readonly Color Strong = new Color(.93f, .76f, .42f, 1f);
        private static readonly Color StrongText = new Color(.12f, .09f, .04f, 1f);
        private static readonly Color Weak = new Color(.15f, .2f, .19f, 1f);

        [SerializeField] private Button _button;
        [SerializeField] private RawImage _icon;
        [SerializeField] private Text _name;

        public CosmeticOption Option { get; private set; }

        public void Init(CosmeticOption option, Action onClick)
        {
            Option = option;
            _icon.texture = option.Icon;
            _icon.enabled = option.Icon != null; // 그림이 없으면 흰 네모 대신 이름만
            _name.text = option.Name;
            _button.onClick.AddListener(() => onClick());
        }

        public void SetWorn(bool worn)
        {
            _button.image.color = worn ? Strong : Weak;
            _name.color = worn ? StrongText : Color.white;
        }
    }
}
