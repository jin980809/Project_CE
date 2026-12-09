using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>자리를 골라 놓는 시설 종류. 씬·에셋에 번호로 저장될 수 있으니 새 종류는 맨 뒤에 추가합니다.</summary>
    public enum FacilityKind
    {
        None,
        Workbench,
        Campfire,
        StorageChest,
        Tent,
        FencePost,
        FencePanel,
        Ladder,
    }

    /// <summary>시설 하나를 미리보기·검사·짓는 방법. 그 시설을 가진 기능이 만들어 Facilities에 등록합니다.</summary>
    public interface IFacilityBuilder
    {
        string Name { get; }

        /// <summary>충돌체 없는 반투명 미리보기.</summary>
        GameObject BuildGhost();

        void SetGhostColor(GameObject ghost, Color color);

        /// <summary>at 근처 바닥에 놓을 수 있는지. 바닥에 붙인 자리를 floor로, 안 되면 까닭을 reason으로.</summary>
        bool CheckSpot(Vector3 at, Quaternion rotation, Transform person, out Vector3 floor, out string reason);

        void Build(Vector3 position, Quaternion rotation);
    }

    /// <summary>
    /// 설치(망치질)에 걸리는 시간을 시설 쪽이 정할 때 IFacilityBuilder와 함께 붙입니다.
    /// 예: 텐트·목책·판자는 건설 설계도의 단계 시간 합을 씁니다. 없으면 놓기 화면의 기본값을 씁니다.
    /// </summary>
    public interface IFacilityBuildTime
    {
        float BuildSeconds { get; }
    }

    /// <summary>
    /// 설치하는 동안 사람이 할 일을 시설 쪽이 정할 때 IFacilityBuilder와 함께 붙입니다.
    /// 예: 모닥불은 놓은 자리 앞에 쪼그려 앉아 나무를 비벼 불을 피웁니다. 없으면 제작 동작을 합니다.
    /// 놓기 화면이 설치를 시작할 때 InstallStarted, 끝나거나 그만둘 때 InstallEnded를 부릅니다.
    /// </summary>
    public interface IFacilityInstallWork
    {
        void InstallStarted(Vector3 position);
        void InstallEnded();
    }

    /// <summary>
    /// 시설을 짓는 기능과 놓을 자리를 고르는 기능(가방·제작)을 잇는 곳. 기능끼리 직접 참조하지 않으려고 Core에 둡니다.
    /// 예: 작업대는 인벤토리가, 모닥불은 사냥(모닥불·요리를 가진 쪽)이 등록하고, 놓기 화면은 종류만 보고 찾아 씁니다.
    /// </summary>
    public static class Facilities
    {
        private static readonly Dictionary<FacilityKind, IFacilityBuilder> Builders = new Dictionary<FacilityKind, IFacilityBuilder>();

        public static FacilityKind KindFor(ResourceType item) => item switch
        {
            ResourceType.WorkbenchKit => FacilityKind.Workbench,
            ResourceType.StorageChestKit => FacilityKind.StorageChest,
            ResourceType.CampfireKit => FacilityKind.Campfire,
            ResourceType.TentKit => FacilityKind.Tent,
            ResourceType.FencePostKit => FacilityKind.FencePost,
            ResourceType.FencePanelKit => FacilityKind.FencePanel,
            ResourceType.LadderKit => FacilityKind.Ladder,
            _ => FacilityKind.None,
        };

        public static void Register(FacilityKind kind, IFacilityBuilder builder) => Builders[kind] = builder;

        public static void Unregister(FacilityKind kind, IFacilityBuilder builder)
        {
            if (Builders.TryGetValue(kind, out var current) && current == builder) Builders.Remove(kind);
        }

        public static bool TryGet(FacilityKind kind, out IFacilityBuilder builder) => Builders.TryGetValue(kind, out builder);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRegistry() => Builders.Clear();
    }
}
