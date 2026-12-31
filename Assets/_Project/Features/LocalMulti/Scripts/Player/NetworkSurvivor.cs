using Mirror;
using ProjectCE.Core;
using ProjectCE.Features.Hunting;
using ProjectCE.Features.Inventory;
using ProjectCE.Features.Survival;
using UnityEngine;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 접속한 사람마다 하나씩 생기는 네트워크 아바타(플레이어 프리팹).
    ///
    /// 왜 생존자(Survivor) 자체를 네트워크 오브젝트로 만들지 않았나:
    /// 생존자는 IslandField·인벤토리·생존 등 여러 기능이 붙은 싱글 구성이라, 지금 바꾸면 다른 담당 기능이 모두 흔들린다.
    /// 1단계에서는 각 PC가 자기 생존자를 싱글처럼 그대로 조작하고, 이 아바타가 그 위치·방향을 따라가서 다른 사람에게 보낸다.
    /// - 내 아바타(isLocalPlayer): 보이지 않음. 매 프레임 내 생존자 위치를 복사 → NetworkTransform(클라이언트 권한)이 보냄.
    ///   하고 있는 동작(앉기·잠·수영·치료·손질·작업·기절, 걸음 종류)과 출혈 여부도 바뀔 때만 방장에게 보낸다.
    /// - 남의 아바타: 생존자 모델(SurvivorBody)을 만들고, 움직인 거리로 걷기·달리기를, 받은 동작으로 활동 클립을 튼다(SurvivorMotion).
    ///   출혈 중이면 내 화면에서도 그 발밑에 핏자국을 떨어뜨린다(방울 위치는 PC마다 조금씩 다르지만 자국이 남는 모습은 같다).
    /// - 손에 든 것(12-08): 활(등에 메기·꺼내기·겨누는 방향), 돌 창(낚시 겨누는 곳·찌르기·잡은 물고기), 횃불을 보내고,
    ///   남의 아바타는 SurvivorGear로 같은 모양을 그린다. 쏜 화살은 방장을 거쳐 다른 사람 화면에 보이기만 하는 화살로 날아간다.
    /// 섬 상태(시계·채집·건축·모닥불)는 LocalWorldSync·LocalBuildSync가 맞춘다.
    /// 기절하면 _down을 켜서 다른 사람 화면에서는 아바타가 쓰러진 자세로 보인다(동료 업기·소생은 NetworkSurvivor.Rescue).
    ///
    /// 그 밖의 모습(12-08): 손에 든 아이템과 퀵슬롯 도구(HeldItemView), 허리에 맨 토끼·쥐(SurvivorGear),
    /// 시설 설치 중 윤곽(FacilityInstallView)도 바뀔 때만 보내고 남의 아바타에 같은 모습으로 그린다.
    /// </summary>
    [RequireComponent(typeof(NetworkIdentity))]
    public sealed partial class NetworkSurvivor : NetworkBehaviour
    {
        [SerializeField] private Font _font;
        [Tooltip("닉네임이 보이는 최대 거리(m).")]
        [SerializeField, Min(1f)] private float _nameDistance = 45f;

        // IslandField의 걷기·달리기 속도. 남의 아바타가 걷는지 달리는지를 받은 이동 속도로 가른다.
        private const float WalkSpeed = 2.6f, RunSpeed = 5.6f;
        private const float NameHeight = 2.15f;
        // 쪼그린 정도(0~1)를 이만큼 잘게 나눠 보낸다(조금 바뀔 때마다 보내지 않도록).
        private const int CrouchSteps = 20;
        // 겨누는 방향은 바뀔 때마다가 아니라 이 간격(초)으로 보낸다. 받는 쪽은 SurvivorGear가 부드럽게 따라간다.
        private const float AimInterval = .1f, AimDegrees = 1f;
        // _gearBits 비트: 활이 보임, 활을 꺼냄, 활 겨눔, 창 겨눔, 창에 물고기, 찌가 물 위, 입질, 낚싯줄에 물고기.
        private const byte BowShownBit = 1, BowOutBit = 2, AimingBit = 4, SpearAimingBit = 8, SpearCaughtBit = 16,
            RodLineBit = 32, RodBiteBit = 64, RodHookedBit = 128;

        [SyncVar] private string _nickname = "";
        [SyncVar] private int _slot;
        [SyncVar] private byte _color;
        [SyncVar] private bool _down;
        // 하는 동작(SurvivorMotion.Activity), 걸음 종류(SurvivorMotion.Style), 쪼그린 정도(0~CrouchSteps), 출혈 중인지.
        [SyncVar] private byte _activity;
        [SyncVar] private byte _mood;
        [SyncVar] private byte _crouch;
        [SyncVar] private bool _bleeding;
        // 손에 든 것(SurvivorGear.Hand), 활·창 상태 비트(GearBits), 창으로 휘두른 횟수.
        [SyncVar] private byte _held;
        [SyncVar] private byte _gearBits;
        [SyncVar] private int _swings;
        // 겨누는 방향(피치, 요)과 창으로 겨누는 물속 지점. 겨누는 동안만 AimInterval마다 보낸다.
        [SyncVar] private Vector2 _aim;
        [SyncVar] private Vector3 _spearTarget;
        // 공격·작업하며 상체를 시선 쪽으로 기울인 각도(숙임, 오른쪽, 도). 한도가 40도라 1바이트씩이면 된다.
        [SyncVar] private sbyte _leanPitch;
        [SyncVar] private sbyte _leanYaw;
        // 퀵슬롯에서 든 아이템(ResourceType 번호, -1 맨손)과 퀵슬롯 도구(종류 비트): HeldItemView가 손·등·허리에 그린다.
        [SyncVar] private short _heldItem = -1;
        [SyncVar] private ulong _stow;
        // 손에 보이는 것. 배낭의 도구를 넣고 꺼내는 동안은 _heldItem보다 늦게, 손이 등에 닿을 때 바뀐다.
        [SyncVar] private short _shownItem = -1;
        [SyncVar(hook = nameof(TravelWearChanged))] private byte _travelWear;
        private SurvivorOutfit _travelOutfit;

        private void TravelWearChanged(byte before, byte after) => _travelOutfit?.Show(new TravelWear(after));

        [Server]
        private void RefreshTravelWear()
        {
            if (connectionToClient != null && HostAuthority.HostPlayers.TryGet(connectionToClient.connectionId, out var player))
                _travelWear = PlayerEquipment.TravelGearFromSnapshot(player.Worn).Mask;
        }

        // 방장: 참가자가 보낸 손에 든 것·메는 것. 사본 가방에 있는 것만 SyncVar로 퍼뜨리고,
        // 가방 보고가 조금 늦게 와도 저절로 맞도록 가끔 다시 맞춘다.
        private const float ItemRecheckInterval = .5f;
        private short _askedHeldItem = -1;
        private short _askedShownItem = -1;
        private ulong _askedStow;
        private byte _askedHand, _askedBits;
        private float _itemRecheckAt;
        // 허리에 맨 토끼·쥐 수.
        [SyncVar] private byte _hares;
        [SyncVar] private byte _rats;
        // 시설 설치 중(FacilityKind 번호, 0이면 안 함)과 그 자리·방향·걸리는 시간.
        [SyncVar] private byte _installKind;
        [SyncVar] private Vector3 _installSpot;
        [SyncVar] private Quaternion _installRotation;
        [SyncVar] private float _installSeconds;

        public string Nickname => _nickname;
        public int Slot => _slot;
        /// <summary>머리 위 닉네임과 말풍선 이름표의 색. 방장이 겹치지 않게 정한다.</summary>
        public Color NameColor => PlayerColors.Get(_color);
        /// <summary>기절해 쓰러져 있는지(방장 화면의 멧돼지가 노리지 않음).</summary>
        public bool Down => _down;

        /// <summary>바닥에 앉아 쉬는 중인지(Z 휴식, 앉아서 낚시 포함). 방장이 모닥불에 함께 앉은 사람끼리 지도를 합칠 때 쓴다.</summary>
        public bool Sitting => !_down && _activity == (byte)SurvivorMotion.Activity.Sit;

        /// <summary>헤엄치는 중인지. 방장 화면의 상어가 바다에 있는 사람을 쫓을 때 쓴다(12-17).</summary>
        public bool Swimming => !_down && _activity == (byte)SurvivorMotion.Activity.Swim;

        /// <summary>지금 섬에 있는 모든 아바타(내 것 포함). 방장이 동물에게 참가자 위치를 알려 줄 때 쓴다.</summary>
        public static readonly System.Collections.Generic.List<NetworkSurvivor> All = new System.Collections.Generic.List<NetworkSurvivor>();

        private SurvivorMotion _motion;
        private BloodTrail _blood;
        [SyncVar] private long _deckId;
        [SyncVar] private Vector3 _deckPoint;
        [SyncVar] private float _deckYaw;
        private long _sentDeckId;
        private Vector3 _sentDeckPoint;
        private float _sentDeckYaw, _nextDeckReport;
        private FieldRaft _remoteDeck;
        private Vector3 _shownDeckPoint;
        private float _shownDeckYaw;
        private FieldRaft _lastMotionDeck;
        private IslandField _field;
        private bool _sentDown;
#if UNITY_EDITOR
        private int _sentDebugTravel, _sentDebugVitals;
        private float _nextDebugVitals;
#endif
        private byte _sentActivity, _sentMood, _sentCrouch;
        private bool _sentBleeding;
        private SurvivorGear _gear;
        private byte _sentHeld, _sentGearBits;
        private int _sentSwings;
        private Vector2 _sentAim;
        private sbyte _sentLeanPitch, _sentLeanYaw;
        private float _nextLean;
        private Vector3 _sentSpearTarget;
        private float _nextAim;
        private IslandField _shotSource;
        private Vector3 _lastPosition;
        private float _speed, _blend, _runBlend, _riseSpeed;
        private GUIStyle _nameStyle, _shadowStyle;

        // 내 아바타: 보낸 값과 내 생존자 쪽 컴포넌트.
        private Quickbar _quickbar;
        private PlayerInventory _inventory;
        private FacilityPlacement _placement;
        private short _sentHeldItem = -1;
        private ulong _sentStow;
        private byte _sentHares, _sentRats, _sentInstall;

        // 남의 아바타: 손에 든 아이템·퀵슬롯 도구 모습과 설치 중 모습.
        private HeldItemView _heldView, _myView;
        private short _sentShownItem = -1;
        private readonly ToolSwap _toolSwap = new ToolSwap();
        private SurvivorPack _pack;
        private FacilityInstallView _installView;
        private byte _shownInstall;
        private float _installElapsed;

        public override void OnStartServer()
        {
            if (connectionToClient != null && connectionToClient.authenticationData is LocalPlayerInfo info)
            {
                _nickname = info.Nickname;
                _slot = info.Slot;
                _color = (byte)info.Color;
            }
            name = "NetworkSurvivor [" + _nickname + "]";
        }

        public override void OnStartClient()
        {
            if (!All.Contains(this)) All.Add(this);
            if (!isLocalPlayer) BuildModel();
            // 지도에 동료로 보이게(NetworkSurvivor.Party).
            if (!isLocalPlayer) PartyMembers.Add(this);
            StartChat();
            _lastPosition = transform.position;
        }

        public override void OnStartLocalPlayer()
        {
            // 내 아바타는 그리지 않는다. 화면에는 내 생존자가 이미 있다.
            FollowLocalSurvivor();
        }

        private void LateUpdate()
        {
            if (isLocalPlayer)
            {
                FollowLocalSurvivor();
                ReportDown();
                ReportReviveAsked();
#if UNITY_EDITOR
                ReportDebugTravel();
                ReportDebugVitals();
#endif
                ReportMotion();
                ReportDeck();
                ReportGear();
                ReportItems();
                WatchShots();
                ReportInstall();
                ReportRescue();
                ReportSight();
                if (isServer)
                {
                    WatchBase();
                    RefreshTravelWear();
                }
                return;
            }
            if (isServer) WatchBase();
            if (isServer && Time.unscaledTime >= _itemRecheckAt)
            {
                _itemRecheckAt = Time.unscaledTime + ItemRecheckInterval;
                ApplyAskedItems();
                RefreshTravelWear();
            }
            ResolveDeck(Time.deltaTime);
            Animate(Time.deltaTime);
            PlaceModel(Time.deltaTime);
            TickRagdoll(Time.deltaTime);
            Bleed(Time.deltaTime);
            ShowInstall(Time.deltaTime);
        }

        private void ReportDeck()
        {
            var deck = Field?.PlayerDeck;
            long id = deck != null ? deck.NetId : 0;
            var point = id != 0 ? deck.transform.InverseTransformPoint(transform.position) : Vector3.zero;
            float yaw = id != 0 ? Mathf.DeltaAngle(deck.transform.eulerAngles.y, transform.eulerAngles.y) : 0f;
            if (id == _sentDeckId && (id == 0 || Time.unscaledTime < _nextDeckReport ||
                (point - _sentDeckPoint).sqrMagnitude < .0004f && Mathf.Abs(Mathf.DeltaAngle(_sentDeckYaw, yaw)) < 2f)) return;
            _sentDeckId = id;
            _sentDeckPoint = point;
            _sentDeckYaw = yaw;
            _nextDeckReport = Time.unscaledTime + .05f;
            CmdSetDeck(id, point, yaw);
        }

        [Command]
        private void CmdSetDeck(long id, Vector3 point, float yaw)
        {
            _deckId = id != 0 && FieldRaft.IsDeckPoint(point) && Finite(new Vector3(yaw, 0f, 0f)) ? id : 0;
            _deckPoint = _deckId != 0 ? point : Vector3.zero;
            _deckYaw = _deckId != 0 ? yaw : 0f;
        }

        private void ResolveDeck(float dt)
        {
            var previous = _remoteDeck;
            if (_remoteDeck == null || !_remoteDeck.isActiveAndEnabled || _remoteDeck.NetId != _deckId)
            {
                _remoteDeck = null;
                if (_deckId != 0)
                    foreach (var raft in FieldRaft.All)
                    {
                        if (raft.NetId != _deckId) continue;
                        _remoteDeck = raft;
                        break;
                    }
            }
            if (_remoteDeck == null) return;
            float blend = previous == _remoteDeck ? 1f - Mathf.Exp(-20f * dt) : 1f;
            _shownDeckPoint = Vector3.Lerp(_shownDeckPoint, _deckPoint, blend);
            _shownDeckYaw = Mathf.LerpAngle(_shownDeckYaw, _deckYaw, blend);
        }

        private void FollowLocalSurvivor()
        {
            var survivor = LocalIslandBootstrap.LocalSurvivor;
            if (survivor == null) return;
            transform.SetPositionAndRotation(survivor.position, survivor.rotation);
        }

        private IslandField Field
        {
            get
            {
                if (_field == null) _field = FindFirstObjectByType<IslandField>();
                return _field;
            }
        }

        // 내 생존자가 기절했는지 바뀔 때만 방장에게 알린다.
        private void ReportDown()
        {
            bool down = Field != null && Field.Fainted;
            if (down == _sentDown) return;
            _sentDown = down;
            CmdSetDown(down);
        }

        [Command]
        private void CmdSetDown(bool down)
        {
            // 깨어나면 거점으로 옮겨진다. 방장이 믿는 위치(B1)가 그 순간이동을 바로 따르게 한다.
            if (_down && !down) HostAuthority.HostAuthorityServer.NoteWoke(connectionToClient);
            if (_down == down) return;
            _down = down;
            RescueDownChanged();
        }

#if UNITY_EDITOR
        // 테스트 이동(구조물 이동 창)으로 옮겨졌으면 방장에게 알린다.
        // 그러지 않으면 방장이 믿는 위치가 초당 9m씩 따라오는 동안 연료통 내려놓기·채집·놓기가 모두 거절된다.
        private void ReportDebugTravel()
        {
            var field = Field;
            if (field == null || field.DebugTravelCount == _sentDebugTravel) return;
            _sentDebugTravel = field.DebugTravelCount;
            CmdDebugTravel();
        }

        // 테스트 창으로 상태 이상·포만감·수분을 바꿨으면 방장에게 알린다. 막대를 끄는 동안 매 프레임 보내지 않게 간격을 둔다.
        private void ReportDebugVitals()
        {
            var field = Field;
            if (field == null || field.DebugVitalsCount == _sentDebugVitals || Time.unscaledTime < _nextDebugVitals) return;
            _nextDebugVitals = Time.unscaledTime + .5f;
            _sentDebugVitals = field.DebugVitalsCount;
            CmdDebugVitals();
        }
#endif

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // 출시 빌드에는 넣지 않는다. 있으면 아무 참가자나 이걸 보내 거리 판정을 넘을 수 있다.
        [Command]
        private void CmdDebugTravel() => HostAuthority.HostAuthorityServer.NoteDebugTravel(connectionToClient);

        [Command]
        private void CmdDebugVitals() => HostAuthority.HostAuthorityServer.NoteDebugVitals(connectionToClient);
#endif

        // 내 생존자의 동작·걸음 종류·쪼그린 정도·출혈이 바뀔 때만 방장에게 알린다(방장이 SyncVar로 모두에게 퍼뜨림).
        private void ReportMotion()
        {
            var field = Field;
            if (field == null) return;
            byte activity = (byte)field.MotionState;
            byte mood = (byte)field.MotionMoodState;
            byte crouch = (byte)Mathf.RoundToInt(Mathf.Clamp01(field.MotionCrouch) * CrouchSteps);
            bool bleeding = field.DrippingBlood;
            if (activity == _sentActivity && mood == _sentMood && crouch == _sentCrouch && bleeding == _sentBleeding) return;
            _sentActivity = activity;
            _sentMood = mood;
            _sentCrouch = crouch;
            _sentBleeding = bleeding;
            CmdSetMotion(activity, mood, crouch, bleeding);
        }

        [Command]
        private void CmdSetMotion(byte activity, byte mood, byte crouch, bool bleeding)
        {
            _activity = activity;
            _mood = mood;
            _crouch = crouch;
            _bleeding = bleeding;
        }

        // 손에 든 것·활·창 상태가 바뀌면 바로, 겨누는 방향은 겨누는 동안 AimInterval마다 방장에게 알린다.
        private void ReportGear()
        {
            var field = Field;
            if (field == null) return;
            var gear = field.GearState;
            byte hares = (byte)Mathf.Clamp(gear.Hares, 0, 255), rats = (byte)Mathf.Clamp(gear.Rats, 0, 255);
            if (hares != _sentHares || rats != _sentRats)
            {
                _sentHares = hares;
                _sentRats = rats;
                CmdSetBelt(hares, rats);
            }
            byte held = (byte)gear.Held;
            byte bits = (byte)((gear.BowShown ? BowShownBit : 0) | (gear.BowOut ? BowOutBit : 0) | (gear.Aiming ? AimingBit : 0)
                | (gear.SpearAiming ? SpearAimingBit : 0) | (gear.SpearCaught ? SpearCaughtBit : 0)
                | (gear.RodLine ? RodLineBit : 0) | (gear.RodBite ? RodBiteBit : 0) | (gear.RodHooked ? RodHookedBit : 0));
            if (held != _sentHeld || bits != _sentGearBits || gear.Swings != _sentSwings)
            {
                _sentHeld = held;
                _sentGearBits = bits;
                _sentSwings = gear.Swings;
                CmdSetGear(held, bits, gear.Swings);
            }
            ReportLean(gear.Lean);
            // 창 낚시는 겨누기가 끝난 뒤(던지기·거두기)에도 그 지점이 필요하므로 창을 든 동안은 계속 맞춘다(낚시대는 찌 자리).
            bool aimingNow = gear.Aiming || gear.Held == SurvivorGear.Hand.Spear || gear.Held == SurvivorGear.Hand.Rod;
            if (!aimingNow || Time.time < _nextAim) return;
            var aim = new Vector2(gear.AimPitch, gear.AimYaw);
            if (Mathf.Abs(Mathf.DeltaAngle(aim.x, _sentAim.x)) < AimDegrees && Mathf.Abs(Mathf.DeltaAngle(aim.y, _sentAim.y)) < AimDegrees
                && (gear.SpearTarget - _sentSpearTarget).sqrMagnitude < .01f) return;
            _nextAim = Time.time + AimInterval;
            _sentAim = aim;
            _sentSpearTarget = gear.SpearTarget;
            CmdSetAim(aim, gear.SpearTarget);
        }

        // 상체를 기울인 각도. 시작할 때와 끝날 때(0)는 바로, 그 사이에는 AimInterval마다 보낸다.
        private void ReportLean(Vector2 lean)
        {
            sbyte pitch = (sbyte)Mathf.Clamp(Mathf.RoundToInt(lean.x), -90, 90), yaw = (sbyte)Mathf.Clamp(Mathf.RoundToInt(lean.y), -90, 90);
            if (pitch == _sentLeanPitch && yaw == _sentLeanYaw) return;
            bool edge = pitch == 0 && yaw == 0 || _sentLeanPitch == 0 && _sentLeanYaw == 0;
            if (!edge && Time.time < _nextLean) return;
            _nextLean = Time.time + AimInterval;
            _sentLeanPitch = pitch;
            _sentLeanYaw = yaw;
            CmdSetLean(pitch, yaw);
        }

        // 참가자가 보는 화면. 방장이 그 안에서 동물을 만들거나 치우지 않게(12-28) 방장에게만 알린다. 많이 바뀌었을 때만 SightInterval마다.
        private const float SightInterval = .25f, SightDegrees = 3f, SightMove = .5f, SightReach = 30f;
        private Vector3 _sightOffset, _sentSightOffset;
        private Vector2 _sightAngles, _sentSightAngles, _sightSpan, _sentSightSpan;
        private float _nextSight;

        /// <summary>방장: 이 사람 카메라 자리·방향과 화면 절반의 가로·세로 탄젠트(아직 못 받았으면 0).</summary>
        public Vector3 SightEye => transform.position + _sightOffset;
        public Quaternion SightLook => Quaternion.Euler(_sightAngles.x, _sightAngles.y, 0f);
        public Vector2 SightSpan => _sightSpan;

        private void ReportSight()
        {
            if (isServer || Time.unscaledTime < _nextSight) return;
            var cam = Camera.main;
            if (cam == null) return;
            var turn = cam.transform.eulerAngles;
            var angles = new Vector2(turn.x, turn.y);
            var offset = cam.transform.position - transform.position;
            float tall = Mathf.Tan(cam.fieldOfView * .5f * Mathf.Deg2Rad);
            var span = new Vector2(tall * cam.aspect, tall);
            if (Mathf.Abs(Mathf.DeltaAngle(angles.x, _sentSightAngles.x)) < SightDegrees && Mathf.Abs(Mathf.DeltaAngle(angles.y, _sentSightAngles.y)) < SightDegrees
                && (offset - _sentSightOffset).sqrMagnitude < SightMove * SightMove && (span - _sentSightSpan).sqrMagnitude < .0025f) return;
            _nextSight = Time.unscaledTime + SightInterval;
            _sentSightAngles = angles;
            _sentSightOffset = offset;
            _sentSightSpan = span;
            CmdSetSight(offset, angles, span);
        }

        [Command]
        private void CmdSetSight(Vector3 offset, Vector2 angles, Vector2 span)
        {
            if (!Finite(offset) || !Finite(angles) || !Finite(span)) return;
            _sightOffset = Vector3.ClampMagnitude(offset, SightReach);
            _sightAngles = angles;
            _sightSpan = new Vector2(Mathf.Clamp(span.x, 0f, 5f), Mathf.Clamp(span.y, 0f, 3f));
        }

        [Command]
        private void CmdSetLean(sbyte pitch, sbyte yaw)
        {
            _leanPitch = pitch;
            _leanYaw = yaw;
        }

        [Command]
        private void CmdSetGear(byte held, byte bits, int swings)
        {
            _askedHand = held;
            _askedBits = bits;
            _swings = swings;
            ApplyAskedItems();
        }

        [Command]
        private void CmdSetAim(Vector2 aim, Vector3 spearTarget)
        {
            _aim = aim;
            _spearTarget = spearTarget;
        }

        // 내 생존자가 쏜 화살을 방장에게 알리고, 방장이 나 말고 모두에게 퍼뜨린다(받은 PC는 보이기만 하는 화살을 날림).
        private void WatchShots()
        {
            var field = Field;
            if (field == _shotSource) return;
            Unwatch();
            _shotSource = field;
            if (field == null) return;
            field.ArrowShot += OnArrowShot;
            field.SpearThrown += OnSpearThrown;
            field.SpearSettled += OnSpearSettled;
            field.SpearGone += OnSpearGone;
        }

        private void Unwatch()
        {
            if (_shotSource == null) return;
            _shotSource.ArrowShot -= OnArrowShot;
            _shotSource.SpearThrown -= OnSpearThrown;
            _shotSource.SpearSettled -= OnSpearSettled;
            _shotSource.SpearGone -= OnSpearGone;
        }

        private void OnArrowShot(Vector3 tip, Vector3 velocity)
        {
            if (isLocalPlayer) CmdShoot(tip, velocity);
        }

        // ---- 던진 창 (12-10): 화살과 같은 길(방장 판정 → 나 말고 모두). 창 번호는 던진 사람 PC 안에서만 유일해서
        // 받는 쪽은 이 아바타의 netId를 위 32비트에 붙인 key로 찾는다. 박힌 창은 주인이 회수할 때까지 남는다.
        // OnDestroy 때는 netId가 이미 지워졌을 수 있어 받을 때 적어 둔다.
        private uint _spearOwner;

        private long SpearKey(int id)
        {
            _spearOwner = netId;
            return ((long)netId << 32) | (uint)id;
        }

        private void OnSpearThrown(int id, Vector3 tip, Vector3 velocity)
        {
            if (isLocalPlayer) CmdThrowSpear(id, tip, velocity);
        }

        private void OnSpearSettled(int id, Vector3 position, Quaternion rotation, int fish)
        {
            if (isLocalPlayer) CmdSettleSpear(id, position, rotation, fish);
        }

        private void OnSpearGone(int id)
        {
            if (isLocalPlayer) CmdSpearGone(id);
        }

        // 방장이 허락한 창 번호. 허락하지 않은 창의 박힘·회수 소식은 퍼뜨리지 않는다.
        private readonly System.Collections.Generic.HashSet<int> _allowedSpears = new System.Collections.Generic.HashSet<int>();

        [Command]
        private void CmdThrowSpear(int id, Vector3 tip, Vector3 velocity)
        {
            // 방장 판정: 던진 사람 근처에서, 창을 가진 채, 던질 수 있는 세기로 던졌는지.
            if (!HostAuthority.HostAuthorityServer.AllowSpearThrow(connectionToClient, tip, velocity)) return;
            _allowedSpears.Add(id);
            RpcThrowSpear(id, tip, velocity);
        }

        [Command]
        private void CmdSettleSpear(int id, Vector3 position, Quaternion rotation, int fish)
        {
            if (!_allowedSpears.Contains(id) || !Finite(position) || !Finite(rotation)) return;
            RpcSettleSpear(id, position, rotation, fish);
        }

        [Command]
        private void CmdSpearGone(int id)
        {
            if (!_allowedSpears.Remove(id)) return;
            RpcSpearGone(id);
        }

        private static bool Finite(Vector3 v) => !float.IsNaN(v.x + v.y + v.z) && !float.IsInfinity(v.x + v.y + v.z);

        private static bool Finite(Quaternion q) => !float.IsNaN(q.x + q.y + q.z + q.w) && !float.IsInfinity(q.x + q.y + q.z + q.w)
            && q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w > .5f;

        // 던진 사람 화면에는 이미 날아가고 있다.
        [ClientRpc(includeOwner = false)]
        private void RpcThrowSpear(int id, Vector3 tip, Vector3 velocity)
        {
            _gear?.Hurled();
            var field = Field;
            if (field != null) field.ThrowRemote(SpearKey(id), tip, velocity);
        }

        [ClientRpc(includeOwner = false)]
        private void RpcSettleSpear(int id, Vector3 position, Quaternion rotation, int fish)
        {
            var field = Field;
            if (field != null) field.SettleRemote(SpearKey(id), position, rotation, fish);
        }

        [ClientRpc(includeOwner = false)]
        private void RpcSpearGone(int id)
        {
            var field = Field;
            if (field != null) field.RemoveRemoteSpear(SpearKey(id));
        }

        [Command]
        private void CmdSetBelt(byte hares, byte rats)
        {
            _hares = hares;
            _rats = rats;
        }

        // 퀵슬롯에서 든 아이템, 손에 보이는 것, 배낭·허리에 걸린 도구가 바뀔 때만 방장에게 알린다.
        private void ReportItems()
        {
            var survivor = LocalIslandBootstrap.LocalSurvivor;
            if (survivor != null && _quickbar == null)
            {
                _quickbar = survivor.GetComponent<Quickbar>();
                _inventory = survivor.GetComponent<PlayerInventory>();
                _placement = survivor.GetComponent<FacilityPlacement>();
            }
            short held = _quickbar != null && _quickbar.TryGetHeld(out var type) ? (short)type : (short)-1;
            if (_myView == null && _quickbar != null) _myView = _quickbar.GetComponent<HeldItemView>();
            short shown = _myView != null ? (short?)_myView.InHand ?? -1 : held;
            ulong stow = _myView != null ? _myView.Hung : 0;
            if (held == _sentHeldItem && shown == _sentShownItem && stow == _sentStow) return;
            _sentHeldItem = held;
            _sentShownItem = shown;
            _sentStow = stow;
            CmdSetItems(held, shown, stow);
        }

        [Command]
        private void CmdSetItems(short held, short shown, ulong stow)
        {
            _askedHeldItem = held;
            _askedShownItem = shown;
            _askedStow = stow;
            ApplyAskedItems();
        }

        // 방장 판정: 가방 사본에 없는 물건은 든 것·멘 것으로 보여 주지 않는다(방장 자신과 가방을 아직 모를 때는 그대로).
        [Server]
        private void ApplyAskedItems()
        {
            var conn = connectionToClient;
            bool Has(ResourceType type) => HostAuthority.HostAuthorityServer.HasItem(conn, type);

            _heldItem = _askedHeldItem >= 0 && !Has((ResourceType)_askedHeldItem) ? (short)-1 : _askedHeldItem;
            _shownItem = _askedShownItem >= 0 && !Has((ResourceType)_askedShownItem) ? (short)-1 : _askedShownItem;
            ulong stow = _askedStow;
            for (int i = 0; i < 64; i++)
                if ((stow & (1UL << i)) != 0 && !Has((ResourceType)i)) stow &= ~(1UL << i);
            _stow = stow;

            var hand = (SurvivorGear.Hand)_askedHand;
            if ((hand == SurvivorGear.Hand.Spear && !Has(ResourceType.Spear)) || (hand == SurvivorGear.Hand.Torch && !Has(ResourceType.Torch))
                || (hand == SurvivorGear.Hand.Rod && !Has(ResourceType.FishingRod)))
                hand = SurvivorGear.Hand.None;
            byte bits = _askedBits;
            if (!Has(ResourceType.Bow)) bits &= unchecked((byte)~(BowShownBit | BowOutBit | AimingBit));
            if (!Has(ResourceType.Spear)) bits &= unchecked((byte)~(SpearAimingBit | SpearCaughtBit));
            if (!Has(ResourceType.FishingRod)) bits &= unchecked((byte)~(RodLineBit | RodBiteBit | RodHookedBit));
            _held = (byte)hand;
            _gearBits = bits;
        }

        [Command]
        private void CmdShoot(Vector3 tip, Vector3 velocity)
        {
            // 방장 판정: 쏜 사람 근처에서, 활로 낼 수 있는 세기로 쐈는지. 아니면 다른 사람에게 보여 주지 않는다.
            if (!HostAuthority.HostAuthorityServer.AllowShot(connectionToClient, tip, velocity)) return;
            RpcShoot(tip, velocity);
        }

        // 쏜 사람 화면에는 이미 날아가고 있다.
        [ClientRpc(includeOwner = false)]
        private void RpcShoot(Vector3 tip, Vector3 velocity)
        {
            _gear?.Released();
            var field = Field;
            if (field != null) field.ShootRemote(tip, velocity);
        }

        private SurvivorGear.State ReceivedGear => new SurvivorGear.State
        {
            Held = (SurvivorGear.Hand)_held,
            BowShown = (_gearBits & BowShownBit) != 0,
            BowOut = (_gearBits & BowOutBit) != 0,
            Aiming = (_gearBits & AimingBit) != 0,
            SpearAiming = (_gearBits & SpearAimingBit) != 0,
            SpearCaught = (_gearBits & SpearCaughtBit) != 0,
            RodLine = (_gearBits & RodLineBit) != 0,
            RodBite = (_gearBits & RodBiteBit) != 0,
            RodHooked = (_gearBits & RodHookedBit) != 0,
            AimPitch = _aim.x,
            AimYaw = _aim.y,
            SpearTarget = _spearTarget,
            Swings = _swings,
            Lean = _down ? Vector2.zero : new Vector2(_leanPitch, _leanYaw),
            // 든 아이템은 방장이 가방으로 확인한 값(_heldItem). 무기마다 다른 공격 동작으로 보인다.
            Weapon = _heldItem >= 0 ? (ResourceType)_heldItem : (ResourceType?)null,
            Hares = _hares,
            Rats = _rats,
        };

        // 시설 설치를 시작·끝낼 때만 알린다. 진행은 받는 쪽이 같은 시간으로 센다.
        private void ReportInstall()
        {
            if (_placement == null) return;
            byte kind = (byte)_placement.InstallKind;
            if (kind == _sentInstall) return;
            _sentInstall = kind;
            CmdSetInstall(kind, _placement.InstallSpot, _placement.InstallRotation, _placement.InstallSeconds);
        }

        [Command]
        private void CmdSetInstall(byte kind, Vector3 spot, Quaternion rotation, float seconds)
        {
            _installSpot = spot;
            _installRotation = rotation;
            _installSeconds = seconds;
            _installKind = kind;
        }

        // ---- 남의 아바타

        private void BuildModel()
        {
            var model = SurvivorBody.Create(transform);
            if (model == null)
            {
                Debug.LogWarning("[LocalMulti] 생존자 모델(Resources/" + SurvivorMotion.ModelResource + ")을 찾지 못해 다른 사람이 보이지 않습니다.", this);
                return;
            }
            model.name = "Model";
            KeepModel(model.transform);
            _travelOutfit = model.GetComponentInChildren<SurvivorOutfit>();
            _pack = SurvivorPack.Of(model.transform);
            if (_pack != null) _pack.SetRollColor(NameColor);
            _travelOutfit?.Show(new TravelWear(_travelWear));

            try
            {
                _motion = new SurvivorMotion(model);
                // 내 생존자(IslandField)와 같은 순서: 동작을 만든 뒤, 첫 클립을 틀기 전에 활·창·횃불을 붙인다(Archer가 이때 뼈 축을 잼).
                try
                {
                    _gear = new SurvivorGear(transform);
                }
                catch (System.Exception e)
                {
                    Debug.LogWarning("[LocalMulti] 다른 사람 손에 든 것(활·창·횃불)을 붙이지 못했습니다: " + e.Message, this);
                }
                // 손에 든 아이템·퀵슬롯 도구(활·횃불·창·낚시대 말고)는 HeldItemView가 받은 값으로 그린다.
                _heldView = gameObject.AddComponent<HeldItemView>();
                _motion.Tick(0f, Vector3.zero, 0f, 0f, true);
                _ragdoll = SurvivorRagdoll.Create(transform, model, turnRoot: false);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[LocalMulti] 다른 사람 애니메이션을 붙이지 못했습니다: " + e.Message, this);
            }
        }

        // 받은 위치가 움직인 거리로 걷기·달리기를 고르고(입력은 받지 않으므로 속도만 본다), 받은 동작을 그대로 튼다.
        // 몸 기준 이동 방향을 넘겨서 조준 중 옆걸음·뒷걸음도 내 화면과 같게 보인다.
        private FieldLadder _ladder;

        private void Animate(float dt)
        {
            if (_motion == null || dt <= 0f) return;
            var motionPoint = _remoteDeck != null ? _shownDeckPoint : transform.position;
            var delta = _lastMotionDeck == _remoteDeck ? motionPoint - _lastPosition : Vector3.zero;
            _lastPosition = motionPoint;
            _lastMotionDeck = _remoteDeck;
            var motionDirection = _remoteDeck != null
                ? Quaternion.Euler(0f, -_shownDeckYaw, 0f) * delta : transform.InverseTransformDirection(delta);
            // 헤엄칠 때 그 자리에서 가라앉는지·떠오르는지 보려고 위아래 속도도 고른다(m/초).
            float rise = Mathf.Abs(delta.y) < RunSpeed * 3f * Mathf.Max(dt, 0.02f) ? delta.y / dt : 0f;
            _riseSpeed = Mathf.Lerp(_riseSpeed, rise, 1f - Mathf.Exp(-dt * 6f));
            delta.y = 0f;
            float distance = delta.magnitude;
            // 순간이동(기절 뒤 깨어남 등)이나 누워 있는 동안의 위치 보정은 걸음으로 치지 않는다.
            if (_down || distance > RunSpeed * 3f * Mathf.Max(dt, 0.02f))
            {
                distance = 0f;
                delta = Vector3.zero;
            }
            _speed = Mathf.Lerp(_speed, distance / dt, 1f - Mathf.Exp(-dt * 10f));

            var activity = _down ? SurvivorMotion.Activity.Faint : (SurvivorMotion.Activity)_activity;
            bool climbing = SurvivorMotion.OnLadder(activity);
            bool walking = _speed > 0.3f && activity != SurvivorMotion.Activity.Swim && !climbing;
            float runTarget = Mathf.InverseLerp(WalkSpeed + 0.4f, RunSpeed - 0.6f, _speed);
            _runBlend = Mathf.MoveTowards(_runBlend, walking ? runTarget : 0f, dt * 6f);
            _blend = Mathf.MoveTowards(_blend, walking ? 1f : 0f, dt * 8f);

            _motion.Want = activity;
            // 그 사람이 이동 키로 동작을 끊고 걷기 시작했으면 여기서도 남은 끝 클립을 끊는다(앉은 채 미끄러지지 않게).
            if (walking) _motion.Cut(activity);
            _motion.Mood = (SurvivorMotion.Style)_mood;
            _motion.Crouch = _crouch / (float)CrouchSteps;
            // 헤엄은 움직이는 만큼 힘껏 젓는다(내 화면의 IslandField와 같은 규칙).
            _motion.ActivityRate = activity == SurvivorMotion.Activity.Swim ? Mathf.Lerp(.6f, 1f, Mathf.Clamp01(_speed / 1.5f)) : 1f;
            // 헤엄 클립 섞기(내 화면은 입력으로 정하지만 여기서는 받은 위치로 짐작한다).
            // 잠수(Ctrl)는 초당 1.4m, 빨리 떠오르기(Space)는 1.6m, 저절로 떠오르기는 0.35m라 그 사이로 가른다.
            bool swimNow = activity == SurvivorMotion.Activity.Swim;
            _motion.SwimDrive = swimNow ? Mathf.Clamp01(_speed / 1.5f) : 0f;
            _motion.SwimVertical = !swimNow ? 0f
                : _riseSpeed < 0f ? -Mathf.InverseLerp(.4f, 1.2f, -_riseSpeed) : Mathf.InverseLerp(.8f, 1.4f, _riseSpeed);
            // 오른 높이는 따로 받지 않는다. 사다리는 모든 PC의 같은 자리에 있으므로 받은 위치에서 잰다.
            // 한 번 잡은 사다리는 놓을 때까지 그대로 본다(올라서는 동안에는 사다리에서 멀어짐).
            if (!climbing) _ladder = null;
            else if (_ladder == null) _ladder = FieldLadder.HeldAt(transform.position);
            if (_ladder != null) _motion.SetLadder(_ladder, transform.position, dt);
            // 손에 든 것: 클립 전에 지난 자세를 되돌리고, 클립 뒤에 활 자세와 창·횃불을 얹는다(내 화면의 IslandField와 같은 순서).
            bool swimming = activity == SurvivorMotion.Activity.Swim;
            var gear = ReceivedGear;
            if (_down) gear.Held = SurvivorGear.Hand.None;
            _gear?.BeforeMotion(dt, _motion, gear, walking, _runBlend, swimming || climbing);
            bool armFree = activity == SurvivorMotion.Activity.None && !gear.Aiming && !gear.SpearAiming && _motion.AttackShown == SurvivorMotion.AttackMove.None;
            _toolSwap.Follow(dt, ItemOf(_heldItem), ItemOf(_shownItem), armFree);
            _motion.Swap(_toolSwap);
            _motion.Carrying = !_down && !swimming && !climbing && ItemOf(_shownItem) is ResourceType inArms && Crops.IsCaughtAnimal(inArms);
            _motion.Tick(dt, distance > 0f ? motionDirection : Vector3.zero, _blend, _runBlend, false);
            // 누우면 배낭과 걸린 도구를 숨긴다(내 화면의 IslandField와 같음).
            if (_pack != null) _pack.Hidden = _motion.Shown == SurvivorMotion.Activity.Sleep;
            _gear?.AfterMotion(dt, _motion, gear, swimming);

            // 손에 든 아이템·퀵슬롯 도구는 자세가 정해진 뒤에 붙인다.
            if (_heldView != null)
            {
                _heldView.SetRemote(_down ? null : ItemOf(_shownItem), _stow, _motion.Shown == SurvivorMotion.Activity.Chop,
                    _motion.SwingingTool, climbing || _motion.Shown == SurvivorMotion.Activity.FireStick, _motion.ToolSlide);
                _heldView.Refresh();
            }
        }

        private static ResourceType? ItemOf(short item) => item >= 0 ? (ResourceType)item : (ResourceType?)null;

        // 다른 사람이 시설을 설치하는 동안 그 자리에 윤곽과 차오르는 모습을 보인다. 다 지은 시설은 LocalBuildSync가 세운다.
        private void ShowInstall(float dt)
        {
            if (_installKind != _shownInstall)
            {
                _installView?.Dispose();
                _installView = null;
                _shownInstall = _installKind;
                _installElapsed = 0f;
                if (_installKind != 0 && Facilities.TryGet((FacilityKind)_installKind, out var builder))
                    _installView = new FacilityInstallView(builder, _installSpot, _installRotation);
            }
            if (_installView == null) return;
            _installElapsed += dt;
            _installView.SetProgress(_installSeconds > 0f ? _installElapsed / _installSeconds : 1f);
        }


        // 출혈 중인 사람의 발밑에 내 화면에서도 핏자국을 남긴다. 자국은 그 사람이 멈춰도 내 화면에서 서서히 흐려진다.
        private void Bleed(float dt)
        {
            if (_blood == null)
            {
                if (!_bleeding) return;
                var field = Field;
                int mask = field != null && field.StandMask != 0 ? field.StandMask : Physics.DefaultRaycastLayers;
                _blood = new BloodTrail(mask);
                // 방장이면 늑대가 이 사람의 핏자국도 맡는다.
                if (field != null) field.AddPeerTrail(_blood);
            }
            var deck = _remoteDeck != null ? _remoteDeck.transform : null;
            var feet = deck != null ? deck.TransformPoint(_shownDeckPoint) : transform.position;
            var activity = (SurvivorMotion.Activity)_activity;
            _blood.Tick(dt, feet, _bleeding && !_down, activity != SurvivorMotion.Activity.Swim, deck, FieldRaft.DeckHeight);
        }

        private void OnGUI()
        {
            if (ProjectCE.Shared.UI.GameUi.Covered) return;
            if (isLocalPlayer || string.IsNullOrEmpty(_nickname)) return;
            // 말풍선 이름표가 떠 있으면 닉네임이 두 번 보이지 않게 숨긴다(12-22). "(기절)"은 가리면 안 되므로 기절 중에는 그대로 둔다.
            if (!_down && _bubbles != null && _bubbles.Named) return;
            var cam = Camera.main;
            if (cam == null) return;
            var head = ChatPoint;
            if ((cam.transform.position - head).sqrMagnitude > _nameDistance * _nameDistance) return;
            var screen = cam.WorldToScreenPoint(head);
            if (screen.z <= 0f) return;

            // 다른 사람 이름표가 말풍선 글자를 가리지 않게 말풍선(ChatHud, 1)보다 뒤에 그린다.
            GUI.depth = 2;
            float scale = Mathf.Clamp(Screen.height / 720f, .7f, 1.6f);
            if (_nameStyle == null)
            {
                _nameStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                if (_font != null) _nameStyle.font = _font;
                _shadowStyle = new GUIStyle(_nameStyle);
                _shadowStyle.normal.textColor = new Color(0f, 0f, 0f, .75f);
            }
            _nameStyle.normal.textColor = NameColor;
            _nameStyle.fontSize = _shadowStyle.fontSize = Mathf.RoundToInt(15 * scale);
            var rect = new Rect(screen.x - 120f * scale, Screen.height - screen.y - 14f * scale, 240f * scale, 28f * scale);
            string label = _down ? _nickname + " (기절)" : _dozing ? _nickname + " (잠듦)" : _nickname;
            GUI.Label(new Rect(rect.x + 1.5f, rect.y + 1.5f, rect.width, rect.height), label, _shadowStyle);
            GUI.Label(rect, label, _nameStyle);
        }

        private void OnDestroy()
        {
            All.Remove(this);
            PartyMembers.Remove(this);
            // 나간 사람이 던져 둔 창은 다른 사람 화면에서 지운다(회수할 사람이 없음).
            if (_spearOwner != 0 && _field != null) _field.RemoveRemoteSpears(_spearOwner);
            Unwatch();
            UnwatchRescue();
            _gear?.Dispose();
            _installView?.Dispose();
            _ragdoll?.Dispose();
            _motion?.Dispose();
            if (_field != null) _field.RemovePeerTrail(_blood);
            _blood?.Dispose();
        }
    }
}
