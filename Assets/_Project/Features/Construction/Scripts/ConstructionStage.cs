using System;
using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Construction
{
    /// <summary>건설 단계 하나. 시작할 때 재료를 내고, 망치질 시간이 지나면 다음 단계로 넘어갑니다.</summary>
    [Serializable]
    public class ConstructionStage
    {
        [SerializeField] private string _name;
        [SerializeField, Min(.1f)] private float _seconds = 3f;
        [SerializeField] private ResourceCost[] _costs = Array.Empty<ResourceCost>();

        public ConstructionStage(string name, float seconds, params ResourceCost[] costs)
        {
            _name = name;
            _seconds = seconds;
            _costs = costs;
        }

        public string Name => _name;
        public float Seconds => _seconds;
        public IReadOnlyList<ResourceCost> Costs => _costs;
    }
}
