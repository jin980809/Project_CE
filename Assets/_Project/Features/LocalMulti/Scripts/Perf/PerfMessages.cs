using Mirror;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>성능 기록(<see cref="PerfRecorder"/>)을 모든 PC에서 함께 켜고 끄고, 결과를 방장에게 모으는 메시지.</summary>
    public static class PerfMessages
    {
        /// <summary>방장 → 참가자: 기록을 시작하거나 끝낸다.</summary>
        public struct Control : NetworkMessage
        {
            public bool Recording;
            /// <summary>방장이 기록한 지 몇 초째인지. 모든 PC의 시간 표를 같은 시각으로 맞춘다.</summary>
            public float Elapsed;
        }

        /// <summary>참가자 → 방장: 결과 글(UTF-8)의 한 조각. 한 번에 보내면 EOS 패킷보다 커서 나눈다.</summary>
        public struct ReportPart : NetworkMessage
        {
            public int Index;
            public int Count;
            public byte[] Data;
        }
    }
}
