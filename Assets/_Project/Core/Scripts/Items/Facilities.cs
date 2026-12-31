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
        // 텐트는 12-23에 게임에서 뺐다. 뒤 번호가 밀리지 않게 자리만 남긴다.
        Tent,
        FencePost,
        FencePanel,
        Ladder,
        // 통나무 묶음(12-10): 1m×1m 묶음(12-18)을 눕히거나 세운다. 건설(Construction)이 등록한다.
        Board,
        // 문(12-10): 폭 1m·높이 3m, 통나무 벽과 같은 자리에 세우고 E로 여닫는다. 건설(Construction)이 등록한다.
        Door,
        // 집 설계도(12-10): 6m×6m 통나무 집(바닥·벽·문·지붕)을 통나무 묶음·문 부품으로 한 번에 짓는다. 건설(Construction)이 등록한다.
        House,
        // 12-10: 바닷물을 넣어 두면 정제수·소금이 나오는 시설(증류 장치를 놓아 세움).
        Distiller,
        // 땅에 세우거나 벽에 거는 횃불(12-14): 손에 드는 횃불 아이템을 그대로 쓴다. 사냥(횃불을 가진 쪽)이 등록한다.
        Torch,
        Raft,
        Lookout,
        RaftSail,
        // 풀 침대(12-23).
        Bed,
        // 먹이통(12-29). 농사(Farming)가 등록한다.
        Trough,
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
    /// 예: 목책·판자는 건설 설계도의 단계 시간 합을 씁니다. 없으면 놓기 화면의 기본값을 씁니다.
    /// </summary>
    public interface IFacilityBuildTime
    {
        float BuildSeconds { get; }
    }

    /// <summary>
    /// 놓을 자리를 검사하면서 방향도 시설 쪽이 정할 때 IFacilityBuilder와 함께 붙입니다.
    /// 예: 벽에 기대는 시설은 가리킨 곳 근처의 벽을 찾아 등이 벽을 향하게 돌립니다(R로 돌릴 필요 없음).
    /// 놓기 화면은 CheckSpot이 통과하면 SpotRotation을 미리보기·설치 방향으로 씁니다.
    /// </summary>
    public interface IFacilitySpotRotation
    {
        Quaternion SpotRotation { get; }
    }

    /// <summary>
    /// 바닥뿐 아니라 벽·나무 옆면에도 놓는 시설에 IFacilityBuilder와 함께 붙입니다(12-14 횃불).
    /// 커서가 가리키는 면을 시설이 직접 찾습니다(나무는 충돌체와 보이는 줄기가 달라 놓기 화면의 판정을 쓸 수 없음).
    /// 돌려준 방향은 CheckSpot에 그대로 들어가므로, 시설은 방향만 보고 어느 면에 놓는 것인지 압니다.
    /// </summary>
    public interface IFacilitySurface
    {
        /// <summary>turn은 R로 돌린 각(도). 가리킨 곳에 면이 없으면 false.</summary>
        bool FindSurface(Ray pointer, float turn, Transform person, out Pose pose);
    }

    /// <summary>움직이는 것(문짝, 사람)에 붙이는 표시. 벽에 거는 시설은 여기에 걸지 않습니다.</summary>
    public interface IMovingSurface
    {
    }

    /// <summary>
    /// 정해진 자리에서만 놓는 시설에 IFacilityBuilder와 함께 붙입니다(12-14 사다리).
    /// 놓기 화면은 커서로 자리를 고르지 않고 Guide를 보여 줍니다. 설치는 그 시설을 가진 기능이 IFacilityInstaller로 시작합니다.
    /// </summary>
    public interface IFacilityFixedSpot
    {
        /// <summary>어디서 어떻게 놓는지 안내.</summary>
        string Guide { get; }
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
        /// <summary>
        /// 설치하는 동안 시설이 조금씩 생기는 모습을 보일지. false면 옅은 가이드만 두고 다 끝났을 때 한 번에 생깁니다
        /// (모닥불: 아직 불을 피우는 중인데 앞에서 모닥불이 지어지면 어색함, 12-23 사용자).
        /// </summary>
        bool ShowsProgress { get; }
    }

    /// <summary>
    /// 놓을 자리와 방향을 시설 쪽이 격자·다른 부품에 맞춰 정할 때 IFacilityBuilder와 함께 붙입니다(12-10 판자).
    /// 놓기 화면은 커서가 가리킨 곳(hit)과 기본 방향을 넘기고, 돌려받은 pose로 미리보기를 놓고 짓습니다.
    /// 다 지을 때 다시 볼 때는 IFacilityBuilder.CheckSpot(pose 그대로)을 씁니다.
    /// T 키(Toggle)로 놓는 모양(예: 눕히기 ↔ 세우기)을 바꿉니다.
    /// </summary>
    public interface IFacilityPose
    {
        bool CheckPose(RaycastHit hit, Quaternion rotation, Transform person, out Pose pose, out string reason);

        /// <summary>T를 눌렀을 때 바뀔 모양 안내(예: "T 세우기"). 없으면 null.</summary>
        string ToggleHint { get; }

        void Toggle();
    }

    /// <summary>놓기 화면이 자리를 찾는 시설(IFacilitySlots)에 넘기는 조준 정보.</summary>
    public struct FacilityAim
    {
        public Ray Ray;
        /// <summary>조준선이 닿은 표면이 있는지. 허공이면 false.</summary>
        public bool HasHit;
        public RaycastHit Hit;
        public Transform Person;
        /// <summary>손이 닿는 거리(평면, m).</summary>
        public float Reach;
        /// <summary>화면 가운데로 겨누는지(3인칭).</summary>
        public bool Centered;
        /// <summary>자동으로 붙이지 않고 가리킨 곳에 세밀하게 맞출지.</summary>
        public bool Fine;
        /// <summary>가진 개수. 한 번에 여러 개 놓을 때 이보다 많이 쓰지 않는다.</summary>
        public int Have;
    }

    /// <summary>
    /// 붙일 수 있는 자리를 시설 쪽이 찾아 조준에 가장 가까운 곳을 골라 줄 때 IFacilityBuilder와 함께 붙입니다(12-23 통나무 묶음·문).
    /// 표면을 정확히 가리키지 않아도 되고, 한 번에 여러 개를 놓을 수 있습니다.
    /// </summary>
    public interface IFacilitySlots
    {
        /// <summary>놓을 자리와 한 번에 쓰는 개수. 못 놓으면 false와 까닭. 보여 줄 자리도 없으면 count가 0.</summary>
        bool FindSlot(in FacilityAim aim, out Pose pose, out int count, out string reason);

        void BuildSlot(Pose pose, int count);

        /// <summary>아이템을 새로 들었을 때 고른 방향을 처음으로 돌린다.</summary>
        void Begin();

        /// <summary>R: 다른 방향의 자리로.</summary>
        void Turn();

        /// <summary>T: 놓는 모양 바꾸기.</summary>
        void Toggle();

        /// <summary>T를 눌렀을 때 바뀔 모양 안내. 없으면 null.</summary>
        string ToggleHint { get; }

        /// <summary>지금 모양 이름(안내 글자).</summary>
        string ShapeName { get; }
    }

    /// <summary>
    /// 놓는 자리(가운데)까지 손이 닿는 거리(m)를 시설 쪽이 정할 때 IFacilityBuilder와 함께 붙입니다(12-10 집 설계도).
    /// 큰 시설은 가운데가 멀어도 가장자리가 가까우면 되므로 놓기 화면의 기본 거리보다 길게 줍니다.
    /// </summary>
    public interface IFacilityReach
    {
        float Reach { get; }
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
            ResourceType.BedKit => FacilityKind.Bed,
            ResourceType.FencePostKit => FacilityKind.FencePost,
            ResourceType.FencePanelKit => FacilityKind.FencePanel,
            ResourceType.LadderKit => FacilityKind.Ladder,
            ResourceType.BoardKit => FacilityKind.Board,
            ResourceType.DoorKit => FacilityKind.Door,
            ResourceType.HousePlan => FacilityKind.House,
            ResourceType.DistillKit => FacilityKind.Distiller,
            ResourceType.Torch => FacilityKind.Torch,
            ResourceType.RaftKit => FacilityKind.Raft,
            ResourceType.RaftSailKit => FacilityKind.RaftSail,
            ResourceType.LookoutKit => FacilityKind.Lookout,
            ResourceType.TroughKit => FacilityKind.Trough,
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
