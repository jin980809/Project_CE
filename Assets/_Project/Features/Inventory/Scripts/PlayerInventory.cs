using System;
using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;
#if UNITY_EDITOR
using UnityEngine.InputSystem;
#endif

namespace ProjectCE.Features.Inventory
{
    /// <summary>플레이어가 가진 재료 개수. 저장하지 않고 플레이할 때마다 0개에서 시작합니다.</summary>
    public class PlayerInventory : MonoBehaviour, IResourceStore, IInventorySection
    {
        private static readonly ResourceType[] AllTypes = (ResourceType[])Enum.GetValues(typeof(ResourceType));
        [SerializeField, Min(1)] private int _cheatAmount = 20;
        private readonly int[] _counts = new int[AllTypes.Length];

        public static IReadOnlyList<ResourceType> Types => AllTypes;
        public event Action Changed;

        public int Get(ResourceType type) => _counts[(int)type];

        public void Add(ResourceType type, int amount)
        {
            if (amount <= 0) return;
            _counts[(int)type] += amount;
            Changed?.Invoke();
        }

        public bool TrySpend(IReadOnlyList<ResourceCost> costs, List<ResourceCost> missing)
        {
            missing?.Clear();
            bool enough = true;
            if (costs != null)
            {
                foreach (var cost in costs)
                {
                    int lack = cost.Amount - Get(cost.Type);
                    if (lack <= 0) continue;
                    enough = false;
                    missing?.Add(new ResourceCost(cost.Type, lack));
                }
            }
            if (!enough) return false;
            if (costs != null)
                foreach (var cost in costs) _counts[(int)cost.Type] -= cost.Amount;
            Changed?.Invoke();
            return true;
        }

        public void Clear()
        {
            Array.Clear(_counts, 0, _counts.Length);
            Changed?.Invoke();
        }

        int IInventorySection.Order => 0;
        string IInventorySection.Title => "재료";

        void IInventorySection.Fill(List<InventoryLine> lines)
        {
            foreach (var type in AllTypes)
                if (_counts[(int)type] > 0) lines.Add(new InventoryLine(ResourceTypeNames.Korean(type), _counts[(int)type]));
        }

#if UNITY_EDITOR
        // 테스트용 치트: 에디터에서만 F9로 모든 재료를 얻습니다. 빌드에는 들어가지 않습니다.
        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null || !keyboard.f9Key.wasPressedThisFrame) return;
            foreach (var type in AllTypes) _counts[(int)type] += _cheatAmount;
            Changed?.Invoke();
        }
#endif
    }
}
