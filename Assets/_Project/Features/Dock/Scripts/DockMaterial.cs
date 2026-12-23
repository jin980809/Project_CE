using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.Dock
{
    /// <summary>사다리 연습 재료 한 개(나무나 줄). 주우면 사라졌다가 같은 자리에 다시 생긴다. 내 화면에서만 바뀐다.</summary>
    public sealed class DockMaterial : MonoBehaviour
    {
        private const float RespawnSeconds = 30f;

        private static readonly List<DockMaterial> _all = new List<DockMaterial>();
        public static IReadOnlyList<DockMaterial> All => _all;

        [Tooltip("켜면 줄, 끄면 나무")]
        [SerializeField] private bool _rope;

        private Renderer[] _parts;
        private float _backIn;

        public bool IsRope => _rope;
        public bool Ready => _backIn <= 0f;

        private void Awake() => _parts = GetComponentsInChildren<Renderer>();

        private void OnEnable() => _all.Add(this);

        private void OnDisable() => _all.Remove(this);

        public void Take()
        {
            _backIn = RespawnSeconds;
            Show(false);
        }

        private void Update()
        {
            if (Ready) return;
            _backIn -= Time.deltaTime;
            if (Ready) Show(true);
        }

        private void Show(bool on)
        {
            foreach (var part in _parts) part.enabled = on;
        }
    }
}
