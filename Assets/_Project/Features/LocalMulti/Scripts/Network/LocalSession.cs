using ProjectCE.Core;
using ProjectCE.Core.Api;
using UnityEngine;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 로컬(같은 공유기) 멀티 한 판의 값. 로비 씬 → 섬 씬으로 넘어갈 때 씬 오브젝트로는 넘길 수 없어서 static으로 둔다.
    /// 방장은 방을 열 때, 참가자는 접속 인증(<see cref="LocalAuthenticator"/>)에서 방장이 보내 준 값으로 채운다.
    /// </summary>
    public static class LocalSession
    {
        /// <summary>한 방 최대 인원.</summary>
        public const int MaxPlayers = RoomLimits.MaxPlayers;

        /// <summary>게임 접속 포트(KCP, UDP). 방 찾기 포트(47777)와 다르다.</summary>
        public const ushort GamePort = 7777;

        /// <summary>
        /// 접속 규칙이 바뀌면 올린다. 버전이 다른 빌드끼리는 방 목록에 보이지 않고 참가도 거절된다.
        /// 섬 생성 규칙(IslandMapGenerator.GenVersion)이 다르면 같은 시드라도 섬이 달라지므로 그것도 함께 비교한다.
        /// </summary>
        public const int ProtocolVersion = 29; // 2: 방장 판정 메시지(참가표, 물고기 잡기 등) 추가, 3: 바닥 아이템 남은 시간, 땅 파기·판자 건축, 4: 동물 종별 뼈 무더기, 남은 내구도, 5: 땅에 세운 횃불, 6: 찍어서 쓰러지는 나무·캐는 바위, 7: 찍을 때마다 파이는 나무·깨지는 바위, 8: 여러 개 한 번에 제작·만들어 본 제작법, 9: 정찰 망루·뗏목, 10: 뗏목 돛, 11: 성능 기록 함께 하기, 12: 코코넛 깨기·껍데기 물 끓이기, 열매 덤불 비율·꺾은 횟수 공유, 버린 사람 구분하는 자동 줍기, 탈출에 세지 않는 미량 통, 13: feature/mapgenerator의 줍는 돌이 쓴다, 14: 이름표 색·채팅 40자·닉네임 한글 8자, 15: 흙 쌓기, 16: 문 높이 2m, 17: 침대·모두 자면 아침, 텐트·돌망치 삭제, 18: 회수한 재료를 방장이 바닥에 떨어뜨림, 19: 배낭에 걸린 도구·손에 보이는 도구, 20: GDD 12-25 맞추기(처음 준 연료통·뗏목에 싣기, 엔딩 버튼), 21: 그루터기 파내기, 도끼로 모닥불 회수, 22: 냄비 요리, 한 칸 개수 시트대로, 횃불 내구도, 물에 뜨는 바닥 아이템, 23: 깨어나 일어나는 동작(GetUp), 껍데기에 담긴 정제수·소금물, 24: 비스듬한 통나무 묶음과 맞춤 판 길이, 25: 종류별 날고기 11종과 구운 통게, 잡은 물고기 종류, 26: 강에는 강꼬치고기·연어, 바다에는 농어·연어, 27: 프라이팬과 대표 요리, 들고 하는 조리와 불 옆에 놓이는 요리, 28: 정제기 칸 셋(물·빈 그릇·소금), 29: 농사·목축과 그 동작·효과

        private const string NicknameKey = "ProjectCE.LocalMulti.Nickname";

        /// <summary>이번 판 섬 시드. 0이면 아직 없음.</summary>
        public static ulong Seed { get; set; }

        /// <summary>방 안에서 내 자리 번호(0 = 방장). 스폰 위치를 옆으로 벌리는 데 쓴다.</summary>
        public static int Slot { get; set; }

        /// <summary>방 이름(방 찾기 목록에 보임).</summary>
        public static string RoomName { get; set; } = "";

        /// <summary>방장이 정해 준 최종 닉네임(같은 이름이 있으면 뒤에 (2)가 붙음).</summary>
        public static string ConfirmedNickname { get; set; } = "";

        /// <summary>
        /// 방장: 로비 서버의 방 번호. 0이 아니면 참가자는 참가표를 내야 하고, 방장이 로비 API로 확인해 계정을 안다(A1).
        /// 0이면 같은 공유기 방(로비를 거치지 않음)이라 참가표 없이 손님으로 받는다.
        /// 접속을 다시 시도해도(ResetGame) 남아야 해서 따로 둔다.
        /// </summary>
        public static long LobbyRoomId { get; private set; }

        /// <summary>참가자: 로비에서 받은 참가표. 없으면 빈 문자열.</summary>
        public static string JoinTicket { get; private set; } = "";

        /// <summary>아웃게임(로비 서버)을 거쳐 왔을 때 채운다. 같은 공유기 방 화면에서 열거나 참가하면 비운다.</summary>
        public static void SetLobby(long roomId, string ticket)
        {
            LobbyRoomId = roomId;
            JoinTicket = ticket ?? "";
        }

        /// <summary>로비로 돌아왔을 때 보여 줄 안내(접속 실패, 방장 종료 등). 보여 주고 나면 비운다.</summary>
        public static string LastMessage { get; set; }

        /// <summary>
        /// 저장해 둔 닉네임. 처음이면 "생존자1234"처럼 만들어 저장한다.
        /// ParrelSync 클론은 같은 PC라 PlayerPrefs를 같이 쓰므로, 두 창이 같은 이름이면 방장이 뒤에 (2)를 붙여 구분한다.
        /// </summary>
        public static string Nickname
        {
            get
            {
                var saved = PlayerPrefs.GetString(NicknameKey, "");
                if (!string.IsNullOrWhiteSpace(saved)) return saved;
                var made = "생존자" + Random.Range(1000, 10000);
                PlayerPrefs.SetString(NicknameKey, made);
                return made;
            }
            set
            {
                var clean = CleanNickname(value);
                if (clean.Length == 0) return;
                PlayerPrefs.SetString(NicknameKey, clean);
                PlayerPrefs.Save();
            }
        }

        /// <summary>앞뒤 공백을 빼고 최대 길이(한글 8자, 영문 16자)로 자른다. 2자 미만이면 빈 문자열.</summary>
        public static string CleanNickname(string value)
        {
            var clean = NicknameRules.Cut((value ?? "").Trim().Replace("\n", "").Replace("\r", "")).Trim();
            return clean.Length < NicknameRules.MinChars ? "" : clean;
        }

        /// <summary>한 판이 끝나면(로비로 돌아오면) 비운다. 닉네임과 안내 문구는 남긴다.</summary>
        public static void ResetGame()
        {
            Seed = 0;
            Slot = 0;
            RoomName = "";
            ConfirmedNickname = "";
        }

        // 도메인 리로드를 끈 에디터 설정에서도 이전 플레이 값이 남지 않게 한다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay()
        {
            ResetGame();
            SetLobby(0, null);
            LastMessage = null;
        }
    }
}
