using System.IO;
using UnityEngine;

namespace ProjectCE.Features.EosNetwork
{
    /// <summary>
    /// Epic 개발자 포털의 제품 키. 공개 저장소라 코드·Assets에 넣지 않고 <c>Config/eos.secret.json</c>(git 제외)에서 읽는다.
    /// 위치는 로비 API 설정과 같다: 에디터는 프로젝트 폴더, 빌드는 실행 파일 옆의 Config 폴더.
    /// </summary>
    [System.Serializable]
    public sealed class EosConfig
    {
        public const string FileName = "eos.secret.json";

        public string productName;
        public string productVersion;
        public string productId;
        public string sandboxId;
        public string deploymentId;
        public string clientId;
        public string clientSecret;

        public static string FilePath => Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, "Config", FileName);

        /// <summary>설정 파일을 읽는다. 없거나 빈칸이 있으면 null(EOS를 쓰지 않음).</summary>
        public static EosConfig Load()
        {
            var path = FilePath;
            if (!File.Exists(path))
            {
                return null;
            }

            var config = JsonUtility.FromJson<EosConfig>(File.ReadAllText(path));
            if (config == null || Empty(config.productId) || Empty(config.sandboxId) || Empty(config.deploymentId) ||
                Empty(config.clientId) || Empty(config.clientSecret))
            {
                Debug.LogWarning($"[EOS] {path}에 빈칸이 있어 EOS를 쓰지 않습니다.");
                return null;
            }

            if (Empty(config.productName)) config.productName = "CastEmber";
            if (Empty(config.productVersion)) config.productVersion = Application.version;
            return config;
        }

        private static bool Empty(string value) => string.IsNullOrWhiteSpace(value);
    }
}
