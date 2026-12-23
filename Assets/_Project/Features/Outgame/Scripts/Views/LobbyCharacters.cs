using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Outgame
{
    /// <summary>
    /// 대기실 명단대로 캐릭터를 땅에 세운다. 들어오면 나타나 인사하고, 준비하면 환호하고, 나가면 사라진다.
    /// 자리(순서)는 화면의 자리 칸(SeatView)과 같고, 앞사람이 나가 자리가 당겨지면 캐릭터도 옮긴다.
    /// 모델은 Core의 CharacterModels에서 받고, 각자 고른 꾸미기 옷을 입힌다(CharacterDresser).
    /// </summary>
    public sealed class LobbyCharacters : MonoBehaviour
    {
        private sealed class Entry
        {
            public GameObject Root;
            public LobbyCharacter Character;
            public GameObject Model;
            public CharacterLook Look;
            public bool Ready;
        }

        [SerializeField] private OutgameFlow _flow;
        [SerializeField] private OutgameCameraRig _rig;
        [SerializeField] private AnimationClip _idle;
        [Tooltip("내가 있는 대기실에 누가 들어왔을 때")]
        [SerializeField] private AnimationClip _greet;
        [Tooltip("준비를 눌렀을 때")]
        [SerializeField] private AnimationClip _ready;

        private readonly Dictionary<string, Entry> _entries = new Dictionary<string, Entry>();
        private readonly HashSet<string> _present = new HashSet<string>();
        private readonly List<string> _gone = new List<string>();
        private bool _modelMissing;

        private void OnEnable()
        {
            if (_flow != null)
            {
                _flow.Changed += Refresh;
            }
        }

        private void OnDisable()
        {
            if (_flow != null)
            {
                _flow.Changed -= Refresh;
            }

            Clear();
        }

        private void Refresh()
        {
            // 알림을 도는 중에 꺼지면(선착장을 열 때) 그 알림이 한 번 더 온다. 꺼진 채로 세우지 않는다.
            if (!isActiveAndEnabled)
            {
                return;
            }

            // 섬으로 넘어가는 동안(InGame)에도 로딩 화면이 덮을 때까지 그대로 세워 둔다.
            var shown = _flow.Current == OutgameStep.WaitingRoom || _flow.Current == OutgameStep.InGame;
            if (!shown || _rig == null)
            {
                Clear();
                return;
            }

            var members = _flow.Room.Members;
            var me = _flow.Me?.Nickname;
            // 내가 막 들어왔을 때 이미 있던 사람들까지 한꺼번에 인사하지 않게 한다.
            var greetNew = _entries.Count > 0;
            _present.Clear();
            for (var seat = 0; seat < members.Count; seat++)
            {
                var spot = _rig.LobbySpot(seat);
                if (spot == null)
                {
                    break;
                }

                var member = members[seat];
                // 내 옷은 방장을 거쳐 돌아오기를 기다리지 않고 고른 즉시 보여 준다.
                var look = member.Nickname == me ? _flow.Wardrobe.Look : member.Look;
                // 닉네임은 겹치지 않지만, 이름을 못 받은 손님 등으로 겹쳐도 한 명씩 서게 번호를 붙인다.
                var key = member.Nickname ?? "";
                while (!_present.Add(key))
                {
                    key += "+";
                }

                if (!_entries.TryGetValue(key, out var entry))
                {
                    entry = Spawn(seat, look.Worn);
                    if (entry == null)
                    {
                        return;
                    }

                    entry.Ready = member.Ready;
                    _entries.Add(key, entry);
                    if (greetNew)
                    {
                        entry.Character.Play(_greet);
                    }
                }

                entry.Root.transform.SetPositionAndRotation(spot.position, spot.rotation);
                if (member.Ready && !entry.Ready)
                {
                    entry.Character.Play(_ready);
                }

                entry.Ready = member.Ready;

                if (!look.Equals(entry.Look))
                {
                    entry.Look = look;
                    entry.Character.Wear(look.Worn);
                    CharacterDresser.Dress(entry.Model, look);
                }
            }

            RemoveGone();
        }

        private Entry Spawn(int seat, TravelWear wear)
        {
            if (_modelMissing)
            {
                return null;
            }

            var root = new GameObject("LobbyCharacter");
            root.transform.SetParent(transform, false);
            var model = CharacterModels.Create(root.transform, new TravelWear((byte)(wear.Mask & ~TravelWear.Shoes)));
            if (model == null)
            {
                // 모델이 없어도 대기실은 쓸 수 있어야 한다. 상태가 바뀔 때마다 경고가 쌓이지 않게 한 번만 알린다.
                _modelMissing = true;
                Destroy(root);
                Debug.LogWarning("[Outgame] 플레이어 모델을 만들지 못해 대기실에 캐릭터를 세우지 않습니다.", this);
                return null;
            }

            var character = root.AddComponent<LobbyCharacter>();
            character.Init(model.GetComponentInChildren<Animator>(), _idle, seat * 3.1f);
            character.SetShoes(CharacterModels.WearShoes(model));
            character.Wear(wear);
            return new Entry { Root = root, Model = model, Character = character };
        }

        private void RemoveGone()
        {
            _gone.Clear();
            foreach (var key in _entries.Keys)
            {
                if (!_present.Contains(key))
                {
                    _gone.Add(key);
                }
            }

            foreach (var key in _gone)
            {
                Destroy(_entries[key].Root);
                _entries.Remove(key);
            }
        }

        private void Clear()
        {
            foreach (var entry in _entries.Values)
            {
                if (entry.Root != null)
                {
                    Destroy(entry.Root);
                }
            }

            _entries.Clear();
        }
    }
}
