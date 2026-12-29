using System;
using System.Collections.Generic;
using ProjectCE.Core;

namespace ProjectCE.Features.Outgame
{
    /// <summary>
    /// 아웃게임이 Mirror에 시키는 일. 방장 = StartHost, 참가자 = StartClient, 그리고 대기실 상태 주고받기.
    /// 인터페이스로 둔 이유: 인게임 NetworkManager가 정해지면 구현만 바꾸고 아웃게임 흐름은 그대로 쓰려고.
    /// </summary>
    public interface ISessionNetwork
    {
        /// <summary>방장으로 켜져 있는지.</summary>
        bool IsHosting { get; }

        /// <summary>방장일 때 지금 접속한 인원 (방장 포함). 하트비트로 서버에 알린다.</summary>
        int PlayerCount { get; }

        /// <summary>다른 사람이 접속할 수 있게 방에 등록할 이 PC의 주소.</summary>
        string LocalAddress { get; }

        /// <summary>대기실에 있는 사람들. 방장이 보내 준 마지막 상태.</summary>
        IReadOnlyList<RoomMember> Members { get; }

        /// <summary>내 접속 번호(<see cref="RoomMember.Id"/>). 아직 명단을 못 받았으면 -1.</summary>
        int MyId { get; }

        /// <summary>선착장에서 내가 선 자리와 섬 준비 진행률(0~1)을 알린다. 자주 부르고, 잃어버려도 다음 것이 덮는다.</summary>
        void SendPose(DockPose pose, float prep);

        /// <summary>그 사람이 마지막으로 알린 자리와 섬 준비 진행률. 아직 없으면 false.</summary>
        bool TryGetPose(int id, out DockPose pose, out float prep);

        /// <summary>선착장에서 모두가 함께 쓰는 것. 방장이 보내 준 마지막 상태.</summary>
        DockTeamView Team { get; }

        /// <summary>선착장의 공동 상태를 바꿔 달라고 방장에게 부탁한다.</summary>
        void AskTeam(DockAsk what, int number, LadderAnchor at);

        /// <summary>방장이 출발했는지. (출발 뒤에 들어온 사람은 준비하면 바로 합류)</summary>
        bool GameStarted { get; }

        /// <summary>대기실 상태(Members, GameStarted)가 바뀌었다.</summary>
        event Action RoomStateChanged;

        /// <summary>참가자 연결이 끊겼을 때 (방장 종료, 접속 실패 포함). 직접 Stop한 경우는 오지 않는다.</summary>
        event Action Disconnected;

        /// <summary>방장으로 켠다. 켜지 못하면 false.</summary>
        bool StartHost(ushort port, string nickname, CharacterLook look);

        /// <summary>방장에게 접속을 시작한다. 실패는 나중에 Disconnected로 온다. ticket은 로비에서 받은 참가표.</summary>
        void StartClient(string address, ushort port, string nickname, string ticket, CharacterLook look);

        /// <summary>방장: 참가자가 대기실에 들어왔다(접속 번호, 참가표). 참가표는 아직 확인하지 않은 값이다.</summary>
        event Action<int, string> GuestArrived;

        /// <summary>방장: 그 참가자에게 본인 지도를 보낸다. 이미 나갔으면 아무것도 하지 않는다.</summary>
        void SendMap(int connectionId, WaitingMap map);

        /// <summary>참가자: 방장이 내 지도를 보내 줬다.</summary>
        event Action<WaitingMap> MapReceived;

        /// <summary>준비 / 준비 취소를 방장에게 알린다.</summary>
        void SetReady(bool ready);

        /// <summary>갈아입은 옷을 방장에게 알린다. 접속 전이면 접속할 때 같이 보낸다.</summary>
        void SetLook(CharacterLook look);

        /// <summary>방장: 출발. 모두에게 알린다.</summary>
        void StartGame();

        /// <summary>방장이든 참가자든 끈다.</summary>
        void Stop();

        /// <summary>
        /// 섬으로 넘어가기 전: 끄고, 대기실용으로 만든 NetworkManager도 없앤다.
        /// 남아 있으면 로비 씬의 섬용 NetworkManager가 "중복"으로 지워진다(Mirror는 하나만 둔다).
        /// </summary>
        void Release();

        /// <summary>매 프레임 부른다. 접속·끊김을 확인하고, 방장이면 나간 사람을 명단에서 뺀다.</summary>
        void Tick();
    }
}
