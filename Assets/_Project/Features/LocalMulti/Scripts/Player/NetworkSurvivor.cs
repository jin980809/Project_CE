using Mirror;
using ProjectCE.Features.Hunting;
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
    /// 기절하면 _down을 켜서 다른 사람 화면에서는 아바타가 쓰러진 자세로 보인다(소생은 아직 없음, 각자 거점에서 깨어남).
    /// </summary>
    [RequireComponent(typeof(NetworkIdentity))]
    public sealed class NetworkSurvivor : NetworkBehaviour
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

        public string Nickname => _nickname;
        public int Slot => _slot;
        /// <summary>기절해 쓰러져 있는지(방장 화면의 멧돼지가 노리지 않음).</summary>
        public bool Down => _down;

        /// <summary>지금 섬에 있는 모든 아바타(내 것 포함). 방장이 동물에게 참가자 위치를 알려 줄 때 쓴다.</summary>
        public static readonly System.Collections.Generic.List<NetworkSurvivor> All = new System.Collections.Generic.List<NetworkSurvivor>();

        private SurvivorMotion _motion;
        private BloodTrail _blood;
        private IslandField _field;
        private bool _sentDown;
        private byte _sentActivity, _sentMood, _sentCrouch;
        private bool _sentBleeding;
        private SurvivorGear _gear;
        private byte _sentHeld, _sentGearBits;
        private int _sentSwings;
        private Vector2 _sentAim;
        private Vector3 _sentSpearTarget;
        private float _nextAim;
        private IslandField _shotSource;
        private Vector3 _lastPosition;
        private float _speed, _blend, _runBlend;
        private GUIStyle _nameStyle, _shadowStyle;

        public override void OnStartServer()
        {
            if (connectionToClient != null && connectionToClient.authenticationData is LocalPlayerInfo info)
            {
                _nickname = info.Nickname;
                _slot = info.Slot;
            }
            name = "NetworkSurvivor [" + _nickname + "]";
        }

        public override void OnStartClient()
        {
            if (!All.Contains(this)) All.Add(this);
            if (!isLocalPlayer) BuildModel();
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
                ReportMotion();
                ReportGear();
                WatchShots();
                return;
            }
            Animate(Time.deltaTime);
            Bleed(Time.deltaTime);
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
        private void CmdSetDown(bool down) => _down = down;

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

        [Command]
        private void CmdSetGear(byte held, byte bits, int swings)
        {
            _held = held;
            _gearBits = bits;
            _swings = swings;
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
            if (_shotSource != null) _shotSource.ArrowShot -= OnArrowShot;
            _shotSource = field;
            if (field != null) field.ArrowShot += OnArrowShot;
        }

        private void OnArrowShot(Vector3 tip, Vector3 velocity) => CmdShoot(tip, velocity);

        [Command]
        private void CmdShoot(Vector3 tip, Vector3 velocity) => RpcShoot(tip, velocity);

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
        };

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
                _motion.Tick(0f, Vector3.zero, 0f, 0f, true);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[LocalMulti] 다른 사람 애니메이션을 붙이지 못했습니다: " + e.Message, this);
            }
        }

        // 받은 위치가 움직인 거리로 걷기·달리기를 고르고(입력은 받지 않으므로 속도만 본다), 받은 동작을 그대로 튼다.
        // 몸 기준 이동 방향을 넘겨서 조준 중 옆걸음·뒷걸음도 내 화면과 같게 보인다.
        private void Animate(float dt)
        {
            if (_motion == null || dt <= 0f) return;
            var delta = transform.position - _lastPosition;
            _lastPosition = transform.position;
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
            bool walking = _speed > 0.3f && activity != SurvivorMotion.Activity.Swim;
            float runTarget = Mathf.InverseLerp(WalkSpeed + 0.4f, RunSpeed - 0.6f, _speed);
            _runBlend = Mathf.MoveTowards(_runBlend, walking ? runTarget : 0f, dt * 6f);
            _blend = Mathf.MoveTowards(_blend, walking ? 1f : 0f, dt * 8f);

            _motion.Want = activity;
            _motion.Mood = (SurvivorMotion.Style)_mood;
            _motion.Crouch = _crouch / (float)CrouchSteps;
            // 헤엄은 움직이는 만큼 힘껏 젓는다(내 화면의 IslandField와 같은 규칙).
            _motion.ActivityRate = activity == SurvivorMotion.Activity.Swim ? Mathf.Lerp(.6f, 1f, Mathf.Clamp01(_speed / 1.5f)) : 1f;
            // 손에 든 것: 클립 전에 지난 자세를 되돌리고, 클립 뒤에 활 자세와 창·횃불을 얹는다(내 화면의 IslandField와 같은 순서).
            bool swimming = activity == SurvivorMotion.Activity.Swim;
            var gear = ReceivedGear;
            if (_down) gear.Held = SurvivorGear.Hand.None;
            _gear?.BeforeMotion(dt, _motion, gear, walking, _runBlend, swimming);
            _motion.Tick(dt, transform.InverseTransformDirection(delta), _blend, _runBlend, false);
            _gear?.AfterMotion(dt, _motion, gear, swimming);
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
            }
            _blood.Tick(dt, transform.position, _bleeding && !_down, true);
        }

        private void OnGUI()
        {
            if (isLocalPlayer || string.IsNullOrEmpty(_nickname)) return;
            var cam = Camera.main;
            if (cam == null) return;
            var head = transform.position + Vector3.up * (_down ? .7f : NameHeight);
            if ((cam.transform.position - head).sqrMagnitude > _nameDistance * _nameDistance) return;
            var screen = cam.WorldToScreenPoint(head);
            if (screen.z <= 0f) return;

            float scale = Mathf.Clamp(Screen.height / 720f, .7f, 1.6f);
            if (_nameStyle == null)
            {
                _nameStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                if (_font != null) _nameStyle.font = _font;
                _nameStyle.normal.textColor = Color.white;
                _shadowStyle = new GUIStyle(_nameStyle);
                _shadowStyle.normal.textColor = new Color(0f, 0f, 0f, .75f);
            }
            _nameStyle.fontSize = _shadowStyle.fontSize = Mathf.RoundToInt(15 * scale);
            var rect = new Rect(screen.x - 120f * scale, Screen.height - screen.y - 14f * scale, 240f * scale, 28f * scale);
            string label = _down ? _nickname + " (기절)" : _nickname;
            GUI.Label(new Rect(rect.x + 1.5f, rect.y + 1.5f, rect.width, rect.height), label, _shadowStyle);
            GUI.Label(rect, label, _nameStyle);
        }

        private void OnDestroy()
        {
            All.Remove(this);
            if (_shotSource != null) _shotSource.ArrowShot -= OnArrowShot;
            _gear?.Dispose();
            _motion?.Dispose();
            _blood?.Dispose();
        }
    }
}
