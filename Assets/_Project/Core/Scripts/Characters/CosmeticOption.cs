using System;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 고를 수 있는 꾸미기 옷 하나. 모델은 그대로 두고 머터리얼만 갈아 끼운다.
    /// id가 비어 있으면 기본 옷(갈아 끼울 것 없음).
    /// </summary>
    [Serializable]
    public sealed class CosmeticOption
    {
        /// <summary>원본 모델의 머터리얼 이름 → 대신 쓸 머터리얼.</summary>
        [Serializable]
        public struct Swap
        {
            public string Source;
            public Material Material;
        }

        [SerializeField] private CosmeticPart _part;
        [SerializeField] private string _id;
        [SerializeField] private string _name;
        [SerializeField] private Swap[] _swaps;

        [Tooltip("고르는 화면에 보이는 그림")]
        [SerializeField] private Texture _icon;

        public CosmeticPart Part => _part;
        public string Id => _id ?? "";
        public string Name => _name;
        public Swap[] Swaps => _swaps ?? Array.Empty<Swap>();

        public Texture Icon => _icon;

        public CosmeticOption(CosmeticPart part, string id, string name, Swap[] swaps, Texture icon)
        {
            _part = part;
            _id = id;
            _name = name;
            _swaps = swaps;
            _icon = icon;
        }
    }
}
