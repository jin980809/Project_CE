using System.Collections.Generic;
using ProjectCE.Core;
using ProjectCE.Features.Hunting;
using ProjectCE.Shared.UI;
using UnityEngine;

namespace ProjectCE.Features.Dock
{
    /// <summary>
    /// 선착장이 대기실일 때의 일: 방 사람들을 세우고, 내 자리를 알리고, 옷걸이·출발 안내판을 [E]로 쓰게 하고, 머리 위에 이름과 준비 상태를 띄운다.
    /// 방 없이 씬만 따로 켰으면(<see cref="DockLobby.Room"/>이 null) 아무것도 하지 않는다.
    /// </summary>
    [DefaultExecutionOrder(-20)] // 내 캐릭터(DockWalker)보다 먼저 자리를 정한다.
    public sealed class DockCrew : MonoBehaviour
    {
        // 자리를 알리는 간격(초).
        private const float SendGap = .1f;
        private const float WardrobeReach = 2.2f, BoardReach = 2.6f, ListReach = 5f;
        private const float NameHeight = 2.05f, NameDistance = 40f;

        [SerializeField] private DockWalker _walker;
        [Tooltip("옷걸이. 가까이서 [E]를 누르면 옷 고르기")]
        [SerializeField] private Transform _wardrobe;
        [Tooltip("출발 안내판. 가까이서 [E]를 누르면 준비·출발")]
        [SerializeField] private Transform _board;

        private readonly Dictionary<int, DockRemote> _remotes = new Dictionary<int, DockRemote>();
        private readonly List<int> _gone = new List<int>();
        private IReadOnlyList<DockPerson> _shown;
        private float _sendIn;
        private DockGuideArrow _arrow;

        private static IDockRoom Room => DockLobby.Room;

        private void Update()
        {
            var room = Room;
            if (room == null || _walker == null) return;
            if (!ReferenceEquals(room.People, _shown))
            {
                _shown = room.People;
                Rebuild();
            }

            foreach (var pair in _remotes)
                if (room.TryGetPose(pair.Key, out var pose)) pair.Value.Set(pose);

            GuideToBoard(room);
            if (!_walker.Begun) return;
            _sendIn -= Time.unscaledDeltaTime;
            if (_sendIn <= 0f)
            {
                _sendIn = SendGap;
                room.SendPose(_walker.Pose);
            }

            if (room.MenuOpen || DockLobby.WindowOpen || _walker.Climbing || _walker.Sitting || !HuntInput.InteractPressed) return;
            if (Near(_wardrobe, WardrobeReach)) room.OpenWardrobe();
            else if (Near(_board, BoardReach)) room.UseBoard();
        }

        // 아직 준비하지 않은 참가자에게 출발 안내판 쪽을 가리킨다. 방장은 준비가 없어서 보이지 않는다.
        private void GuideToBoard(IDockRoom room)
        {
            if (_arrow == null)
            {
                if (_board == null) return;
                _arrow = DockGuideArrow.Create(transform, _walker.transform, _board, GetComponent<DockSite>());
            }

            bool waiting = false;
            foreach (var person in _shown)
                if (person.IsMe) waiting = !person.IsHost && !person.Ready;
            _arrow.Visible = waiting && _walker.Begun && !room.MenuOpen && !_walker.Climbing && !Near(_board, BoardReach);
        }

        // 명단이 바뀌었다: 새로 온 사람을 만들고, 옷을 갈아입히고, 나간 사람을 지운다.
        private void Rebuild()
        {
            _gone.Clear();
            _gone.AddRange(_remotes.Keys);
            for (int seat = 0; seat < _shown.Count; seat++)
            {
                var person = _shown[seat];
                if (person.IsMe)
                {
                    _walker.Wear(person.Look);
                    _walker.Place(seat);
                    continue;
                }

                _gone.Remove(person.Id);
                if (_remotes.TryGetValue(person.Id, out var remote)) remote.Wear(person.Look);
                else _remotes.Add(person.Id, DockRemote.Create(transform, person));
            }

            foreach (int id in _gone)
            {
                Destroy(_remotes[id].gameObject);
                _remotes.Remove(id);
            }
        }

        private bool Near(Transform spot, float reach)
        {
            if (spot == null) return false;
            var gap = spot.position - _walker.transform.position;
            return Mathf.Abs(gap.y) < 2.5f && new Vector2(gap.x, gap.z).sqrMagnitude < reach * reach;
        }

        // ---------------- 화면 ----------------

