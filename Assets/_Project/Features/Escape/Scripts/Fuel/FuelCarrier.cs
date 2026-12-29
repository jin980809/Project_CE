using ProjectCE.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.Escape
{
    /// <summary>
    /// 내 생존자가 연료통을 두 손으로 들고 기장에게 가져가는 조작(G-01, 기장 급유). <see cref="EscapeWorld"/>가 생존자에 붙인다.
    /// - 연료통 가까이에서 E: 줍는 동작 뒤 손에 든다. 들고 있던 퀵슬롯 아이템은 넣는다.
    /// - 들고 있을 때 E: 기장 옆이면 연료를 붓고(통은 없어짐), 아니면 앞에 내려놓는다.
    /// - 헤엄쳐야 하는 깊이에 들어서거나, 기절하거나, 멧돼지 돌진에 맞으면 놓친다. 깊은 물에서는 통이 그 자리에 뜬다.
    /// - 빈손으로 기장 옆에서 E: 지금 연료가 얼마나 찼는지 묻는다. 비행기를 고친 뒤(통 2개)에는 방장에게 떠나기 선택지를 연다(12-10 엔딩).
    /// 들고 있는 동안은 PlayerFocus.FuelCanHeld(이동 -10%, 점프·사다리·퀵슬롯·활 겨누기·다른 E 막힘. 달리기는 된다)를 켠다.
    /// 연료통은 가방 아이템이 아니라 세계에 있는 물건이다(시트 Item 6101 KeyItem, Slot Hand, 1개).
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class FuelCarrier : MonoBehaviour
    {
        // 줍는 동작에서 손이 통에 닿는 시점(동작 길이 대비). 채집 줍기와 같은 값.
        private const float PickupMoment = .45f;
        private const float PutDownDistance = .65f;

        public static FuelCarrier Local { get; private set; }

        private IGatherWorker _worker;
        private ICraftWorker _crafter;
        private IHeldItem _held;
        private Animator _animator;
        private float _nextFind;

        private FuelCan _carried;
        private FuelCan _nearCan;
        private bool _nearCaptain;
        // 빈손일 때 연료통과 기장도 다른 E 대상과 겨룬다(InteractArbiter). 들고 있을 때는 상태가 E를 차지하므로 겨루지 않는다.
        private readonly InteractOffer _canOffer = new InteractOffer(InteractKind.FuelCan), _captainOffer = new InteractOffer(InteractKind.Facility);
        private FuelCan _pickingUp;
        private float _pickupAt;
        // 놓치는 부탁은 방장 답이 올 때까지 되풀이하지 않는다.
        private const float DropRetry = .5f;
        private float _nextDrop;

        private static EscapeTuning T => EscapeTuning.Current;

        private void Awake()
        {
            Local = this;
            FindParts();
            // 손에 매다는 것은 모든 LateUpdate(몸·팔 자세를 다듬는 코드) 뒤에 해야 손을 정확히 따라간다.
            if (GetComponent<FuelCanHoldLate>() == null) gameObject.AddComponent<FuelCanHoldLate>();
        }

        private void OnDestroy()
        {
            if (Local == this) Local = null;
            PlayerFocus.FuelCanHeld = false;
            PlayerFocus.InteractTaken = false;
        }

        private void OnDisable()
        {
            PlayerFocus.FuelCanHeld = false;
            PlayerFocus.InteractTaken = false;
        }

        private void FindParts()
        {
            // 사냥 쪽 작업자는 시작 뒤에 붙는 씬도 있어 비어 있으면 다시 찾는다.
            if (_worker == null) _worker = GetComponent<IGatherWorker>();
            if (_crafter == null) _crafter = GetComponent<ICraftWorker>();
            if (_held == null) _held = GetComponent<IHeldItem>();
        }

        private void Update()
        {
            FindParts();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            // 테스트(혼자 플레이만): F6 = 남은 연료통 하나를 기장에게 바로 넣는다. 엔딩 단계를 빨리 보려고 둔다.
            if (EscapeFuel.Net == null && Keyboard.current != null && Keyboard.current.f6Key.wasPressedThisFrame) PourAnyForTest();
#endif
            _carried = EscapeFuel.CarriedByMe();
            PlayerFocus.FuelCanHeld = _carried != null;
            var captain = CaptainNpc.Current;
            var position = transform.position;

            // 기절하거나 헤엄치는 깊이에 들어서면 그 자리에 놓친다.
            if (_carried != null && (PlayerFocus.Swimming || _crafter != null && _crafter.IsDown)) DropNow();

            // 줍는 동작 중: 손이 닿는 순간 든다. 그사이 다른 사람이 가져갔으면 그냥 끝난다.
            if (_pickingUp != null)
            {
                PlayerFocus.InteractTaken = true;
                if (Time.time < _pickupAt) return;
                if (_pickingUp != null && _pickingUp.State == FuelCanState.Resting)
                {
                    _held?.PutAway();
                    EscapeFuel.RequestPickUp(_pickingUp);
                }
                _pickingUp = null;
                return;
            }

            bool busy = _worker != null && _worker.IsBusy;
            // 쓰러진 동료가 앞에 있거나 업고 있으면 E는 동료 구조 것이다(기절하며 떨어뜨린 통이 바로 옆에 있어도).
            bool free = !PlayerFocus.CursorWanted && !PlayerFocus.Typing && !PlayerFocus.AllyTargeted && !PlayerFocus.AllyHeld && !EscapeFuel.Departing && (_crafter == null || !_crafter.IsDown);
            _nearCaptain = free && captain != null && captain.InRange(position);
            // 물에 뜬 통은 발이 닿는 곳이나 뗏목 위에서만 집는다.
            _nearCan = free && !busy && _carried == null && !PlayerFocus.Swimming ? NearestCan(position) : null;
            PlayerFocus.InteractTaken = false;
            if (!free) return;
            // 기믹이 아직 안 끝난 통(늑대 굴 우두머리)은 들지 못하므로 후보로 내지 않는다. 까닭은 안내 문구로 보인다.
            if (_nearCan != null && EscapeWorld.PickUpBlocked(_nearCan) == null) _canOffer.Show(_nearCan.Bottom);
            if (_carried == null && _nearCaptain && !busy) _captainOffer.Show(captain.transform.position);

            if (!GameKeys.Pressed(GameAction.Interact)) return;

            if (_carried != null)
            {
                if (!_nearCaptain)
                {
                    PutDownAhead(position);
                    return;
                }
                captain.FaceTowards(position);
                EscapeFuel.RequestPour(_carried); // 기장은 Poured 소식을 받고 말한다
                return;
            }
            if (_nearCan != null && _canOffer.Wins)
            {
                _pickingUp = _nearCan;
                float seconds = _worker != null ? _worker.PlayPickup(_nearCan.Bottom) : 0f;
                _pickupAt = Time.time + seconds * PickupMoment;
                return;
            }
            if (_nearCaptain && _captainOffer.Wins)
            {
                captain.FaceTowards(position);
                if (!CanDepartHere(captain)) captain.SayStatus();
                else if (EscapeFuel.IsHost) DepartMenu.Open(gameObject);
                else captain.SayWaitForHost();
            }
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private static void PourAnyForTest()
        {
            foreach (var can in FuelCan.All)
            {
                if (can == null || can.State != FuelCanState.Resting) continue;
                EscapeFuel.ApplyPour(can.Index, EscapeFuel.LocalSlot);
                return;
            }
        }
#endif

        // 비행기를 다 고쳤고 기장이 제자리에 돌아와 있을 때만 떠나기를 묻는다.
        private static bool CanDepartHere(CaptainNpc captain) => EscapeFuel.Stage == PlaneStage.Repaired && captain.AtHome;

        /// <summary>내가 든 통을 손에 맞춘다. <see cref="FuelCanHoldLate"/>가 모든 LateUpdate 뒤에 부른다.</summary>
        internal void HoldCarried()
        {
            if (_carried == null || _carried.State != FuelCanState.Carried) return;
            if (_animator == null && Time.time >= _nextFind)
            {
                _nextFind = Time.time + 1f;
                _animator = GetComponentInChildren<Animator>();
            }
            _carried.HoldAt(_animator, transform);
        }

        private FuelCan NearestCan(Vector3 position)
        {
            FuelCan best = null;
            var pick = new InteractPick();
            float range = T.PickupRange;
            foreach (var can in FuelCan.All)
            {
                if (can == null || can.State != FuelCanState.Resting || !can.Reachable(position, range) || !InteractFacing.Faces(position, can.Bottom)) continue;
                if (pick.Take(can.Bottom, InteractFacing.DistanceTo(can.Bottom))) best = can;
            }
            return best;
        }

        /// <summary>든 통을 발밑에 놓친다(기절, 깊은 물, 멧돼지 돌진). 들고 있지 않으면 아무것도 하지 않는다.</summary>
        internal void DropNow()
        {
            var can = EscapeFuel.CarriedByMe();
            if (can == null) return;
            if (Time.time >= _nextDrop)
            {
                _nextDrop = Time.time + DropRetry;
                PutDown(can, transform.position);
                ProjectCE.Shared.UI.GameNotice.Post("연료통을 놓쳤어요");
            }
            _carried = null;
            PlayerFocus.FuelCanHeld = false;
        }

        private void PutDownAhead(Vector3 position)
        {
            var at = position + transform.forward * PutDownDistance;
            var deck = MovingDecks.Under(GroundAt(at));
            if (deck != null && FuelCan.On(deck))
            {
                ProjectCE.Shared.UI.GameNotice.Post("뗏목에는 연료통을 하나만 실을 수 있어요");
                return;
            }
            PutDown(_carried, at);
        }

        private void PutDown(FuelCan can, Vector3 at)
        {
            EscapeFuel.RequestPutDown(can, GroundAt(at), transform.eulerAngles.y);
        }

        // 내려놓을 자리의 땅(또는 바위·건물 윗면). 나 자신과 다른 연료통은 건너뛴다.
        private Vector3 GroundAt(Vector3 at)
        {
            var hits = Physics.RaycastAll(at + Vector3.up * 1.5f, Vector3.down, 4f, ~(1 << WorldLayers.Carried), QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            // 앞이 절벽이라 땅을 못 찾으면 발밑에 놓는다.
            var ground = transform.position;
            foreach (var hit in hits)
            {
                if (hit.transform.IsChildOf(transform) || hit.collider.GetComponentInParent<FuelCan>() != null) continue;
                if (hit.distance < best)
                {
                    best = hit.distance;
                    ground = hit.point;
                }
            }
            return EscapeFuel.Settle(ground);
        }

        // ---- 안내 ----

        private string Prompt()
        {
            if (_pickingUp != null) return null;
            if (_carried != null)
            {
                if (_nearCaptain) return "[E] 연료통 주기 " + EscapeFuel.CansPoured + "/" + T.RequiredCans + (_carried.Counts ? "" : " · 거의 빈 통이라 개수에 안 들어가요");
                return "[E] 연료통 내려놓기";
            }
            if (_nearCan != null && _canOffer.Wins) return "[E] 연료통 들기";
            if (_nearCan != null && InteractArbiter.Winner == null && EscapeWorld.PickUpBlocked(_nearCan) is string blocked) return blocked;
            if (_nearCaptain && _captainOffer.Wins)
            {
                var captain = CaptainNpc.Current;
                if (captain != null && CanDepartHere(captain)) return EscapeFuel.IsHost ? "[E] 떠나자고 하기" : "[E] 말 걸기";
                return "[E] 연료 물어보기";
            }
            return null;
        }

        private void OnGUI()
        {
            if (ProjectCE.Shared.UI.GameUi.Covered) return;
            if (Event.current.type != EventType.Repaint || PlayerFocus.CursorWanted) return;
            string prompt = Prompt();
            if (string.IsNullOrEmpty(prompt)) return;
            // 12-21 피드백: E로 할 수 있는 일은 글자 대신 연료통·기장 옆에 동그란 E와 짧은 설명만. 못 드는 까닭 같은 안내 글은 그대로 아래에 쓴다.
            if (prompt.StartsWith("[E]"))
            {
                var captain = CaptainNpc.Current;
                // 빈손이면 E 대상으로 골라진 쪽(통이나 기장) 옆에 띄운다.
                Transform target = _carried == null && _canOffer.Wins && _nearCan != null ? _nearCan.transform
                    : _nearCaptain && captain != null ? captain.transform
                    : _carried != null ? _carried.transform : null;
                if (target != null && ProjectCE.Shared.UI.GameUi.WorldKey(target, label: ProjectCE.Shared.UI.GameUi.KeyLabel(prompt))) return;
            }
            // 사냥 안내(72%)와 채집 안내(그 아래 34) 다음 줄에 같은 알약 모양으로 둔다.
            ProjectCE.Shared.UI.GameUi.HintPrompt("fuel", new Vector2(Screen.width * .5f, Screen.height * .72f + 68 * ProjectCE.Shared.UI.GameUi.Scale), prompt);
        }
    }
}
