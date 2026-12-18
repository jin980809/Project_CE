using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 사슴 무리(2~4마리). 우두머리(살아 있는 첫 마리)가 풀을 뜯으며 천천히 옮겨 다니고, 나머지는 우두머리 곁에 머문다.
    // 한 마리가 놀라 달아나면 무리 전체가 같은 위협에서 달아난다. 방장(혼자) PC에서만 쓴다.
    public sealed class DeerHerd
    {
        public readonly List<FieldDeer> Members = new List<FieldDeer>();

        /// <summary>살아 있는 첫 사슴. 없으면 null.</summary>
        public FieldDeer Leader
        {
            get
            {
                foreach (var d in Members)
                    if (!d.Dead) return d;
                return null;
            }
        }

        /// <summary>한 마리가 threat에 놀랐다: 나머지도 조금씩 늦게 같은 쪽에서 달아난다. unseen: 화살 소리에만 놀람(FieldDeer.Flee).</summary>
        public void Panic(FieldDeer from, Vector3 threat, bool unseen = false)
        {
            foreach (var d in Members)
                if (d != from && !d.Dead) d.Flee(threat, Random.Range(.05f, .4f), unseen);
        }

        public int IndexOf(FieldDeer deer) => Members.IndexOf(deer);
    }
}
