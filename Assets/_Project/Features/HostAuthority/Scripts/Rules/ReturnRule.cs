using ProjectCE.Core;

namespace ProjectCE.Features.HostAuthority
{
    /// <summary>
    /// 가방에서 빠졌다가 같은 사람에게 되돌아오는 물건(12-10 장부 빈틈).
    /// - 창·화살: 던지고 쏘면 빠지고, 박힌 것을 줍거나 동물을 손질하면 돌아온다.
    /// - 시설 세트와 횃불: 설치를 시작하면 빠지고, 그만두면 돌아온다(가방이 차면 발밑 바닥 아이템으로).
    /// 방장은 빠진 만큼을 <see cref="Seconds"/> 동안 기억해 두고, 그 안에 돌아온 만큼은 정상으로 본다.
    /// 자기가 가졌던 것보다 많이 돌아올 수는 없으므로 복사 조작은 여전히 잡힌다.
    /// </summary>
    public static class ReturnRule
    {
        /// <summary>빠진 것을 기억하는 시간(초). 박힌 화살을 한참 뒤에 주울 수 있어 길게 둔다.</summary>
        public const float Seconds = 1800f;

        public static bool Returns(ResourceType type)
        {
            switch (type)
            {
                case ResourceType.Spear:
                case ResourceType.Arrow:
                case ResourceType.WorkbenchKit:
                case ResourceType.StorageChestKit:
                case ResourceType.CampfireKit:
                case ResourceType.TentKit:
                case ResourceType.FencePostKit:
                case ResourceType.FencePanelKit:
                case ResourceType.LadderKit:
                case ResourceType.Torch:
                case ResourceType.BoardKit:
                case ResourceType.DoorKit:
                case ResourceType.HousePlan:
                    return true;
                default:
                    return false;
            }
        }
    }
}
