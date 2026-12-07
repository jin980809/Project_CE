using System;

namespace ProjectCE.Features.Outgame
{
    /// <summary>아웃게임 안에서 생긴 실패. Code는 <see cref="OutgameErrors"/>의 값.</summary>
    public sealed class OutgameException : Exception
    {
        public string Code { get; }

        public OutgameException(string code, string message) : base(message)
        {
            Code = code;
        }
    }
}
