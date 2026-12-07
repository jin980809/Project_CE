using System;
using UnityEngine;

namespace ProjectCE.Core
{
    [Serializable]
    public struct ResourceCost
    {
        [SerializeField] private ResourceType _type;
        [SerializeField, Min(0)] private int _amount;

        public ResourceCost(ResourceType type, int amount)
        {
            _type = type;
            _amount = amount;
        }

        public ResourceType Type => _type;
        public int Amount => _amount;
    }
}
