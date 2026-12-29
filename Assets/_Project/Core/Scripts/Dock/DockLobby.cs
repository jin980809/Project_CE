using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 대기실로 쓰는 선착장 씬과 아웃게임(방·준비·출발·옷)을 잇는 창구.
    /// 두 기능이 서로 직접 참조하지 않게 Core에 둔다. 아웃게임이 <see cref="Room"/>을 채우고, 선착장이 읽고 부른다.
    /// </summary>
    public static class DockLobby
    {
        public const string SceneName = "Dock";

        /// <summary>처음 만들 때 오래 걸리는 캐릭터 모델·옷·동작을 미리 읽어 둔다. 선착장이 등록하고, 아웃게임이 켜진 뒤 한 번 부른다.</summary>
        public static System.Action Warm { get; set; }

        /// <summary>지금 들어가 있는 방. 선착장 씬만 따로 Play하면 null(혼자 걸어 다니기만 한다).</summary>
        public static IDockRoom Room { get; set; }

        private static DockSoloTeam _solo;

        /// <summary>모두가 함께 쓰는 것(세운 사다리, 단체 목표, 기념품점 돈). 방이 없으면 이 PC 혼자 쓴다.</summary>
        public static DockTeamView Team => Room != null ? Room.Team : (_solo ??= new DockSoloTeam()).View;

        /// <summary>방장에게 부탁한다. 결과는 <see cref="Team"/>이 바뀌어 온다.</summary>
        public static void AskTeam(DockAsk what, int number = 0, LadderAnchor at = default)
        {
            if (Room != null) Room.AskTeam(what, number, at);
            else (_solo ??= new DockSoloTeam()).Ask(what, number, at);
        }

        /// <summary>출발하면 비행기가 떠나는 장면을 보여 주는 시간(초). 모든 PC가 이만큼 기다린 뒤 섬으로 넘어간다.</summary>
        public const float DepartSeconds = 8f;

        /// <summary>선착장의 작업대·가방 창이 열려 마우스를 쓰는 중. Esc를 받는 쪽은 메뉴를 여는 대신 이것을 false로 바꿔 창을 닫는다.</summary>
        public static bool WindowOpen { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Room = null;
            _solo = null;
            WindowOpen = false;
        }
    }

    public interface IDockRoom
    {
        /// <summary>방에 있는 사람들(방장이 맨 앞). 바뀔 때마다 새 목록이 된다.</summary>
        IReadOnlyList<DockPerson> People { get; }

        /// <summary>메뉴나 옷 고르기가 열려 있어 마우스를 화면이 쓰는 중. 이때는 걷지 않는다.</summary>
        bool MenuOpen { get; }

        bool WardrobeOpen { get; }

        /// <summary>Esc 메뉴를 보일 때.</summary>
        bool PauseOpen { get; }

        /// <summary>메뉴에 적을 방 정보(방 이름, 인원, 공개 여부).</summary>
        string Info { get; }

        /// <summary>이미 출발한 방에 늦게 와서 혼자 있는지. 준비 대신 바로 섬으로 들어간다.</summary>
        bool Late { get; }

        /// <summary>출발했고, 비행기가 떠나는 장면을 보여 줄 때.</summary>
        bool Departing { get; }

        /// <summary>이 계정이 이 PC에서 아직 한 번도 섬으로 떠난 적이 없는지. 이때만 연습 안내를 보여 준다.</summary>
        bool FirstTrip { get; }

        /// <summary>출발 안내판에서 지금 할 수 있는 일(예: "준비", "출발"). 아직 못 하면 그 까닭.</summary>
        string BoardLabel { get; }

        /// <summary>내가 밝힌 섬 지도(안 밝힌 곳은 투명). 아직 없거나 보여 줄 수 없으면 null.</summary>
        Texture MapPicture { get; }

        /// <summary>내가 처음 가는 섬인지.</summary>
        bool MapNew { get; }

        bool MapLoading { get; }

        /// <summary>그 사람의 섬 준비 진행률(0~1).</summary>
        float Prep(DockPerson person);

        bool TryGetPose(int id, out DockPose pose);

        void SendPose(DockPose pose);

        /// <summary>모두가 함께 쓰는 것. 바뀔 때마다 새 객체가 된다.</summary>
        DockTeamView Team { get; }

        void AskTeam(DockAsk what, int number, LadderAnchor at);

        /// <summary>출발 안내판을 눌렀다: 방장은 출발, 참가자는 준비 ↔ 준비 취소, 늦게 온 사람은 섬으로.</summary>
        void UseBoard();

        void OpenWardrobe();

        /// <summary>Esc 메뉴를 연다. 아직 선착장이 열리는 중이면 무시한다.</summary>
        void OpenMenu();

        /// <summary>메뉴와 옷 고르기를 닫고 다시 걷는다.</summary>
        void CloseMenu();

        /// <summary>방에서 나가 방 목록으로 돌아간다. 방장이면 방이 닫힌다.</summary>
        void Leave();

        /// <summary>방에서 나오고 게임을 끈다.</summary>
        void Quit();
    }
}
