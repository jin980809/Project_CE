using Mirror;
using UnityEngine;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>침대 설치·철거, 누가 누웠는지, 밤 넘기기 메시지(12-23, LocalBedSync).</summary>
    public static class LocalBedMessages
    {
        /// <summary>놓은 PC → 방장 → 모두: 침대를 놓았다.</summary>
        public struct BedBuilt : NetworkMessage
        {
            public long Id;
            public Vector3 Position;
            public Quaternion Rotation;
            public int From;
        }

        /// <summary>치운 PC → 방장 → 모두: 침대를 치웠다.</summary>
        public struct BedRemoved : NetworkMessage
        {
            public long Id;
            public int From;
        }

        /// <summary>참가자 → 방장: 이 침대에 누웠다(On) / 일어났다.</summary>
        public struct BedUse : NetworkMessage
        {
            public long Id;
            public bool On;
        }

        /// <summary>방장 → 모두: 이 침대에 누운 사람의 자리 번호. -1이면 비었다.</summary>
        public struct BedTaken : NetworkMessage
        {
            public long Id;
            public int Slot;
        }

        /// <summary>방장 → 누운 사람: 이미 다른 사람이 누웠거나 없는 침대라 일어나야 한다.</summary>
        public struct BedDenied : NetworkMessage
        {
            public long Id;
        }

        /// <summary>방장 → 모두: 자는 사람 수 / 자야 하는 사람 수.</summary>
        public struct SleepCount : NetworkMessage
        {
            public int Asleep;
            public int Needed;
        }

        /// <summary>방장 → 모두: 모두 자서 이 날 아침이 되었다.</summary>
        public struct NightSkipped : NetworkMessage
        {
            public int Day;
        }
    }
}
