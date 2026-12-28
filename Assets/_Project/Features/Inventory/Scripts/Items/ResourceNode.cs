using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 나무·돌무더기·천 꾸러미처럼 재료를 얻는 곳. 다 쓰면 숨겼다가 일정 시간 뒤 다시 나타납니다.
    /// 나무는 도끼, 큰 바위는 곡괭이로 찍어야 하고(_chopSeconds > 0), 나머지는 바로 줍습니다.
    /// 12-15 찍는 횟수: 누르고 있는 시간 대신 도끼질 동작에서 날이 닿을 때마다 한 번 찍는다(<see cref="Strike"/>).
    /// - 나무: 크기에 따라 3~8번 찍으면 베는 사람 반대쪽으로 쓰러진다(TreeFall). 쓰러진 통나무를 다시 찍으면
    ///   첫 번째에 잎이 모두 떨어지고, 가지가 있으면 두 번째에 가지가 떨어지고, 그다음부터 끝부터 한 토막씩 준다. 통나무를 찍는 횟수도 크기에 따라 3~8번이고(LogPieces), 찍을 때마다 목재가 1개씩 나온다
    ///   (큰 나무일수록 목재가 많다, 12-15 사용자).
    ///   통나무를 다 없애야 다시 자라기 시작한다(12-15 사용자).
    /// - 큰 바위(RockMining): 크기에 따라 3~8번 찍고, 찍을 때마다 돌이 1개 나온다. 모양은 그대로 있다가 마지막에 사라진다.
    /// </summary>
    public partial class ResourceNode : MonoBehaviour
    {
        private static readonly List<ResourceNode> Nodes = new List<ResourceNode>();
        // 섬 전체 채집물을 매 프레임 다 훑으면 무거워서, 가까운 칸만 찾도록 4m 격자로 나눠 둔다.
        // 채집물은 섬에 놓인 뒤 수평으로 움직이지 않으므로(시작 캠프는 높이만 맞춤) 켜질 때(OnEnable) 한 번만 칸을 정한다.
        private const float CellSize = 4f;
        private static readonly Dictionary<Vector2Int, List<ResourceNode>> Grid = new Dictionary<Vector2Int, List<ResourceNode>>();
        // 격자 검색 반경에 더해 줄 가장 큰 _interactRadius(DistanceTo가 반경을 빼므로).
        private static float LargestRadius;
        [SerializeField] private ResourceType _type;
        [SerializeField, Min(1)] private int _amount = 1;
        // 0보다 크면 도끼·곡괭이로 찍어야 한다. 12-15부터 시간이 아니라 찍는 횟수(_fewestStrikes~_mostStrikes)로 캐서 값 자체는 쓰지 않는다.
        [SerializeField, Min(0)] private float _chopSeconds;
        // 12-08: 작은 나무는 빨리, 큰 나무는 오래 벤다. 같은 종류(나무끼리) 중 키가 가장 작은 것은 _fewestStrikes번,
        // 가장 큰 것은 _mostStrikes번이고 그 사이는 키에 비례한다. 섬에 놓인 크기(배율 포함)로 재므로 나무 모양·크기 종류가 늘어도 저절로 맞는다.
        [SerializeField] private bool _chopBySize = true;
        [SerializeField, Min(1)] private int _fewestStrikes = 3;
        [SerializeField, Min(1)] private int _mostStrikes = 8;
        [SerializeField, Min(0)] private float _respawnSeconds = 10f;
        // 12-18 사용자: 나무·바위·줍는 돌·열매 등 캐거나 주운 것은 다시 나타나지 않는다. 되돌리려면 false로.
        public static readonly bool NoRegrow = true;
        // 다시 나타나기까지 걸리는 시간. 다시 안 나타나면 아주 긴 시간(무한대는 저장 파일(JSON)에 못 씀).
        private float RegrowSeconds => NoRegrow ? 1e7f : _respawnSeconds;
        // 쓰러진 통나무를 자르는 횟수. 0이면 서 있을 때 찍는 횟수와 같다. 큰 나무(120회)는 통나무까지 120번 자르지 않게 따로 정한다.
        [SerializeField, Min(0)] private int _logPieces;
        // 나무를 베면 남는 그루터기. 없으면 아무것도 남기지 않습니다.
        // 12-11: 벨 수 있는 나무는 이 모델 대신 나무 모델 자체의 아랫부분을 남긴다(_stumpFromModel). 잘라 만들지 못하면 이걸 쓴다.
        [SerializeField] private GameObject _depletedVisual;
        // 따로 만든 그루터기 모델은 나무마다 굵기·기울기·방향이 안 맞아 어색해서, 베인 나무 모델을 땅에서 _stumpHeight(m) 높이로 잘라 남긴다.
        [SerializeField] private bool _stumpFromModel = true;
        [SerializeField, Min(.05f)] private float _stumpHeight = .45f;
        // 도끼가 찍는 높이에 맞춘 그루터기의 가장 낮은 높이(m). 파이던 자리에서 부러져야 해서 프리팹의 _stumpHeight가 더 낮으면 이것을 쓴다.
        private const float NotchHeight = .8f;
        // 파인 모양을 둘로 나눌 때 V자 끝보다 이만큼(m) 위를 자른다. 똑같은 높이면 자르는 면이 V자 끝선과 겹쳐 단면에 틈이 생긴다.
        private const float NotchSplit = .004f;
        [SerializeField, Min(.1f)] private float _interactRadius = .6f;
        private Renderer[] _renderers;
        private Collider[] _colliders;
        // 보이는 줄기 모양으로 만든 충돌체(TrunkColliders). 없으면 null.
        private Collider[] _trunk;
        private Vector3 _trunkCenter;
        private float _trunkCenterAt = float.NaN;
        // 서 있는 나무를 찍은 횟수. 손을 뗐다 다시 찍어도, 저장을 불러와도 이어지고 멀티에서는 모두 같다.
        private int _strikes;
        // 서 있는 나무·바위를 처음 찍은 쪽(°, 월드 y축). 그쪽부터 파이고 깨진다. 멀티·저장으로 같이 보낸다.
        private float _struckYaw;
        // 찍은 만큼 파이거나 깨진 모양. 처음 찍을 때 만든다.
        private StrikeDamage _damage;
        private float _rockGround = float.NaN;
        private List<Renderer> _sources;
        // 크기에 맞춘 찍는 횟수. 섬에 놓인 뒤 크기가 정해지므로 처음 찍을 때 잰다(0 = 아직 안 잼).
        private int _strikesNeeded;

        // 크기로 정한 이 나무의 목재 총량(12-18 기획 6~12개). 0 = 나무가 아니거나 아직 안 잼.
        private int _woodTotal;
        // 도끼로 이만큼 찍으면 쓰러지는(2칸짜리) 나무만 도끼 없이 맨손으로 벨 수 있다(12-21 사용자).
        private const int SmallTreeStrikes = 2;
        // 쓰러진 통나무의 남은 토막 수 / 캐다 만 바위의 남은 돌 수. -1 = 손대지 않음(통나무 없음).
        private int _pieces = -1;
        // 그루터기를 삽으로 파냈는지(12-28). 남은 수 자리에 NoStump로 실어 보낸다.
        private const int NoStump = -2;
        private bool _uprooted;
        // 쓰러진 쪽(°, 월드 y축). 멀티·저장으로 같은 쪽에 눕힌다.
        private float _fallYaw;
        private TreeFall _fall;
        // 찍을 때 잠깐 흔들리는 나무·바위.
        private float _wobbleAt = -1f;
        private Vector3 _wobbleAxis;
        private Quaternion _restRotation;
        private float _height = -1f;
        private float _respawnAt = -1f;
        private Vector2Int _cell;
        // 나무 모델에서 잘라 만든 그루터기. 처음 베일 때 한 번 만든다.
        private GameObject _cutStump;
        private bool _cutStumpTried;

        public static IReadOnlyList<ResourceNode> All => Nodes;

        /// <summary>
        /// 이 PC에서 누가 캤을 때(Harvest). 멀티에서는 이 소식을 다른 PC에 보내 같은 채집물을 숨긴다.
        /// 다른 PC가 캔 것을 적용할 때(<see cref="ApplyRemoteHarvest"/>)는 오지 않는다.
        /// </summary>
        public static event System.Action<ResourceNode> Harvested;
        /// <summary>
        /// 이 PC에서 찍어 상태가 바뀌었을 때(12-15): 서 있는 나무가 파임, 나무가 쓰러짐, 통나무 한 토막, 바위 한 번. 멀티에서는 이 상태를 다른 PC에 보낸다.
        /// 다른 PC의 것을 적용할 때(<see cref="ApplyRemoteState"/>)는 오지 않는다.
        /// </summary>
        public static event System.Action<ResourceNode> Worked;
        /// <summary>
        /// 서 있던 나무가 쓰러졌다(쓰러진 쪽 °, 넘어가는 모습을 보이는지). 이 PC에서 벤 것, 다른 PC·저장본에서 받은 것 모두 온다.
        /// 큰 나무 꼭대기 연료통을 떨어뜨리는 데 쓴다(<see cref="LandmarkTreeChopping"/>).
        /// </summary>
        public static event System.Action<ResourceNode, float, bool> Fallen;
        public ResourceType Type => _type;
        public int Amount => _amount;
        public bool RequiresChop => _chopSeconds > 0f;
        /// <summary>도끼로 베는 나무(쓰러진다). 아니면 곡괭이로 캐는 바위.</summary>
        public bool IsTree => RequiresChop && _type == ResourceType.Wood;
        public bool IsRock => RequiresChop && _type != ResourceType.Wood;
        /// <summary>쓰러질 때 코코넛이 떨어지는 야자수인지(12-21). 섬 생성은 프리팹 이름(Coconut1~6)을 남긴다.</summary>
        public bool HasCoconuts => IsTree && name.IndexOf("Coconut", System.StringComparison.OrdinalIgnoreCase) >= 0;
        /// <summary>야자수 한 그루에서 떨어지는 코코넛의 가장 많은 수.</summary>
        public const int MostCoconuts = 2;
        /// <summary>쓰러지기 전에 잎이 있던 자리(월드). 코코넛이 여기서 떨어진다.</summary>
        public Vector3 Crown
        {
            get
            {
                if (_fall != null) return _fall.Crown;
                var bounds = _renderers[0].bounds;
                for (int i = 1; i < _renderers.Length; i++) bounds.Encapsulate(_renderers[i].bounds);
                return new Vector3(bounds.center.x, bounds.max.y, bounds.center.z);
            }
        }
        /// <summary>지금 도끼·곡괭이로 찍을 수 있는지: 서 있는 나무·바위, 또는 땅에 누운 통나무.</summary>
        public bool Workable => RequiresChop && (Available || _fall != null && _fall.Landed && _pieces > 0);
        /// <summary>쓰러진 통나무가 있다(넘어가는 중 포함).</summary>
        public bool Felled => _fall != null;
        /// <summary>베다 만 나무를 쓰러뜨리기까지 남은 횟수 / 쓰러진 통나무의 남은 토막 / 캐다 만 바위의 남은 돌. -1 = 손대지 않음.</summary>
        public int Pieces => IsTree && Available ? (_strikes > 0 ? Mathf.Max(1, StrikesNeeded - _strikes) : -1) : _pieces;
        /// <summary>저장·멀티로 보내는 남은 수. 손대지 않았거나 다 캤으면 0, 그루터기까지 파냈으면 <see cref="NoStump"/>.</summary>
        public int SharedPieces => _uprooted ? NoStump : Mathf.Max(0, Pieces);
        /// <summary>저장·멀티로 같이 보내는 방향(°, 월드 y축): 서 있으면 처음 찍은 쪽, 쓰러졌으면 쓰러진 쪽.</summary>
        public float StateYaw => Available ? _struckYaw : _fallYaw;
        /// <summary>저장·멀티로 알릴 상태가 있는지: 사라졌거나, 베다 만 나무·캐다 만 바위.</summary>
        public bool Changed => !Available || Pieces >= 0;
        /// <summary>보이는 모양이 바뀔 때마다 오른다. 모양을 베껴 쓰는 쪽(아웃라인)이 다시 만들 때를 안다.</summary>
        public int ShapeVersion { get; private set; }
        /// <summary>이 나무·바위를 다 캐는 데 찍는 횟수. 크기에 따라 다르다.</summary>
        public int StrikesNeeded => RequiresChop ? SizedStrikes() : 0;
        /// <summary>도끼 없이 맨손으로 벨 수 있는 작은 나무(서 있는 것·쓰러진 통나무 모두). 도끼로는 2칸짜리.</summary>
        public bool SmallTree => IsTree && _chopBySize && StrikesNeeded <= SmallTreeStrikes;
        /// <summary>지금 찍고 있는 것의 진행도(0~1): 서 있는 나무, 누운 통나무, 바위 각각.</summary>
        public float ChopProgress =>
            !RequiresChop ? 0f
            : _fall != null ? 1f - (float)_pieces / LogPieces
            : IsTree ? (float)_strikes / StrikesNeeded
            : _pieces < 0 ? 0f : 1f - (float)_pieces / StrikesNeeded;
        /// <summary>쓰러진 통나무를 다 자르는 데 찍는 횟수. 서 있을 때와 같이 크기에 따라 다르다.</summary>
        public int LogPieces => _logPieces > 0 ? _logPieces : Mathf.Max(1, StrikesNeeded);
        /// <summary>지금 찍고 있는 것을 다 캐는 데 찍는 횟수(진행 막대를 칸으로 나눌 때).</summary>
        public int ChopSegments => !RequiresChop ? 0 : _fall != null ? LogPieces : StrikesNeeded;
        public bool Available => _respawnAt < 0f;
        /// <summary>다시 나타날 때까지 남은 시간(초). 있으면 0.</summary>
        public float RespawnRemaining => Available ? 0f : float.IsInfinity(_respawnAt) ? RegrowSeconds : Mathf.Max(0f, _respawnAt - Time.time);
        public float InteractRadius => _interactRadius;
        /// <summary>E로 한 번 뒤지는 화물 잔해(<see cref="WreckageSearching"/>). 뒤진 뒤에도 사라지지 않는다.</summary>
        public bool Searchable { get; private set; }
        /// <summary>뒤질 때 Type 말고 하나 더 나오는 것. 대부분 없다.</summary>
        public ResourceType? Extra { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRegistry()
        {
            Nodes.Clear();
            Grid.Clear();
            LargestRadius = 0f;
            Harvested = null;
            Worked = null;
            Fallen = null;
            BananaGate = null;
        }

        private void Awake()
        {
            var renderers = new List<Renderer>();
            var colliders = new List<Collider>();
            foreach (var r in GetComponentsInChildren<Renderer>(true))
                if (!IsDepletedPart(r.transform)) renderers.Add(r);
            foreach (var c in GetComponentsInChildren<Collider>(true))
                if (!IsDepletedPart(c.transform)) colliders.Add(c);
            _renderers = renderers.ToArray();
            _colliders = colliders.ToArray();
            FitTrunk();
            if (_depletedVisual != null) _depletedVisual.SetActive(false);
        }

        // 벨 나무는 충돌체를 보이는 줄기 모양으로 바꾼다. 만들지 못하면 원래 충돌체를 그대로 쓴다.
        private void FitTrunk()
        {
            if (!IsTree) return;
            var trunk = TrunkColliders.Build(StumpSources());
            if (trunk == null) return;
            var kept = new List<Collider>(trunk);
            foreach (var c in _colliders)
            {
                // 트리거는 상호작용용일 수 있어 둔다.
                if (c.isTrigger) { kept.Add(c); continue; }
                c.enabled = false;
                Destroy(c);
            }
            _colliders = kept.ToArray();
            _trunk = trunk;
        }

        private bool IsDepletedPart(Transform t) => _depletedVisual != null && t.IsChildOf(_depletedVisual.transform);

        private void Start() => SetUpBananas();

        private void OnDestroy()
        {
            _damage?.Free();
            DestroyCutStump();
        }

        private void OnEnable()
        {
            Nodes.Add(this);
            _cell = CellOf(transform.position);
            if (!Grid.TryGetValue(_cell, out var cell)) Grid[_cell] = cell = new List<ResourceNode>();
            cell.Add(this);
            LargestRadius = Mathf.Max(LargestRadius, _interactRadius);
            if (Busy) Wake();
        }

        private void OnDisable()
        {
            Nodes.Remove(this);
            if (Grid.TryGetValue(_cell, out var cell)) cell.Remove(this);
        }

        private static Vector2Int CellOf(Vector3 position) =>
            new Vector2Int(Mathf.FloorToInt(position.x / CellSize), Mathf.FloorToInt(position.z / CellSize));

        /// <summary>
        /// position에서 가장자리까지 수평 거리(<see cref="DistanceTo"/>)가 reach 안일 수 있는 채집물을 results에 담는다(먼저 비움).
        /// 격자의 가까운 칸만 보므로 섬 전체를 훑지 않는다. 정확한 거리 판정은 부르는 쪽에서 한다.
        /// </summary>
        public static void Near(Vector3 position, float reach, List<ResourceNode> results)
        {
            results.Clear();
            float r = reach + LargestRadius;
            var min = CellOf(new Vector3(position.x - r, 0f, position.z - r));
            var max = CellOf(new Vector3(position.x + r, 0f, position.z + r));
            for (int x = min.x; x <= max.x; x++)
                for (int y = min.y; y <= max.y; y++)
                    if (Grid.TryGetValue(new Vector2Int(x, y), out var cell)) results.AddRange(cell);
        }

        // 다시 나타날 자리를 팠으면 기다렸다가 다시 본다(흙으로 메워도 판 자리로 남으므로 사실상 다시 안 자람).
        private const float RegrowRetry = 60f;
        private float _nextDugCheck;

        private const float WobbleSeconds = .35f, WobbleDegrees = 1.6f;

        // ResourceNodeTicker가 돌리는 목록에 들어 있는지.
        private bool _awake;

        // 매 프레임 할 일이 생겼을 때(흔들림, 사라짐) 부른다. 할 일이 끝나면 Tick이 스스로 빠진다.
        private void Wake()
        {
            if (_awake || !Application.isPlaying) return;
            _awake = true;
            ResourceNodeTicker.Add(this);
        }

        /// <summary>할 일이 남아 있으면 true. 1만 개가 넘어 Update를 두지 않고 ResourceNodeTicker가 필요한 것만 부른다.</summary>
        internal bool Tick()
        {
            // 꺼져 있으면 Update처럼 멈춘다. 다시 켜지면 OnEnable이 도로 넣는다.
            if (isActiveAndEnabled)
            {
                // 하나가 실패해도 다른 채집물은 계속 돌게 한다(저마다 Update일 때와 같게).
                try { Advance(); }
                catch (System.Exception e) { Debug.LogException(e, this); }
                if (Busy) return true;
            }
            _awake = false;
            return false;
        }

        private bool Busy => _wobbleAt >= 0f || !Available;

        private void Advance()
        {
            if (_wobbleAt >= 0f) Wobbling();
            if (_respawnAt < 0f) return;
            // 그루터기 밑을 파면 그루터기가 떠 있게 되므로 치운다(12-11). 판 자리는 자주 안 바뀌니 1초마다만 본다.
            var stump = StumpVisual;
            if (stump != null && stump.activeSelf && Time.time >= _nextDugCheck)
            {
                _nextDugCheck = Time.time + 1f;
                if (DugHere()) stump.SetActive(false);
            }
            if (Time.time < _respawnAt) return;
            if (NoRegrow) return;
            if (DugHere()) _respawnAt = Time.time + RegrowRetry;
            else SetAvailable(true);
        }

        // 베거나 캔 자리 둘레를 삽으로 팠는지(Core TerrainDig). 팠으면 나무·바위가 구덩이에 떠 있거나 묻히므로 다시 나타나지 않는다.
        private bool DugHere() => TerrainDig.DugNear(transform.position, _interactRadius);

        private int SizedStrikes()
        {
            if (_strikesNeeded > 0) return _strikesNeeded;
            int fewest = Mathf.Max(1, _fewestStrikes), most = Mathf.Max(fewest, _mostStrikes);
            if (!_chopBySize) return _strikesNeeded = Mathf.RoundToInt((fewest + most) * .5f);
            // 같은 종류의 베는 채집물 중 가장 작은 키·가장 큰 키 사이에서 이 나무가 어디쯤인지.
            float min = float.PositiveInfinity, max = float.NegativeInfinity;
            foreach (var node in Nodes)
            {
                if (node._type != _type || !node.RequiresChop || !node._chopBySize) continue;
                float h = node.Height();
                if (h <= 0f) continue;
                min = Mathf.Min(min, h);
                max = Mathf.Max(max, h);
            }
            float mine = Height();
            // 크기가 다 같거나 잴 수 없으면 가운데 값.
            float t = mine > 0f && max - min > .1f ? Mathf.InverseLerp(min, max, mine) : .5f;

            _strikesNeeded = Mathf.RoundToInt(Mathf.Lerp(fewest, most, t));
            // 12-18 기획: 나무는 크기에 따라 쓰러뜨리기 2~5번 + 토막 2~5번(합쳐 4~10), 목재 6~12개. 프리팹 값은 그대로 두고 여기서 정한다.
            if (_type == ResourceType.Wood)
            {
                _strikesNeeded = Mathf.RoundToInt(Mathf.Lerp(TreeFewestStrikes, TreeMostStrikes, t));
                _woodTotal = Mathf.RoundToInt(Mathf.Lerp(TreeFewestWood, TreeMostWood, t));
            }
            return _strikesNeeded;
        }

        // 그루터기를 뺀 모양 전체의 키(m). 숨겨 둔 동안에도 렌더러 크기는 그대로라 잴 수 있다.
        private float Height()
        {
            if (_height >= 0f) return _height;
            if (_renderers == null || _renderers.Length == 0) return 0f;
            var bounds = _renderers[0].bounds;
            for (int i = 1; i < _renderers.Length; i++) bounds.Encapsulate(_renderers[i].bounds);
            _height = bounds.size.y;
            return _height;
        }

        /// <summary>재료를 내주고 사라집니다. 얻은 개수를 돌려줍니다.</summary>
        public int Harvest()
        {
            if (!Available) return 0;
            SetAvailable(false);
            Harvested?.Invoke(this);
            return _amount;
        }

        /// <summary>
        /// 다른 PC에서 캔 것을 이 PC에도 적용한다(재료는 내주지 않음). respawnSeconds가 0 이상이면 그 시간 뒤 다시 나타난다
        /// (늦게 들어온 사람이 방장에게 받은 남은 시간). 음수면 원래 재생 시간.
        /// </summary>
        public void ApplyRemoteHarvest(float respawnSeconds = -1f)
        {
            if (Available) SetAvailable(false);
            if (respawnSeconds >= 0f) _respawnAt = Time.time + respawnSeconds;
        }

        /// <summary>
        /// 방장이 이 PC의 채집을 거절했다(멀리서 캠 등). 이 PC에서만 숨긴 것을 다시 보이게 한다.
        /// 되돌리지 않으면 방장·다른 사람 섬에는 남아 있는데 이 PC에서만 사라져 다시 캘 수도 없다.
        /// </summary>
        public void ApplyRemoteRestore()
        {
            if (!Available) SetAvailable(true);
        }

        // ---------------- 찍기(12-15) ----------------

        /// <summary>한 번 찍은 결과.</summary>
        public enum StrikeOutcome
        {
            /// <summary>찍을 수 없는 상태(이미 사라짐, 넘어가는 중).</summary>
            None,
            /// <summary>서 있는 나무를 찍었다. 아직 안 쓰러짐.</summary>
            Hit,
            /// <summary>나무가 쓰러지기 시작했다. 땅에 누우면 통나무를 다시 찍는다.</summary>
            Felled,
            /// <summary>통나무 한 토막·바위 한 조각이 떨어졌다(재료 1개). 더 남았다.</summary>
            Piece,
            /// <summary>마지막 토막·조각이 떨어졌다(재료 1개). 다 캤다.</summary>
            Last,
            /// <summary>쓰러뜨릴 모양을 못 만들었다. 예전처럼 Harvest로 재료를 한꺼번에 내준다.</summary>
            Gone,
        }

        /// <summary>찍었지만 아직 떨어지지는 않는다: 부스러기만 튄다(바위는 곡괭이질 두 번에 하나).</summary>
        public void Tap(Vector3 from) => Chips(ChopTarget(from), from, 4);

        /// <summary>
        /// from(찍는 사람 발)에서 한 번 찍는다. 재료가 떨어지면 drops개(통나무는 0개일 수도 있음), dropAt이 그 자리다.
        /// 상태가 바뀌면(쓰러짐·토막·바위) <see cref="Worked"/>를 알린다.
        /// </summary>
        public StrikeOutcome Strike(Vector3 from, out Vector3 dropAt, out int drops)
        {
            dropAt = transform.position;
            drops = 0;
            if (!Workable) return StrikeOutcome.None;
            if (_fall != null) return CutLog(from, out dropAt, out drops);
            if (IsTree)
            {
                if (_strikes == 0) _struckYaw = YawTo(from);
                _strikes++;
                Chips(ChopTarget(from), from, 5);
                if (_strikes < StrikesNeeded)
                {
                    ShowDamage();
                    Wobble(from);
                    Worked?.Invoke(this);
                    return StrikeOutcome.Hit;
                }
                var away = MiddleFor(from) - from;
                away.y = 0f;
                float yaw = away.sqrMagnitude > 1e-4f ? Mathf.Atan2(away.x, away.z) * Mathf.Rad2Deg : Random.Range(0f, 360f);
                if (!Fell(yaw, true))
                {
                    // 모양을 못 만들어 한꺼번에 사라져도, 쓰러진 것으로 알려 꼭대기에 걸린 것이 떨어지게 한다.
                    _fallYaw = yaw;
                    Fallen?.Invoke(this, yaw, false);
                    return StrikeOutcome.Gone;
                }
                Worked?.Invoke(this);
                return StrikeOutcome.Felled;
            }

            // 바위: 찍을 때마다 돌 하나. 처음 찍은 쪽 모서리부터 깨져 나가고 마지막에 사라진다(12-15 사용자: 통째로 줄어들지는 않게).
            if (_pieces < 0)
            {
                _pieces = StrikesNeeded;
                _struckYaw = YawTo(from);
            }
            var hit = ChopTarget(from);
            Chips(hit, from, 6);
            // 떨어져 나간 덩어리.
            StrikeChips.Burst(hit, from - hit, ChipMaterial(), 3, .16f);
            dropAt = hit;
            drops = 1;
            _pieces--;
            if (_pieces <= 0) SetAvailable(false);
            else
            {
                ShowDamage();
                Wobble(from);
            }
            Worked?.Invoke(this);
            return Available ? StrikeOutcome.Piece : StrikeOutcome.Last;
        }

        // 누운 통나무를 한 번 찍는다. 첫 번째에는 잎이 모두 떨어지고, 가지가 있는 나무는 두 번째에 가지가 떨어지고, 그다음부터 끝부터 한 토막씩 잘린다(TreeFall.SetPieces).
        private StrikeOutcome CutLog(Vector3 from, out Vector3 dropAt, out int drops)
        {
            drops = LogDrops(_pieces);
            _pieces--;
            dropAt = _fall.PiecePoint(_pieces, LogPieces);
            Chips(dropAt, from, 6);
            if (_pieces <= 0)
            {
                ClearFall();
                // 통나무를 다 없앴다: 이제부터 다시 자라는 시간을 센다.
                _respawnAt = Time.time + RegrowSeconds;
            }
            else _fall.SetPieces(_pieces, LogPieces);
            Worked?.Invoke(this);
            return _pieces > 0 ? StrikeOutcome.Piece : StrikeOutcome.Last;
        }

        // 토막이 left개 남았을 때 한 번 더 자르면 나오는 목재 수. 큰 나무일수록 많이 나오게 토막마다 같은 수(12-15 사용자).
        // 12-18 기획: 크기로 재는 나무는 목재 총량(_woodTotal, 6~12개)을 토막마다 고르게 나눠 준다.
        private int LogDrops(int left)
        {
            if (left <= 0) return 0;
            if (!_chopBySize || _woodTotal <= 0) return 1;
            int pieces = LogPieces;
            left = Mathf.Min(left, pieces);
            return _woodTotal * left / pieces - _woodTotal * (left - 1) / pieces;
        }
        private const int TreeFewestStrikes = 2, TreeMostStrikes = 5, TreeFewestWood = 6, TreeMostWood = 12;

        /// <summary>
        /// 다른 PC가 찍은 상태를 이 PC에도 적용한다(<see cref="Worked"/>를 보내지 않음). 저장 불러오기·늦게 들어온 사람도 이것으로 맞춘다.
        /// standing: 서 있는지(사라지지 않았는지). pieces·yaw: <see cref="Pieces"/>·<see cref="StateYaw"/>(pieces -1·0 = 손대지 않음, 사라졌는데 -2면 그루터기도 파냄).
        /// respawnSeconds가 0 이상이면 그 시간 뒤 다시 나타난다. animate면 나무가 넘어가는 모습을 보인다.
        /// </summary>
        public void ApplyRemoteState(bool standing, int pieces, float yaw, float respawnSeconds = -1f, bool animate = false)
        {
            if (standing)
            {
                if (!Available) SetAvailable(true);
                int before = Pieces;
                if (IsRock) _pieces = pieces > 0 ? pieces : -1;
                else if (IsTree) _strikes = pieces > 0 ? Mathf.Clamp(StrikesNeeded - pieces, 0, StrikesNeeded - 1) : 0;
                _struckYaw = yaw;
                ShowDamage();
                if (animate && Pieces != before) Wobble(transform.position + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward);
                return;
            }
            if (IsTree && pieces > 0)
            {
                if (_fall == null) Fell(yaw, animate);
                if (_fall != null)
                {
                    if (pieces != _pieces)
                    {
                        _pieces = pieces;
                        _fall.SetPieces(pieces, LogPieces);
                    }
                    // 통나무가 남아 있는 동안은 다시 자라지 않는다(받은 남은 시간도 쓰지 않음).
                    return;
                }
            }
            bool hadLog = _fall != null, hadStump = HasStump;
            ClearFall();
            // 12-22: 남은 토막 수도 비운다. 1이 남아 있으면 늦게 들어온 사람·저장본·거절 답장에 "통나무 1토막"으로 나가,
            // 이미 다 캔 나무의 통나무가 그 사람 화면에만 다시 생겼다(캐면 방장이 DEPLETED로 거절).
            if (IsTree) _pieces = 0;
            if (Available)
            {
                // 통나무까지 다 치운 나무(저장 불러오기·늦게 들어온 사람): 그루터기에 벤 자국을 남긴다.
                if (IsTree)
                {
                    StopWobble();
                    _fallYaw = yaw;
                    var sources = NotchedSources(yaw, out bool notched);
                    if (notched) NotchStump(sources, CutHeight(StumpSources()) + NotchSplit);
                }
                SetAvailable(false);
                if (IsTree) Fallen?.Invoke(this, yaw, false);
            }
            // 다른 PC에서 마지막 토막을 잘랐다: 그때부터 다시 자라는 시간을 센다.
            if (hadLog) _respawnAt = Time.time + RegrowSeconds;
            if (respawnSeconds >= 0f) _respawnAt = Time.time + respawnSeconds;
            if (!IsTree) return;
            _uprooted = pieces == NoStump;
            ShowStump();
            if (_uprooted && hadStump && animate) StumpChips(transform.position + Vector3.up);
        }

        // ---------------- 그루터기 파내기(12-28) ----------------

        /// <summary>통나무까지 다 치운 나무의 그루터기가 남아 있는지.</summary>
        public bool HasStump => IsTree && !Available && _fall == null && StumpVisual != null && StumpVisual.activeSelf;

        /// <summary>
        /// center를 파면 뽑혀 나갈 그루터기 중 가장 가까운 것. 땅보다 이것을 먼저 없앤다. 없으면 null.
        /// 통나무가 아직 누워 있는 나무도 돌려준다(<see cref="Felled"/>). 그때는 통나무부터 치워야 한다.
        /// </summary>
        public static ResourceNode StumpAt(Vector3 center)
        {
            Near(center, TerrainDig.Radius, StumpSearch);
            ResourceNode best = null;
            float nearest = TerrainDig.Radius;
            foreach (var node in StumpSearch)
            {
                if (!node.HasStump && !(node.IsTree && node.Felled)) continue;
                float distance = node.DistanceTo(center);
                if (distance > nearest || best != null && distance >= nearest) continue;
                nearest = distance;
                best = node;
            }
            return best;
        }

        private static readonly List<ResourceNode> StumpSearch = new List<ResourceNode>();

        /// <summary>그루터기를 파낸다. 재료는 나오지 않는다. 바뀌면 <see cref="Worked"/>를 알린다.</summary>
        public bool Uproot(Vector3 from)
        {
            if (!HasStump) return false;
            _uprooted = true;
            ShowStump();
            StumpChips(from);
            Worked?.Invoke(this);
            return true;
        }

        private void StumpChips(Vector3 from) => Chips(transform.position + Vector3.up * .3f, from, 10);

        private void ShowStump()
        {
            var stump = StumpVisual;
            if (stump != null) stump.SetActive(!Available && !_uprooted && !DugHere());
        }

        // 다 벤 나무를 yaw 쪽으로 쓰러뜨린다. 서 있던 나무는 숨기고 그루터기를 남긴다. 모양을 못 만들면 false(아무것도 안 바뀜).
        private bool Fell(float yaw, bool animate)
        {
            StopWobble();
            var sources = NotchedSources(yaw, out bool notched);
            float cut = CutHeight(StumpSources()) + (notched ? NotchSplit : 0f);
            var fall = TreeFall.Create(transform, sources, cut, yaw, animate, ChipMaterial(), notched ? StumpSources() : null);
            if (fall == null) return false;
            ClearFall();
            // 파인 모양을 치우기 전에 그루터기도 그 모양에서 만든다.
            if (notched) NotchStump(sources, cut);
            if (Available) SetAvailable(false);
            else ClearDamage();
            // 통나무를 다 없앨 때까지 다시 자라지 않는다(마지막 토막을 자르면 CutLog가 시간을 센다).
            _respawnAt = float.PositiveInfinity;
            _fall = fall;
            _fallYaw = yaw;
            _pieces = LogPieces;
            // 누운 통나무 끝이 밑동에서 멀리 있어도 격자 검색(Near)에 걸리게 한다.
            LargestRadius = Mathf.Max(LargestRadius, fall.Reach);
            Fallen?.Invoke(this, yaw, animate);
            return true;
        }

        // 이 채집물에서 from이 있는 쪽(°, 월드 y축).
        private float YawTo(Vector3 from)
        {
            var toward = from - MiddleFor(from);
            return new Vector2(toward.x, toward.z).sqrMagnitude > 1e-4f ? Mathf.Atan2(toward.x, toward.z) * Mathf.Rad2Deg : 0f;
        }

        // 방향을 잴 때 쓰는 가운데. 나무는 도끼질 자리를 정할 때(TrunkTarget)와 같은 줄기 가운데를 쓴다.
        // 기준점(transform.position)으로 재면 밑동이 휜 참나무는 줄기가 .2m 넘게 비켜 있어 파이는 쪽과 쓰러지는 쪽이 10~15도 틀어졌다(12-21 사용자).
        private Vector3 MiddleFor(Vector3 from) =>
            _trunk != null && TrunkCenter(from.y + ChopHandHeight, out var center) ? center : transform.position;

        // 찍은 횟수에 맞는 모양으로 바꾼다. 손대지 않았으면 원래 모양.
        private void ShowDamage()
        {
            int strikes = !RequiresChop || !Available ? 0 : IsTree ? _strikes : _pieces > 0 ? StrikesNeeded - _pieces : 0;
            if (strikes <= 0)
            {
                ClearDamage();
                return;
            }
            // 흔들려 기운 채로 만들면 PC마다 모양이 달라진다.
            StopWobble();
            var sources = StumpSources();
            _damage ??= new StrikeDamage(sources, _renderers, GetComponentInChildren<LODGroup>(true));
            if (IsTree) _damage.Notch(_struckYaw, CutHeight(sources), strikes, StrikesNeeded);
            else
            {
                if (float.IsNaN(_rockGround)) _rockGround = GroundUnderRock();
                _damage.Break(_struckYaw, _rockGround, strikes, StrikesNeeded);
                // 깨져 나간 자리에 안 보이는 벽이 남지 않게 충돌체도 바꾼다.
                if (_damage.Colliders.Count > 0)
                    foreach (var c in _colliders) c.enabled = c.isTrigger;
            }
            ShapeVersion++;
        }

        // 쓰러뜨릴 때 나눌 모양: 끝까지 파인 나무. 벤 자국이 통나무 밑동과 그루터기에 그대로 남는다(12-15 사용자).
        // 어느 쪽을 찍었는지 모르면(저장·늦게 들어온 사람은 쓰러진 쪽만 안다) 쓰러진 반대쪽으로 본다. 못 파면 원래 모양.
        private List<Renderer> NotchedSources(float fallYaw, out bool notched)
        {
            var sources = StumpSources();
            _damage ??= new StrikeDamage(sources, _renderers, GetComponentInChildren<LODGroup>(true));
            _damage.Notch(_strikes > 0 ? _struckYaw : fallYaw + 180f, CutHeight(sources), Mathf.Max(1, StrikesNeeded - 1), StrikesNeeded);
            var bodies = _damage.Bodies();
            notched = bodies.Count > 0;
            return notched ? bodies : sources;
        }

        // 벨 때마다 찍은 쪽이 달라서 그루터기를 새로 만든다.
        private void NotchStump(List<Renderer> notched, float cut)
        {
            if (!_stumpFromModel) return;
            var stump = TreeStumpBuilder.Build(transform, notched, cut, StumpSources());
            if (stump == null) return;
            DestroyCutStump();
            _cutStump = stump;
            _cutStumpTried = true;
            // 서 있던 나무면 SetAvailable이 켠다.
            if (!Available) stump.SetActive(!DugHere());
        }

        private void DestroyCutStump()
        {
            if (_cutStump == null) return;
            TreeStumpBuilder.Remove(_cutStump);
            _cutStump = null;
        }

        private void ClearDamage()
        {
            if (_damage == null) return;
            _damage.Clear();
            // Clear는 원래 모양을 다시 켜므로, 사라져 있는 동안이면 도로 숨긴다.
            foreach (var r in _renderers) if (r != null) r.enabled = Available;
            foreach (var c in _colliders) if (c != null) c.enabled = Available;
            ShapeVersion++;
        }

        // 찍거나 가리킬 때 쓰는 충돌체: 깨진 바위는 깨진 모양의 것.
        private IReadOnlyList<Collider> Solid => _damage != null && _damage.Colliders.Count > 0 ? _damage.Colliders : _colliders;

        // 바위가 묻힌 땅 높이(월드 y). 바위 위로 기운 나무 같은 것을 땅으로 보지 않게 바위 꼭대기에서 쏘고, 바위 키의 60% 위로는 보지 않는다.
        private float GroundUnderRock()
        {
            var bounds = _renderers[0].bounds;
            for (int i = 1; i < _renderers.Length; i++) bounds.Encapsulate(_renderers[i].bounds);
            var top = new Vector3(bounds.center.x, bounds.max.y + .2f, bounds.center.z);
            if (!TreeFall.GroundBelow(transform, top, out float ground)) return bounds.min.y;
            return Mathf.Clamp(ground, bounds.min.y, bounds.min.y + bounds.size.y * .6f);
        }

        private void ClearFall()
        {
            if (_fall != null) Destroy(_fall.gameObject);
            _fall = null;
        }

        // 찍은 자리에서 찍는 사람 쪽으로 조각이 튄다.
        private void Chips(Vector3 at, Vector3 from, int count)
        {
            var toward = from - at;
            StrikeChips.Burst(at, toward, ChipMaterial(), count, IsTree ? .05f : .06f);
        }

        // 나무는 나무껍질 재질(이름에 trunk·bark), 바위는 첫 재질.
        private Material _chipMaterial;
        private Material ChipMaterial()
        {
            if (_chipMaterial != null) return _chipMaterial;
            foreach (var r in _renderers)
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null) continue;
                    if (_chipMaterial == null) _chipMaterial = m;
                    string name = m.name.ToLowerInvariant();
                    if (IsTree && (name.Contains("trunk") || name.Contains("bark"))) return _chipMaterial = m;
                }
            return _chipMaterial;
        }

        // 찍힌 나무·바위가 찍힌 반대쪽으로 잠깐 흔들린다. 자리는 옮기지 않고 기울이기만 한다(저장·멀티 번호를 자리로 만들어서).
        private void Wobble(Vector3 from)
        {
            var away = transform.position - from;
            away.y = 0f;
            if (away.sqrMagnitude < 1e-4f) return;
            if (_wobbleAt < 0f) _restRotation = transform.rotation;
            _wobbleAxis = Vector3.Cross(Vector3.up, away.normalized);
            _wobbleAt = Time.time;
            Wake();
        }

        private void Wobbling()
        {
            float t = Time.time - _wobbleAt;
            if (t >= WobbleSeconds || !Available)
            {
                StopWobble();
                return;
            }
            float angle = Mathf.Sin(t * 40f) * WobbleDegrees * (1f - t / WobbleSeconds);
            transform.rotation = Quaternion.AngleAxis(angle, _wobbleAxis) * _restRotation;
        }

        private void StopWobble()
        {
            if (_wobbleAt < 0f) return;
            transform.rotation = _restRotation;
            _wobbleAt = -1f;
        }

        /// <summary>
        /// 방장 판정: 참가자가 알린 상태(standing, pieces)가 지금 상태에서 한 번 찍어 될 수 있는 것인지.
        /// drops: 그 한 번에 떨어지는 재료 수(통나무 토막·바위 조각).
        /// </summary>
        public bool AcceptsWork(bool standing, int pieces, out int drops)
        {
            drops = 0;
            if (!RequiresChop) return false;
            if (pieces == NoStump) return !standing && HasStump;
            if (IsTree && Available)
            {
                int more = StrikesNeeded - _strikes - 1;
                return more <= 0 ? !standing && pieces == LogPieces : standing && pieces == more;
            }
            if (IsTree)
            {
                if (_fall == null || _pieces <= 0 || standing || pieces < 0 || pieces >= _pieces) return false;
                // 12-18: 한 토막씩만 받으면, 방장 판정과 알림이 엇갈려 하나를 거절할 때 방장 상태로 되돌리고 그 뒤로 계속 어긋나
                // 마지막 토막이 사라지지 않고 목재만 계속 나왔다. 줄어든 쪽이면 몇 토막이든 받아 방장도 그 수로 맞춘다.
                for (int cut = _pieces; cut > pieces; cut--) drops += LogDrops(cut);
                return true;
            }
            if (!Available) return false;
            drops = 1;
            int left = (_pieces < 0 ? StrikesNeeded : _pieces) - 1;
            return left <= 0 ? !standing : standing && pieces == left;
        }

        /// <summary>
        /// 방장 판정: 거절한 찍기(standing, pieces)에서 그 사람 PC가 만들 재료 수. 방장 섬에서는 이미 다 캔 나무인데
        /// 그 사람 화면에만 통나무가 남아 있으면, 자른 토막의 목재가 계속 생기지 않게 이만큼 막는다.
        /// </summary>
        public int RejectedDrops(bool standing, int pieces) =>
            IsTree && !Available && !standing && pieces >= 0 && pieces < LogPieces ? LogDrops(pieces + 1) : 0;

        /// <summary>
        /// 섬 생성이 놓은 바위를 채집물로 만든다(12-15, RockMining). 프리팹을 고치지 않고 Play 중에 붙인다.
        /// mined면 곡괭이로 캐고(찍을 때마다 1개), 아니면 E로 한 번에 amount개를 줍는다.
        /// 켜진 채로 붙이면 Awake가 설정 전에 돌므로 잠깐 끄고 붙인다.
        /// </summary>
        internal static ResourceNode AddRock(GameObject rock, ResourceType type, bool mined, int amount, float radius, float respawnSeconds)
        {
            bool active = rock.activeSelf;
            rock.SetActive(false);
            var node = rock.AddComponent<ResourceNode>();
            node._type = type;
            node._amount = Mathf.Max(1, amount);
            node._chopSeconds = mined ? 1f : 0f;
            node._stumpFromModel = false;
            node._interactRadius = Mathf.Max(.1f, radius);
            node._respawnSeconds = respawnSeconds;
            rock.SetActive(active);
            return node;
        }

        /// <summary>
        /// 섬 생성이 놓은 큰 구조물 나무(큰 나무 기믹)를 벨 수 있게 만든다. 크기와 상관없이 strikes번 찍어야 쓰러지고,
        /// 통나무는 logPieces번 자르며, 다시 자라지 않는다. AddRock처럼 잠깐 끄고 붙인다.
        /// </summary>
        internal static ResourceNode AddLandmarkTree(GameObject tree, int strikes, int logPieces, float radius)
        {
            bool active = tree.activeSelf;
            tree.SetActive(false);
            var node = tree.AddComponent<ResourceNode>();
            node._type = ResourceType.Wood;
            node._amount = 1;
            node._chopSeconds = 1f;
            // 다른 나무의 크기별 횟수(가장 작은~가장 큰 나무)에 끼지 않게 크기로 재지 않는다.
            node._chopBySize = false;
            node._fewestStrikes = node._mostStrikes = Mathf.Max(1, strikes);
            node._logPieces = Mathf.Max(1, logPieces);
            node._interactRadius = Mathf.Max(.1f, radius);
            // 섬에 하나뿐인 기믹이라 다시 자라지 않는다. 무한대는 저장 파일(JSON)에 못 쓰므로 아주 긴 시간으로 둔다.
            node._respawnSeconds = 1e7f;
            tree.SetActive(active);
            return node;
        }

        /// <summary>섬 생성이 놓은 화물 잔해를 한 번 뒤질 수 있게 만든다. 다시 채워지지 않는다. AddRock처럼 잠깐 끄고 붙인다.</summary>
        internal static ResourceNode AddSearchable(GameObject wreckage, ResourceType type, int amount, ResourceType? extra)
        {
            bool active = wreckage.activeSelf;
            float radius = .4f;
            foreach (var r in wreckage.GetComponentsInChildren<Renderer>())
                radius = Mathf.Max(radius, Mathf.Min(r.bounds.extents.x, r.bounds.extents.z));
            wreckage.SetActive(false);
            var node = wreckage.AddComponent<ResourceNode>();
            node._type = type;
            node._amount = Mathf.Max(1, amount);
            node._chopSeconds = 0f;
            node._interactRadius = Mathf.Min(radius, 1.2f);
            node._respawnSeconds = 1e7f;
            node.Searchable = true;
            node.Extra = extra;
            wreckage.SetActive(active);
            return node;
        }

        public Vector3 ChopTarget(Vector3 playerPosition)
        {
            // 누운 통나무는 줄기 위의 가장 가까운 점.
            if (_fall != null) return _fall.Nearest(playerPosition);
            Vector3 probe = playerPosition + Vector3.up * ChopHandHeight;
            if (_trunk != null)
            {
                if (TrunkTarget(probe, out var bark)) return bark;
                // 그 높이에 줄기가 없으면(비탈 위·아래) 밑동. 아래의 감싸는 상자는 가지까지 들어가 줄기에서 몇 m 떨어진 허공을 가리킨다(12-22).
                Vector3 foot = transform.position;
                return new Vector3(foot.x, Mathf.Clamp(probe.y, foot.y, foot.y + ChopHandHeight), foot.z);
            }
            if (IsRock && _renderers.Length > 0
                && RockSurface(playerPosition, _renderers[0].bounds.center - playerPosition, float.PositiveInfinity, out var side)) return side;
            Vector3 target = transform.position;
            float nearest = float.PositiveInfinity;
            foreach (var collider in Solid)
            {
                if (!collider.enabled || collider.isTrigger) continue;
                // ClosestPoint supports primitive colliders and convex meshes.
                Vector3 point = collider is BoxCollider || collider is CapsuleCollider || collider is SphereCollider
                    || collider is MeshCollider mesh && mesh.convex
                    ? collider.ClosestPoint(probe) : collider.bounds.ClosestPoint(probe);
                float distance = (point - probe).sqrMagnitude;
                if (distance >= nearest) continue;
                nearest = distance;
                var horizontal = Vector3.ProjectOnPlane(point - probe, Vector3.up);
                target = horizontal.sqrMagnitude > .001f ? point : collider.bounds.center;
            }
            return target;
        }

        // 바위는 손보다 낮은 것도 있어 무릎~허리 높이에서 쏘아 본다(발에서 잰 높이, m).
        private static readonly float[] RockProbeHeights = { .3f, .6f, .9f };

        /// <summary>
        /// from(발)에서 direction 쪽(수평)으로 reach(m) 안에 있는 바위 옆면. 넓은 바위는 감싸는 상자가 모양보다 훨씬 커서
        /// 상자로 재면 앞에 서 있어도 가리키지 못하므로 실제 면을 찾는다.
        /// </summary>
        public bool RockSurface(Vector3 from, Vector3 direction, float reach, out Vector3 point)
        {
            point = default;
            direction.y = 0f;
            if (direction.sqrMagnitude < 1e-6f) return false;
            float nearest = reach;
            bool found = false;
            foreach (float height in RockProbeHeights)
            {
                var ray = new Ray(from + Vector3.up * height, direction.normalized);
                foreach (var c in Solid)
                {
                    if (!c.enabled || c.isTrigger || !c.Raycast(ray, out var hit, nearest)) continue;
                    nearest = hit.distance;
                    point = hit.point;
                    found = true;
                }
            }
            return found;
        }

        // 도끼질하는 손 높이(발에서, m).
        private const float ChopHandHeight = 1.1f;

        // height(월드 y)에서 줄기 가운데. 그 높이에 줄기가 없으면 false.
        private bool TrunkCenter(float height, out Vector3 center)
        {
            // 가운데를 재려면 정점을 다 훑으므로 높이가 눈에 띄게 달라졌을 때만 다시 잰다.
            if (!(Mathf.Abs(height - _trunkCenterAt) < .25f))
            {
                _trunkCenterAt = height;
                if (!TrunkColliders.TryCenter(_trunk, height, out _trunkCenter)) _trunkCenter = new Vector3(transform.position.x, float.NaN, transform.position.z);
            }
            center = new Vector3(_trunkCenter.x, height, _trunkCenter.z);
            return !float.IsNaN(_trunkCenter.y);
        }

        // 줄기 메시는 ClosestPoint를 못 쓰므로, 손 높이에서 줄기 가운데 쪽으로 선을 쏘아 닿는 나무껍질을 쓴다.
        private bool TrunkTarget(Vector3 probe, out Vector3 point)
        {
            point = default;
            if (!TrunkCenter(probe.y, out var center)) return false;
            var way = center - probe;
            float distance = way.magnitude;
            point = center;
            if (distance < .05f) return true;
            var ray = new Ray(probe, way / distance);
            float nearest = distance;
            foreach (var c in _trunk)
            {
                if (!c.enabled || !c.Raycast(ray, out var hit, nearest)) continue;
                nearest = hit.distance;
                point = hit.point;
            }
            return true;
        }

        public float DistanceTo(Vector3 position)
        {
            Vector3 delta = position - transform.position;
            return Mathf.Max(0f, new Vector2(delta.x, delta.z).magnitude - _interactRadius);
        }

        private void SetAvailable(bool available)
        {
            _respawnAt = available ? -1f : Time.time + RegrowSeconds;
            if (!available) Wake();
            // 뒤진 잔해는 그 자리에 남아 계속 막는다.
            if (Searchable) return;
            _strikes = 0;
            StopWobble();
            ClearDamage();
            // 다시 자라면 누운 통나무는 치운다.
            if (available)
            {
                ClearFall();
                _pieces = -1;
                _uprooted = false;
            }
            else if (IsRock) _pieces = -1;
            // 나무 렌더러를 끄기 전에 만든다(꺼진 렌더러는 LOD 판정에서 빠질 수 있어서).
            if (!available) EnsureCutStump();
            foreach (var r in _renderers) r.enabled = available;
            foreach (var c in _colliders) c.enabled = available;
            ShowBunch();
            ShowStump();
        }

        private GameObject StumpVisual => _cutStump != null ? _cutStump : _depletedVisual;

        private void EnsureCutStump()
        {
            if (_cutStumpTried || !_stumpFromModel || !RequiresChop) return;
            _cutStumpTried = true;
            var sources = StumpSources();
            if (sources.Count == 0) return;
            _cutStump = TreeStumpBuilder.Build(transform, sources, CutHeight(sources));
        }

        // 그루터기를 자르는 높이(월드 y). 쓰러지는 윗부분도 같은 높이에서 자른다.
        // 땅에 묻힌 나무는 모델 맨 아래가 기준점보다 낮을 수 있으므로, 기준점과 모델 맨 아래 중 높은 쪽에서 잰다.
        private float CutHeight(List<Renderer> sources)
        {
            float bottom = float.PositiveInfinity;
            foreach (var r in sources) bottom = Mathf.Min(bottom, r.bounds.min.y);
            float ground = Mathf.Max(transform.position.y, bottom);
            return ground + Mathf.Max(_stumpHeight, NotchHeight);
        }

        // 가장 자세한 모양(LOD0)만 자른다. 멀리서 쓰는 낮은 LOD·빌보드는 겹쳐 보이므로 쓰지 않는다.
        // 찍는 동안에는 LOD 묶음이 바뀌어 있으므로(StrikeDamage) 처음에 찾은 것을 계속 쓴다.
        private List<Renderer> StumpSources()
        {
            if (_sources != null) return _sources;
            var sources = new List<Renderer>();
            var lodGroup = GetComponentInChildren<LODGroup>(true);
            if (lodGroup != null)
            {
                var lods = lodGroup.GetLODs();
                if (lods.Length > 0)
                    foreach (var r in lods[0].renderers)
                        if (r != null && !IsDepletedPart(r.transform)) sources.Add(r);
            }
            if (sources.Count == 0) sources.AddRange(_renderers);
            return _sources = sources;
        }
    }
}
