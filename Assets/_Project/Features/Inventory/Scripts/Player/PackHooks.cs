using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 배낭에 도구를 거는 자리(12-23 요청서 3장). 기준 자세(팔을 벌린 바인드 포즈)에서 발밑을 원점으로 잰 값(m, 도)이고,
    /// 도구는 모양 한가운데를 이 자리에 맞춘다. 지금 자세의 자리는 SurvivorPack.Place가 가슴 뼈로 구한다.
    /// 활은 사냥 쪽(Archer)이 그리므로 자리도 거기에 있고, 여기서는 곡괭이와 같은 자리를 쓴다는 것만 정한다.
    /// </summary>
    internal static class PackHooks
    {
        /// <summary>한 자리에는 도구 하나만 건다.</summary>
        internal enum Hook { None, Right, Back, Left }

        internal static Hook Of(ResourceType type)
        {
            switch (type)
            {
                case ResourceType.StoneAxe:
                case ResourceType.EmergencyAxe: return Hook.Right;
                case ResourceType.StonePickaxe:
                case ResourceType.Bow: return Hook.Back;
                case ResourceType.Spear:
                case ResourceType.Shovel:
                case ResourceType.Hoe:
                case ResourceType.FishingRod: return Hook.Left;
                default: return Hook.None;
            }
        }

        // 회전은 도구를 "손잡이가 원점, 머리가 +y, 날이 +x"로 세운 뒤의 값.
        internal static bool TryGet(ResourceType type, out Vector3 point, out Quaternion turn)
        {
            switch (type)
            {
                case ResourceType.StoneAxe:
                case ResourceType.EmergencyAxe: return At(.195f, 1.235f, -.270f, 0, 90, 3, out point, out turn);
                case ResourceType.StonePickaxe: return At(.030f, 1.140f, -.420f, -3, 0, 0, out point, out turn);
                case ResourceType.Spear: return At(-.196f, 1.420f, -.277f, -9, 90, 0, out point, out turn);
                case ResourceType.Shovel:
                case ResourceType.Hoe: return At(-.190f, 1.440f, -.262f, -3, 90, 0, out point, out turn);
                case ResourceType.FishingRod: return At(-.200f, 1.385f, -.495f, -1, 90, 0, out point, out turn);
                default:
                    point = default;
                    turn = Quaternion.identity;
                    return false;
            }
        }

        private static bool At(float x, float y, float z, float pitch, float yaw, float roll, out Vector3 point, out Quaternion turn)
        {
            point = new Vector3(x, y, z);
            turn = Quaternion.Euler(pitch, yaw, roll);
            return true;
        }
    }
}
