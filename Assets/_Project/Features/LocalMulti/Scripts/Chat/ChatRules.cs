using System.Collections.Generic;
using System.Text;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>채팅 규칙(12-21 결정, 12-22 제안서 반영). 보내는 PC와 방장이 같은 값을 쓴다.</summary>
    public static class ChatRules
    {
        /// <summary>말이 닿는 거리(m). 말한 캐릭터와 듣는 캐릭터 사이로 재고, 밖에 있는 사람에게는 보내지 않는다.</summary>
        public const float Range = 20f;

        /// <summary>한 번에 쓸 수 있는 글자 수.</summary>
        public const int MaxLength = 40;

        /// <summary>말풍선이 떠 있는 시간(초).</summary>
        public const float ShowSeconds = 5f;

        /// <summary>한 묶음에 보이는 말 수. 넘으면 가장 오래된 말부터 치운다.</summary>
        public const int BundleLines = 3;

        // 도배 막기: 이 시간(초) 안에 보낼 수 있는 수. 손으로 치면 닿지 않는 정도.
        // 방장 쪽은 전송이 몰려서 와도 거절하지 않게 조금 넉넉하다.
        private const double BurstSeconds = 5;
        public const int SendBurst = 8, HostBurst = 12;

        /// <summary>줄바꿈·제어 문자를 빈칸으로 바꾸고 앞뒤 빈칸과 넘치는 글자를 자른다. 보낼 것이 없으면 "".</summary>
        public static string Clean(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var result = new StringBuilder(MaxLength);
            foreach (char c in text)
            {
                bool space = char.IsWhiteSpace(c) || char.IsControl(c);
                if (space && (result.Length == 0 || result[result.Length - 1] == ' ')) continue;
                if (result.Length >= MaxLength) break;
                result.Append(space ? ' ' : c);
            }
            // 이모지처럼 두 칸을 쓰는 글자가 반으로 잘리지 않게 한다.
            if (result.Length > 0 && char.IsHighSurrogate(result[result.Length - 1])) result.Length--;
            return result.ToString().Trim();
        }

        /// <summary>지금(now, 초) 하나 더 보내도 되는지. 되면 보낸 때로 적어 둔다.</summary>
        public static bool TryPass(Queue<double> sent, double now, int burst)
        {
            while (sent.Count > 0 && now - sent.Peek() > BurstSeconds) sent.Dequeue();
            if (sent.Count >= burst) return false;
            sent.Enqueue(now);
            return true;
        }
    }
}
