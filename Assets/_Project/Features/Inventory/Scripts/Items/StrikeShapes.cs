using System.Collections.Generic;
using UnityEngine;
using Part = ProjectCE.Features.Inventory.TreeStumpBuilder.Part;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 찍은 만큼 캔 티가 나는 모양(12-15 사용자): 나무는 찍은 쪽이 V자로 파여 얇아지고, 바위는 찍은 쪽 모서리부터 덩어리가 떨어져 나간다.
    /// 무작위를 쓰지 않고 찍은 횟수와 방향만으로 정해, 멀티의 모든 PC와 저장을 불러온 뒤가 같은 모양이다.
    /// 방향·높이는 모두 모양(Part) 기준이고, 만든 메시는 부른 쪽이 지운다.
    /// </summary>
    internal static class StrikeShapes
    {
        // 쓰러지기 바로 전에 파인 깊이(줄기 굵기 비율). 최대 반까지만 판다(12-15 사용자: .78은 너무 많이 베여 보임).
        private const float NotchDepth = .5f;
        // 파인 곳 윗면·아랫면의 기울기. 도끼로 벤 자리처럼 윗면이 가파르다.
        private const float NotchRise = 1.3f, NotchDrop = .5f;
        // 많이 기운 나무에서도 파인 면이 수직을 넘어 뒤집히지 않게 하는 한계(위로 1만큼 갈 때 옆으로 가는 정도).
        private const float SlopeMin = .25f;
        // 줄기 굵기를 재는 띠의 절반 높이, 파인 곳 위아래로 더 자르는 여유(m).
        private const float SectionHalf = .02f, NotchMargin = .15f;

        // 바위를 깨는 쪽: 찍은 쪽에서 돌린 각도와 위로 든 각도(°). 첫 번째는 찍은 쪽이고, 갈수록 둘레와 위를 돌아가며 깬다.
        // 한쪽만 깎으면 남은 덩어리가 찍는 사람에게서 멀어져 곡괭이가 허공을 친다.
        private static readonly Vector2[] BreakSides =
        {
            new Vector2(30f, 40f), new Vector2(-50f, 50f), new Vector2(105f, 46f), new Vector2(-5f, 74f),
            new Vector2(-150f, 44f), new Vector2(60f, 66f), new Vector2(-95f, 60f),
        };
        // 한 번 깰 때 면 하나로 자르면 칼로 벤 것처럼 매끈해서, 방향과 깊이가 조금씩 다른 면 셋으로 울퉁불퉁하게 깬다.
        // (더 돌린 각도, 더 든 각도, 두께 비율)
        private static readonly Vector3[] Facets =
        {
            new Vector3(0f, 0f, 1f), new Vector3(31f, 13f, .8f), new Vector3(-27f, -17f, .72f),
        };
        // 한 번에 떨어지는 두께(그 방향으로 남은 크기 비율). 적게 찍는 작은 바위는 더 크게 깨진다.
        private const float BreakMost = .4f, BreakLeast = .27f;

        /// <summary>
        /// 나무 whole의 줄기를 up 높이 level에서 toward(수평, 찍은 쪽) 쪽부터 판다. progress 0~1, scale은 1m의 길이(모양 기준).
        /// 줄기를 못 찾으면 Mesh가 null.
        /// </summary>
        public static Part Notch(Part whole, Vector3 up, Vector3 toward, float level, float progress, float scale, Material wood)
        {
            var made = new List<Part>();
            Part Keep(Part part)
            {
                made.Add(part);
                return part;
            }
            try
            {
                var trunk = Keep(TreeStumpBuilder.TrunkOnly(whole, up));
                if (trunk.Mesh == null) return default;
                var section = Keep(Between(trunk, up, level - SectionHalf * scale, level + SectionHalf * scale, wood, made));
                if (section.Mesh == null) return default;
                // 판다누스처럼 밑동이 여러 갈래면 갈래마다 따로 판다. 한꺼번에 파면 앞쪽 줄기는 통째로 끊기고 뒤쪽은 그대로다.
                var rings = WoodRings.Stems(section.Mesh, up, level);
                if (rings.Count == 0) return default;
                var stems = Stems(rings, toward);
                float depth = 0f;
                foreach (var stem in stems) depth = Mathf.Max(depth, stem.Width * NotchDepth * Mathf.Clamp01(progress));
                // 줄기가 휘었거나 굵기가 달라지면 비스듬한 면이 계산보다 더 멀리서 껍질과 만나므로, 깊이만큼 여유를 더 둔다(모자라면 수평으로 잘림).
                float margin = depth + NotchMargin * scale;
                float top = level + depth * NotchRise + margin, bottom = level - depth * NotchDrop - margin;

                // 파는 곳 둘레만 잘라 다루고 나머지 줄기와 잎은 그대로 붙인다. 비스듬한 면이 높은 곳의 잎까지 자르지 않게.
                var above = Keep(TreeStumpBuilder.Trim(trunk, -up, -top, wood));
                var below = Keep(TreeStumpBuilder.Trim(trunk, up, bottom, wood));
                var middle = Keep(Between(trunk, up, bottom, top, wood, made));
                var kept = new List<Part> { Keep(TreeStumpBuilder.WithoutTrunk(whole)), above, below };
                // 쐐기를 빼고 남는 것 = 윗면보다 위 + (윗면보다 아래이면서 아랫면보다 아래).
                foreach (var stem in stems)
                {
                    // 이 갈래의 몫: 다른 갈래와의 가운데에서 세로로 나눈다.
                    var mine = middle;
                    foreach (var other in stems)
                    {
                        var gap = Vector3.ProjectOnPlane(other.Center - stem.Center, up);
                        if (gap.sqrMagnitude < 1e-8f) continue;
                        var side = gap.normalized;
                        mine = Keep(TreeStumpBuilder.Trim(mine, side, Vector3.Dot((other.Center + stem.Center) * .5f, side), wood));
                    }
                    // 파인 곳의 가장 깊은 선은 (높이 level, 찍은 쪽으로 apex).
                    float apex = stem.Near - stem.Width * NotchDepth * Mathf.Clamp01(progress);
                    // 두 면을 줄기가 기운 만큼 같이 기울인다. 땅 기준으로만 자르면 찍는 쪽으로 기운 나무는 윗면이 줄기와 거의 나란해져
                    // 위로 길게 깎였다(12-15 사용자). 벌어지는 높이는 곧은 나무와 같은 깊이 × NotchRise·NotchDrop이 된다.
                    float steepRise = 1f / Mathf.Max(SlopeMin, 1f / NotchRise + stem.Lean);
                    float steepDrop = 1f / Mathf.Max(SlopeMin, 1f / NotchDrop - stem.Lean);
                    // 갈래가 위에서 합쳐지는 판다누스처럼 바깥으로 더 나온 줄기도 있으니, 다루는 띠 안에서 두 면이 꼭 껍질 밖까지 닿게 눕힌다.
                    // 못 닿으면 남은 데가 수평으로 잘려 보인다.
                    Reach(mine, up, toward, level, out float upper, out float lower);
                    if (upper > apex) steepRise = Mathf.Min(steepRise, (top - level) / (upper - apex));
                    if (lower > apex) steepDrop = Mathf.Min(steepDrop, (level - bottom) / (lower - apex));
                    Vector3 rise = up - toward * steepRise, drop = up + toward * steepDrop;
                    float riseLevel = (level - apex * steepRise) / rise.magnitude, dropLevel = (level + apex * steepDrop) / drop.magnitude;
                    var under = Keep(TreeStumpBuilder.Trim(mine, rise.normalized, riseLevel, wood));
                    kept.Add(Keep(TreeStumpBuilder.Trim(mine, -rise.normalized, -riseLevel, wood)));
                    kept.Add(Keep(TreeStumpBuilder.Trim(under, drop.normalized, dropLevel, wood)));
                }
                var notched = TreeStumpBuilder.Join(whole.Shadows, kept.ToArray());
                WoodRings.Map(notched, wood, up, level, rings);
                return notched;
            }
            finally
            {
                foreach (var part in made) Free(part);
            }
        }

        private struct Stem
        {
            public Vector3 Center;
            // Lean: 위로 1만큼 갈 때 찍은 쪽으로 기우는 정도(반대로 기울면 음수).
            public float Near, Width, Lean;
        }

        // level보다 위·아래에서 찍은 쪽으로 가장 나온 자리.
        private static void Reach(Part part, Vector3 up, Vector3 toward, float level, out float upper, out float lower)
        {
            upper = lower = float.NegativeInfinity;
            if (part.Mesh == null) return;
            foreach (var v in part.Mesh.vertices)
            {
                float d = Vector3.Dot(v, toward);
                if (Vector3.Dot(v, up) >= level) upper = Mathf.Max(upper, d);
                else lower = Mathf.Max(lower, d);
            }
        }

        // 갈래마다 찍은 쪽에서 본 가장자리와 굵기.
        private static List<Stem> Stems(List<WoodRings.Stem> rings, Vector3 toward)
        {
            var stems = new List<Stem>();
            foreach (var ring in rings)
            {
                float near = float.NegativeInfinity, far = float.PositiveInfinity;
                foreach (var v in ring.Points)
                {
                    float d = Vector3.Dot(v, toward);
                    near = Mathf.Max(near, d);
                    far = Mathf.Min(far, d);
                }
                stems.Add(new Stem { Center = ring.Center, Near = near, Width = near - far, Lean = Vector3.Dot(ring.Lean, toward) });
            }
            return stems;
        }

        private static Part Between(Part whole, Vector3 up, float bottom, float top, Material inside, List<Part> made)
        {
            var part = TreeStumpBuilder.Trim(whole, up, top, inside);
            made.Add(part);
            return TreeStumpBuilder.Trim(part, -up, -bottom, inside);
        }

        /// <summary>
        /// 바위 whole(이미 done번 깨진 모양)을 total번 중 strikes번 깨진 모양으로 만든다. toward는 찍은 쪽(수평), ground는 땅 높이(up 방향):
        /// 묻힌 아랫부분까지 크기로 치면 보이는 곳이 거의 안 깨지므로 땅 위만 보고 정한다. 못 만들면 Mesh가 null.
        /// </summary>
        public static Part Break(Part whole, Vector3 up, Vector3 toward, float ground, int done, int strikes, int total, Material inside)
        {
            float bite = Mathf.Lerp(BreakMost, BreakLeast, Mathf.InverseLerp(3f, 8f, total));
            var part = whole;
            for (int i = done * Facets.Length; i < strikes * Facets.Length; i++)
            {
                var side = BreakSides[i / Facets.Length % BreakSides.Length];
                var facet = Facets[i % Facets.Length];
                var outward = Quaternion.AngleAxis(side.x + facet.x, up) * toward;
                float tilt = (side.y + facet.y) * Mathf.Deg2Rad;
                var normal = (outward * Mathf.Cos(tilt) + up * Mathf.Sin(tilt)).normalized;
                if (!RangeAbove(part.Mesh, normal, up, ground, out float far, out float near)) break;
                var next = TreeStumpBuilder.Trim(part, normal, Mathf.Lerp(near, far, bite * facet.z), inside);
                if (next.Mesh == null) break;
                if (part.Mesh != whole.Mesh) Free(part);
                part = next;
            }
            return part.Mesh != whole.Mesh ? part : default;
        }

        public static void Free(Part part)
        {
            if (part.Mesh != null) Object.Destroy(part.Mesh);
        }

        private static bool RangeAbove(Mesh mesh, Vector3 direction, Vector3 up, float ground, out float min, out float max)
        {
            min = float.PositiveInfinity;
            max = float.NegativeInfinity;
            foreach (var v in mesh.vertices)
            {
                if (Vector3.Dot(v, up) < ground) continue;
                float d = Vector3.Dot(v, direction);
                min = Mathf.Min(min, d);
                max = Mathf.Max(max, d);
            }
            return max > min;
        }
    }
}
