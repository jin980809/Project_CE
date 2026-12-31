using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 채집과 줍기(기획서 5장, 12/1 확정).
    /// - 나무는 돌도끼, 바위는 돌곡괭이를 손에 들고(퀵슬롯) 조준점으로 가리킨 채 좌클릭을 길게 누르고 있는 동안 캔다.
    ///   짧게 누르면 베지 않고 공격한다(12-11, 마인크래프트처럼, Core ToolPress).
    /// - 12-15: 누르고 있는 시간이 아니라 도끼질 동작에서 날이 닿을 때마다 한 번 찍는다(IGatherWorker.ChopStrikes).
    ///   찍을 때마다 도구가 1 닳고, 나무는 다 찍으면 쓰러지며 누운 통나무·바위는 찍을 때마다 재료가 1개씩 나온다(ResourceNode.Strike).
    /// - 돌무더기·풀·천처럼 손으로 집는 것은 E로 줍는다(환경 상호작용 = E, 12-08). 보관 상자가 가까우면 E는 상자에 양보한다.
    /// - 캔 재료는 바로 가방에 들어가지 않고 바닥에 떨어진다(GroundItem).
    /// - 바닥 재료(GroundItem)는 가까이 가면 자동으로 줍는다(12-21, AutoPickUp). 통째로 들어가지 않는 묶음은 바닥에 남긴다.
    ///   코코넛(바닥에서 깨야 하므로)과 내가 버리고 아직 곁에 있는 것만 E로 줍는다. 그런 것이 있으면 돌무더기·풀보다 먼저다.
    /// </summary>
    public class ResourceGatherer : MonoBehaviour
    {
        [SerializeField] private MonoBehaviour _inventoryBehaviour;
        [SerializeField] private MonoBehaviour _workerBehaviour;
        [SerializeField, Min(.3f)] private float _range = 1.2f;
        // 조준점으로 가리킨 나무·바위를 벨 수 있는 거리(몸에서 맞은 자리까지 수평 m, 12-11).
        [SerializeField, Min(.5f)] private float _chopReach = 2.2f;
        // 줍기 동작에서 손이 바닥에 닿는 시점(동작 길이 대비)에 재료가 떨어집니다.
        [SerializeField, Range(0, 1)] private float _pickupMoment = .45f;
        // 바닥 재료를 자동으로(코코넛 등은 E로) 줍는 반경(m).
        [FormerlySerializedAs("_autoPickupRadius")]
        [SerializeField, Min(.5f)] private float _pickupRadius = 2f;
        // 자동 줍기를 살피는 간격(초). 버린 사람은 줍기 반경보다 LeaveMargin(m) 더 멀어지거나 OwnDropDelay(초)가 지나면 다시 자동으로 줍는다.
        // 그사이 옆 사람은 바로 주울 수 있어서 상대가 먼저 먹는다(12-21 사용자).
        private const float AutoPickupEvery = .1f, LeaveMargin = 1f, OwnDropDelay = 3f;
        private float _nextAutoPickup;
        // 가방으로 오는 중이거나 허락을 기다리는 바닥 재료의 개수. 가방 자리를 미리 뺀 것으로 센다.
        private readonly Dictionary<ResourceType, int> _incoming = new Dictionary<ResourceType, int>();
        // 자동으로 주울 것이 곁에 있는데 가방이 차서 못 줍는지(안내 문구용).
        private bool _groundFull;
        // 처음 섬에 왔을 때 받는 비상용 도끼와 운동화. 곡괭이·망치는 맨손 제작으로 만든다.
        // 죽으면 가방과 함께 잃는다.
        [SerializeField] private bool _starterAxe = true;
        private IResourceStore _inventory;
        private IGatherWorker _worker;
        private Quickbar _quickbar;
        private IHeldWear _wear;
        private ResourceNode _nearby;
        // 조준점이 가리키는 벨 나무·캘 바위(12-11). 손 닿는 곳에 있을 때만.
        private ResourceNode _aimed;
        private readonly ToolPress _press = new ToolPress();
        // 지금 E·좌클릭이 향하는 채집물에 흰 아웃라인(12-10). 나무는 줄기 콜라이더(WorldGen ColliderFit)와 같은 모델에 붙는다.
        private readonly OutlineMarker _outline = new OutlineMarker();
        private int _outlineShape;
        private ResourceNode _chopping;
        // 베기 시작할 때 겨눈 자리(월드). 몸과 도끼날은 멈출 때까지 이 자리를 향한다.
        private Vector3 _chopPoint;
        // 찍기 시작할 때 작업자가 센 횟수. 늘어난 만큼 찍는다. 작업자가 셀 수 없으면(-1) 일정한 간격으로 대신 센다.
        private int _lastStrikes;
        // 맨손으로 작은 나무를 베는 중인지, 그리고 아직 안 센 손질 수. 맨손은 도끼의 2배를 쳐야 한 번 찍은 것으로 센다(12-18 사용자).
        private bool _bareHanded;
        private int _handHits;
        // 두 번에 하나 떨어지는 동작(바위 캐기)에서 첫 번째를 찍은 뒤. 손을 뗐다가 같은 바위를 다시 쳐도 채운 칸이 남게 그 바위를 기억한다.
        private bool _halfStruck;
        private ResourceNode _halfNode;
        // 손질하던 나무. 손을 뗐다가 다시 쳐도 채워 둔 칸이 줄지 않게 기억한다.
        private ResourceNode _handNode;
        private const int HandHitsPerStrike = 2;
        private float _nextStrikeAt;
        private const float FallbackStrikeSeconds = 1.6f;
        // 코코넛 깨기(12-21): 정면의 바닥 코코넛과 지금 깨는 코코넛. 나무 베기와 같은 동작·조작을 쓴다.
        private GroundItem _aimedNut, _cracking;
        private ResourceNode _pickingUp;
        private float _pickupAt;
        // E로 집기 시작한 바닥 재료. 손이 바닥에 닿는 순간(_pickupAt) 가방 쪽으로 날아오기 시작한다.
        private readonly List<GroundItem> _pickingItems = new List<GroundItem>();
        // FindNearby가 매 프레임 새 리스트를 만들지 않도록 재사용한다.
        private readonly List<ResourceNode> _nearbyNodes = new List<ResourceNode>();
        // 손 닿는 곳의 E로 줍는 바닥 재료(안내 문구용): 개수, 대표 재료, 여러 종류인지, 가방에 들어갈 것이 있는지.
        private int _groundCount;
        private ResourceType _groundType;
        // 그중 가장 정면인 것. 이 자리로 다른 E 대상과 겨루고, 동그란 E도 그 옆에 띄운다(12-21).
        private GroundItem _groundFront;
        private bool _groundMixed, _groundFits;
        // 알림을 띄운 동안은 찍을 자리·안내를 잠깐 숨긴다(알림 글자는 Shared GameNotice가 그린다).
        private float _messageUntil;
        // 잠깐 사이에 주운 것을 "나무 +3"처럼 묶어서 보여 줍니다.
        private ResourceType _gainType;
        private int _gainAmount;

        public ResourceNode Nearby => _nearby;

        /// <summary>
        /// 안내가 "[E] … 줍기·뒤지기"일 때 그 대상(E 대상으로 골라진 바닥 재료나 채집물). 그 밖이면 null.
        /// 채집 안내 줄(InventoryHud)이 글자 대신 이 물체 옆에 동그란 E를 띄운다(12-21 피드백).
        /// </summary>
        public Transform PromptTarget
        {
            get
            {
                if (Time.unscaledTime < _messageUntil || _chopping != null || _pickingUp != null || _pickingItems.Count > 0) return null;
                if (_aimed != null && HasTool(_aimed)) return null;
                if (_groundOffer.Wins) return _groundFront != null ? _groundFront.transform : null;
                return _nodeOffer.Wins && _nearby != null ? _nearby.transform : null;
            }
        }
        /// <summary>
        /// 좌클릭 안내(나무 베기·바위 캐기)를 그림으로 띄울 자리: 자르는 중이면 자르는 곳, 가리키기만 하면 찍을 곳. 그 밖이면 null.
        /// 채집 안내 줄(InventoryHud)이 글자 대신 이 자리에 마우스 그림·둥근 손질도를 띄운다(12-21 피드백).
        /// </summary>
        public Vector3? ChopMark
        {
            get
            {
                if (Time.unscaledTime < _messageUntil) return null;
                if (_chopping != null) return _chopping.Felled ? _chopping.ChopTarget(_chopPoint) : _chopPoint;
                if (_pickingUp != null || _pickingItems.Count > 0) return null;
                return _aimed != null && HasTool(_aimed) ? TargetOf(_aimed) : (Vector3?)null;
            }
        }

        public ResourceNode Aimed => _aimed;
        public ResourceNode Chopping => _chopping;
        // 두 번 쳐야 한 번 찍은 것으로 치는 가벼운 타격인지(맨손, 곡괭이).
        private bool LightStrikes => _bareHanded || _worker.StrikesInPairs;
        // 가벼운 타격 중 아직 한 번으로 안 센 수(0 또는 1).
        private int LooseHits => _bareHanded ? _handHits : _worker.StrikesInPairs && _halfStruck ? 1 : 0;
        /// <summary>지금 캐는 것의 진행 막대 칸 수. 맨손·곡괭이는 도끼의 2배(2칸짜리가 4칸)이고 한 번 칠 때마다 한 칸씩 찬다.</summary>
        public int ChopSegments => _chopping == null ? 0 : _chopping.ChopSegments * (LightStrikes ? HandHitsPerStrike : 1);
        /// <summary>지금 캐는 것의 진행도(0~1). 맨손·곡괭이는 아직 한 번으로 안 센 타격까지 더한다.</summary>
        public float ChopProgress => _chopping == null ? 0f
            : _chopping.ChopProgress + (ChopSegments > 0 ? (float)LooseHits / ChopSegments : 0f);

        public string Prompt
        {
            get
            {
                if (Time.unscaledTime < _messageUntil) return null;
                if (_chopping != null) return ChopVerb(_chopping) + " 중  ·  좌클릭에서 손을 떼면 멈춥니다";
                if (_cracking != null) return "코코넛 깨는 중  ·  좌클릭에서 손을 떼면 멈춥니다";
                if (_pickingUp != null || _pickingItems.Count > 0) return null;
                if (_aimedNut != null) return "[좌클릭 길게] 코코넛 깨기" + (_groundOffer.Wins ? "   [E] 줍기" : "");
                if (_aimed != null && HasTool(_aimed))
                    return HoldsTool(_aimed) ? "[좌클릭 길게] " + ChopVerb(_aimed) + (_nearby != null && _nearby.IsBanana && _nodeOffer.Wins ? "   [E] 바나나 따기" : "   [좌클릭] 공격") : "[좌클릭 길게] " + ChopVerb(_aimed) + " (맨손이라 느려요)";
                if (_groundCount > 0 && _groundOffer.Wins)
                    return _groundMixed ? "[E] 물건 " + _groundCount + "개 줍기"
                        : "[E] " + ResourceTypeNames.Korean(_groundType) + " 줍기" + (_groundCount > 1 ? " (" + _groundCount + "묶음)" : "")
                            + (_groundType == ResourceType.Coconut ? "  ·  도끼나 돌칼을 들면 깰 수 있어요" : "");
                if (_nearby != null && _nodeOffer.Wins) return _nearby.IsBanana ? "[E] 바나나 따기" : _nearby.Searchable ? "[E] 화물 뒤지기" : "[E] " + ResourceTypeNames.Korean(_nearby.Type) + " 줍기";
                // 맨손이거나 다른 도구를 들고 나무·바위를 가리키면 무엇을 들어야 하는지 알려 준다.
                if (_aimed != null && HandsFreeOrTool()) return NeedTool(_aimed);
                if (_groundFull || _groundCount > 0 && !_groundFits) return "가방이 가득 차서 주울 수 없어요";
                return null;
            }
        }

        private void Awake()
        {
            _inventory = _inventoryBehaviour as IResourceStore;
            _worker = _workerBehaviour as IGatherWorker;
            if (_inventory == null || _worker == null)
            {
                Debug.LogError("[ResourceGatherer] 인벤토리·작업자 연결을 확인하세요.", this);
                enabled = false;
            }
        }

        private void Start()
        {
            // 이어 하는 섬이면 산 것이 있을 수 없지만, 다음 섬으로 넘어가지 않게 늘 비운다.
            var bought = SouvenirShop.TakeAll();
            if (!_starterAxe || _inventory == null || WorldLaunch.Save != null) return;
            if (_inventory.Get(ResourceType.EmergencyAxe) == 0) _inventory.Add(ResourceType.EmergencyAxe, 1);
            // 운동화는 가방이 아니라 신발 칸에 신은 채로 시작한다(기획서 8-3). 장비 칸이 없거나 이미 신고 있으면 예전처럼 가방에.
            var equipment = (_inventoryBehaviour as Component)?.GetComponent<PlayerEquipment>();
            foreach (var item in bought)
            {
                // 산 모자는 쓰고 시작한다. 모자 칸이 차므로 원래 모자는 받지 않는다.
                if (CosmeticItems.Original(item) == ResourceType.IslandFedora && equipment != null && equipment.TryWearNew(item)) continue;
                _inventory.Add(item, 1);
            }
            if (equipment != null)
            {
                // 대기실에서 고른 색의 옷을 입고 시작한다(고르지 않았으면 원래 옷, 벗기를 고른 부위는 없이).
                if (CosmeticItems.TryChosen(ResourceType.IslandFedora, out var hat)) equipment.TryWearNew(hat);
                if (CosmeticItems.TryChosen(ResourceType.HawaiianShirt, out var top)) equipment.TryWearNew(top);
                if (CosmeticItems.TryChosen(ResourceType.CottonShorts, out var bottom)) equipment.TryWearNew(bottom);
            }
            if (!CosmeticItems.TryChosen(ResourceType.Sneakers, out var sneakers)) return;
            bool wearing = equipment != null && equipment.TryGet(PlayerEquipment.Slot.Shoes, out var shoes) && CosmeticItems.Original(shoes) == ResourceType.Sneakers;
            if (!wearing && _inventory.Get(sneakers) == 0 && (equipment == null || !equipment.TryWearNew(sneakers)))
                _inventory.Add(sneakers, 1);
        }

        private void Update()
        {
            // 죽어 있는 동안은 줍지 않는다(죽은 자리에 쏟은 가방을 그 자리에서 바로 다시 줍지 않게).
            _groundFull &= !Down;
            if (!Down)
            {
                CollectArrived();
                AutoPickUp();
            }
            var mouse = Mouse.current;
            var keyboard = Keyboard.current;
            if (mouse == null) return;

            if (_pickingItems.Count > 0)
            {
                if (Time.time < _pickupAt) return;
                // 손이 바닥에 닿았다: 집은 것들이 가방 쪽으로 날아온다(멀티는 방장이 먼저 집은 사람을 정함).
                foreach (var item in _pickingItems)
                    if (item != null && item.Ready) item.TryBeginPickup(transform);
                _pickingItems.Clear();
                return;
            }

            if (_pickingUp != null)
            {
                if (Time.time < _pickupAt) return;
                if (_pickingUp.IsBanana) PickBananas(_pickingUp);
                else DropFrom(_pickingUp);
                _pickingUp = null;
                return;
            }

            if (_chopping != null)
            {
                // 베는 중에 다른 것으로 바꿔 들면 멈춘다(도구를 닳게 하지 않고 계속 베지 못하게).
                if (!mouse.leftButton.isPressed || !_chopping.Workable || PlayerFocus.LeftClickTaken || PlayerFocus.CancelWorkRequested
                    || !HasTool(_chopping))
                {
                    StopChop();
                    return;
                }
                // 멀티에서 다른 사람이 같은 통나무를 잘라 짧아져도 멈추게, 찍을 때만이 아니라 매 프레임 본다.
                if (StopIfLogGone()) return;
                int hits = CountStrikes();
                if (hits <= 0 || StopIfTooFar()) return;
                _worker.SpendStrike(LightStrikes);
                Land(hits);
                // 기운이 다하면 마지막 타격까지는 치고 멈춘다.
                if (_chopping != null && !_worker.CanStrike(out string tired))
                {
                    StopChop();
                    ShowMessage(tired);
                }
                return;
            }

            // 비교는 ReferenceEquals로: 깨는 사이 다른 사람이 주워 사라진 코코넛(Unity null)도 도끼질을 멈춰야 한다.
            if (!ReferenceEquals(_cracking, null))
            {
                if (!mouse.leftButton.isPressed || PlayerFocus.LeftClickTaken || PlayerFocus.CancelWorkRequested || !CanCrack(_cracking) || !HoldsCracker())
                {
                    StopChop();
                    return;
                }
                if (CountStrikes() <= 0) return;
                var nut = _cracking;
                StopChop();
                _worker.SpendStrike();
                Crack(nut);
                return;
            }

            // 건설 모드이거나 가방 창이 열려 있으면 좌클릭은 그쪽 것입니다.
            bool clickFree = !PlayerFocus.LeftClickTaken && !PlayerFocus.CursorWanted;
            // 연료통을 두 손으로 들고 있으면 캐거나 줍지 않는다(안내도 띄우지 않음).
            bool canAct = clickFree && !_worker.IsBusy && !PlayerFocus.HandsFull;
            // 도구 좌클릭(12-11): 조준점이 벨 나무·캘 바위를 가리킬 때 길게 누르면 베기, 짧게 떼면 공격(사냥 쪽이 휘두름).
            // 지난 프레임에 찾은 대상(_aimed)으로 정한다. 사냥 쪽이 읽는 ChopTargeted도 같은 대상으로 LateUpdate에서 적는다.
            bool aimedWithTool = canAct && _aimed != null && _aimed.Workable && HasTool(_aimed);
            bool aimedNut = canAct && _aimedNut != null && CanCrack(_aimedNut) && HoldsCracker();
            if (_press.Step(aimedWithTool || aimedNut, mouse.leftButton.wasPressedThisFrame, mouse.leftButton.isPressed))
            {
                if (aimedNut)
                {
                    if (_worker.Tired)
                    {
                        StopTired();
                        return;
                    }
                    _cracking = _aimedNut;
                    _lastStrikes = _worker.ChopStrikes;
                    _nextStrikeAt = Time.time + FallbackStrikeSeconds;
                    _worker.BeginCrack(_cracking.transform.position);
                    _aimedNut = null;
                    _aimed = null;
                    _nearby = null;
                    return;
                }
                if (!_worker.CanStrike(out string weak))
                {
                    ShowMessage(weak);
                    return;
                }
                _chopping = _aimed;
                _lastStrikes = _worker.ChopStrikes;
                _bareHanded = !HoldsTool(_aimed);
                if (!_bareHanded || _handNode != _aimed) _handHits = 0;
                _handNode = _bareHanded ? _aimed : null;
                _nextStrikeAt = Time.time + FallbackStrikeSeconds;
                _chopPoint = TargetOf(_aimed);
                if (_halfNode != _aimed) _halfStruck = false;
                _halfNode = _aimed;
                if (_aimed.IsRock) _worker.BeginMine(_chopPoint);
                else _worker.BeginChop(_chopPoint);
                _aimed = null;
                _nearby = null;
                return;
            }
            float aimAngle = float.MaxValue;
            _aimed = canAct ? FindAimedChop(out aimAngle) : null;
            // 쓰러진 야자수 옆에 코코넛이 흩어져 있으므로, 도구로 찍을 나무가 있으면 더 정면에 있는 쪽을 고른다.
            _aimedNut = canAct && HoldsCracker() ? FindAimedNut(_aimed != null && HasTool(_aimed) ? aimAngle : float.MaxValue) : null;
            if (_aimedNut != null) _aimed = null;
            _nearby = canAct ? FindNearby() : null;
            ScanGround(canAct);
            // 가방에 자리가 없는 바닥 재료는 E로 할 일이 없으므로 후보로 내지 않는다(옆의 다른 것을 막지 않게).
            if (_groundFront != null) _groundOffer.Show(_groundFront.transform.position);
            if (_nearby != null) _nodeOffer.Show(_nearby.transform.position);
            if (!GameKeys.Pressed(GameAction.Interact)) return;
            if (_groundCount > 0 && _groundOffer.Wins)
            {
                PickUpGround();
                _nearby = null;
                return;
            }
            if (_nearby == null || !_nodeOffer.Wins) return;
            _pickingUp = _nearby;
            _pickupAt = Time.time + _worker.PlayPickup(_nearby.transform.position) * _pickupMoment;
            _nearby = null;
        }

        // 날이 닿은 만큼 친다. 맨손·곡괭이는 두 번 쳐야 한 번 찍은 것으로 센다.
        private void Land(int hits)
        {
            if (_bareHanded)
            {
                _handHits += hits;
                if (_handHits < HandHitsPerStrike) return;
                _handHits = 0;
            }
            if (hits == 1 && _worker.StrikesInPairs)
            {
                _halfStruck = !_halfStruck;
                if (_halfStruck)
                {
                    _chopping.Tap(transform.position);
                    return;
                }
            }
            Strike(_chopping);
        }

        // 도끼질 동작에서 이번 프레임에 날이 닿은 횟수. 작업자가 셀 수 없으면 FallbackStrikeSeconds마다 한 번.
        private int CountStrikes()
        {
            int strikes = _worker.ChopStrikes;
            if (strikes < 0)
            {
                if (Time.time < _nextStrikeAt) return 0;
                _nextStrikeAt = Time.time + FallbackStrikeSeconds;
                return 1;
            }
            int hits = strikes - _lastStrikes;
            _lastStrikes = strikes;
            return Mathf.Max(0, hits);
        }

        // 한 번 찍는다: 도구가 1 닳고, 통나무 토막·바위 조각에서 나온 재료를 튀긴다.
        // 나무가 쓰러지거나 다 캤으면 멈춘다(통나무는 땅에 누운 뒤 다시 눌러 찍는다). 도구가 부서져도 멈춘다.
        private void Strike(ResourceNode node)
        {
            // 쓰러지면 달려 있는지 알 수 없으므로 먼저 본다.
            bool ripe = node.BananasRipe;
            var outcome = node.Strike(transform.position, out var dropAt, out int drops);
            if (outcome == ResourceNode.StrikeOutcome.None)
            {
                StopChop();
                return;
            }
            bool broke = WearHeld(ItemDurability.ToolStrike);
            switch (outcome)
            {
                case ResourceNode.StrikeOutcome.Felled:
                    StopChop();
                    DropCoconuts(node);
                    if (ripe) TakeBananas(node);
                    // 12-21 피드백: 나무가 쓰러질 때 띄우던 "나무가 쓰러져요!" 안내는 화면을 가려서 뺐다(쓰러지는 모습으로 충분).
                    return;
                case ResourceNode.StrikeOutcome.Gone:
                    StopChop();
                    DropCoconuts(node);
                    if (ripe) TakeBananas(node);
                    DropFrom(node);
                    return;
                case ResourceNode.StrikeOutcome.Last:
                    for (int i = 0; i < drops; i++) DropOne(node, dropAt);
                    StopChop();
                    return;
                case ResourceNode.StrikeOutcome.Piece:
                    for (int i = 0; i < drops; i++) DropOne(node, dropAt);
                    break;
            }
            if (broke) StopChop();
            else StopIfLogGone();
        }

        private void StopTired()
        {
            StopChop();
            ShowMessage("지쳤어요. 잠깐 쉬었다가 하세요");
        }

        // 통나무는 끝부터 짧아지므로 찍던 자리에 줄기가 없어질 수 있다. 그대로 두면 멀리 있는 통나무가 허공 도끼질로 잘린다(12-15 사용자).
        private const float LogGoneDistance = .5f;

        private bool StopIfLogGone()
        {
            if (_chopping == null || !_chopping.Felled) return false;
            var gap = _chopping.ChopTarget(_chopPoint) - _chopPoint;
            if (gap.sqrMagnitude <= LogGoneDistance * LogGoneDistance) return false;
            StopChop();
            ShowMessage("통나무가 짧아졌어요. 가까이 가서 다시 찍으세요");
            return true;
        }

        // 찍는 순간 찍을 자리까지의 수평 거리 한도(m). 제대로 다가서면 약 .85m다.
        // 나무로 걸어가다 다른 것에 막히면 _chopReach(2.2m) 떨어진 곳에서 허공을 치면서도 캐졌다(12-22).
        private const float StrikeReach = 1.6f;

        private bool StopIfTooFar()
        {
            var gap = _chopPoint - transform.position;
            gap.y = 0f;
            if (gap.sqrMagnitude <= StrikeReach * StrikeReach) return false;
            StopChop();
            ShowMessage("너무 멀어요. 더 가까이 가서 찍으세요");
            return true;
        }

        // 찍을 때 떨어지는 재료 1개(통나무 토막·바위 조각). 주로 캐는 사람 쪽으로 튄다.
        private void DropOne(ResourceNode node, Vector3 at)
        {
            var toPlayer = transform.position - at;
            toPlayer.y = 0;
            float baseAngle = toPlayer.sqrMagnitude > .01f ? Mathf.Atan2(toPlayer.x, toPlayer.z) * Mathf.Rad2Deg : Random.Range(0f, 360f);
            var dir = Quaternion.Euler(0, baseAngle + Random.Range(-50f, 50f), 0) * Vector3.forward;
            GroundItem.Spawn(node.Type, 1, at + Vector3.up * .3f, dir * Random.Range(.8f, 1.6f) + Vector3.up * Random.Range(2f, 3f));
        }

        // 야자수가 쓰러질 때 잎에서 코코넛 1~2개가 떨어진다(12-21 기획). 넘어가는 쪽으로 같이 날아가되
        // 통나무 밑에 깔려 안 보이지 않게 옆으로 벌린다.
        private void DropCoconuts(ResourceNode node)
        {
            if (!node.HasCoconuts) return;
            var crown = node.Crown;
            float seconds = Mathf.Sqrt(2f * Mathf.Max(1f, crown.y - node.transform.position.y) / 14f);
            float height = crown.y - node.transform.position.y;
            var along = Quaternion.Euler(0f, node.StateYaw, 0f) * Vector3.forward;
            var aside = Vector3.Cross(Vector3.up, along) * (Random.value < .5f ? -1f : 1f);
            int count = Random.Range(1, ResourceNode.MostCoconuts + 1);
            for (int i = 0; i < count; i++)
            {
                var velocity = along * (height * Random.Range(.35f, .5f) / seconds) + aside * Random.Range(1f, 1.6f);
                GroundItem.Spawn(ResourceType.Coconut, 1, crown, velocity);
                aside = -aside;
            }
        }

        // 바나나 나무에서 E로 딴다(12-28). 멀티에서는 방장이 허락한 뒤 TakeBananas가 불린다.
        private void PickBananas(ResourceNode node)
        {
            if (!node.BananasRipe) return;
            if (ResourceNode.BananaGate != null && !ResourceNode.BananaGate(node)) return;
            node.MarkBananasPicked();
            TakeBananas(node);
        }

        /// <summary>딴 바나나를 나무와 나 사이에 떨어뜨린다.</summary>
        public void TakeBananas(ResourceNode node)
        {
            var toMe = Vector3.ProjectOnPlane(transform.position - node.transform.position, Vector3.up);
            toMe = toMe.sqrMagnitude > .01f ? toMe.normalized : -transform.forward;
            var at = node.transform.position + toMe * (node.InteractRadius + .2f) + Vector3.up * 1.4f;
            for (int i = 0; i < ResourceNode.BananasPerTree; i++)
            {
                var dir = Quaternion.Euler(0f, Random.Range(-50f, 50f), 0f) * toMe;
                GroundItem.Spawn(ResourceType.Banana, 1, at, dir * Random.Range(.4f, 1f) + Vector3.up * Random.Range(.5f, 1.2f));
            }
        }

        // ---------------- 코코넛 깨기(12-21) ----------------
        // 바닥의 코코넛을 도끼·돌칼로 한 번 찍으면 과육 1·껍데기 1이 바닥에 나오고 도구가 1 닳는다.

        private bool CanCrack(GroundItem item) => item != null && item.Type == ResourceType.Coconut && item.Ready && !item.Pending;

        private bool HoldsCracker()
        {
            if (_quickbar == null) _quickbar = GetComponent<Quickbar>();
            return _quickbar != null && _quickbar.TryGetHeld(out var held) && ResourceTypeNames.CracksCoconut(held);
        }

        // 손 닿는 곳의 코코넛 중 가장 정면에 있는 것. 각이 widest보다 크면 고르지 않는다.
        private GroundItem FindAimedNut(float widest)
        {
            Vector3 position = transform.position;
            var forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            GroundItem best = null;
            float bestAngle = widest;
            foreach (var item in GroundItem.All)
            {
                if (item.Type != ResourceType.Coconut || !InReach(item, position)) continue;
                var toward = Vector3.ProjectOnPlane(item.transform.position - position, Vector3.up);
                float angle = toward.sqrMagnitude > .04f ? Vector3.Angle(forward, toward) : 0f;
                if (angle >= bestAngle) continue;
                bestAngle = angle;
                best = item;
            }
            return best;
        }

        private void Crack(GroundItem nut)
        {
            var at = nut.transform.position;
            var look = nut.GetComponentInChildren<Renderer>();
            StrikeChips.Burst(at + Vector3.up * .1f, transform.position - at, look != null ? look.sharedMaterial : null, 5, .04f);
            // 부탁을 먼저 보낸 뒤 닳게 한다: 마지막 한 번에 부서진 도구도 방장이 가방에서 볼 수 있어야 한다.
            if (GroundItem.CrackGate == null || GroundItem.CrackGate(nut))
            {
                nut.SetAmount(nut.Amount - 1);
                TakeCracked(at);
            }
            WearHeld(ItemDurability.ToolStrike);
        }

        /// <summary>깬 코코넛의 과육과 껍데기를 깬 자리(at)에 떨어뜨린다. 멀티에서는 방장이 허락한 뒤에 불린다.</summary>
        public void TakeCracked(Vector3 at)
        {
            GroundItem.Spawn(ResourceType.CoconutFlesh, 1, at + Vector3.up * .3f, Vector3.up * 2f + transform.right * .6f);
            GroundItem.Spawn(ResourceType.CoconutShell, 1, at + Vector3.up * .3f, Vector3.up * 2f - transform.right * .6f);
        }

        // 손에 든 도구를 닳게 한다. 퀵슬롯이 없는 씬에서는 닳지 않는다. 부서졌으면 true.
        private bool WearHeld(float amount)
        {
            if (_quickbar == null || !_quickbar.TryGetHeld(out var held)) return false;
            if (_wear == null) _wear = GetComponent<IHeldWear>();
            return _wear != null && _wear.Wear(held, amount);
        }

        /// <summary>가방의 한 칸을 앞쪽 바닥에 버립니다(amount가 0 이하이면 통째로). 나무·돌이 나올 때처럼 튀어나가 땅에 떨어진 뒤에 줍히고, 버린 나는 OwnDropDelay 뒤부터 자동으로 줍습니다.</summary>
        public void DropSlot(PlayerInventory inventory, int index, int amount = 0)
        {
            var slot = inventory.GetSlot(index);
            if (slot.Empty) return;
            var forward = transform.forward;
            var at = transform.position + forward * .5f + Vector3.up;
            var velocity = forward * 2.2f + Vector3.up * 2;
            // 멀티: 방장에게 허락을 받는다(B6). 방장이 아이템을 만들어 모두에게 보내고, 허락되면 그때 내 가방에서 빠진다.
            int wanted = amount <= 0 || amount >= slot.Count ? slot.Count : amount;
            if (HostAuthority.HostAuthorityClient.RequestDrop(index, wanted, at, velocity, this,
                    (type, count) => ShowMessage(ResourceTypeNames.Korean(type) + " " + count + "개를 버렸어요")))
                return;

            if (amount <= 0 || amount >= slot.Count) slot = inventory.TakeSlot(index);
            else slot.Count = inventory.TakeFrom(index, amount);
            if (slot.Count <= 0) return;
            GroundItem.Spawn(slot.Type, slot.Count, at, velocity, this, durability: slot.Durability);
            ShowMessage(ResourceTypeNames.Korean(slot.Type) + " " + slot.Count + "개를 버렸어요");
        }

        // 다 캔 채집물의 재료를 하나씩 주변 바닥으로 튀어나오게 합니다. 주로 플레이어 쪽으로 떨어집니다.
        private void DropFrom(ResourceNode node)
        {
            int amount = node.Harvest();
            if (amount <= 0) return;
            var center = node.transform.position;
            var toPlayer = transform.position - center;
            toPlayer.y = 0;
            float baseAngle = toPlayer.sqrMagnitude > .01f ? Mathf.Atan2(toPlayer.x, toPlayer.z) * Mathf.Rad2Deg : Random.Range(0f, 360f);
            float height = node.RequiresChop ? 1.2f : .4f;
            int extra = node.Extra.HasValue ? 1 : 0;
            for (int i = 0; i < amount + extra; i++)
            {
                var dir = Quaternion.Euler(0, baseAngle + Random.Range(-70f, 70f), 0) * Vector3.forward;
                var at = center + dir * (node.InteractRadius + .15f) + Vector3.up * height;
                GroundItem.Spawn(i < amount ? node.Type : node.Extra.Value, 1, at, dir * Random.Range(1.2f, 2.4f) + Vector3.up * Random.Range(2f, 3.2f));
            }
        }

        // E로 주울 것 둘: 손 닿는 바닥 재료(그중 가장 정면인 것의 자리로 겨룬다)와 채집물. 둘 중 하나, 또는 다른 기능의 대상이 E를 받는다(InteractArbiter).
        private readonly InteractOffer _groundOffer = new InteractOffer(InteractKind.Pickup), _nodeOffer = new InteractOffer(InteractKind.Pickup);

        // 손 닿는 곳(반경 HandReach, 높이 차 ReachHeight 안)의 땅에 닿은 바닥 재료인지. 캐릭터 정면 쪽만(12-11, 발밑에 붙은 것은 넓게).
        private const float HandReach = 1.4f, ReachHeight = 1.5f;
        private bool InReach(GroundItem item, Vector3 position)
        {
            if (!item.Ready || item.Pending) return false;
            var delta = item.transform.position - position;
            float flat = delta.x * delta.x + delta.z * delta.z;
            return Mathf.Abs(delta.y) <= ReachHeight && flat <= HandReach * HandReach
                && InteractFacing.Faces(position, item.transform.position, Mathf.Sqrt(flat));
        }

        private bool Down => _worker is ICraftWorker crafter && crafter.IsDown;

        // 자동으로 줍지 않고 E로 줍는 것(12-21 사용자): 코코넛은 바닥에 있어야 깰 수 있고, 방금 버린 것은 옆 사람이 먼저 줍게 둔다.
        private bool ByHand(GroundItem item) => item.Type == ResourceType.Coconut || item.BlockedFor(this);

        // 곁에 있는 바닥 재료를 끌어온다. 바라보는 쪽과 상관없고, 나무를 베거나 싸우는 중에도 멈추지 않는다.
        // 멀티에서는 방장이 한 사람에게만 허락하고, 허락이 온 뒤에 날아온다(GroundItem.PickupGate).
        private void AutoPickUp()
        {
            if (Time.time < _nextAutoPickup) return;
            _nextAutoPickup = Time.time + AutoPickupEvery;
            _groundFull = false;
            CountIncoming();
            Vector3 position = transform.position;
            float leave = _pickupRadius + LeaveMargin;
            var items = GroundItem.All;
            for (int i = items.Count - 1; i >= 0; i--)
            {
                var item = items[i];
                if (!item.Ready) continue;
                var delta = item.transform.position - position;
                if (item.BlockedFor(this))
                {
                    if (delta.sqrMagnitude > leave * leave) item.Unblock();
                    // 가방 창에서 여러 개를 버리는 동안 먼저 버린 것이 도로 들어오지 않게, 창을 닫은 때부터 다시 잰다.
                    else if (PlayerFocus.CursorNeeded) item.BlockFor(this);
                    else if (item.BlockedSeconds >= OwnDropDelay) item.Unblock();
                }
                // 연료통을 두 손으로 들고 있으면 줍지 않는다.
                if (PlayerFocus.HandsFull || item.Pending || ByHand(item)) continue;
                // 땅에 닿고 잠깐 지난 뒤부터.
                if (!item.Settled || Mathf.Abs(delta.y) > ReachHeight || delta.x * delta.x + delta.z * delta.z > _pickupRadius * _pickupRadius) continue;
                if (Reserve(item)) item.TryBeginPickup(transform);
                else _groundFull = true;
            }
        }

        private void CountIncoming()
        {
            _incoming.Clear();
            foreach (var item in GroundItem.All)
                if (item.Flying || item.Pending) _incoming[item.Type] = (_incoming.TryGetValue(item.Type, out int n) ? n : 0) + item.Amount;
        }

        // 오는 중인 것까지 합쳐 이 묶음이 통째로 들어가면 자리를 잡아 두고 true.
        // 자리보다 많이 부르면 넘친 것이 가방 앞에서 되튀어 나오고, 다음 순간 또 주우려 해서 끝없이 되풀이된다.
        private bool Reserve(GroundItem item)
        {
            _incoming.TryGetValue(item.Type, out int before);
            _incoming[item.Type] = before + item.Amount;
            if (_inventory is PlayerInventory bag ? bag.FitsAll(_incoming) : _inventory.SpaceFor(item.Type) >= before + item.Amount) return true;
            if (before > 0) _incoming[item.Type] = before;
            else _incoming.Remove(item.Type);
            return false;
        }

        // 안내 문구와 E 판단에 쓸, 손 닿는 곳의 E로 줍는 바닥 재료를 센다.
        private void ScanGround(bool canAct)
        {
            _groundCount = 0;
            _groundMixed = false;
            _groundFits = false;
            _groundFront = null;
            if (!canAct) return;
            Vector3 position = transform.position;
            var pick = new InteractPick();
            foreach (var item in GroundItem.All)
            {
                if (!ByHand(item) || !InReach(item, position)) continue;
                if (_groundCount == 0) _groundType = item.Type;
                else if (item.Type != _groundType) _groundMixed = true;
                if (_inventory.SpaceFor(item.Type) >= item.Amount)
                {
                    _groundFits = true;
                    if (pick.Take(item.transform.position, InteractFacing.DistanceTo(item.transform.position))) _groundFront = item;
                }
                _groundCount++;
            }
        }

        // E: 손 닿는 곳의 E로 줍는 바닥 재료를 한 번에 집는다. 줍는 동작을 하고, 손이 바닥에 닿는 순간 날아오기 시작한다.
        // 통째로 들어가지 않는 묶음은 바닥에 둔다(칸이 비면 다시 E).
        private void PickUpGround()
        {
            if (!_groundFits)
            {
                ShowMessage("가방이 가득 찼어요");
                return;
            }
            Vector3 position = transform.position;
            GroundItem closest = null;
            float best = float.MaxValue;
            CountIncoming();
            foreach (var item in GroundItem.All)
            {
                if (!ByHand(item) || !InReach(item, position) || !Reserve(item)) continue;
                _pickingItems.Add(item);
                float distance = (item.transform.position - position).sqrMagnitude;
                if (distance >= best) continue;
                best = distance;
                closest = item;
            }
            if (closest == null) return;
            _pickupAt = Time.time + _worker.PlayPickup(closest.transform.position) * _pickupMoment;
        }

        // 가방 쪽으로 날아와 도착한 바닥 재료를 가방에 넣습니다. 날아오는 사이 가방이 찼으면 남은 것을 발밑에 다시 떨어뜨립니다.
        private void CollectArrived()
        {
            var items = GroundItem.All;
            Vector3 position = transform.position;
            for (int i = items.Count - 1; i >= 0; i--)
            {
                var item = items[i];
                if (!item.Arrived) continue;
                int added = _inventory.Add(item.Type, item.Amount, item.Durability);
                if (added > 0) NoteGain(item.Type, added);
                if (added < item.Amount)
                    GroundItem.Spawn(item.Type, item.Amount - added, position + Vector3.up, Vector3.up * 2, durability: item.Durability);
                Destroy(item.gameObject);
            }
        }

        private void NoteGain(ResourceType type, int amount)
        {
            if (Time.unscaledTime >= _messageUntil || type != _gainType) _gainAmount = 0;
            _gainType = type;
            _gainAmount += amount;
            // 이어서 얻으면 "돌 +1" 줄을 "돌 +2"로 바꾼다.
            ShowMessage(ResourceTypeNames.Korean(type) + " +" + _gainAmount, "gather-gain");
        }

        private static ResourceType ToolFor(ResourceNode node) => node.Type == ResourceType.Wood ? ResourceType.StoneAxe : ResourceType.StonePickaxe;

        // 벨 수 있는지: 알맞은 도구를 들었거나, 작은 나무를 맨손으로(12-18 사용자).
        private bool HasTool(ResourceNode node) => HoldsTool(node) || node.SmallTree && BareHanded();

        // 아무것도 들지 않았는지(퀵슬롯이 없는 씬은 늘 맨손으로 본다).
        private bool BareHanded()
        {
            if (_quickbar == null) _quickbar = GetComponent<Quickbar>();
            return _quickbar == null || !_quickbar.TryGetHeld(out _);
        }

        // 퀵슬롯이 있으면 그 도구를 손에 들어야 하고, 없는 씬(예전 Player)에서는 가방에 있으면 된다.
        private bool HoldsTool(ResourceNode node)
        {
            var tool = ToolFor(node);
            if (_quickbar == null) _quickbar = GetComponent<Quickbar>();
            if (_quickbar == null)
                return _inventory.Get(tool) > 0 || (node.Type == ResourceType.Wood && _inventory.Get(ResourceType.EmergencyAxe) > 0);
            return _quickbar.TryGetHeld(out var held)
                && (node.Type == ResourceType.Wood ? ResourceTypeNames.IsAxe(held) : held == tool);
        }

        // 맨손이거나 도구를 들고 있음(좌클릭이 채집 몫인지).
        private bool HandsFreeOrTool()
        {
            if (_quickbar == null) _quickbar = GetComponent<Quickbar>();
            return _quickbar == null || !_quickbar.TryGetHeld(out var held) || Quickbar.UsedByOthers(held);
        }

        // "돌도끼를 들어야 …"(12-22: 몇 번 키인지는 퀵슬롯에 보여서 뺌) / "돌도끼를 퀵슬롯에 넣어 들어야 …" / "돌도끼가 있어야 …"
        private string NeedTool(ResourceNode node)
        {
            var tool = node.Type == ResourceType.Wood && _inventory.Get(ResourceType.EmergencyAxe) > 0
                ? ResourceType.EmergencyAxe : ToolFor(node);
            if (_inventory.Get(tool) > 0 && _quickbar != null)
            {
                for (int i = 0; i < Quickbar.Count; i++)
                    if (_quickbar.SlotType(i) == tool) return ResourceTypeNames.Korean(tool) + "를 들어야 " + ChopVerb(node) + "를 할 수 있어요";
                return ResourceTypeNames.Korean(tool) + "를 퀵슬롯으로 옮겨 들어야 " + ChopVerb(node) + "를 할 수 있어요 (Tab 가방에서 드래그)";
            }
            return ResourceTypeNames.Korean(tool) + "가 있어야 " + ChopVerb(node) + "를 할 수 있어요 (맨손 제작)";
        }
        private static string ChopVerb(ResourceNode node) => node.Felled ? "통나무 자르기" : node.Type == ResourceType.Wood ? "나무 베기" : "바위 캐기";

        private void StopChop()
        {
            _chopping = null;
            _cracking = null;
            _worker.StopChop();
        }

        // 캐릭터 정면에 있는 벨 나무·캘 바위(12-11). 카메라(화면 가운데) 기준이면 몸이 뒤돌아 있어도 카메라가 가리키는 나무가 잡혀서 바꿨다.
        // 콜라이더 겉면(ChopTarget)까지 수평 거리가 _chopReach 안이고, 몸이 보는 쪽 ChopFacingAngle 안(아주 붙어 있으면 ChopTouchAngle)인 것 중 각이 가장 작은 것.
        private const float ChopFacingAngle = 50f, ChopTouchAngle = 80f, ChopTouchDistance = .8f;

        // 찍을 자리. 누운 통나무는 길어서 발에서 가장 가까운 점이 몸 옆이나 뒤일 수 있으므로,
        // 몸 앞 LogProbe(m) 지점에서 가장 가까운 줄기 위 점을 쓴다(바라보는 쪽의 통나무를 찍게, 12-15 사용자).
        private const float LogProbe = .8f;

        private Vector3 TargetOf(ResourceNode node)
        {
            var forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            // 바위는 몸이 바라보는 면을 먼저 찾는다(넓은 바위의 끝 쪽에 서면 가운데는 옆으로 멀다).
            if (node.IsRock && node.RockSurface(transform.position, forward, _chopReach, out var side)) return side;
            if (!node.Felled) return node.ChopTarget(transform.position);
            return node.ChopTarget(transform.position + forward * LogProbe);
        }

        private ResourceNode FindAimedChop(out float bestAngle)
        {
            Vector3 position = transform.position;
            var forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            ResourceNode.Near(position, _chopReach, _nearbyNodes);
            ResourceNode best = null;
            bestAngle = float.MaxValue;
            foreach (var node in _nearbyNodes)
            {
                if (!node.Workable) continue;
                var delta = TargetOf(node) - position;
                if (Mathf.Abs(delta.y) > 3f) continue;
                delta.y = 0f;
                float distance = delta.magnitude;
                if (distance > _chopReach) continue;
                // 겉면 점이 몸과 거의 겹치면 방향이 흔들리므로 가운데 쪽으로 잰다.
                // 누운 통나무는 밑동(채집물 자리)이 옆으로 멀리 있으므로, 바로 앞·위에 걸쳐 있으면 정면으로 본다.
                var toward = distance > .2f ? delta : node.Felled ? forward : Vector3.ProjectOnPlane(node.transform.position - position, Vector3.up);
                float angle = forward.sqrMagnitude > 1e-6f && toward.sqrMagnitude > 1e-6f ? Vector3.Angle(forward, toward) : 0f;
                if (angle > (distance <= ChopTouchDistance ? ChopTouchAngle : ChopFacingAngle) || angle >= bestAngle) continue;
                bestAngle = angle;
                best = node;
            }
            return best;
        }

        // E로 줍는 채집물(돌무더기·풀 등) 중 E가 향하는 것(InteractPick). 베고 캐는 것은 FindAimedChop이 고른다.
        private ResourceNode FindNearby()
        {
            ResourceNode closest = null;
            var pick = new InteractPick();
            Vector3 position = transform.position;
            // 섬 전체가 아니라 근처 격자 칸의 채집물만 본다(프로파일러: 전체를 훑을 때 매 프레임 1~1.5ms).
            ResourceNode.Near(position, _range, _nearbyNodes);
            foreach (var node in _nearbyNodes)
            {
                if (node.RequiresChop && !node.BananasRipe || !node.Available || Mathf.Abs(node.transform.position.y - position.y) > ReachHeight) continue;
                float distance = node.DistanceTo(position);
                if (distance > _range || !InteractFacing.Faces(position, node.transform.position, distance)) continue;
                if (pick.Take(node.transform.position, distance)) closest = node;
            }
            return closest;
        }

        // 12-21: 채집 알림도 생존·건설 알림과 같은 자리·모양(Shared GameNotice).
        private void ShowMessage(string message, string key = null)
        {
            ProjectCE.Shared.UI.GameNotice.Post(message, ProjectCE.Shared.UI.GameNotice.Seconds, key);
            _messageUntil = Time.unscaledTime + 1.5f;
        }

        // 모든 Update가 끝난 뒤 다음 프레임에 쓸 판단을 적는다: 사냥 쪽 휘두르기가 채집과 같은 대상을 보고 정하게.
        // 아웃라인은 들고 있는 도구로 벨 수 있는 가리킨 나무·바위가 먼저, 없으면 E로 주울 채집물. 베는 중·줍는 중에는 뗀다.
        private void LateUpdate()
        {
            bool aimedWithTool = _aimed != null && _aimed.Workable && HasTool(_aimed);
            PlayerFocus.ChopTargeted = _chopping != null || _cracking != null || _press.Pending || aimedWithTool || _aimedNut != null;
            bool busy = _chopping != null || _cracking != null || _pickingUp != null || _pickingItems.Count > 0;
            // E 몫(줍기)은 E 대상으로 골라졌을 때만 테두리를 그린다.
            bool ground = !busy && _groundCount > 0 && _groundOffer.Wins;
            // 좌클릭 몫(가리킨 나무·바위)이 먼저, 없으면 E로 주울 채집물.
            var target = busy ? null : aimedWithTool ? _aimed : _nearby != null && _nearby.Available && _nodeOffer.Wins ? _nearby : null;
            // 가리키는 동안 다른 사람이 찍어 모양이 바뀌면 테두리를 새 모양으로 다시 만든다.
            int shape = target != null ? target.ShapeVersion : 0;
            if (shape != _outlineShape) _outline.Clear();
            _outlineShape = shape;
            // 코코넛은 E로 주울 바닥 재료 테두리에 이미 들어 있다. 가방이 차서 그 테두리가 없을 때만 따로 그린다.
            _outline.Set(target != null ? target.gameObject : !busy && !ground && _aimedNut != null ? _aimedNut.gameObject : null);
            OutlineGround(ground);
        }

        // E 한 번에 주울 바닥 재료(손 닿는 곳, 가방에 들어갈 것)마다 테두리(12-11). 너무 많으면 가까운 것부터 GroundOutlineMax개.
        private const int GroundOutlineMax = 8;
        private readonly List<OutlineMarker> _groundOutlines = new List<OutlineMarker>();

        private void OutlineGround(bool show)
        {
            int used = 0;
            if (show)
            {
                Vector3 position = transform.position;
                foreach (var item in GroundItem.All)
                {
                    if (used >= GroundOutlineMax) break;
                    if (item == null || !ByHand(item) || !InReach(item, position) || _inventory.SpaceFor(item.Type) < item.Amount) continue;
                    if (used == _groundOutlines.Count) _groundOutlines.Add(new OutlineMarker());
                    _groundOutlines[used++].Set(item.gameObject);
                }
            }
            for (int i = used; i < _groundOutlines.Count; i++) _groundOutlines[i].Clear();
            GlowGround(show);
        }

        // 가까이 가면 바닥 아이템 테두리가 은은하게 빛난다(GDD 8-1). E로 주울 것의 또렷한 흰 테두리와 겹치지 않게 그것은 뺀다.
        // 켜지는 거리(m)는 자동 줍기(2m)보다 멀어야 줍기 전에 보인다. 굵기는 흰 테두리(OutlineMaterials.Width)보다 가늘게(12-29 요청서 D4).
        private const float GlowReach = 3f, GlowWidth = 3f;
        private static readonly Color GlowColor = new Color(1f, 238f / 255f, 195f / 255f, .38f);
        private readonly List<OutlineMarker> _glows = new List<OutlineMarker>();
        private readonly List<GroundItem> _glowing = new List<GroundItem>();

        private void GlowGround(bool handShown)
        {
            Vector3 position = transform.position;
            // 이미 빛나는 것은 자리를 지켜, 하나가 사라질 때 나머지 테두리를 모두 다시 만들지 않게 한다.
            for (int i = 0; i < _glowing.Count; i++)
                if (_glowing[i] != null && !Glows(_glowing[i], position, handShown)) _glowing[i] = null;
            foreach (var item in GroundItem.All)
            {
                if (item == null || _glowing.Contains(item) || !Glows(item, position, handShown)) continue;
                int slot = _glowing.FindIndex(g => g == null);
                if (slot >= 0) _glowing[slot] = item;
                else if (_glowing.Count < GroundOutlineMax) _glowing.Add(item);
                else break;
            }
            for (int i = 0; i < _glowing.Count; i++)
            {
                if (i == _glows.Count) _glows.Add(new OutlineMarker());
                _glows[i].Set(_glowing[i] != null ? _glowing[i].gameObject : null);
                if (_glowing[i] != null) _glows[i].Tint(GlowColor, GlowWidth);
            }
        }

        private bool Glows(GroundItem item, Vector3 position, bool handShown) =>
            item.Ready && (item.transform.position - position).sqrMagnitude <= GlowReach * GlowReach
            && !(handShown && ByHand(item) && InReach(item, position))
            && (_aimedNut == null || _aimedNut != item);

        private void OnEnable() => GroundDrops.Handler = DropForOthers;

        // 다른 기능(덤불 가지 꺾기)이 부탁한 재료를 바닥에 떨어뜨린다.
        private static void DropForOthers(ResourceType type, Vector3 at, Vector3 velocity) => GroundItem.Spawn(type, 1, at, velocity);

        private void OnDisable()
        {
            GroundDrops.Handler = null;
            _outline.Clear();
            foreach (var marker in _groundOutlines) marker.Clear();
            foreach (var marker in _glows) marker.Clear();
            _glowing.Clear();
            _press.Cancel();
            if (_chopping != null || !ReferenceEquals(_cracking, null)) StopChop();
            PlayerFocus.ChopTargeted = false;
            _pickingUp = null;
            _pickingItems.Clear();
            _aimed = null;
            _aimedNut = null;
        }
    }
}