        private void OnGUI()
        {
            var room = Room;
            if (room == null || _shown == null || GameUi.Covered || Event.current.type != EventType.Repaint) return;
            if (_walker == null || !_walker.Begun) return;
            foreach (var person in _shown)
                if (!person.IsMe && _remotes.TryGetValue(person.Id, out var remote) && remote.isActiveAndEnabled) Name(person, remote.transform);

            if (room.MenuOpen || DockLobby.WindowOpen) return;
            if (Near(_wardrobe, WardrobeReach)) GameUi.WorldKey(_wardrobe.position, "E", false, "옷 고르기");
            else if (Near(_board, BoardReach)) GameUi.WorldKey(_board.position, "E", false, room.BoardLabel);
            if (Near(_board, ListReach)) List();
            else MyState();
            GameUi.Prompt(new Vector2(Screen.width * .5f, Screen.height - 28f * GameUi.Scale), "[Esc] 메뉴");
        }

        private static string State(DockPerson person)
        {
            float prep = Room.Prep(person);
            if (prep < 1f) return $"준비 중 {Mathf.FloorToInt(prep * 100f)}%";
            return Room.Late ? "출발 가능" : person.IsHost ? "방장" : person.Ready ? "준비 완료" : "준비 가능";
        }

        // 머리 위에는 짧게(기획 배치도): 준비 중 42% → ✓ → 준비 ✓. 굵은 체크(✔)는 글꼴에 없어 같은 체크를 쓴다.
        private static string Mark(DockPerson person) =>
            Room.Prep(person) < 1f ? State(person) : person.Ready ? "준비 ✓" : "✓";

        private byte Stamps(DockPerson person) =>
            person.IsMe ? _walker.Flags : Room.TryGetPose(person.Id, out var pose) ? pose.Flags : (byte)0;

        private static Color StateColor(DockPerson person) =>
            Room.Prep(person) < 1f ? GameUi.Muted : person.IsHost || person.Ready ? GameUi.Good : GameUi.Gold;

        private static void Name(DockPerson person, Transform body)
        {
            var view = Camera.main;
            if (view == null) return;
            var at = view.WorldToScreenPoint(body.position + Vector3.up * NameHeight);
            if (at.z <= 0f || at.z > NameDistance) return;
            float s = GameUi.Scale, x = at.x - 150f * s, y = Screen.height - at.y;
            GameUi.Text(new Rect(x, y - 38f * s, 300f * s, 20f * s), person.Nickname, 14, GameUi.Paper, TextAnchor.MiddleCenter, true);
            GameUi.Text(new Rect(x, y - 19f * s, 300f * s, 18f * s), Mark(person), 12, StateColor(person), TextAnchor.MiddleCenter, true);
        }

        // 화면 위 가운데: 내 상태. 준비가 끝나면 어디로 가야 하는지 알려 준다.
        private void MyState()
        {
            foreach (var person in _shown)
            {
                if (!person.IsMe) continue;
                string text = Room.Prep(person) < 1f ? "섬 " + State(person)
                    : Room.Late ? "친구들은 이미 섬에 있어요. 출발 안내판에서 들어가세요"
                    : person.IsHost ? "출발 안내판에서 출발할 수 있어요"
                    : person.Ready ? "준비 완료! 방장이 출발하기를 기다려요" : "출발 안내판에서 준비해 주세요";
                GameUi.Prompt(new Vector2(Screen.width * .5f, 30f * GameUi.Scale), text);
                return;
            }
        }

        // 안내판 가까이: 모두의 상태와 사다리 연습 도장.
        private void List()
        {
            float s = GameUi.Scale, row = 26f * s, w = 350f * s, mark = 18f * s, h = row * _shown.Count + 52f * s;
            var box = new Rect((Screen.width - w) * .5f, 16f * s, w, h);
            GameUi.Rounded(box, new Color(GameUi.Ink.r, GameUi.Ink.g, GameUi.Ink.b, .85f), 10f * s);
            GameUi.Text(new Rect(box.x, box.y + 8f * s, w, 26f * s), "출발 안내", 15, GameUi.Gold, TextAnchor.MiddleCenter, true);
            for (int i = 0; i < _shown.Count; i++)
            {
                var line = new Rect(box.x + 18f * s, box.y + 40f * s + row * i, w - 36f * s, row);
                GameUi.Text(line, _shown[i].Nickname, 13, GameUi.Paper, TextAnchor.MiddleLeft, _shown[i].IsMe);
                byte stamps = Stamps(_shown[i]);
                float markY = line.y + (row - mark) * .5f;
                DockPractice.StampMark(new Rect(line.x + 176f * s, markY, mark, mark), "1", (stamps & DockPractice.MadeStamp) != 0);
                DockPractice.StampMark(new Rect(line.x + 198f * s, markY, mark, mark), "2", (stamps & DockPractice.TopStamp) != 0);
                GameUi.Text(line, State(_shown[i]), 13, StateColor(_shown[i]), TextAnchor.MiddleRight, true);
            }
        }
    }
}
