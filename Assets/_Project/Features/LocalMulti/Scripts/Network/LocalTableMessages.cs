using Mirror;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>섬에 접속할 때 참가자가 방장과 같은 기획 표를 쓰게 맞추는 메시지. 인증이 끝나기 전에 주고받는다(LocalAuthenticator).</summary>
    public static class LocalTableMessages
    {
        /// <summary>방장 → 참가자: 이 버전의 표를 쓰고 JoinRequest를 다시 보내 달라. 거절이 아니라 접속은 그대로 둔다.</summary>
        public struct UseTables : NetworkMessage
        {
            public string Version;
        }

        /// <summary>참가자 → 방장: 표를 맞췄다. 지금 쓰는 버전.</summary>
        public struct TablesReady : NetworkMessage
        {
            public string Version;
        }
    }
}
