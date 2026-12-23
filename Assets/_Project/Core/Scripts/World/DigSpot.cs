using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 땅을 바꾼 한 번: 자리(월드 x, z)와 팠는지(삽) 쌓았는지(흙).
    /// 결과 높이가 그때 땅에 따라 달라지므로 판 것과 쌓은 것을 한 목록에 순서대로 적는다(<see cref="ITerrainDigger.Digs"/>).
    /// </summary>
    public readonly struct DigSpot
    {
        public readonly float x;
        /// <summary>월드 z.</summary>
        public readonly float y;
        /// <summary>true면 흙을 쌓은 것, false면 판 것.</summary>
        public readonly bool Fill;

        public DigSpot(float x, float z, bool fill)
        {
            this.x = x;
            y = z;
            Fill = fill;
        }

        public DigSpot(Vector3 center, bool fill) : this(center.x, center.z, fill) { }

        public Vector2 At => new Vector2(x, y);
    }
}
