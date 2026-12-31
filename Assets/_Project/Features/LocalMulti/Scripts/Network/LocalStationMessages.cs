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
            // 불 옆에 놓인 요리들(MealSpots.Write). 요리할 수 없는 시설이면 null.
            public int[] Meals;
        }

        /// <summary>참가자 → 방장: 조리를 마친 요리(Meal.Write)를 이 모닥불 옆 Side 자리에 놓아 달라.</summary>
        public struct MealPlace : NetworkMessage
        {
            public byte Kind;
            public long Id;
            public int Side;
            public int[] Meal;
        }

        /// <summary>참가자 → 방장: Side 자리의 요리를 한 그릇 떠 달라.</summary>
        public struct MealEat : NetworkMessage
        {
            public byte Kind;
            public long Id;
            public int Side;
        }

        /// <summary>방장 → 부탁한 사람: 요리를 한 그릇 떴다. Ok가 false면 남은 것이 없었다.</summary>
        public struct MealServed : NetworkMessage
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
