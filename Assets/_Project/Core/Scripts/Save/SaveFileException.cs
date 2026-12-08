using System;

namespace ProjectCE.Core
{
    /// <summary>저장 파일을 읽을 수 없을 때(깨짐, 형식이 더 새것 등).</summary>
    public sealed class SaveFileException : Exception
    {
        public SaveFileException(string message, Exception inner = null)
            : base(message, inner)
        {
        }
    }
}
