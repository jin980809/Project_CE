using System;

namespace ProjectCE.Core
{
    /// <summary>저장본에서 찾은 한 사람의 지도.</summary>
    public readonly struct SavedIslandMap
    {
        public SavedIslandMap(bool visited, byte[] map)
        {
            Visited = visited;
            Map = map;
        }

        /// <summary>이 섬에 들어온 적이 있는지.</summary>
        public bool Visited { get; }

        /// <summary>밝힌 곳(MapReveal 형식). 지도 기능이 생기기 전에 저장했으면 들어온 적이 있어도 null.</summary>
        public byte[] Map { get; }
    }

    /// <summary>
    /// 섬을 열기 전에 저장본에서 사람별 지도를 꺼내는 창구. 저장 칸 "players"의 모양은 HostAuthority만 알아서 거기서 등록한다.
    /// </summary>
    public static class SavedIslandMaps
    {
        /// <summary>월드 주인(방장)을 가리키는 계정 번호 자리.</summary>
        public const long Owner = 0;

        private static Func<WorldSaveData, long, SavedIslandMap> _reader;

        public static void Register(Func<WorldSaveData, long, SavedIslandMap> reader) => _reader = reader;

        /// <summary>accountId(방장은 <see cref="Owner"/>)의 지도. 새 섬(save가 null)이면 가 본 적 없음.</summary>
        public static SavedIslandMap Find(WorldSaveData save, long accountId) =>
            save == null || _reader == null ? default : _reader(save, accountId);
    }
}
