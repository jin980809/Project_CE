namespace ProjectCE.Core.Api
{
    /// <summary>내려받은 저장본. Content는 gzip 그대로다. (풀기는 저장 시스템이 한다)</summary>
    public sealed class SaveDownload
    {
        public SaveInfo Info { get; set; }
        public byte[] Content { get; set; }
    }
}