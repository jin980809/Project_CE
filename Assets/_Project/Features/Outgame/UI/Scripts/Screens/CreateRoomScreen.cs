using System.Linq;
using ProjectCE.Core.Api;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectCE.Features.Outgame
{
    /// <summary>
    /// 방 생성하기: 1) 내 월드 고르기·새로 만들기·삭제 2) 방 이름, 공개/비공개(+비밀번호) → 방 열기.
    /// </summary>
    public sealed class CreateRoomScreen : OutgameScreen
    {
        [SerializeField] private Button _back;

        [Header("1. 월드")]
        [SerializeField] private Text _worldCount;
        [SerializeField] private RectTransform _worldList;
        [SerializeField] private WorldRowView _worldTemplate;
        [SerializeField] private Text _worldEmpty;
        [SerializeField] private InputField _newWorldName;
        [SerializeField] private Button _createWorld;

        [Header("2. 방 설정")]
        [SerializeField] private InputField _roomName;
        [SerializeField] private Toggle _public;
        [SerializeField] private Toggle _private;
        [SerializeField] private GameObject _passwordRow;
        [SerializeField] private InputField _roomPassword;
        [SerializeField] private Text _selected;
        [SerializeField] private Button _open;

        private long _selectedWorldId;
        private long _deleteArmedWorldId;

        public override OutgameStep Step => OutgameStep.CreateRoom;

        private bool IsPrivate => _private != null && _private.isOn;

        protected override void OnBind()
        {
            Click(_back, Flow.BackToMultiplayer);
            Click(_createWorld, () => Flow.Run(() => Flow.CreateRoom.CreateWorldAsync(Value(_newWorldName))));
            Click(_open, () =>
            {
                var world = SelectedWorld();
                Flow.Run(() => Flow.CreateRoom.OpenRoomAsync(world, Value(_roomName), IsPrivate, Value(_roomPassword)));
            });
            if (_private != null)
            {
                _private.onValueChanged.AddListener(_ => Refresh());
            }
        }

        public override void OnShow()
        {
            _deleteArmedWorldId = 0;
            if (_newWorldName != null && string.IsNullOrEmpty(_newWorldName.text))
            {
                _newWorldName.text = "새 월드";
            }

            if (_public != null)
            {
                _public.isOn = true;
            }

            if (_roomPassword != null)
            {
                _roomPassword.text = "";
            }
        }

        public override void Refresh()
        {
            var create = Flow.CreateRoom;
            var worlds = create.Worlds;

            // 고른 월드가 지워졌으면 고르기를 푼다. 하나뿐이면 알아서 고른다.
            if (worlds.All(w => w.WorldId != _selectedWorldId))
            {
                _selectedWorldId = worlds.Count == 1 ? worlds[0].WorldId : 0;
            }

            SetText(_worldCount, $"내 월드 {worlds.Count}/{CreateRoomStep.MaxWorlds}");
            SetActive(_worldEmpty, worlds.Count == 0);
            Rebuild(_worldList, _worldTemplate, worlds.Count, (row, i) =>
            {
                var world = worlds[i];
                row.Set(world, world.WorldId == _selectedWorldId, world.WorldId == _deleteArmedWorldId,
                    () => Select(world), () => Delete(world));
            });

            if (_createWorld != null)
            {
                _createWorld.interactable = create.CanCreateWorld;
            }

            SetActive(_passwordRow, IsPrivate);
            var selected = SelectedWorld();
            SetText(_selected, selected == null ? "월드를 고르세요. (방 이름이 비면 월드 이름을 씁니다)" : $"고른 월드: {selected.Name}");
            if (_open != null)
            {
                _open.interactable = selected != null;
            }
        }

        private WorldSummary SelectedWorld() => Flow.CreateRoom.Worlds.FirstOrDefault(w => w.WorldId == _selectedWorldId);

        private void Select(WorldSummary world)
        {
            _selectedWorldId = world.WorldId;
            _deleteArmedWorldId = 0;
            Refresh();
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
