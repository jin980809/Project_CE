using Mirror;
using UnityEngine;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 모닥불·증류기 칸(ProcessStation)과 증류기 설치·철거 메시지(12-11, LocalStationSync).
    /// 시설은 (Kind, Id)로 가린다: Kind 1 = 모닥불(Id는 LocalBuildSync 모닥불 번호), 2 = 증류기(Id는 증류기 번호).
    /// </summary>
    public static class LocalStationMessages
    {
        /// <summary>놓은 PC → 방장 → 모두: 증류기를 세웠다.</summary>
        public struct DistillerBuilt : NetworkMessage
        {
            public long Id;
            public Vector3 Position;
            public Quaternion Rotation;
            public int From;
        }

        /// <summary>치운 PC → 방장 → 모두: 증류기를 치웠다(안의 것은 치운 PC가 바닥에 쏟음).</summary>
        public struct DistillerRemoved : NetworkMessage
        {
            public long Id;
            public int From;
        }

        /// <summary>참가자 → 방장: 가방에서 뺀 것을 칸에 넣어 달라.</summary>
        public struct StationPut : NetworkMessage
        {
            public byte Kind;
            public long Id;
            public int Type;
            public int Amount;
        }

        /// <summary>참가자 → 방장: 이 칸을 비우고 받을 것을 달라.</summary>
        public struct StationTake : NetworkMessage
        {
            public byte Kind;
            public long Id;
            public int Slot;
        }

        /// <summary>방장 → 모두: 시설 칸 전부(종류·개수·돌아간 시간).</summary>
        public struct StationContents : NetworkMessage
        {
            public byte Kind;
            public long Id;
            public int[] Types;
            public int[] Counts;
            public float[] Elapsed;
            // 냄비(CookingPot.State). 냄비를 달 수 없는 시설이거나 아직 안 달았으면 PotInstalled가 false.
            public bool PotInstalled;
            // 불 옆에 내려놓은 쪽. 안 내려놓았으면 -1.
            public int PotSide;
            public int[] PotItems;
            public float PotElapsed;
            public int PotLeft;
            // 올린 것의 종류(ResourceType 번호).
            public int PotKind;
        }

        /// <summary>참가자 → 방장: 이 모닥불의 냄비에 할 일(Act = CookingPot.Act 번호). Value는 Install이면 냄비 종류, Put이면 넣을 아이템, SetAside면 내려놓을 쪽.</summary>
        public struct PotRequest : NetworkMessage
        {
            public byte Kind;
            public long Id;
            public byte Act;
            public int Value;
        }

        /// <summary>방장 → 부탁한 사람: 요리를 한 그릇 떴다. Ok가 false면 남은 것이 없었다.</summary>
        public struct PotServed : NetworkMessage
        {
            public bool Ok;
            public string Name;
            public float Hunger;
            public float Thirst;
            public float Heal;
            public bool PoisonBerry;
        }

        /// <summary>방장 → 부탁한 사람: 가방에 넣을 것(못 들어간 것·꺼낸 것).</summary>
        public struct StationReturn : NetworkMessage
        {
            public int Type;
            public int Amount;
        }
    }
}
