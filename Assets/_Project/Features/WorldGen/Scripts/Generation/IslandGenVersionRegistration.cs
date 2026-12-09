using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 지금 섬 생성기 버전을 Core에 알려 둔다. 아웃게임이 월드를 열 때 저장본의 버전과 비교한다.
    /// (아웃게임이 이 기능을 직접 참조하지 않게 하려고)
    /// </summary>
    internal static class IslandGenVersionRegistration
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Register() => WorldLaunch.GenVersion = IslandMapGenerator.GenVersion;
    }
}
