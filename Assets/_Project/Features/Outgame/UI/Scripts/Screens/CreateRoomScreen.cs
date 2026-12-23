using System.Collections.Generic;
using System.Linq;
using ProjectCE.Core.Api;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectCE.Features.Outgame
{
    /// <summary>
    /// 로비 생성하기 팝업(와이어프레임 4p "내 섬 설정"), 플레이 로비 위에 뜬다.
    /// - 내 섬 3칸: 칸을 눌러 고르기, 빈 칸을 눌러 새 섬 만들기, X로 삭제(두 번).
    /// - 방 이름(비우면 섬 이름), 공개/비공개 버튼(비공개일 때만 비밀번호 칸이 켜짐).
    /// - 만들기 → 방을 열고 대기실로. 취소 → 플레이 로비로.
    /// 공개/비공개는 방을 열 때만 정한다. 바꾸려면 방을 다시 연다(12/11 결정).
    /// </summary>
    public sealed class CreateRoomScreen : OutgameScreen
    {
        [SerializeField] private WorldRowView[] _slots;
        [SerializeField] private InputField _roomName;
        [SerializeField] private Button _access;
        [SerializeField] private InputField _password;
        [SerializeField] private Button _create;
        [SerializeField] private Button _cancel;

        private long _selectedWorldId;
        private long _deleteArmedWorldId;
        private bool _private;

        // 빈 칸을 눌러 새 섬을 만들 때, 만들기 전 섬 번호들. 새로 받은 목록에서 처음 보는 섬을 골라 준다.
        private HashSet<long> _beforeCreate;

        public override OutgameStep Step => OutgameStep.CreateRoom;

        protected override void OnBind()
        {
            Click(_cancel, Flow.BackToLobby);
            Click(_access, () =>
            {
                _private = !_private;
                Refresh();
            });
            Click(_create, () =>
            {
                var world = SelectedWorld();
                Flow.Run(() => Flow.CreateRoom.OpenRoomAsync(world, Value(_roomName), _private, Value(_password)));
            });
        }

        public override void OnShow()
        {
            _deleteArmedWorldId = 0;
            _beforeCreate = null;
            _private = false;
            if (_roomName != null)
            {
                _roomName.text = "";
            }

            if (_password != null)
            {
                _password.text = "";
            }
        }

        public override void OnEscape() => Flow.BackToLobby();

        public override void Refresh()
        {
            var create = Flow.CreateRoom;
            var worlds = create.Worlds;

            // 방금 만든 섬을 고른다.
            if (_beforeCreate != null)
            {
                var made = worlds.FirstOrDefault(w => !_beforeCreate.Contains(w.WorldId));
                if (made != null)
                {
                    _selectedWorldId = made.WorldId;
                    _beforeCreate = null;
                }
            }

            // 고른 섬이 지워졌으면 고르기를 푼다. 하나뿐이면 알아서 고른다.
            if (worlds.All(w => w.WorldId != _selectedWorldId))
            {
                _selectedWorldId = worlds.Count == 1 ? worlds[0].WorldId : 0;
            }

            if (_slots != null)
            {
                for (var i = 0; i < _slots.Length; i++)
                {
                    var slot = _slots[i];
                    if (slot == null)
                    {
                        continue;
                    }

                    if (i < worlds.Count)
                    {
                        var world = worlds[i];
                        slot.Set(world, create.MapOf(world), world.WorldId == _selectedWorldId, world.WorldId == _deleteArmedWorldId,
                            () => Select(world), () => Delete(world));
                    }
                    else
                    {
                        slot.SetEmpty(CreateWorld);
                    }

                    // 섬은 서버 제한(3개)까지만. 칸이 더 많아도 남는 칸은 숨긴다.
                    slot.gameObject.SetActive(i < CreateRoomStep.MaxWorlds);
                }
            }

            SetButtonText(_access, _private ? "비공개" : "공개");
            if (_password != null)
            {
                _password.interactable = _private;
                if (!_private && _password.text.Length > 0)
                {
                    _password.text = "";
                }
            }

            if (_create != null)
            {
                _create.interactable = SelectedWorld() != null;
            }
        }

        private WorldSummary SelectedWorld() => Flow.CreateRoom.Worlds.FirstOrDefault(w => w.WorldId == _selectedWorldId);

        private void Select(WorldSummary world)
        {
            _selectedWorldId = world.WorldId;
            _deleteArmedWorldId = 0;
            Refresh();
        }

        private void CreateWorld()
        {
            if (!Flow.CreateRoom.CanCreateWorld)
            {
                return;
            }

            _deleteArmedWorldId = 0;
            _beforeCreate = new HashSet<long>(Flow.CreateRoom.Worlds.Select(w => w.WorldId));
            Flow.Run(Flow.CreateRoom.CreateNextWorldAsync);
        }

        private void Delete(WorldSummary world)
        {
            if (_deleteArmedWorldId != world.WorldId)
            {
                _deleteArmedWorldId = world.WorldId;
                Refresh();
                return;
            }

            _deleteArmedWorldId = 0;
            Flow.Run(() => Flow.CreateRoom.DeleteWorldAsync(world));
        }
    }
}
