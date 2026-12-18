using System;
using System.Globalization;
using System.Threading.Tasks;
using ProjectCE.Core.Api;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 기획자가 서버에 배포한 표를 받아 <see cref="GameTables"/>를 바꾼다.
    ///
    /// - 방장: 방을 열 때 <see cref="UseLatestAsync"/>. 그 뒤 섬을 닫을 때까지 바꾸지 않는다(하는 도중 새로 배포돼도 다음 방부터).
    /// - 참가자: 섬에 접속할 때 방장이 알려 준 버전을 <see cref="UseVersionAsync"/>로 받는다. 모두 같은 숫자로 플레이하게.
    /// </summary>
    public static class GameTableSync
    {
        /// <summary>
        /// 이 빌드가 읽을 수 있는 가장 새 표를 쓴다. 배포된 것이 없으면 빌드에 든 표.
        /// 받지 못해도 예외를 내지 않고 지금 표를 그대로 쓴다. 표 때문에 방을 못 여는 일은 없게 한다.
        /// </summary>
        public static async Task UseLatestAsync(ILobbyApi api)
        {
            try
            {
                var package = await api.GetLatestTablesAsync(TableStructure.Lines);
                if (package == null) UseBuiltin();
                else Use(package);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[수치표] 서버에서 표를 받지 못해 지금 표({GameTables.Version})를 그대로 씁니다: {e.Message}");
                return;
            }

            Debug.Log($"[수치표] 표 버전: {GameTables.Version}");
        }

        /// <summary>방장과 같은 버전의 표를 쓴다. 이미 같으면 아무것도 하지 않는다. 받지 못하면 예외(다른 숫자로 들어가면 안 되므로).</summary>
        public static async Task UseVersionAsync(ILobbyApi api, string version)
        {
            if (version == GameTables.Version) return;
            if (version == GameTables.BuiltinVersion)
            {
                UseBuiltin();
                return;
            }

            if (!long.TryParse(version, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
                throw new FormatException($"[수치표] 표 버전 '{version}'을 읽을 수 없습니다.");
            var package = await api.GetTablesAsync(number);
            if (package == null) throw new InvalidOperationException($"[수치표] 표 버전 {version}을 받지 못했습니다.");
            Use(package);
            Debug.Log($"[수치표] 방장과 같은 표 버전으로 바꿨습니다: {GameTables.Version}");
        }

        private static void Use(TablePackage package)
        {
            var version = package.Version.ToString(CultureInfo.InvariantCulture);
            if (version != GameTables.Version) GameTables.Use(version, package.Tables);
        }

        private static void UseBuiltin()
        {
            if (GameTables.Version != GameTables.BuiltinVersion) GameTables.ResetToBuiltin();
        }
    }
}
