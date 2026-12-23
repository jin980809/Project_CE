#if UNITY_EDITOR
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 테스트용 동물 소환(에디터 메뉴 ProjectCE > Test > 동물 소환, 12-18 예전 F7 늑대 소환 대신). 빌드에는 들어가지 않는다.
    // 동물은 방장 기준이라 혼자 플레이나 방장 PC에서만 만든다. 만든 동물은 서식지 소환과 같은 길로 참가자에게도 보인다.
    public sealed partial class IslandField
    {
        public enum DebugAnimal
        {
            Rabbit,
            Rat,
            Boar,
            BaldBoar,
            Wolf,
            WolfPack,
            DeerHerd,
            Bird,
            Chicken,
        }

        // 여러 마리를 따로 둘 때 한 자리에 겹치지 않게 벌리는 거리(m).
        const float DebugSpread = 3;
        // 소환한 멧돼지·늑대 무리가 머무는 범위(m). 예전 F7 늑대 무리와 같게 둔다.
        const float DebugBoarRoam = 24, DebugWolfRoam = 40;

        // 새를 앉힐 나뭇가지를 찾는 거리(m).
        const float DebugBirdRange = 60;

        /// <summary>내 생존자가 바라보는 쪽 distance(m) 앞 땅에 동물을 count마리(무리는 한 무리에 count마리) 둔다. 둔 마릿수와 안내.</summary>
        public int DebugSpawn(DebugAnimal kind, int count, float distance, out string message)
        {
            message = null;
            if (_player == null || camp == null) message = "생존자가 아직 준비되지 않았습니다.";
            else if (RemoteWildlife) message = "동물은 방장 기준이라 방장 PC(또는 혼자 플레이)에서만 소환할 수 있습니다.";
            if (message != null) return 0;
            count = Mathf.Max(1, count);
            var ahead = Flat(_player.forward);
            var side = Vector3.Cross(Vector3.up, ahead);
            var point = _player.position + ahead * distance;
            int placed = 0;
            switch (kind)
            {
                case DebugAnimal.WolfPack:
                    if (OpenGround(point, out var packGround, out _)) placed = AddWolfPack(packGround, packGround, DebugWolfRoam, count);
                    break;
                case DebugAnimal.DeerHerd:
                    if (OpenGround(point, out var herdGround, out _)) placed = AddDeerHerd(herdGround, count);
                    break;
                case DebugAnimal.Bird:
                    // 새는 땅이 아니라 가까운 빈 나뭇가지에 앉힌다.
                    placed = critters.FillBirdsNear(point, count, DebugBirdRange);
                    if (placed > 0) break;
                    message = "근처에 새가 앉을 판다누스 나무가 없습니다. 나무 가까이에서 다시 해 보세요.";
                    return 0;
                default:
                    for (int i = 0; i < count; i++)
                    {
                        // 앞쪽 줄에 좌우로 번갈아 벌린다(0, +1, -1, +2, ...).
                        int step = (i + 1) / 2 * (i % 2 == 0 ? 1 : -1);
                        if (SpawnOne(kind, point + side * (step * DebugSpread))) placed++;
                    }
                    break;
            }
            message = placed > 0 ? $"{placed}마리를 소환했습니다." : "둘 만한 땅을 찾지 못했습니다(물·바위·나무가 없는 쪽을 보고 다시 해 보세요).";
            if (placed > 0) camp.Notify("[테스트] 동물 " + placed + "마리 소환");
            return placed;
        }

        bool SpawnOne(DebugAnimal kind, Vector3 point)
        {
            switch (kind)
            {
                case DebugAnimal.Rabbit: return SpawnRabbitNear(point);
                case DebugAnimal.Rat: return SpawnRatNear(point);
                case DebugAnimal.Boar: return SpawnBoarNear(point);
                case DebugAnimal.BaldBoar:
                    if (!OpenGround(point, out var ground, out _)) return false;
                    return SpawnBoarNear(ground, ground, DebugBoarRoam, bald: true);
                case DebugAnimal.Chicken: return SpawnChickens(point, 1) > 0;
                case DebugAnimal.Wolf: return SpawnWolfNear(point);
                default: return false;
            }
        }
    }
}
#endif
