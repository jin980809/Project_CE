using System;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    [CreateAssetMenu(menuName = "ProjectCE/WorldGen/World Prop Catalog")]
    public sealed class WorldPropCatalog : ScriptableObject
    {
        public const string DefaultResourcePath = "WorldGen/WorldPropCatalog_Default";
        [Serializable]
        public struct Entry
        {
            public WorldPropKind Kind;
            public GameObject Prefab;
        }
        [SerializeField] private Entry[] _entries = Array.Empty<Entry>();
        public GameObject Find(WorldPropKind kind)
        {
            foreach (var entry in _entries) if (entry.Kind == kind) return entry.Prefab;
            return null;
        }
    }
}
