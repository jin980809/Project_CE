using System;
using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectCE.Features.Construction
{
    /// <summary>
    /// 착공한 건설 현장. 단계마다 재료를 내고 망치질하면 그 단계 부위(Stage_N)의 부품이 낮은 것부터 하나씩 생깁니다(부품이 하나뿐인 단계는 아래에서 위로).
    /// 완성 후에는 철거(해체)할 수 있고, 철거하면 재료 일부를 돌려줍니다.
    /// </summary>
    public class ConstructionSite : MonoBehaviour, IConstructionTraversal
    {
        private static readonly int CutHeight = Shader.PropertyToID("_CutHeight");
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly Color HighlightColor = new Color(1f, .32f, .25f, 1f);
        private static readonly Color HighlightGhostColor = new Color(1f, .25f, .2f, .45f);
        private const float Hidden = -1e5f;
        private const float Shown = 1e5f;
        // 해체는 짓는 시간의 절반이 걸립니다.
        private const float DemolishTimeRatio = .5f;
        private static readonly List<ConstructionSite> Sites = new List<ConstructionSite>();
        private readonly List<Material> _constructionMaterials = new List<Material>();
        private ConstructionBlueprint _blueprint;
        private Renderer[] _renderers;
        private int[] _rendererStage;
        private Vector2[] _stageHeights;
        // 렌더러마다 그 단계에서 몇 번째로 놓이는지와, 단계별 부품 수.
        private int[] _rendererOrder;
        private int[] _stageParts;
        private Renderer[] _silhouetteRenderers = Array.Empty<Renderer>();
        private int[] _silhouetteStage = Array.Empty<int>();
        private Material[][] _originalMaterials;
        private Material[][] _revealMaterials;
        private Collider[] _solidColliders;
        private Light[] _lights;
        private BoxCollider _reservation;
        private GameObject _silhouette;
        private FenceConnections _fences;
        private MaterialPropertyBlock _properties;
        private MaterialPropertyBlock _ghostProperties;
        private Vector2 _footprint;
        private int _stage;
        private float _stageProgress;
        private bool _stagePaid;
        private float _demolishProgress;
        private bool _working;
        private bool _demolishing;
        private bool _highlighted;

        public static IReadOnlyList<ConstructionSite> All => Sites;
        public ConstructionBlueprint Blueprint => _blueprint;
        public int StageCount => _blueprint.Stages.Count;
        public int StageIndex => _stage;
        public bool IsComplete => _stage >= StageCount;
        public bool IsSolidConstruction => IsComplete;
        public bool IsLevelConstruction => IsComplete &&
            (_blueprint.Piece == ConstructionPiece.Foundation || _blueprint.Piece == ConstructionPiece.Floor);
        public bool IsWalkableConstruction => IsComplete &&
            (_blueprint.Piece == ConstructionPiece.Foundation || _blueprint.Piece == ConstructionPiece.Floor ||
             _blueprint.Piece == ConstructionPiece.Stairs);
        public bool IsReservation(Collider collider) => collider == _reservation;
        public ConstructionSite Support { get; set; }
        public bool HasDependents => Sites.Exists(site => site != null && site.Support == this);

        /// <summary>목책이 딛고 선 통나무 묶음(12-29). 땅에 섰거나 목책이 아니면 null. 자리로 찾으므로 저장·멀티에 담지 않는다.</summary>
        internal PlacedBoard Deck => _blueprint != null && _blueprint.IsFencePost && ConstructionPlacement.TryDeck(transform.position, out _, out var board) ? board : null;

        /// <summary>딛고 선 바닥이 떨어질 때 목책을 같이 내린다(BoardSupport). 걸린 판자도 따라온다.</summary>
        internal void Drop(float step)
        {
            transform.position += Vector3.down * step;
            _fences?.FollowPost(this);
        }

        /// <summary>다 떨어진 뒤 판자를 걸 수 있는 자리를 다시 계산한다.</summary>
        internal void Settle() => _fences?.Refresh();

        public ConstructionStage CurrentStage => IsComplete ? null : _blueprint.Stages[_stage];
        public bool StagePaid => _stagePaid;
        public float StageProgress => _stageProgress;
        public float Progress => IsComplete ? 1f : (_stage + _stageProgress) / StageCount;
        public bool IsWorking => _working || _demolishing;
        public bool IsDemolishing => _demolishing;
        public float DemolishProgress => _demolishProgress;
        public Vector2 Footprint => _footprint;
        public event Action<ConstructionSite> Completed;

        // ---- 멀티(LocalMulti)에서 같은 현장을 다른 PC에 똑같이 만들 때 쓰는 값 ----
        /// <summary>PC끼리 같은 현장을 가리키는 번호. 0이면 아직 다른 PC에 알리지 않은 것.</summary>
        public long NetId { get; set; }
        /// <summary>Initialize에 준 판자 길이(0이면 늘이지 않음).</summary>
        public float SpanLength { get; private set; }
        /// <summary>Initialize에 준 기초 받침 깊이.</summary>
        public float FoundationSkirt { get; private set; }
        /// <summary>판자가 걸린 두 목책(판자만).</summary>
        public ConstructionSite PlankA { get; set; }
        public ConstructionSite PlankB { get; set; }

        /// <summary>진행 정도를 한 숫자로: 단계 + 재료 냄(.5) + 망치질(.49까지). 커질 뿐 작아지지 않는다.</summary>
        public float StateKey => IsComplete ? StageCount : _stage + (_stagePaid ? .5f : 0f) + _stageProgress * .49f;

        /// <summary>
        /// 다른 PC에서 진행한 상태를 적용한다. 지금보다 앞선 상태일 때만 바꾼다(늦게 온 옛 소식으로 되돌아가지 않게).
        /// 마지막 단계를 넘으면 완성 처리까지 한다.
        /// </summary>
        public void ApplyRemoteState(int stage, bool paid, float progress)
        {
            if (IsComplete) return;
            stage = Mathf.Clamp(stage, 0, StageCount);
            float key = stage >= StageCount ? StageCount : stage + (paid ? .5f : 0f) + Mathf.Clamp01(progress) * .49f;
            if (key <= StateKey + 1e-4f) return;
            _stage = stage;
            _stagePaid = paid && stage < StageCount;
            _stageProgress = stage < StageCount ? Mathf.Clamp01(progress) : 0f;
            if (IsComplete) FinishConstruction();
            else
            {
                UpdateVisuals();
                RefreshSilhouette();
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRegistry() => Sites.Clear();

        /// <param name="spanLength">판자처럼 두 목책 사이 길이에 맞춰 늘이는 구조물의 길이(로컬 X). 0이면 늘이지 않습니다.</param>
        public void Initialize(ConstructionBlueprint blueprint, Material silhouetteMaterial,
            Shader revealShader, FenceConnections fences, float spanLength = 0f, float foundationSkirt = 0f)
        {
            _blueprint = blueprint;
            _fences = fences;
            SpanLength = spanLength;
            FoundationSkirt = foundationSkirt;
            _footprint = spanLength > 0f ? new Vector2(spanLength, blueprint.Footprint.y) : blueprint.Footprint;
            name = blueprint.DisplayName + "_Construction";
            var structure = Instantiate(blueprint.CompletedPrefab, transform);
            structure.name = "Structure";
            _silhouette = Instantiate(blueprint.CompletedPrefab, transform);
            _silhouette.name = "UnfinishedOutline";
            if (foundationSkirt > 0f)
            {
                AddFoundationSkirt(structure, foundationSkirt);
                AddFoundationSkirt(_silhouette, foundationSkirt);
            }
            if (spanLength > 0f)
            {
                structure.transform.localScale = new Vector3(spanLength, 1f, 1f);
                _silhouette.transform.localScale = new Vector3(spanLength, 1f, 1f);
            }
            _renderers = structure.GetComponentsInChildren<Renderer>(true);
            _solidColliders = structure.GetComponentsInChildren<Collider>(true);
            _lights = structure.GetComponentsInChildren<Light>(true);
            foreach (var col in _solidColliders) col.enabled = false;
            foreach (var light in _lights) light.enabled = false;
            _reservation = gameObject.AddComponent<BoxCollider>();
            _reservation.isTrigger = true;
            _reservation.center = new Vector3(0, (blueprint.Height - foundationSkirt) * .5f, 0);
            _reservation.size = new Vector3(_footprint.x, blueprint.Height + foundationSkirt, _footprint.y);

            SetGhost(_silhouette, silhouetteMaterial);
            _silhouetteRenderers = _silhouette.GetComponentsInChildren<Renderer>(true);
            _silhouetteStage = new int[_silhouetteRenderers.Length];
            for (int i = 0; i < _silhouetteRenderers.Length; i++)
                _silhouetteStage[i] = StageOf(_silhouetteRenderers[i].transform, _silhouette.transform);
            _properties = new MaterialPropertyBlock();
            _ghostProperties = new MaterialPropertyBlock();
            CacheStages(structure.transform);
            CreateRevealMaterials(revealShader);
            ApplyMaterials(_revealMaterials);
            Sites.Add(this);
            if (blueprint.IsFencePost) _fences?.Register(this);
            UpdateVisuals();
            RefreshSilhouette();
        }

        // 렌더러마다 어느 단계(Stage_N)에 속하는지와 단계별 높이 범위를 기억합니다.
        private static void AddFoundationSkirt(GameObject root, float depth)
        {
            var skirt = RuntimeMaterials.CreatePrimitive(PrimitiveType.Cube);
            skirt.name = "FoundationSupport";
            var stage = root.transform.Find("Stage_1");
            skirt.transform.SetParent(stage != null ? stage : root.transform, false);
            skirt.transform.localPosition = Vector3.down * (depth * .5f);
            skirt.transform.localScale = new Vector3(ConstructionSnap.Tile - .04f, depth, ConstructionSnap.Tile - .04f);
            skirt.GetComponent<Renderer>().sharedMaterial = root.GetComponentInChildren<Renderer>().sharedMaterial;
        }

        private void CacheStages(Transform structure)
        {
            int count = Mathf.Max(1, StageCount);
            _rendererStage = new int[_renderers.Length];
            _stageHeights = new Vector2[count];
            for (int i = 0; i < count; i++) _stageHeights[i] = new Vector2(float.MaxValue, float.MinValue);
            for (int i = 0; i < _renderers.Length; i++)
            {
                int stage = StageOf(_renderers[i].transform, structure);
                _rendererStage[i] = stage;
                Bounds b = _renderers[i].bounds;
                _stageHeights[stage] = new Vector2(Mathf.Min(_stageHeights[stage].x, b.min.y), Mathf.Max(_stageHeights[stage].y, b.max.y));
            }
            var order = new List<int>();
            for (int i = 0; i < _renderers.Length; i++) order.Add(i);
            order.Sort((a, b) =>
            {
                int byHeight = _renderers[a].bounds.center.y.CompareTo(_renderers[b].bounds.center.y);
                return byHeight != 0 ? byHeight : a.CompareTo(b);
            });
            _rendererOrder = new int[_renderers.Length];
            _stageParts = new int[count];
            foreach (int i in order) _rendererOrder[i] = _stageParts[_rendererStage[i]]++;
            for (int i = 0; i < count; i++)
                if (_stageHeights[i].x > _stageHeights[i].y) _stageHeights[i] = new Vector2(transform.position.y, transform.position.y + .1f);
        }

        // Stage_N 이름의 조상을 찾아 단계 번호(0부터)를 돌려줍니다. 없으면 0단계.
        private int StageOf(Transform t, Transform root)
        {
            for (; t != null && t != root.parent; t = t.parent)
                if (t.name.StartsWith("Stage_") && int.TryParse(t.name.Substring(6), out int number))
                    return Mathf.Clamp(number - 1, 0, Mathf.Max(1, StageCount) - 1);
            return 0;
        }

        private void CreateRevealMaterials(Shader revealShader)
        {
            _originalMaterials = new Material[_renderers.Length][];
            _revealMaterials = new Material[_renderers.Length][];
            var mapped = new Dictionary<Material, Material>();
            for (int i = 0; i < _renderers.Length; i++)
            {
                _originalMaterials[i] = _renderers[i].sharedMaterials;
                var materials = new Material[_originalMaterials[i].Length];
                for (int j = 0; j < materials.Length; j++)
                {
                    Material original = _originalMaterials[i][j];
                    if (!mapped.TryGetValue(original, out Material replacement))
                    {
                        replacement = new Material(revealShader);
                        replacement.SetColor("_BaseColor", original.HasProperty("_BaseColor") ? original.GetColor("_BaseColor") : original.color);
                        if (original.HasProperty("_BaseMap")) replacement.SetTexture("_BaseMap", original.GetTexture("_BaseMap"));
                        mapped.Add(original, replacement);
                        _constructionMaterials.Add(replacement);
                    }
                    materials[j] = replacement;
                }
                _revealMaterials[i] = materials;
            }
        }

        public void SetWorking(bool working)
        {
            _working = working && !IsComplete;
            RefreshSilhouette();
        }

        // 반투명 윤곽은 지금 지을 단계의 부품만 보여 줍니다. 한 단계라도 지은 뒤 쉬는 동안에는 꺼서 지은 부분만 보입니다.
        // 착공 직후(아직 지은 게 없음)와 망치질하는 동안에만 켭니다.
        private void RefreshSilhouette()
        {
            if (_silhouette == null || IsComplete) return;
            _silhouette.SetActive(_working || _stage == 0);
            for (int i = 0; i < _silhouetteRenderers.Length; i++)
                if (_silhouetteRenderers[i] != null) _silhouetteRenderers[i].enabled = _silhouetteStage[i] == _stage;
        }

        /// <summary>현재 단계 재료를 냅니다. 이미 냈거나 다 내면 true, 모자라면 부족분을 missing에 담고 false.</summary>
        public bool TryPayStage(IResourceStore store, List<ResourceCost> missing)
        {
            missing?.Clear();
            if (IsComplete || _stagePaid) return true;
            if (store == null || !store.TrySpend(CurrentStage.Costs, missing)) return false;
            _stagePaid = true;
            return true;
        }

        /// <summary>망치질을 진행합니다. 이번 호출로 한 단계를 끝냈으면 true.</summary>
        public bool Advance(float seconds)
        {
            if (!_working || IsComplete || !_stagePaid || seconds <= 0) return false;
            _stageProgress = Mathf.Min(1f, _stageProgress + seconds / CurrentStage.Seconds);
            if (_stageProgress < 1f)
            {
                UpdateVisuals();
                return false;
            }
            _stage++;
            _stageProgress = 0f;
            _stagePaid = false;
            if (IsComplete) FinishConstruction();
            else UpdateVisuals();
            return true;
        }

        private void FinishConstruction()
        {
            _working = false;
            _reservation.enabled = false;
            ApplyMaterials(_originalMaterials);
            foreach (var col in _solidColliders) col.enabled = true;
            foreach (var light in _lights) light.enabled = true;
            _silhouette.SetActive(false);
            Destroy(_silhouette);
            _silhouetteRenderers = Array.Empty<Renderer>();
            name = _blueprint.DisplayName;
            UpdateVisuals();
            Physics.SyncTransforms();
            if (_blueprint.IsFencePost || _blueprint.IsPlank) _fences?.Refresh();
            Completed?.Invoke(this);
        }

        /// <summary>
        /// 철거할 때 돌려받을 재료. 완성품은 전체 재료 전부(12-18 사용자 결정, 전에는 절반), 미완성은 이미 낸 재료 전부입니다.
        /// </summary>
        public List<ResourceCost> DemolitionRefund()
        {
            var result = new List<ResourceCost>();
            if (IsComplete)
            {
                foreach (var cost in _blueprint.TotalCosts())
                    if (cost.Amount > 0) result.Add(new ResourceCost(cost.Type, cost.Amount));
                return result;
            }
            int paidStages = _stage + (_stagePaid ? 1 : 0);
            var totals = new Dictionary<ResourceType, int>();
            for (int i = 0; i < paidStages; i++)
                foreach (var cost in _blueprint.Stages[i].Costs)
                    totals[cost.Type] = (totals.TryGetValue(cost.Type, out int v) ? v : 0) + cost.Amount;
            foreach (var pair in totals) result.Add(new ResourceCost(pair.Key, pair.Value));
            return result;
        }

        /// <summary>완성된 구조물을 위에서부터 허물기 시작합니다. 취소하면 원래 모습으로 돌아옵니다.</summary>
        public bool BeginDemolition()
        {
            if (!IsComplete || _demolishing) return false;
            _demolishing = true;
            _demolishProgress = 0f;
            ApplyMaterials(_revealMaterials);
            UpdateVisuals();
            return true;
        }

        public void CancelDemolition()
        {
            if (!_demolishing) return;
            _demolishing = false;
            _demolishProgress = 0f;
            ApplyMaterials(_originalMaterials);
            UpdateVisuals();
        }

        /// <summary>해체를 진행하고, 다 허물었으면 true를 돌려줍니다. 오브젝트 제거는 호출한 쪽이 합니다.</summary>
        public bool AdvanceDemolition(float seconds)
        {
            if (!_demolishing || seconds <= 0) return false;
            _demolishProgress = Mathf.Min(1f, _demolishProgress + seconds / (_blueprint.BuildSeconds * DemolishTimeRatio));
            UpdateVisuals();
            return _demolishProgress >= 1f;
        }

        public void SetHighlight(bool highlighted)
        {
            if (_highlighted == highlighted) return;
            _highlighted = highlighted;
            UpdateVisuals();
        }

        private void UpdateVisuals()
        {
            bool reveal = !IsComplete || _demolishing;
            if (!reveal && !_highlighted)
            {
                foreach (var renderer in _renderers) renderer.SetPropertyBlock(null);
            }
            else
            {
                // 해체는 전체가 위에서부터 내려가며 사라집니다.
                float total = transform.position.y + Mathf.Lerp(.025f, _blueprint.Height + .1f, 1f - _demolishProgress);
                for (int i = 0; i < _renderers.Length; i++)
                {
                    _properties.Clear();
                    if (reveal) _properties.SetFloat(CutHeight, _demolishing ? total : StageCut(_rendererStage[i], _rendererOrder[i]));
                    if (_highlighted) _properties.SetColor(BaseColor, HighlightColor);
                    _renderers[i].SetPropertyBlock(_properties);
                }
            }
            _ghostProperties.Clear();
            if (_highlighted) _ghostProperties.SetColor(BaseColor, HighlightGhostColor);
            foreach (var renderer in _silhouetteRenderers)
                if (renderer != null) renderer.SetPropertyBlock(_highlighted ? _ghostProperties : null);
        }

        // 지난 단계는 다 보이고, 지금 단계는 진행률만큼 부품을 하나씩, 다음 단계는 숨깁니다(윤곽만 보임).
        private float StageCut(int stage, int part)
        {
            if (stage < _stage) return Shown;
            if (stage > _stage) return Hidden;
            int parts = _stageParts[stage];
            if (parts > 1) return _stageProgress * (parts + 1) >= part + 1 ? Shown : Hidden;
            Vector2 range = _stageHeights[stage];
            return Mathf.Lerp(range.x - .02f, range.y + .05f, _stageProgress);
        }

        private void ApplyMaterials(Material[][] materials)
        {
            for (int i = 0; i < _renderers.Length; i++) _renderers[i].sharedMaterials = materials[i];
        }

        public float DistanceToWorker(Vector3 position)
        {
            Vector3 local = transform.InverseTransformPoint(position);
            Vector2 half = _footprint * .5f;
            return new Vector2(Mathf.Max(0, Mathf.Abs(local.x) - half.x), Mathf.Max(0, Mathf.Abs(local.z) - half.y)).magnitude;
        }

        public static void SetGhost(GameObject root, Material material)
        {
            foreach (Transform child in root.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = 2;
            foreach (var col in root.GetComponentsInChildren<Collider>(true)) col.enabled = false;
            foreach (var light in root.GetComponentsInChildren<Light>(true)) light.enabled = false;
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                PreviewSource.Keep(renderer);
                var materials = new Material[renderer.sharedMaterials.Length];
                for (int i = 0; i < materials.Length; i++) materials[i] = material;
                renderer.sharedMaterials = materials;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
        }

        private void OnDestroy()
        {
            Sites.Remove(this);
            if (_blueprint != null && _blueprint.IsFencePost) _fences?.Unregister(this);
            if (_blueprint != null && _blueprint.IsPlank) _fences?.UnregisterPlank(this);
            foreach (Material material in _constructionMaterials) if (material != null) Destroy(material);
            _constructionMaterials.Clear();
        }
    }
}
