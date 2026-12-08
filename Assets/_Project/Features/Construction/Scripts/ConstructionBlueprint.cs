using System;
using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Construction
{
    [CreateAssetMenu(menuName = "ProjectCE/Construction Blueprint")]
    public class ConstructionBlueprint : ScriptableObject
    {
        // 이름과 단계(시간·재료)는 Data/Tables/buildables.json에서 가져오기가 덮어씁니다. 인스펙터에서 고쳐도 다음 가져오기 때 사라집니다.
        [SerializeField] private string _id;
        [SerializeField] private string _displayName;
        [SerializeField] private GameObject _completedPrefab;
        // 완성 프리팹 안의 Stage_1, Stage_2… 오브젝트가 단계 순서대로 나타납니다.
        [SerializeField] private ConstructionStage[] _stages = Array.Empty<ConstructionStage>();
        [SerializeField] private Vector2 _footprint = Vector2.one;
        [SerializeField, Min(.1f)] private float _height = 2f;
        [SerializeField] private bool _isFencePost;
        [SerializeField] private bool _isPlank;
        [SerializeField] private ConstructionPiece _piece;

        /// <summary>buildables.json의 id. BuildableDatabase.Get으로 찾을 때 씁니다.</summary>
        public string Id => _id;
        public string DisplayName => _displayName;
        public GameObject CompletedPrefab => _completedPrefab;
        public IReadOnlyList<ConstructionStage> Stages => _stages;
        public Vector2 Footprint => _footprint;
        public float Height => _height;
        public bool IsFencePost => _isFencePost;
        public bool IsPlank => _isPlank;
        public ConstructionPiece Piece => _piece;

        public float BuildSeconds
        {
            get
            {
                float total = 0f;
                foreach (var stage in _stages) total += stage.Seconds;
                return Mathf.Max(.1f, total);
            }
        }

#if UNITY_EDITOR
        /// <summary>에디터 가져오기 전용: 표의 이름과 단계로 덮어씁니다.</summary>
        public void EditorSetTableData(string id, string displayName, ConstructionStage[] stages)
        {
            _id = id;
            _displayName = displayName;
            _stages = stages;
        }
#endif

        /// <summary>모든 단계 재료를 합친 목록.</summary>
        public List<ResourceCost> TotalCosts()
        {
            var totals = new Dictionary<ResourceType, int>();
            foreach (var stage in _stages)
                foreach (var cost in stage.Costs)
                    totals[cost.Type] = (totals.TryGetValue(cost.Type, out int v) ? v : 0) + cost.Amount;
            var result = new List<ResourceCost>();
            foreach (var pair in totals) result.Add(new ResourceCost(pair.Key, pair.Value));
            result.Sort((a, b) => a.Type.CompareTo(b.Type));
            return result;
        }
    }
}
