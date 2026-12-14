using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 자리를 고르는 화면 없이, 정해진 자리에 시설 설치를 바로 시작하는 쪽(가방의 놓기 화면이 구현).
    /// 사다리처럼 놓을 자리가 정해진 시설은 그 시설을 가진 기능이 자리와 방향을 넘긴다. 기능끼리 직접 참조하지 않으려고 Core에 둔다.
    /// </summary>
    public interface IFacilityInstaller
    {
        /// <summary>item 하나를 써서 spot에 설치를 시작한다. 시작했으면 true.</summary>
        bool InstallAt(ResourceType item, Vector3 spot, Quaternion rotation);
    }
}
