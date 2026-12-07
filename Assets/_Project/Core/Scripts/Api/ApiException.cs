using System;

namespace ProjectCE.Core.Api
{
    /// <summary>
    /// 로비 서버 요청이 실패했을 때 던지는 예외.
    /// UI는 <see cref="Code"/>(<see cref="ApiErrorCodes"/>의 값)로 어떤 문구를 보여 줄지 정한다. Message는 개발용이라 화면에 그대로 띄우지 않는다.
    /// </summary>
    public sealed class ApiException : Exception
    {
        /// <summary>HTTP 상태 코드. 서버에 닿지 못했으면 0.</summary>
        public int Status { get; }

        /// <summary>실패 코드. 예: LOGIN_FAILED, WORLD_LIMIT_REACHED, NETWORK_ERROR</summary>
        public string Code { get; }

        public ApiException(int status, string code, string message) : base(message)
        {
            Status = status;
            Code = code;
        }

        public override string ToString() => $"[{Status} {Code}] {Message}";
    }
}
