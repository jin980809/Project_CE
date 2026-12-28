using System;
using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 제작법 하나. 목록·순서·제작 시간은 Data/Tables/recipes.json이고, 에디터 가져오기가 RecipeDatabase 에셋에 채웁니다.
    /// 만드는 곳·재료·개수·이름은 기획 시트 Recipe 표에 같은 완성품이 있으면 시트를 따릅니다(CraftingRecipe.Sheet.cs).
    /// 맨손 제작은 어디서나(가방 창), 작업대 제작은 작업대 가까이에서만 됩니다.
    /// </summary>
    [Serializable]
    public sealed partial class CraftingRecipe
    {
        public enum Place { Hand, Workbench }

        [SerializeField] private string _id;
        [SerializeField] private string _name;
        [SerializeField] private Place _where;
        [SerializeField, Min(.1f)] private float _seconds;
        [SerializeField] private ResourceType _output;
        [SerializeField, Min(1)] private int _outputAmount = 1;
        [SerializeField] private ResourceCost[] _costs = Array.Empty<ResourceCost>();

        public CraftingRecipe(string id, string name, Place where, float seconds, ResourceType output, int amount, ResourceCost[] costs)
        {
            _id = id;
            _name = name;
            _where = where;
            _seconds = seconds;
            _output = output;
            _outputAmount = amount;
            _costs = costs;
        }

        /// <summary>recipes.json의 id. RecipeDatabase.Get으로 찾을 때 씁니다.</summary>
        public string Id => _id;
        public string Name => Plain(Now.Name);

        // 이름 뒤 괄호("그릇 (임시)", "소금물 (끓인 물)")는 제작법을 구분하려고 적은 것이라 화면에는 보이지 않게 뺀다.
        private static string Plain(string name)
        {
            int at = name == null ? -1 : name.IndexOf(" (", System.StringComparison.Ordinal);
            return at > 0 ? name.Substring(0, at) : name;
        }
        public Place Where => Now.Where;
        public float Seconds => _seconds;
        public IReadOnlyList<ResourceCost> Costs => Now.Costs;
        public ResourceType Output => _output;

        /// <summary>한 번에 여러 개 만들 때(+ - 버튼) 고를 수 있는 가장 큰 수(가진 재료로 만들 수 있는 만큼이 먼저 막는다).</summary>
        public const int MaxBatch = 99;

        /// <summary>count번 만들 때 드는 재료. 재료마다 배수만큼 든다.</summary>
        public IReadOnlyList<ResourceCost> CostsFor(int count)
        {
            var one = Now.Costs;
            if (count <= 1) return one;
            var costs = new ResourceCost[one.Length];
            for (int i = 0; i < costs.Length; i++) costs[i] = new ResourceCost(one[i].Type, one[i].Amount * count);
            return costs;
        }
        public int OutputAmount => Now.Amount;
    }
}
