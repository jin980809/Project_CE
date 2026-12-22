namespace ProjectCE.Core.Api
{
    /// <summary>닉네임 길이 규칙. 한글은 2칸, 영문·숫자는 1칸으로 세어 16칸까지(한글 8자, 영문 16자). 서버 AccountRules와 같아야 한다.</summary>
    public static class NicknameRules
    {
        public const int MinChars = 2, MaxWidth = 16;

        /// <summary>서버가 받아 주는 닉네임인지. 완성형 한글과 영문·숫자만 된다.</summary>
        public static bool IsValid(string nickname)
        {
            if (nickname == null || nickname.Length < MinChars) return false;
            int width = 0;
            foreach (char c in nickname)
            {
                bool korean = c >= '가' && c <= '힣';
                if (!korean && !(c >= '0' && c <= '9' || c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z')) return false;
                width += korean ? 2 : 1;
            }
            return width <= MaxWidth;
        }

        /// <summary>최대 길이를 넘는 뒤쪽 글자를 자른다. 쓰는 중에도 부르므로 못 쓰는 글자도 남겨 두고 길이만 센다(영문·숫자·기호 1칸, 나머지 2칸).</summary>
        public static string Cut(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            int width = 0;
            for (int i = 0; i < text.Length; i++)
            {
                width += text[i] < 128 ? 1 : 2;
                if (width <= MaxWidth) continue;
                // 이모지처럼 두 칸을 쓰는 글자가 반으로 잘리지 않게 한다.
                if (i > 0 && char.IsHighSurrogate(text[i - 1])) i--;
                return text.Substring(0, i);
            }
            return text;
        }
    }
}
