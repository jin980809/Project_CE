#if UNITY_EDITOR
using System.Collections.Generic;
using ProjectCE.Core;
using ProjectCE.Features.Farming;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 테스트 창(ProjectCE > Test > 농사·목축)이 쓰는 가축 기능. 빌드에는 들어가지 않는다.
    public sealed partial class IslandField
    {
        // 불러올 때는 소환 창으로 둔 동물이 조금 멀어도 오게 평소보다 넓게 찾는다(m).
        const float DebugLureRange = 80;

        /// <summary>방장: 기다리지 않고 지금 바로 동물을 작물로 보낸다. 나선 마릿수.</summary>
        public int DebugLure()
        {
            if (RemoteWildlife) return 0;
            int sent = 0;
            foreach (var thing in FarmThing.All)
            {
                if (errands.Count >= MostErrands) break;
                if (!thing.Tempting || errands.Exists(e => e.Thing == thing.Id)) continue;
                if (SendGrazer(thing, DebugLureRange, DebugLureRange)) sent++;
            }
            return sent;
        }

        /// <summary>방장: 우리마다 짝이 있는 종류가 지금 바로 새끼를 낳는다. 낳은 수.</summary>
        public int DebugBirth()
        {
            if (RemoteWildlife) return 0;
            int born = 0;
            var done = new HashSet<(Pen, ResourceType)>();
            foreach (var t in new List<Tamed>(livestock))
                if (Exists(t.Animal) && ClosedPenAt(BodyOf(t.Animal).position) is Pen pen && done.Add((pen, t.Kind)) && TryBirth(t, pen, true)) born++;
            return born;
        }

        /// <summary>방장: 새끼를 모두 다 자라게 한다.</summary>
        public void DebugGrowBabies()
        {
            if (RemoteWildlife) return;
            foreach (var t in livestock)
                if (Exists(t.Animal)) SetSize(t, 1);
        }

        /// <summary>방장: 가축을 모두 치운다. 치운 수.</summary>
        public int DebugClearLivestock()
        {
            if (RemoteWildlife) return 0;
            int count = 0;
            foreach (var t in new List<Tamed>(livestock))
            {
                if (!Exists(t.Animal)) continue;
                RemoveAnimal(t.Animal);
                count++;
            }
            livestock.Clear();
            return count;
        }

        /// <summary>가축 수(어른, 새끼)와, 내가 선 자리가 막힌 우리인지. 우리면 넓이(㎡)와 그 안의 가축 수.</summary>
        public void DebugLivestockState(out int adults, out int babies, out bool penned, out float area, out int inside)
        {
            adults = babies = inside = 0;
            var pen = _player != null ? ClosedPenAt(_player.position) : null;
            penned = pen != null;
            area = penned ? pen.Cells.Count * PenCell * PenCell : 0;
            foreach (var t in livestock)
            {
                if (!Exists(t.Animal)) continue;
                if (t.Size >= 1) adults++;
                else babies++;
                if (penned && pen.Contains(BodyOf(t.Animal).position)) inside++;
            }
        }
    }
}
#endif
