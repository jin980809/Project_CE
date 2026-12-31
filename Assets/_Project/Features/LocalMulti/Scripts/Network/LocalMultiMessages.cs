using Mirror;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>로컬 멀티에서 주고받는 메시지 모음. Mirror Weaver가 직렬화 코드를 만든다.</summary>
    public static class LocalMultiMessages
    {
        // ---- 방 찾기 (UDP 브로드캐스트, LocalRoomDiscovery) ----

        /// <summary>참가자 → 같은 공유기의 모든 PC: "열린 방 있어요?"</summary>
        public struct RoomQuery : NetworkMessage
        {
            public int Protocol;
        }

        /// <summary>방장 → 참가자: 방 정보. 버전이 다르거나 다 찬 방은 답하지 않는다.</summary>
        public struct RoomInfo : NetworkMessage
        {
            public long ServerId;
            public string RoomName;
            public string HostNickname;
            public int Players;
            public int MaxPlayers;
            public ushort Port;
        }

        // ---- 접속 인증 (LocalAuthenticator) ----

        /// <summary>참가자 → 방장: 접속 직후 내 닉네임과 버전.</summary>
        public struct JoinRequest : NetworkMessage
        {
            public string Nickname;
            public int Protocol;
            public int GenVersion;
            /// <summary>로비에서 받은 참가표(A1). 같은 공유기 방이면 빈 문자열.</summary>
            public string Ticket;
        }

        /// <summary>방장 → 참가자: 받아 줬는지, 섬 시드와 자리 번호. 거절이면 Reason에 문구.</summary>
        public struct JoinReply : NetworkMessage
        {
            public bool Accepted;
            public string Reason;
            public ulong Seed;
            public int Slot;
            public string Nickname;
            public string RoomName;
        }
    
        // ---- 섬 상태 (LocalWorldSync) ----
        // From은 보낸 사람 자리 번호(LocalSession.Slot). 방장이 접속 정보로 채워서 다시 보내므로 참가자가 속일 수 없다.

        /// <summary>방장 → 모두: 섬 시계. 1초마다.</summary>
        public struct ClockSync : NetworkMessage
        {
            public int Day;
            public float Time;
        }

        /// <summary>누가 채집물을 캤다. 참가자 → 방장 → 모두.</summary>
        public struct NodeHarvested : NetworkMessage
        {
            public int NodeId;
            public int From;
        }

        /// <summary>방장 → 캔 사람: 그 채집을 거절했다(방장 섬에는 남아 있음). 캔 사람 PC에서 다시 보이게 한다.</summary>
        public struct NodeRestored : NetworkMessage
        {
            public int NodeId;
        }

        /// <summary>방장 → 늦게 들어온 사람: 지금 숨어 있는 채집물과 다시 나타날 때까지 남은 시간, 쓰러진 통나무·캐다 만 바위·베다 만 나무.</summary>
        public struct NodeSnapshot : NetworkMessage
        {
            public int[] NodeIds;
            public float[] Remaining;
            /// <summary>아직 서 있음(캐다 만 바위·베다 만 나무).</summary>
            public bool[] Standing;
            /// <summary>통나무 남은 토막 / 바위 남은 돌 / 서 있는 나무의 남은 횟수. 0 = 없음.</summary>
            public int[] Pieces;
            /// <summary>나무가 쓰러진 쪽. 서 있으면 처음 찍은 쪽(°).</summary>
            public float[] Yaws;
        }

        /// <summary>
        /// 서 있는 나무 한 번·쓰러뜨림·통나무 한 토막·바위 한 번(12-15). 찍은 사람 → 방장 → 모두. 방장이 거절하면 방장 섬의 상태를 찍은 사람에게 돌려준다(From -1).
        /// </summary>
        public struct NodeWorked : NetworkMessage
        {
            public int NodeId;
            public bool Standing;
            public int Pieces;
            public float Yaw;
            public int From;
        }

        /// <summary>
        /// 삽으로 여기(x, z)를 파고 싶다(Fill이면 흙을 쌓고 싶다). 참가자 → 방장. 방장이 허락하면 <see cref="DigApplied"/>로 모두에게.
        /// 쌓기는 가방에서 흙을 먼저 빼고 보낸다. 거절하면 <see cref="FillRefused"/>로 돌려준다.
        /// </summary>
        public struct DigRequest : NetworkMessage
        {
            public float X;
            public float Z;
            public bool Fill;
        }

        /// <summary>방장 → 모두: 여기를 판다(쌓는다). 결과가 땅 높이에 따라 달라지므로 모두 방장이 보낸 순서대로 한다.</summary>
        public struct DigApplied : NetworkMessage
        {
            public float X;
            public float Z;
            public bool Fill;
        }

        /// <summary>방장 → 쌓으려던 사람: 거절했다. 뺀 흙을 돌려받는다.</summary>
        public struct FillRefused : NetworkMessage { }

        /// <summary>방장 → 늦게 들어온 사람: 지금까지 파거나 쌓은 자리 전체(한 순서대로).</summary>
        public struct DigSnapshot : NetworkMessage
        {
            public float[] Xs;
            public float[] Zs;
            public bool[] Fills;
        }

        /// <summary>바닥 아이템이 생겼다. 만든 PC → 방장 → 모두.</summary>
        public struct ItemSpawned : NetworkMessage
        {
            public long Id;
            public int Type;
            public int Amount;
            public UnityEngine.Vector3 Position;
            public UnityEngine.Vector3 Velocity;
            public int From;
            public int Durability; // 남은 내구도, 닳지 않는 것은 0
            public float Life; // 사라지기까지 남은 초(기절해 쏟은 것은 5분)
        }

        /// <summary>참가자 → 방장: 이 나무의 바나나를 따겠다. 방장 → 그 참가자: 땄다(그 PC가 바나나를 떨어뜨린다).</summary>
        public struct BananaPick : NetworkMessage
        {
            public int NodeId;
        }

        /// <summary>참가자 → 방장: 독 열매를 먹고 중독됐다(BerryLore).</summary>
        public struct PoisonBerryLearned : NetworkMessage { }

        /// <summary>참가자 → 방장: 이 자리의 게를 잡았다(CrabStock).</summary>
        public struct CrabTaken : NetworkMessage
        {
            public byte Slot;
        }

        /// <summary>방장 → 부탁한 사람: 거절했다. 답이 없으면 게이지만 차고 아무 일도 안 일어나 고장처럼 보인다(12-18 테스트).</summary>
        public struct RequestDenied : NetworkMessage
        {
            public byte Reason; // DenyReason 번호
        }

        public enum DenyReason : byte { PickupTooFar, FuelTooFar, ReviveTooFar, ReviveTooShort }

        /// <summary>이 아이템을 줍고 싶다. 참가자 → 방장. 방장은 먼저 온 한 사람에게만 ItemTaken을 보낸다.</summary>
        public struct ItemClaim : NetworkMessage
        {
            public long Id;
        }

        /// <summary>방장 → 모두: By가 이 아이템을 가져갔다. By 본인은 줍고, 나머지는 지운다. By -1: 아무도 못 가져감(그냥 지움).</summary>
        public struct ItemTaken : NetworkMessage
        {
            public long Id;
            public int By;
        }

        /// <summary>바닥의 코코넛을 깼다(12-21). 참가자 → 방장. 허락하면 ItemCracked가 모두에게 간다.</summary>
        public struct ItemCrack : NetworkMessage
        {
            public long Id;
        }

        /// <summary>방장 → 모두: By가 코코넛 하나를 깼고 그 자리에 Left개 남았다(0이면 없앰). By 본인은 과육·껍데기를 받는다.</summary>
        public struct ItemCracked : NetworkMessage
        {
            public long Id;
            public int Left;
            public int By;
        }

        /// <summary>방장 → 모두: 아침이 되어 바닥의 이 날고기·날생선이 상했다.</summary>
        public struct ItemsSpoiled : NetworkMessage
        {
            public long[] Ids;
        }

        /// <summary>방장 → 늦게 들어온 사람: 지금 바닥에 있는 아이템.</summary>
        public struct ItemSnapshot : NetworkMessage
        {
            public long[] Ids;
            public int[] Types;
            public int[] Amounts;
            public UnityEngine.Vector3[] Positions;
            public float[] Remaining; // 방장 PC에서 사라질 때까지 남은 초
            public int[] Durabilities;
        }
    
        // ---- 건축·작업대·모닥불 (LocalBuildSync) ----

        /// <summary>현장을 착공했다(늦게 들어온 사람에게는 지금 진행 상태까지 담아 하나씩 보낸다). 만든 PC → 방장 → 모두.</summary>
        public struct SitePlaced : NetworkMessage
        {
            public long Id;
            public int From;
            public int Blueprint;
            public UnityEngine.Vector3 Position;
            public UnityEngine.Quaternion Rotation;
            public float Span;
            public float Skirt;
            public long SupportId;
            public long PlankAId;
            public long PlankBId;
            public int Stage;
            public bool Paid;
            public float Progress;
        }

        /// <summary>현장 진행(단계·재료 냄·망치질). 진행한 PC → 방장 → 모두. 받은 쪽은 지금보다 앞선 상태일 때만 적용.</summary>
        public struct SiteState : NetworkMessage
        {
            public long Id;
            public int From;
            public int Stage;
            public bool Paid;
            public float Progress;
        }

        /// <summary>현장을 철거했다(재료는 철거한 사람만 돌려받음).</summary>
        public struct SiteRemoved : NetworkMessage
        {
            public long Id;
            public int From;
        }

        public struct BenchBuilt : NetworkMessage
        {
            public long Id;
            public int From;
            public UnityEngine.Vector3 Position;
            public UnityEngine.Quaternion Rotation;
        }

        public struct BenchRemoved : NetworkMessage
        {
            public long Id;
            public int From;
        }

        /// <summary>방장 → 피운 사람: 그 모닥불을 거절했다(닿지 않는 곳에 놓음). 방장 → 모두: 누가 회수했거나 되감아 없어졌다. 받은 PC에서 치운다.</summary>
        public struct FireRemoved : NetworkMessage
        {
            public long Id;
        }

        /// <summary>모닥불 세트로 새 모닥불을 피웠다.</summary>
        public struct FireBuilt : NetworkMessage
        {
            public long Id;
            public int From;
            public UnityEngine.Vector3 Position;
            public UnityEngine.Quaternion Rotation;
        }

        /// <summary>참가자 → 방장: 이 모닥불에 장작을 넣어 연료가 Seconds만큼 늘었다.</summary>
        public struct FireFed : NetworkMessage
        {
            public long Id;
            public float Seconds;
        }

        /// <summary>방장 → 모두: 모닥불 연료. 2초마다.</summary>
        public struct FireFuel : NetworkMessage
        {
            public long[] Ids;
            public float[] Fuel;
        }

        // ---- 보관 상자

        public struct ChestBuilt : NetworkMessage
        {
            public long Id;
            public int From;
            public UnityEngine.Vector3 Position;
            public UnityEngine.Quaternion Rotation;
        }

        public struct ChestRemoved : NetworkMessage
        {
            public long Id;
            public int From;
        }

        /// <summary>사다리를 세웠다(발 위치·수평 방향·길이·기울기·꼭대기 자리는 세운 PC가 잰 값 그대로).</summary>
        public struct LadderBuilt : NetworkMessage
        {
            public long Id;
            public int From;
            public UnityEngine.Vector3 Position;
            public UnityEngine.Quaternion Rotation;
            public float Length;
            public float Lean;
            public UnityEngine.Vector3 Landing;
            public bool Lookout;
        }

        public struct RaftBuilt : NetworkMessage
        {
            public long Id;
            public int From;
            public UnityEngine.Vector3 Position;
            public UnityEngine.Quaternion Rotation;
            public int Driver;
            public bool HasSail;
        }

        public struct RaftSail : NetworkMessage
        {
            public long Id;
            public int Requester;
            public bool Accepted;
        }

        public struct RaftMotion : NetworkMessage
        {
            public long Id;
            public int Driver;
            public bool Driving;
            public UnityEngine.Vector3 Position;
            public float Yaw;
        }

        public struct RaftRemoved : NetworkMessage
        {
            public long Id;
        }

        public struct LadderRemoved : NetworkMessage
        {
            public long Id;
            public int From;
        }

        /// <summary>횃불을 땅에 세웠다(12-14). Left는 남은 시간(초).</summary>
        public struct TorchBuilt : NetworkMessage
        {
            public long Id;
            public int From;
            public UnityEngine.Vector3 Position;
            public UnityEngine.Quaternion Rotation;
            public float Left;
        }

        /// <summary>세운 횃불을 뽑았다. 다 타서 없어진 것은 보내지 않는다.</summary>
        public struct TorchRemoved : NetworkMessage
        {
            public long Id;
            public int From;
        }

        /// <summary>판자를 놓았다(12-10). 가운데 위치와 회전(눕힘·세움이 회전에 들어 있음).</summary>
        public struct BoardBuilt : NetworkMessage
        {
            public long Id;
            public int From;
            public UnityEngine.Vector3 Position;
            public UnityEngine.Quaternion Rotation;
            // 문(12-10)이면 true, 그때 여닫힌 상태(0 닫힘, ±1 열린 쪽).
            public bool Door;
            public int DoorState;
            // 두 경사 사이에 맞춘 판(12-29)의 길이. 다른 부품은 0.
            public float Fit;
        }

        public struct BoardRemoved : NetworkMessage
        {
            public long Id;
            public int From;
        }

        /// <summary>문을 열거나 닫았다(12-10). State 0 닫힘, ±1 열린 쪽.</summary>
        public struct BoardDoorChanged : NetworkMessage
        {
            public long Id;
            public int From;
            public int State;
        }

        /// <summary>방장 → 모두: 상자 안 물건 전부(칸 순서대로 종류 번호, 개수, 남은 내구도).</summary>
        public struct ChestContents : NetworkMessage
        {
            public long Id;
            public int[] Types;
            public int[] Counts;
            public int[] Durabilities;
        }

        /// <summary>→ 방장: 가방에서 뺀 물건을 상자에 넣어 달라.</summary>
        public struct ChestPut : NetworkMessage
        {
            public long Id;
            public int Type;
            public int Amount;
            public int Durability;
        }

        /// <summary>→ 방장: 상자 칸에서 꺼내 달라.</summary>
        public struct ChestTake : NetworkMessage
        {
            public long Id;
            public int Slot;
            public int Type;
            public int Amount;
        }

        /// <summary>방장 → 요청한 사람: 가방에 넣을 물건(꺼낸 것, 또는 상자에 못 들어간 것).</summary>
        public struct ChestReturn : NetworkMessage
        {
            public int Type;
            public int Amount;
            public int Durability;
        }

        // ---- 3단계: 동물·사냥·손질 (동물은 방장 PC에서만 생각하고 움직인다)

        /// <summary>방장 → 모두: 동물이 생겼다(늦게 들어온 사람에게는 이미 쓰러진 몸도 Dead로).</summary>
        public struct AnimalSpawn : NetworkMessage
        {
            public long Id;
            public byte Kind;
            public UnityEngine.Vector3 Position;
            public UnityEngine.Quaternion Rotation;
            public bool Dead;
            public float DeadAge; // 죽은 뒤 지난 시간(초), 부패 정도
        }

        /// <summary>방장 → 모두: 살아 있는 동물 위치·방향. 0.1초마다(순서 보장 없음).</summary>
        public struct AnimalPoses : NetworkMessage
        {
            public long[] Ids;
            public UnityEngine.Vector3[] Positions;
            public UnityEngine.Quaternion[] Rotations;
            // 동물마다 지금 동작(늑대의 으르렁·물기·올라타기 등). 나머지 동물은 0.
            public byte[] Acts;
        }

        /// <summary>방장 → 모두: 동물이 죽었다(맞은 방향·자리로 같은 쪽으로 쓰러짐).</summary>
        public struct AnimalKill : NetworkMessage
        {
            public long Id;
            public UnityEngine.Vector3 Blow;
            public UnityEngine.Vector3 Point;
        }

        /// <summary>방장 → 모두: 동물을 치웠다(멀어진 동물, 오래된 몸).</summary>
        public struct AnimalRemove : NetworkMessage
        {
            public long Id;
        }

        /// <summary>참가자 → 방장: 화살·칼로 이 동물을 맞혔다.</summary>
        public struct AnimalHit : NetworkMessage
        {
            public long Id;
            public UnityEngine.Vector3 Blow;
            public UnityEngine.Vector3 Point;
        }

        /// <summary>참가자 → 방장: 화살·칼이 여기 떨어졌다(근처 동물이 놀람).</summary>
        public struct AnimalStartle : NetworkMessage
        {
            public UnityEngine.Vector3 Point;
        }

        /// <summary>→ 방장: 이 쓰러진 몸을 줍거나 손질하겠다.</summary>
        public struct AnimalClaim : NetworkMessage
        {
            public long Id;
        }

        /// <summary>방장 → 그 참가자: 이 몸은 가져갈 수 없다(너무 멂 등 방장 판정 C7). 가까이 가서 다시 물을 수 있다.</summary>
        public struct AnimalClaimDenied : NetworkMessage
        {
            public long Id;
        }

        /// <summary>방장 → 모두: 쓰러진 몸을 By 자리가 가져갔다(먼저 말한 사람).</summary>
        public struct AnimalTaken : NetworkMessage
        {
            public long Id;
            public int By;
        }

        // ---- 12-08: 화살은 NetworkSurvivor의 Command/ClientRpc. 덤불 열매·모닥불 요리는 아래.

        /// <summary>
        /// 손질한 자리에 남은 뼈·피 웅덩이. 참가자 → 방장(손질을 끝냄), 방장 → 모두(By 자리가 남김, -1 = 늦게 들어온 사람에게 보내는 목록).
        /// Seed가 같으면 모든 화면에서 같은 모양이 나온다. Age는 남은 지 몇 초 됐는지.
        /// </summary>
        public struct RemainsLeft : NetworkMessage
        {
            public UnityEngine.Vector3 Point;
            public float Size;
            public int Seed;
            public byte Kind;
            public float Age;
            public int By;
            public bool Dry; // 썩어서 남은 뼈(피 없음)
        }

        /// <summary>참가자 → 방장: 이 덤불의 열매를 따겠다.</summary>
        public struct BerryClaim : NetworkMessage
        {
            public UnityEngine.Vector3Int Key;
        }

        /// <summary>방장 → 모두: 덤불이 비었다(Left초 뒤 다시 열림). By 자리가 땄다(-1 = 늦게 들어온 사람에게 보내는 목록).</summary>
        public struct BerryPicked : NetworkMessage
        {
            public UnityEngine.Vector3Int Key;
            public float Left;
            public int By;
        }

        /// <summary>
        /// 참가자 → 방장: 덤불에서 잔가지·풀잎을 훑는다. 방장은 손이 닿는지 보고, 들어올 잔가지·풀잎을 장부에 적고 횟수를 센다.
        /// 방장 → 모두: 이 덤불이 지금까지 Count번 꺾였다(그만큼 작게 보인다).
        /// </summary>
        public struct BushStripped : NetworkMessage
        {
            public UnityEngine.Vector3Int Key;
            public int Count;
        }

        /// <summary>
        /// 덤불이 사라졌다(열매·가지·잎을 다 땀, 12-11). Left초 뒤 다시 자란다. 참가자 → 방장 → 모두.
        /// By 자리가 사라지게 했다(-1 = 늦게 들어온 사람에게 보내는 목록).
        /// </summary>
        public struct BushCleared : NetworkMessage
        {
            public UnityEngine.Vector3Int Key;
            public float Left;
            public int By;
        }

        /// <summary>방장 → 그 참가자: 다른 사람이 먼저 땄다.</summary>
        public struct BerryDenied : NetworkMessage
        {
            public UnityEngine.Vector3Int Key;
        }

        /// <summary>방장 → 모두: 모닥불 꼬치 3칸(0 빔, 1 고기, 2 작은 고기)과 익은 시간, 그릇(0 없음, 1 끓이기, 2 증류)과 진행 시간.</summary>
        public struct CampCook : NetworkMessage
        {
            public long Id;
            public byte Kind0, Kind1, Kind2;
            public float Heat0, Heat1, Heat2;
            public byte Pot;
            public float PotHeat;
        }

        /// <summary>→ 방장: 모닥불에 부탁(Action: 0 고기 올리기, 1 그릇 올리기, 2 고기 꺼내기, 3 그릇 꺼내기). Arg는 작은 고기·증류 여부 또는 꼬치 칸.</summary>
        public struct CampRequest : NetworkMessage
        {
            public long Id;
            public byte Action;
            public byte Arg;
        }

        /// <summary>방장 → 부탁한 사람: 꺼낸 것(Action 2 고기 Type, 3 그릇 Arg) 또는 못 올려서 돌려주는 재료(Action 0·1, Type·Amount).</summary>
        public struct CampGive : NetworkMessage
        {
            public long Id;
            public byte Action;
            public byte Arg;
            public int Type;
            public int Amount;
        }

        /// <summary>방장 → 그 참가자: 멧돼지에게 들이받혔다.</summary>
        public struct PeerGore : NetworkMessage
        {
            public UnityEngine.Vector3 From;
            public UnityEngine.Vector3 Push;
            public float Damage;
            /// <summary>멧돼지 돌진(들고 있던 연료통을 떨어뜨린다).</summary>
            public bool Charge;
        }

        // ---- 연료통·기장 급유 (LocalEscapeSync) ----

        /// <summary>→ 방장: 연료통 부탁(Action: 0 들기, 1 내려놓기, 2 기장에게 붓기). 내려놓기는 Ground(바닥 점)·Yaw를 쓰고, Deck이 0이 아니면 그 뗏목 기준이다.</summary>
        public struct FuelCanRequest : NetworkMessage
        {
            public int Index;
            public byte Action;
            public UnityEngine.Vector3 Ground;
            public float Yaw;
            public long Deck;
        }

        /// <summary>방장 → 모두: 연료통 하나의 새 상태(State = Escape.FuelCanState 번호). Deck은 FuelCanRequest와 같다.</summary>
        public struct FuelCanUpdate : NetworkMessage
        {
            public int Index;
            public byte State;
            public int Slot;
            public UnityEngine.Vector3 Ground;
            public float Yaw;
            public long Deck;
        }

        /// <summary>방장 → 모두: 탈출 결과 화면에서 방장이 "타이틀로"를 눌렀다. 방이 곧 닫히므로 각자 나간다.</summary>
        public struct EscapeClosing : NetworkMessage
        {
        }

        /// <summary>방장 → 모두: 방장이 기장에게 떠나기를 골랐다(Success = 연료통이 충분해 탈출 성공). 12-10 엔딩.</summary>
        public struct EscapeDeparted : NetworkMessage
        {
            public bool Success;
        }

        /// <summary>방장 → 늦게 들어온 참가자: 옮겨진 연료통들의 상태와 기장에게 처음 준 통 번호(없으면 -1).</summary>
        public struct FuelSnapshot : NetworkMessage
        {
            public int[] Indices;
            public byte[] States;
            public int[] Slots;
            public UnityEngine.Vector3[] Grounds;
            public float[] Yaws;
            public long[] Decks;
            public int First;
        }

        /// <summary>방장 → 깔린 참가자 한 명: 늑대(WolfId)가 나를 깔았다(On) / 풀었다.</summary>
        public struct PeerPin : NetworkMessage
        {
            public long WolfId;
            public bool On;
        }

        /// <summary>참가자 → 방장: 나를 깔고 있던 늑대(WolfId)를 연타로 밀쳐냈다.</summary>
        public struct PinEscape : NetworkMessage
        {
            public long WolfId;
        }

        // ---- 헤엄치는 물고기(12-09, 방장 PC에서만 만들고 움직인다)

        /// <summary>방장 → 모두: 물고기가 생겼다.</summary>
        public struct FishSpawn : NetworkMessage
        {
            public long Id;
            public UnityEngine.Vector3 Position;
            public UnityEngine.Quaternion Rotation;
        }

        /// <summary>방장 → 모두: 물고기 위치·방향. 0.1초마다(순서 보장 없음).</summary>
        public struct FishPoses : NetworkMessage
        {
            public long[] Ids;
            public UnityEngine.Vector3[] Positions;
            public UnityEngine.Quaternion[] Rotations;
        }

        /// <summary>방장 → 모두: 물고기를 없앴다(멀어짐·잡힘).</summary>
        public struct FishRemove : NetworkMessage
        {
            public long Id;
        }

        /// <summary>참가자 → 방장: 물고기를 잡았다(내 화면에서는 이미 없앰). 가방에 넣어도 되는지 묻는다.
        /// 낚싯대는 물고기 무리와 상관없이 입질로 잡히기도 해서 Id가 0일 수 있다.</summary>
        public struct FishCatch : NetworkMessage
        {
            public long Id;
            public UnityEngine.Vector3 Point;
            public bool Rod;
        }

        /// <summary>방장 → 그 참가자: 잡은 물고기를 가방에 넣어도 되는지(방장 판정).</summary>
        public struct FishLanded : NetworkMessage
        {
            public bool Ok;
            public bool Rod;
            /// <summary>방장이 정한 물고기 종류(ResourceType).</summary>
            public int Type;
        }

        /// <summary>참가자 → 방장: 빗나간 창이 이 둘레 물고기를 놀라게 했다.</summary>
        public struct FishScare : NetworkMessage
        {
            public UnityEngine.Vector3 Point;
            public float Radius;
        }

        /// <summary>참가자 → 방장: 내가 낚시 중인 자리(창으로 겨누는 곳, 찌). 하는 동안 0.25초마다.</summary>
        public struct FishLure : NetworkMessage
        {
            public UnityEngine.Vector3 Point;
        }

        // ---- 모닥불에서 지도 맞춰 보기 (12-11) ----

        /// <summary>
        /// 방장 → 같은 모닥불에 함께 앉은 사람: 함께 앉은 사람들의 밝힌 지도를 모두 합친 것. 받으면 내 지도에 더한다.
        /// With = 함께 앉은 다른 사람들 이름(안내에 씀).
        /// </summary>
        public struct MapCampfire : NetworkMessage
        {
            public string With;
            public byte[] Map;
        }

        // ---- 연료통 기믹 상태 (12-16, LocalGimmickSync) ----

        /// <summary>
        /// 방장 → 참가자: 기믹 상태 값 하나(Core GimmickStates). 박치기 바위 횟수, 둥지가 떨어졌는지, 늑대 우두머리 등.
        /// Live = 지금 일어난 일(흔들림·떨어지는 연출을 보임). 늦게 들어온 사람·아침 되감기는 false.
        /// </summary>
        public struct GimmickState : NetworkMessage
        {
            public string Key;
            public int Value;
            public bool Live;
        }

        // ---- 농사·목축 (12-29, LocalFarmSync) ----

        /// <summary>참가자 → 방장: 농사·목축에서 하려는 일(FarmRequest). 쓸 아이템은 이미 가방에서 뺐다.</summary>
        public struct FarmAsk : NetworkMessage
        {
            public byte Op;
            public long Id;
            public int Item;
            public UnityEngine.Vector3 Position;
            public float Yaw;
        }

        /// <summary>방장 → 부탁한 사람: 하지 못했다. 뺀 아이템을 돌려받는다(Refund가 false면 돌려받을 것이 없음).</summary>
        public struct FarmDenied : NetworkMessage
        {
            public byte Op;
            public int Item;
            public bool Refund;
            public string Reason;
        }

        /// <summary>방장 → 일한 사람을 뺀 모두: 흙 튐·물방울·잎 조각 효과를 이 자리에 보인다(FarmOp).</summary>
        public struct FarmWorked : NetworkMessage
        {
            public byte Op;
            public UnityEngine.Vector3 Position;
        }

        /// <summary>방장 → 모두: 밭·들작물·먹이통 하나의 지금 상태(FarmState). 아이템은 없으면 -1.</summary>
        public struct FarmChanged : NetworkMessage
        {
            public long Id;
            public byte Kind;
            public UnityEngine.Vector3 Position;
            public float Yaw;
            public int Item;
            public float Grown;
            public float Since;
            public float WetUntil;
            public bool Pure;
            public int Count;
        }

        /// <summary>방장 → 모두: 밭·들작물·먹이통이 없어졌다.</summary>
        public struct FarmGone : NetworkMessage
        {
            public long Id;
        }

        /// <summary>방장 → 모두: 이 동물은 가축이고 이만큼 자랐다. Tame이 false면 다시 야생.</summary>
        public struct LivestockChanged : NetworkMessage
        {
            public long Id;
            public float Size;
            public bool Tame;
        }
    }
}
