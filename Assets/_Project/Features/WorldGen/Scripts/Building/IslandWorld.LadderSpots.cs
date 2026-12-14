using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    // 바위·절벽 고원의 사다리 자리(LadderSpotTable)를 섬에 놓인 프랍마다 실제 땅에 맞춰 등록한다(LadderAnchorMarker → Core LadderAnchors).
    // 돌산은 바위 여러 개를 한 덩어리로 보고, 되는 자리를 모두 모은 뒤 둘레 방향으로 고르게 골라 쓴다(한쪽에 몰리지 않게).
    // Play 중에만 한다. 씬에 미리 배치된 섬도 다시 굽지 않고 쓸 수 있고, 자리는 프랍 배치로만 정해져 모든 PC가 같다.
    // 벽에 닿을 때까지 밀어 붙이고, 그래도 윗부분이 벽에서 뜨는 자리는 버린다(바위가 클수록 정한 자리의 틈도 벌어진다).
    // 발 놓을 땅이 없거나, 기둥이 바위에 걸리거나, 꼭대기가 막힌 자리는 등록하지 않는다(돌산처럼 바위가 겹쳐 있는 곳).
    public sealed partial class IslandWorld
    {
        // 바위가 이보다 많이 누워 있으면(도) 정한 모양이 맞지 않는다. 바위를 세워 쓰는 돌산 기둥은 따로 정한 자리를 쓴다.
        private const float LadderMaxTilt = 12f;
        // 걸친 곳 바로 아래 벽을 건너뛰고 재기 시작하는 거리, 기둥 좌우 간격의 절반(m).
        private const float LadderProbeStart = .25f, LadderRailHalfGap = .22f;
        // 벽에 붙였을 때 남기는 틈, 꼭대기와 벽 사이로 봐주는 틈, 윗부분 틈의 평균 한도(m). 넘으면 사다리가 공중에 떠 보인다(12-14 사용자).
        private const float LadderContact = .1f, LadderTopGap = .35f, LadderUpperGap = .45f;
        private const float LadderGapStep = .3f, LadderGapReach = 3f;
        // 정한 걸침 위치를 벽에서 이만큼 띄워 재기 시작한다(바위가 커지면 가장자리 안쪽에 묻힐 수 있어서).
        private const float LadderStandOff = .25f;
        // 바위에서는 이보다 낮은 자리(m)는 사다리가 필요 없어 뺀다. 발끼리는 이만큼(m) 떨어뜨린다.
        private const float LadderRockMinRise = 1.8f, LadderSpacing = 4f;
        // 한 덩어리에서 고르는 최대 수: 땅에서 오르는 자리, 턱에서 이어 오르는 자리. 돌산은 크고 홀로 선 바위는 작다.
        private const int FormationGroundSpots = 16, FormationLedgeSpots = 10, RockGroundSpots = 8, RockLedgeSpots = 3;
        // 발 자리가 이보다 깊은 물속이면(m) 사다리를 놓을 수 없으므로 뺀다.
        private const float LadderMaxWater = .8f;
        // 바위 속인지 볼 때 위로 살피는 높이(m). 가장 높은 돌산 기둥보다 높다.
        private const float LadderSkyHeight = 80f;
        // 올라설 자리를 찾는 거리(사다리에서 벽 안쪽으로, m). 가까운 곳부터 본다.
        private static readonly float[] LadderLandings = { .8f, 1.1f, 1.4f, 1.8f };

        private struct LadderFit
        {
            public Vector3 Foot, Top, Landing, Front;
            public float UpperGap;
            // 땅(지형)에서 바로 오르는 자리인지. 아니면 다른 바위 턱에서 이어 오른다.
            public bool FromGround;
            // 덩어리 가운데에서 본 방향(도).
            public float Angle;
            public string Name;
        }

        private void BuildLadderSpots()
        {
            if (!Application.isPlaying || _generated == null) return;
            Physics.SyncTransforms();
            var root = new GameObject("LadderSpots").transform;
            root.SetParent(_generated, false);
            var feet = new List<Vector3>();
            int rocks = 0, lower = 0, upper = 0;
            var timer = System.Diagnostics.Stopwatch.StartNew();
            // 돌산마다 한 묶음, 홀로 선 바위는 저마다 한 묶음.
            var mountains = new List<LadderFit>[Map.Formations.Count];
            var singles = new List<List<LadderFit>>();
            foreach (var go in _objects.Values)
            {
                if (go == null) continue;
                string name = go.name;
                int mark = name.LastIndexOf('#');
                if (mark > 0) name = name.Substring(0, mark);
                var t = go.transform;
                bool upright = Vector3.Angle(t.right, Vector3.up) <= LadderMaxTilt;
                if (!upright && Vector3.Angle(t.up, Vector3.up) > LadderMaxTilt) continue;
                if (!(upright ? LadderSpotTable.TryGetUprightRock(name, out var spots) : LadderSpotTable.TryGetRock(name, out spots))) continue;
                int mountain = FormationAt(t.position);
                List<LadderFit> found;
                if (mountain >= 0) found = mountains[mountain] ??= new List<LadderFit>();
                else singles.Add(found = new List<LadderFit>());
                CollectLadderSpots(found, name, t.position, t.rotation, t.localScale.x, spots, LadderRockMinRise,
                    mountain >= 0 ? Map.Formations[mountain].Center : t.position);
            }
            int mountainSpots = 0;
            foreach (var found in mountains)
                if (found != null) mountainSpots += SpreadLadderSpots(root, found, FormationGroundSpots, FormationLedgeSpots, feet);
            foreach (var found in singles) rocks += SpreadLadderSpots(root, found, RockGroundSpots, RockLedgeSpots, feet);
            var cliff = FindPlateau();
            var model = LandmarkModels.CliffPlateau;
            if (cliff != null && model != null)
            {
                // 모델 뿌리의 회전·배율(FBX 축 변환)은 정한 좌표에 이미 들어 있으므로 빼고 쓴다.
                var pt = model.transform;
                var rotation = cliff.rotation * Quaternion.Inverse(pt.localRotation);
                float scale = cliff.localScale.x / pt.localScale.x;
                lower = AddPlateauSpots(root, cliff.position, rotation, scale, LadderSpotTable.PlateauLower);
                upper = AddPlateauSpots(root, cliff.position, rotation, scale, LadderSpotTable.PlateauUpper);
                // 섬 생성이 벽을 재서 만든 예전 자리는 정한 모양이 아니라 끈다.
                // 땅 모양 때문에 1단 자리가 하나도 안 잡혔을 때만 남긴다(고원에 오를 길이 없어지면 안 되므로).
                if (lower > 0) HideMeasuredPlateauSpot(root);
            }
            Debug.Log($"[IslandWorld] 사다리 자리: 돌산 {Map.Formations.Count}개에 {mountainSpots}곳, 홀로 선 바위 {singles.Count}개에 {rocks}곳, 절벽 고원 1단 {lower}곳 · 2단 {upper}곳 ({timer.ElapsedMilliseconds}ms)", this);
        }

        private void HideMeasuredPlateauSpot(Transform keep)
        {
            foreach (var marker in _generated.GetComponentsInChildren<LadderAnchorMarker>())
                if (marker.name == "LadderSpot_CliffPlateau" && !marker.transform.IsChildOf(keep)) marker.gameObject.SetActive(false);
        }

        private Transform FindPlateau()
        {
            if (_plateau != null) return _plateau.transform;
            // 씬에 배치된 섬에서는 _plateau가 비어 있다.
            foreach (Transform group in _generated)
            {
                var found = group.Find("CliffPlateau");
                if (found != null) return found;
            }
            return null;
        }

        private int FormationAt(Vector3 position)
        {
            int best = -1;
            float bestGap = float.MaxValue;
            for (int i = 0; i < Map.Formations.Count; i++)
            {
                var formation = Map.Formations[i];
                float x = position.x - formation.Center.x, z = position.z - formation.Center.z;
                float gap = x * x + z * z;
                if (gap > formation.Radius * formation.Radius || gap >= bestGap) continue;
                bestGap = gap;
                best = i;
            }
            return best;
        }

        private int AddPlateauSpots(Transform root, Vector3 position, Quaternion rotation, float scale, IReadOnlyList<LadderSpotTable.Spot> spots)
        {
            var found = new List<LadderFit>();
            CollectLadderSpots(found, "CliffPlateau", position, rotation, scale, spots, LadderAnchor.MinRise, position);
            foreach (var fit in found) AddLadderAnchor(root, "LadderSpot_" + fit.Name, fit.Foot, fit.Top, fit.Landing, fit.Front);
            return found.Count;
        }

        // 이 바위에서 실제로 세울 수 있는 자리를 모두 모은다.
        private void CollectLadderSpots(List<LadderFit> found, string name, Vector3 position, Quaternion rotation, float scale,
            IReadOnlyList<LadderSpotTable.Spot> spots, float minRise, Vector3 center)
        {
            foreach (var spot in spots)
            {
                var front = rotation * spot.Front;
                front.y = 0f;
                front.Normalize();
                var top = position + rotation * (spot.Top * scale) + front * LadderStandOff;
                if (!FitLadder(top, front, spot.Lean, minRise, out var fit)) continue;
                if (TryGetWaterColumn(fit.Foot, out float surface, out _) && surface - fit.Foot.y > LadderMaxWater) continue;
                fit.Name = name;
                fit.Angle = Mathf.Atan2(fit.Foot.z - center.z, fit.Foot.x - center.x) * Mathf.Rad2Deg;
                found.Add(fit);
            }
        }

        // 모은 자리에서 이미 고른 방향과 가장 먼 것부터 골라 둘레에 고르게 놓는다. 땅에서 오르는 자리를 먼저 채운다.
        private static int SpreadLadderSpots(Transform root, List<LadderFit> found, int ground, int ledge, List<Vector3> feet)
        {
            var angles = new List<float>();
            int added = 0;
            for (int pass = 0; pass < 2; pass++)
            {
                bool fromGround = pass == 0;
                angles.Clear();
                for (int n = fromGround ? ground : ledge; n > 0; n--)
                {
                    int best = -1;
                    float bestScore = float.MinValue;
                    for (int i = 0; i < found.Count; i++)
                    {
                        var fit = found[i];
                        if (fit.FromGround != fromGround || TooClose(feet, fit.Foot)) continue;
                        float apart = 60f;
                        foreach (float angle in angles) apart = Mathf.Min(apart, Mathf.Abs(Mathf.DeltaAngle(angle, fit.Angle)));
                        // 방향이 먼저이고, 비슷하면 높고 벽에 잘 붙는 자리.
                        float score = apart + Mathf.Min(fit.Top.y - fit.Foot.y, 6f) - fit.UpperGap * 10f;
                        if (score <= bestScore) continue;
                        bestScore = score;
                        best = i;
                    }
                    if (best < 0) break;
                    var pick = found[best];
                    angles.Add(pick.Angle);
                    feet.Add(pick.Foot);
                    AddLadderAnchor(root, "LadderSpot_" + pick.Name, pick.Foot, pick.Top, pick.Landing, pick.Front);
                    added++;
                }
            }
            return added;
        }

        private static bool TooClose(List<Vector3> feet, Vector3 foot)
        {
            foreach (var other in feet)
                if ((other - foot).sqrMagnitude < LadderSpacing * LadderSpacing) return true;
            return false;
        }

        /// <summary>걸친 곳(top)에서 기울기대로 내려가 발 놓을 땅을 찾고, 벽에 닿게 밀어 붙인 뒤 올라설 수 있는지 봅니다.</summary>
        private static bool FitLadder(Vector3 top, Vector3 front, float lean, float minRise, out LadderFit fit)
        {
            int mask = 1 | (1 << WorldLayers.Ground) | (1 << WorldLayers.Obstacle);
            float a = lean * Mathf.Deg2Rad;
            var down = front * Mathf.Sin(a) + Vector3.down * Mathf.Cos(a);
            var right = Vector3.Cross(Vector3.up, front);
            fit = default;
            if (!StandLadder(top, down, right, minRise, mask, out var foot, out _)) return false;
            MeasureGaps(top, foot, down, front, right, mask, out float nearest, out _, out _);
            top -= front * (nearest - LadderContact);
            // 밀어 붙인 자리에서 다시 세워 본다.
            if (!StandLadder(top, down, right, minRise, mask, out foot, out bool fromGround)) return false;
            MeasureGaps(top, foot, down, front, right, mask, out _, out float topGap, out float upperGap);
            if (topGap > LadderTopGap || upperGap > LadderUpperGap) return false;
            // 바위 틈에 갇혀 사람이 다가갈 수 없는 자리.
            if (Physics.Raycast(foot + Vector3.up, front, 2f, mask, QueryTriggerInteraction.Ignore)) return false;
            if (!FindLanding(top, front, right, mask, out var landing)) return false;
            // 겹친 바위 속에 묻힌 자리. 메시 콜라이더는 안쪽에서 쏜 레이에 맞지 않아 위의 검사로는 걸러지지 않는다.
            if (InsideRock(foot + front * .6f, mask) || InsideRock(top + front * .15f, mask) || InsideRock(landing, mask)) return false;
            fit = new LadderFit { Foot = foot, Top = top, Landing = landing, Front = front, UpperGap = upperGap, FromGround = fromGround };
            return true;
        }

        /// <summary>사다리 꼭대기 안쪽에서 사람이 설 만한 평평한 자리를 찾습니다. 나무나 다른 바위가 겹쳐 있으면 안 됩니다.</summary>
        private static bool FindLanding(Vector3 top, Vector3 front, Vector3 right, int mask, out Vector3 landing)
        {
            landing = top;
            foreach (float back in LadderLandings)
            {
                if (!Physics.Raycast(top - front * back + Vector3.up * 1.2f, Vector3.down, out var stand, 2.4f, mask, QueryTriggerInteraction.Ignore)
                    || stand.normal.y < .7f || Mathf.Abs(stand.point.y - top.y) > 1f) continue;
                var at = stand.point;
                if (!HasFloor(at, front, mask) || !HasFloor(at, -front, mask) || !HasFloor(at, right, mask) || !HasFloor(at, -right, mask)) continue;
                if (Physics.CheckCapsule(at + Vector3.up * .5f, at + Vector3.up * 1.6f, .28f, mask, QueryTriggerInteraction.Ignore)) continue;
                landing = at;
                return true;
            }
            return false;
        }

        /// <summary>
        /// 이 점이 바위 속인지. 머리 위의 윗면(위에서 쏴 맞는 면)과 아랫면(아래에서 쏴 맞는 면) 수를 비교한다.
        /// 튀어나온 바위 아래처럼 밖이면 둘이 같고, 속이면 윗면이 더 많다.
        /// </summary>
        private static bool InsideRock(Vector3 at, int mask)
        {
            at.y += .3f;
            return CountFaces(at + Vector3.up * LadderSkyHeight, Vector3.down, mask) > CountFaces(at, Vector3.up, mask);
        }

        private static int CountFaces(Vector3 from, Vector3 direction, int mask)
        {
            int count = 0;
            float left = LadderSkyHeight;
            while (count < 24 && left > 0f && Physics.Raycast(from, direction, out var hit, left, mask, QueryTriggerInteraction.Ignore))
            {
                count++;
                // 맞은 면을 지나 그다음 면을 센다.
                from = hit.point + direction * .02f;
                left -= hit.distance + .02f;
            }
            return count;
        }

        private static bool HasFloor(Vector3 at, Vector3 side, int mask) =>
            Physics.Raycast(at + side * .5f + Vector3.up, Vector3.down, out var floor, 2f, mask, QueryTriggerInteraction.Ignore)
            && floor.normal.y >= .5f && Mathf.Abs(floor.point.y - at.y) <= .55f;

        /// <summary>top에서 down으로 내려가 발 놓을 땅을 찾고, 양쪽 기둥이 바위에 걸리지 않는지 봅니다.</summary>
        private static bool StandLadder(Vector3 top, Vector3 down, Vector3 right, float minRise, int mask, out Vector3 foot, out bool fromGround)
        {
            foot = top;
            fromGround = false;
            var start = top + down * LadderProbeStart;
            if (!Physics.Raycast(start, down, out var ground, LadderAnchor.MaxRise / -down.y + 1f, mask, QueryTriggerInteraction.Ignore)
                || ground.normal.y < .6f) return false;
            foot = ground.point;
            fromGround = ground.collider is TerrainCollider;
            float rise = top.y - foot.y;
            if (rise < minRise || rise > LadderAnchor.MaxRise) return false;
            // 발 근처는 땅 높이가 조금 달라도 봐준다.
            float clear = ground.distance + LadderProbeStart - .9f;
            for (int side = -1; side <= 1; side += 2)
                if (clear > 0f && Physics.Raycast(start + right * (side * LadderRailHalfGap), down, clear, mask, QueryTriggerInteraction.Ignore)) return false;
            return true;
        }

        /// <summary>사다리를 따라 벽까지의 수평 거리를 잽니다: 가장 가까운 곳, 꼭대기, 윗부분(위 60%) 평균.</summary>
        private static void MeasureGaps(Vector3 top, Vector3 foot, Vector3 down, Vector3 front, Vector3 right, int mask,
            out float nearest, out float topGap, out float upperGap)
        {
            float length = Vector3.Distance(top, foot);
            nearest = topGap = LadderGapReach;
            float sum = 0f;
            int count = 0;
            for (float along = LadderProbeStart; along < Mathf.Max(.5f, length - .6f); along += LadderGapStep)
            {
                float gap = LadderGapReach;
                for (int side = -1; side <= 1; side++)
                    if (Physics.Raycast(top + down * along + right * (side * LadderRailHalfGap), -front, out var wall, LadderGapReach, mask, QueryTriggerInteraction.Ignore))
                        gap = Mathf.Min(gap, wall.distance);
                nearest = Mathf.Min(nearest, gap);
                if (count == 0) topGap = gap;
                if (count > 0 && along > length * .6f) continue;
                sum += gap;
                count++;
            }
            upperGap = sum / Mathf.Max(1, count);
        }
    }
}
