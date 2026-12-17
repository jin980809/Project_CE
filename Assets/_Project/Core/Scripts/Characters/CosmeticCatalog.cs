using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 고를 수 있는 꾸미기 옷 전체. 에셋은 메뉴 ProjectCE/Cosmetics/옷 색상 머터리얼 만들기가 만든다(손으로 고치지 않음).
    /// 대기실(Outgame)과 섬이 같이 쓰므로 Core에 둔다.
    /// </summary>
    public sealed class CosmeticCatalog : ScriptableObject
    {
        public const string ResourcePath = "Player/CosmeticCatalog";

        [SerializeField] private CosmeticOption[] _options = Array.Empty<CosmeticOption>();

        // 벗기는 그림도 머터리얼도 없어서 에셋에 넣지 않고 부위마다 하나씩 여기서 만든다.
        private static readonly CosmeticOption[] Bare = Enumerable.Range(0, CharacterLook.PartCount)
            .Select(part => new CosmeticOption((CosmeticPart)part, CharacterLook.Bare, "벗기", Array.Empty<CosmeticOption.Swap>(), null))
            .ToArray();

        private static CosmeticCatalog _current;
        private HashSet<string> _sources;

        /// <summary>옷 목록. 에셋이 아직 없으면 null(그러면 모두 기본 옷).</summary>
        public static CosmeticCatalog Current => _current != null ? _current : _current = Resources.Load<CosmeticCatalog>(ResourcePath);

        /// <summary>그 부위에서 고를 수 있는 옷. 기본 옷이 맨 앞, 벗기가 맨 뒤.</summary>
        public IEnumerable<CosmeticOption> For(CosmeticPart part) => _options.Where(o => o.Part == part).Append(Bare[(int)part]);

        /// <summary>그 id의 옷. 없으면(지워졌거나 다른 버전의 옷) null → 기본 옷으로 보인다.</summary>
        public CosmeticOption Find(CosmeticPart part, string id) => For(part).FirstOrDefault(o => o.Id == id);

        /// <summary>꾸미기 옷이 갈아 끼우는 원본 머터리얼의 이름인지.</summary>
        public bool IsReplaceable(string materialName) =>
            (_sources ??= new HashSet<string>(_options.SelectMany(o => o.Swaps).Select(s => s.Source))).Contains(materialName);

        /// <summary>에디터 빌더가 목록을 채울 때만 쓴다.</summary>
        public void SetOptions(CosmeticOption[] options)
        {
            _options = options;
            _sources = null;
        }
    }
}
