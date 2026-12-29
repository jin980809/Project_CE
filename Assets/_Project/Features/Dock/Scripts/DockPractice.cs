using System.Collections.Generic;
using System.Linq;
using ProjectCE.Core;
using ProjectCE.Features.Hunting;
using ProjectCE.Shared.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.Dock
{
    /// <summary>
    /// 선착장 사다리 연습(기획 C01): 재료 줍기 → 작업대에서 만들기 → 1단에 세우고 오르기 → 회수 → 2단에 다시 세우기. 도장 1은 만들었을 때, 2는 꼭대기에 올랐을 때.
    /// 도장은 단체 목표다(12-29 사용자). 한 사람만 해내도 모두에게 찍힌다.
    ///
    /// 조작과 시간은 섬과 같다(가까이 가면 줍기, 좌클릭 놓기, 우클릭 길게 챙기기). 세울 자리도 섬과 같은 계산(LadderFitter)으로 찾는다.
    /// 섬의 가방·제작 창을 쓰지 않는 이유: 생존·저장·퀵슬롯과 한 덩어리다. 여기서는 개수만 세고 창은 작게 따로 그린다(DockPractice.Windows.cs).
    /// 안내 상자는 첫 출발 전에만, 연습하는 세 곳 가까이에서만 보인다(기획 배치도 v0.9).
    /// 출발하면 씬과 함께 모두 사라진다.
    /// 세운 사다리는 모두에게 보이고 누구나 타고 챙긴다(방장이 정한다, DockTeam). 주운 재료와 손에 든 사다리는 각자 것이다.
    /// </summary>
    [DefaultExecutionOrder(10)] // 내 캐릭터(DockWalker)가 움직이고 가까운 사다리를 찾은 뒤.
    public sealed partial class DockPractice : MonoBehaviour
    {
        // 섬의 값과 같게: ResourceGatherer 줍기 반경, LadderBuilder 설치 시간, IslandField 회수 시간·사다리 간격.
        private const float PickupRadius = 2f, PickupHeight = 1.5f, PickupGap = .1f;
        private const float BuildSeconds = 4f, ReclaimSeconds = .5f, LadderClearance = 1.5f;
        private const float ProbeMove = .3f, ProbeTurn = 12f;

        private const float CraftReach = 2.2f, CraftSeconds = 1.5f, BuildMoveLimit = .4f, NoticeSeconds = 4f;
        // 재료는 사다리 3개 분까지만 든다(기획: 작업대 옆에 놓인 양).
        private const int MaxSets = 3;
        // 도장을 찍는 높이(선착장 기준, m): 1단 위가 약 3m, 꼭대기가 약 6m다. 절벽은 Z 11보다 북쪽에만 있다.
        private const float LowTop = 2.3f, HighTop = 5f, CliffSouth = 11f;
        // 시트 아이템 번호: 사다리, 줄.
        private const int LadderItem = 6203, RopeItem = 6506;

        private static readonly Color GhostColor = new Color(.35f, 1f, .45f, .35f);
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        [SerializeField] private DockWalker _walker;
        [SerializeField] private Transform _workbench;

        // 함께 세운 사다리: 방장이 매긴 번호 → 사다리.
        private readonly Dictionary<int, FieldLadder> _team = new Dictionary<int, FieldLadder>();
        private readonly List<int> _gone = new List<int>();
        private DockTeamView _seen = DockTeamView.Unknown;
        private int _wood, _rope, _ladders, _woodCost = 6, _ropeCost = 2;
        private bool _iMade, _iTopped, _reachedLow;
        private float _nextPickup, _crafting, _reclaiming, _building = -1f, _noticeUntil;
        private string _notice;
        private bool _held;
        private Vector3 _buildFrom;
        private FieldLadder _reclaim;

        private LadderAnchor? _spot, _shown;
        private bool _fromTop, _probeAgain = true;
        private Vector3 _probeFeet, _probeLook;
        private int _probeSide;
        private GameObject _ghost;
        private Material _ghostMaterial;

        private static bool MenuOpen => DockLobby.Room != null && DockLobby.Room.MenuOpen;

        private bool CanCraft => _wood >= _woodCost && _rope >= _ropeCost;
        private bool AtWorkbench => _workbench != null && Flat(_workbench.position - _walker.transform.position) < CraftReach * CraftReach
            && Mathf.Abs(_workbench.position.y - _walker.transform.position.y) < 2f;

        private void OnEnable()
        {
            // 절벽과 땅에만 세운다. 건물·상자·야자나무·부두는 섬의 나무처럼 "걸칠 수 없는 것"으로 알려 준다.
            // 이 목록은 섬을 만들 때 섬의 나무로 통째로 바뀐다.
            LadderFitter.SetTrees(GetComponentsInChildren<Collider>(true).Where(c => !(c is TerrainCollider) && !OnCliff(c.transform)));
            ReadRecipe();
        }

        private void OnDisable()
        {
            LadderFitter.SetTrees(System.Array.Empty<Collider>());
            HideGhost();
            CloseWindow();
        }

        private void OnDestroy()
        {
            if (_ghost != null) Destroy(_ghost);
            if (_ghostMaterial != null) Destroy(_ghostMaterial);
        }

        private bool OnCliff(Transform part)
        {
            for (; part != null && part != transform; part = part.parent)
                if (part.name.StartsWith("IslandCliff", System.StringComparison.Ordinal)) return true;
            return false;
        }

        // 섬과 같은 재료 수. 시트에서 못 읽으면 기획서 값(나무 6, 줄 2)을 쓴다.
        private void ReadRecipe()
        {
            var row = Tables.Recipe.FirstOrDefault(r => r.ResultItemID == LadderItem);
            if (row == null || row.Mat2ItemID != RopeItem || row.Mat1Count < 1 || (row.Mat2Count ?? 0) < 1) return;
            _woodCost = row.Mat1Count;
            _ropeCost = row.Mat2Count.Value;
        }

        private void Update()
        {
            if (_walker == null || !_walker.Begun) return;
            Sync(DockLobby.Team);
            float dt = Time.deltaTime;
            bool free = _walker.Controlled && !_walker.Climbing && !_walker.Swimming && !_walker.Sitting;
            PickUp();
            TickWindow(free);
            Craft(dt);
            TickHand(free);
            Reclaim(free, dt);
            Place(free, dt);
            Stamp();
        }

        // ---------------- 함께 쓰는 것 ----------------

        // 방장이 정한 상태에 내 화면을 맞춘다.
        private void Sync(DockTeamView team)
        {
            if (ReferenceEquals(team, _seen)) return;
            var old = _seen;
            _seen = team;

            _gone.Clear();
            _gone.AddRange(_team.Keys);
            foreach (var ladder in team.Ladders)
            {
                if (_gone.Remove(ladder.Id)) continue;
                if (FieldLadder.ShapeOf(ladder.At, out var foot, out var facing, out float length, out float lean, out var landing))
                    _team.Add(ladder.Id, FieldLadder.Build(foot, facing, length, lean, landing));
            }

            foreach (int id in _gone)
            {
                if (_team[id] != null) _team[id].Demolish();
                _team.Remove(id);
            }

            _probeAgain = true;
            for (int i = old.Returned; i < team.Returned; i++) TakeLadder();
            // 들어왔을 때 이미 찍혀 있던 도장은 알리지 않는다.
            if (!old.Known) return;
            if (team.Top && !old.Top) Notify(_iTopped ? "도장 2개 완성! 섬에서도 똑같이 하면 돼요" : "친구가 꼭대기에 올랐어요! 도장 2개 완성");
            else if (team.Made && !old.Made)
                Notify(_iMade ? "첫 번째 도장! 이제 건물 북쪽 절벽에 사다리를 세워요" : "친구가 사다리를 만들었어요! 첫 번째 도장이 찍혔어요");
        }

        private int IdOf(FieldLadder ladder)
        {
            foreach (var pair in _team)
                if (pair.Value == ladder) return pair.Key;
            return 0;
        }

        // 다른 사람이 타고 있는 사다리를 빼면 떨어진다.
        private bool SomeoneOn(FieldLadder ladder)
        {
            foreach (var remote in GetComponentsInChildren<DockRemote>())
                if (remote.On(ladder)) return true;
            return false;
        }

        // ---------------- 재료와 작업대 ----------------

        private void PickUp()
        {
            if (Time.time < _nextPickup || _walker.Climbing) return;
            _nextPickup = Time.time + PickupGap;
            var feet = _walker.transform.position;
            foreach (var item in DockMaterial.All)
            {
                if (!item.Ready || (item.IsRope ? _rope >= _ropeCost * MaxSets : _wood >= _woodCost * MaxSets)) continue;
                var gap = item.transform.position - feet;
                if (Mathf.Abs(gap.y) > PickupHeight || Flat(gap) > PickupRadius * PickupRadius) continue;
                item.Take();
                if (item.IsRope) _rope++;
                else _wood++;
                // 한 번에 하나씩 주워져야 무엇이 늘었는지 보인다.
                return;
            }
        }

        // 작업대 창에서 "만들기"를 누르면 시작한다. 창을 닫으면 그만둔다.
        private void Craft(float dt)
        {
            if (!_making) return;
            if (!CraftOpen || !CanCraft)
            {
                _making = false;
                _crafting = 0f;
                return;
            }

            _crafting += dt;
            if (_crafting < CraftSeconds) return;
            _making = false;
            _crafting = 0f;
            _wood -= _woodCost;
            _rope -= _ropeCost;
            TakeLadder();
            CloseWindow();
            if (_seen.Made) Notify("사다리를 만들었어요! 건물 북쪽 절벽으로 가세요");
            else
            {
                _iMade = true;
                DockLobby.AskTeam(DockAsk.Made);
            }
        }

        // 만들거나 챙긴 사다리는 바로 손에 든다.
        private void TakeLadder()
        {
            _ladders++;
            _held = true;
        }

        // [1]: 사다리를 들고 내린다(섬의 퀵슬롯처럼 같은 키를 다시 누르면 맨손).
        private void TickHand(bool free)
        {
            var keys = Keyboard.current;
            if (free && _building < 0f && keys != null && keys.digit1Key.wasPressedThisFrame) _held = !_held;
            if (_ladders <= 0) _held = false;
        }

        // ---------------- 회수 ----------------

        private void Reclaim(bool free, float dt)
        {
            var near = free && _building < 0f ? _walker.NearLadder : null;
            // 다이빙대처럼 원래 있던 사다리는 챙기지 못한다.
            if (near != null && IdOf(near) == 0) near = null;
            if (near != null && HuntInput.AimPressed && SomeoneOn(near))
            {
                Notify("친구가 타고 있어서 챙길 수 없어요");
                return;
            }

            if (near != null && HuntInput.AimPressed)
            {
                _reclaim = near;
                _reclaiming = 0f;
            }

            if (_reclaim == null || near != _reclaim || !HuntInput.AimHeld)
            {
                _reclaim = null;
                _reclaiming = 0f;
                return;
            }

            _reclaiming += dt;
            if (_reclaiming < ReclaimSeconds) return;
            // 사다리가 사라지고 내 손에 들리는 것은 방장이 정한 뒤다(Sync). 둘이 함께 챙기면 먼저 온 쪽만 받는다.
            if (!SomeoneOn(near)) DockLobby.AskTeam(DockAsk.Reclaim, IdOf(near));
            _reclaim = null;
            _reclaiming = 0f;
        }

        // ---------------- 세우기 ----------------

        private void Place(bool free, float dt)
        {
            if (_building >= 0f)
            {
                bool moved = (_walker.transform.position - _buildFrom).sqrMagnitude > BuildMoveLimit * BuildMoveLimit;
                if (!free || moved || !_spot.HasValue)
                {
                    _building = -1f;
                    Notify("움직여서 사다리 세우기를 멈췄어요");
                    return;
                }

                _building += dt;
                if (_building < BuildSeconds) return;
                _building = -1f;
                // 친구가 그새 같은 자리에 세웠으면 방장이 돌려준다(Sync).
                _ladders--;
                DockLobby.AskTeam(DockAsk.Place, 0, _spot.Value);

                Forget();
                return;
            }

            if (!free || !_walker.Grounded || !_held || _walker.NearLadder != null) Forget();
            else Probe();
            ShowGhost();
            if (!_spot.HasValue || !HuntInput.FirePressed) return;
            _building = 0f;
            _buildFrom = _walker.transform.position;
        }

        // 바라보는 벽에서 세울 자리를 찾는다. 레이를 많이 쏘므로 움직였을 때만, 한 프레임에 한 곳씩 본다(섬의 IslandField.LadderSpot과 같은 순서).
        private void Probe()
        {
            var feet = _walker.transform.position;
            var look = Vector3.ProjectOnPlane(_walker.transform.forward, Vector3.up).normalized;
            if (_spot.HasValue)
            {
                var spot = _spot.Value;
                float facing = Vector3.Dot(spot.Front, look);
                bool ok = Flat((_fromTop ? spot.Top : spot.Foot) - feet) <= LadderFitter.Reach * LadderFitter.Reach
                    && (_fromTop ? facing >= .25f : facing <= -.25f);
                if (!ok || FieldLadder.Occupied(spot.Foot, LadderClearance)) Forget();
            }

            if (_probeAgain || (feet - _probeFeet).sqrMagnitude > ProbeMove * ProbeMove || Vector3.Angle(look, _probeLook) > ProbeTurn)
            {
                _probeAgain = false;
                _probeFeet = feet;
                _probeLook = look;
                _probeSide = 0;
            }

            if (_probeSide >= LadderFitter.Sides.Count) return;
            float side = LadderFitter.Sides[_probeSide];
            bool fromTop = false;
            bool hit = LadderFitter.TryFindAt(_probeFeet, _probeLook, side, out var found) && !FieldLadder.Occupied(found.Foot, LadderClearance);
            if (!hit) hit = fromTop = LadderFitter.TryFindFromTop(_probeFeet, _probeLook, side, out found) && !FieldLadder.Occupied(found.Foot, LadderClearance);
            if (hit)
            {
                _spot = found;
                _fromTop = fromTop;
                _probeSide = LadderFitter.Sides.Count;
            }
            else if (++_probeSide >= LadderFitter.Sides.Count) _spot = null;
        }

        private void Forget()
        {
            _spot = null;
            _probeAgain = true;
        }

        // 세워질 모양을 윤곽으로 보여 주고, 카메라가 꼭대기까지 담게 한다.
        private void ShowGhost()
        {
            if (!_spot.HasValue || !FieldLadder.ShapeOf(_spot.Value, out var foot, out var facing, out float length, out float lean, out _))
            {
                HideGhost();
                return;
            }

            var spot = _spot.Value;
            if (_fromTop) _walker.Frame(null, (spot.Top, spot.Top.y - spot.Foot.y));
            else _walker.Frame(spot.Top.y - _walker.transform.position.y, null);
            if (_shown.HasValue && _shown.Value.Foot == spot.Foot && _shown.Value.Top == spot.Top) return;
            _shown = spot;
            if (_ghost == null)
            {
                _ghost = new GameObject("LadderPreview");
                _ghost.transform.SetParent(transform, false);
                _ghostMaterial = CampfireBuilder.MakeTransparent(FieldLadder.BaseMaterial());
                if (_ghostMaterial.HasProperty(BaseColorId)) _ghostMaterial.SetColor(BaseColorId, GhostColor);
                if (_ghostMaterial.HasProperty(ColorId)) _ghostMaterial.SetColor(ColorId, GhostColor);
            }

            FieldLadder.Shape(_ghost.transform, length, lean, _ghostMaterial, false);
            _ghost.transform.SetPositionAndRotation(foot, facing);
            _ghost.SetActive(true);
        }

        private void HideGhost()
        {
            _shown = null;
            if (_ghost != null) _ghost.SetActive(false);
            if (_walker != null) _walker.Frame(null, null);
        }

        // ---------------- 도장 ----------------

        /// <summary>다른 PC로 보내는 값(<see cref="DockPose.Flags"/>)의 비트: 사다리를 손에 듦.</summary>
        internal const byte HeldLadder = 1;

        // 절벽 위에 발을 디디고 섰는지. 사다리에 매달려 있거나 뛰는 중에는 찍지 않는다.
        private float CliffHeight()
        {
            var at = transform.InverseTransformPoint(_walker.transform.position);
            return at.z > CliffSouth && _walker.Grounded && !_walker.Climbing ? at.y : 0f;
        }

        private void Stamp()
        {
            float height = CliffHeight();
            if (!_seen.Top && height > HighTop)
            {
                _reachedLow = true;
                if (!_iTopped) DockLobby.AskTeam(DockAsk.Top);
                _iTopped = true;
            }
            else if (!_seen.Top && !_reachedLow && height > LowTop)
            {
                _reachedLow = true;
                Notify("1단에 올랐어요! 이제 사다리를 챙겨서 한 단 더 올라가요");
            }

            // 든 사다리가 모두에게 보이게 내 자리와 함께 보낸다.
            _walker.Flags = _held ? HeldLadder : (byte)0;
        }

        private void Notify(string text)
        {
            _notice = text;
            _noticeUntil = Time.unscaledTime + NoticeSeconds;
        }

        // 지금 할 일 한 줄.
        private string Goal()
        {
            if (_seen.Top) return "연습을 마쳤어요. 섬에서도 똑같이 하면 돼요";
            bool onLow = CliffHeight() > LowTop;
            foreach (var ladder in _team.Values)
                if (ladder != null && transform.InverseTransformPoint(ladder.Landing).y > HighTop) return "사다리를 [E]로 잡고 [W]로 꼭대기까지 올라가세요";
            if (_ladders > 0 && !_held) return "[1]을 눌러 사다리를 손에 드세요";
            if (_ladders > 0)
                return onLow ? "2단 절벽을 보고 [좌클릭]으로 사다리를 세우세요"
                    : "건물 북쪽 절벽 앞에서 [좌클릭]으로 사다리를 세우세요";
            if (_team.Count > 0)
                return onLow ? "타고 온 사다리 꼭대기에서 [우클릭 길게]로 사다리를 챙기세요" : "사다리를 [E]로 잡고 [W]로 1단까지 올라가세요";
            return CanCraft ? "작업대에서 [E]를 눌러 사다리를 만드세요" : "작업대 옆에서 나무와 줄을 주우세요. 가까이 가면 저절로 주워져요";
        }

        // ---------------- 화면 ----------------

        private void OnGUI()
        {
            if (_walker == null || !_walker.Begun || MenuOpen || GameUi.Covered) return;
            if (DockLobby.WindowOpen)
            {
                DrawWindow();
                return;
            }

            if (Event.current.type != EventType.Repaint) return;
            if (_guide) Panel();
            if (Time.unscaledTime < _noticeUntil) GameUi.Prompt(new Vector2(Screen.width * .5f, Screen.height * .24f), _notice, 16f);
            if (_walker.Climbing) return;

            if (_building >= 0f)
            {
                GameUi.WorldProgressRing(Hand(), _building / BuildSeconds, 0);
                return;
            }

            if (_reclaiming > 0f)
            {
                GameUi.WorldProgressRing(Hand(), _reclaiming / ReclaimSeconds, 0, false);
                return;
            }

            if (_spot.HasValue) GameUi.WorldMouse((_fromTop ? _spot.Value.Top : _spot.Value.Foot) + Vector3.up * 1.2f, true, false, "사다리 세우기");
            else if (_walker.NearLadder != null && IdOf(_walker.NearLadder) != 0) GameUi.WorldMouse(Hand(), false, true, "사다리 챙기기");
            else if (AtWorkbench) GameUi.WorldKey(_workbench, "E", false, "작업대 쓰기");
        }

        private Vector3 Hand() => _walker.transform.position + Vector3.up * 1.2f + _walker.transform.forward * .6f;

        // 왼쪽 위: 도장 두 칸, 지금 할 일, 가진 것.
        private void Panel()
        {
            float s = GameUi.Scale, w = 270f * s, pad = 14f * s;
            string goal = Goal();
            float goalHeight = GameUi.TextHeight(goal, 13f, w - pad * 2f);
            var box = new Rect(16f * s, 16f * s, w, 40f * s + goalHeight + 34f * s);
            GameUi.Rounded(box, new Color(GameUi.Ink.r, GameUi.Ink.g, GameUi.Ink.b, .8f), 10f * s);
            GameUi.Text(new Rect(box.x + pad, box.y + 8f * s, w, 26f * s), "함께 하는 사다리 연습", 15f, GameUi.Gold, TextAnchor.MiddleLeft, true);
            StampMark(new Rect(box.xMax - pad - 58f * s, box.y + 8f * s, 26f * s, 26f * s), "1", _seen.Made);
            StampMark(new Rect(box.xMax - pad - 26f * s, box.y + 8f * s, 26f * s, 26f * s), "2", _seen.Top);
            GameUi.Text(new Rect(box.x + pad, box.y + 40f * s, w - pad * 2f, goalHeight), goal, 13f, GameUi.Paper, TextAnchor.UpperLeft, false, true);
            GameUi.Text(new Rect(box.x + pad, box.yMax - 28f * s, w - pad * 2f, 20f * s), $"나무 {_wood}   줄 {_rope}   사다리 {_ladders}   [Tab] 가방", 12f, GameUi.Muted, TextAnchor.MiddleLeft);
        }

        internal static void StampMark(Rect r, string text, bool done)
        {
            float round = r.height * .5f;
            if (done) GameUi.Rounded(r, GameUi.Gold, round);
            else GameUi.Rounded(r, Texture2D.whiteTexture, GameUi.GoldLine, round, Mathf.Max(1f, 1.5f * GameUi.Scale));
            GameUi.Text(r, text, 13f, done ? GameUi.Ink : GameUi.Muted, TextAnchor.MiddleCenter, true);
        }

        private static float Flat(Vector3 gap) => gap.x * gap.x + gap.z * gap.z;
    }
}
