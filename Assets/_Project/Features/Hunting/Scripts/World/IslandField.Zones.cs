using System;
using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 서식지·사냥감 풀밭에 사는 동물의 소속. 하루 마릿수를 세는 WildlifeSpawner(ZoneQuota)가 쓴다. 방장(혼자) PC에서만 쓴다.
    public sealed partial class IslandField
    {
        // 풀밭에 내보낸 사슴·토끼와 그 풀밭. 놀라서 멀리 달아나도 그 풀밭의 마릿수로 센다.
        readonly List<(object Animal, Vector3 Home)> meadowGame = new List<(object, Vector3)>();

        /// <summary>서식지에 사는 동물이 잡혔다(종류, 소속 자리. 소속을 모르면 null, 잡힌 자리).</summary>
        internal event Action<WildlifeZoneKind, Vector3?, Vector3> ZoneGameKilled;

        void NoteZoneKill(object animal)
        {
            switch (animal)
            {
                case FieldBoar b:
                    ZoneGameKilled?.Invoke(WildlifeZoneKind.Boar, b.Home, b.Body.position);
                    break;
                case FieldWolf w:
                    ZoneGameKilled?.Invoke(WildlifeZoneKind.Wolf, w.Pack != null && w.Pack.Resident ? w.Pack.Home : (Vector3?)null, w.Body.position);
                    break;
                case FieldDeer _:
                case Hare _:
                    Vector3? home = null;
                    foreach (var entry in meadowGame)
                        if (entry.Animal == animal) home = entry.Home;
                    ZoneGameKilled?.Invoke(WildlifeZoneKind.Meadow, home, GameBody(animal).position);
                    break;
            }
        }

        /// <summary>풀밭에 사는 살아 있는 사슴·토끼 수. 우연히 풀밭에 들어와 있는 것도 센다.</summary>
        internal int CountMeadowGame(Vector3 home, float radius)
        {
            meadowGame.RemoveAll(e => GameBody(e.Animal) == null || GameDead(e.Animal));
            int count = 0;
            foreach (var d in deer)
                if (!d.Dead && d.Tame == null && Counts(d, d.Body)) count++;
            foreach (var h in hares)
                if (h.state != HareState.Dead && h.tame == null && Counts(h, h.body)) count++;
            return count;

            bool Counts(object animal, Transform body)
            {
                foreach (var entry in meadowGame)
                    if (entry.Animal == animal) return entry.Home == home;
                return FlatGap(body.position, home) < radius * radius;
            }
        }

        /// <summary>풀밭 안 point에 사슴 무리(count마리) 또는 토끼 한 마리를 내보낸다. 둔 마릿수를 돌려준다.</summary>
        internal int SpawnMeadowGame(Vector3 point, Vector3 home, int count, bool asDeer)
        {
            int deerBefore = deer.Count, haresBefore = hares.Count;
            if (asDeer) SpawnDeerHerdNear(point, count);
            else SpawnRabbitNear(point);
            for (int i = deerBefore; i < deer.Count; i++) meadowGame.Add((deer[i], home));
            for (int i = haresBefore; i < hares.Count; i++) meadowGame.Add((hares[i], home));
            return deer.Count - deerBefore + hares.Count - haresBefore;
        }

        static Transform GameBody(object animal) => animal is FieldDeer d ? d.Body : animal is Hare h ? h.body : null;

        static bool GameDead(object animal) => animal is FieldDeer d ? d.Dead : animal is Hare h && h.state == HareState.Dead;
    }
}
