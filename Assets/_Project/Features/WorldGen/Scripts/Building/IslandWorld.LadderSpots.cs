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
        // 정한 걸침 위치를 벽에서 이만큼 띄워 재기 시작한다(바위가 커지면 가장자리 안쪽에 묻힐 수 있어서).
        private const float LadderStandOff = .25f;
        // 바위에서는 이보다 낮은 자리(m)는 사다리가 필요 없어 뺀다. 발끼리는 이만큼(m) 떨어뜨린다.
        private const float LadderRockMinRise = 1.8f, LadderSpacing = 4f;
        // 한 덩어리에서 고르는 최대 수: 땅에서 오르는 자리, 턱에서 이어 오르는 자리. 돌산은 크고 홀로 선 바위는 작다.
        private const int FormationGroundSpots = 16, FormationLedgeSpots = 10, RockGroundSpots = 8, RockLedgeSpots = 3;
        // 발 자리가 이보다 깊은 물속이면(m) 사다리를 놓을 수 없으므로 뺀다.
        private const float LadderMaxWater = .8f;

        private struct LadderFit
        {
            public LadderFitter.Fit Fit;
            // 덩어리 가운데에서 본 방향(도).
            public float Angle;
            public string Name;
        }

        private void BuildLadderSpots()
        {
            if (!Application.isPlaying || _generated == null) return;
            Physics.SyncTransforms();
            LadderFitter.SetTrees(FindTreeColliders());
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

        // 나무 줄기(큰 나무의 발판 포함). 큰 나무는 연료통을 꺼낼 수 있게 정해 둔 자리(LadderSpot_BigTree) 하나만 쓴다.
        private List<Collider> FindTreeColliders()
        {
            var trees = new List<Collider>();
            foreach (var collider in _generated.GetComponentsInChildren<Collider>(true))
                for (var t = collider.transform; t != null && t != _generated; t = t.parent)
                {
                    if (!ColliderFit.LooksLikeTree(t.name)) continue;
                    trees.Add(collider);
                    break;
                }
            return trees;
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
            foreach (var fit in found) AddFittedAnchor(root, fit);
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
                if (!LadderFitter.TryFit(top, front, spot.Lean, minRise, out var fit)) continue;
                var foot = fit.Anchor.Foot;
                if (TryGetWaterColumn(foot, out float surface, out _) && surface - foot.y > LadderMaxWater) continue;
                found.Add(new LadderFit { Fit = fit, Name = name, Angle = Mathf.Atan2(foot.z - center.z, foot.x - center.x) * Mathf.Rad2Deg });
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
                        var fit = found[i].Fit;
                        var anchor = fit.Anchor;
                        if (fit.FromGround != fromGround || TooClose(feet, anchor.Foot)) continue;
                        float apart = 60f;
                        foreach (float angle in angles) apart = Mathf.Min(apart, Mathf.Abs(Mathf.DeltaAngle(angle, found[i].Angle)));
                        // 방향이 먼저이고, 비슷하면 높고 벽에 잘 붙는 자리.
                        float score = apart + Mathf.Min(anchor.Top.y - anchor.Foot.y, 6f) - fit.UpperGap * 10f;
                        if (score <= bestScore) continue;
                        bestScore = score;
                        best = i;
                    }
                    if (best < 0) break;
                    var pick = found[best];
                    angles.Add(pick.Angle);
                    feet.Add(pick.Fit.Anchor.Foot);
                    AddFittedAnchor(root, pick);
                    added++;
                }
            }
            return added;
        }

        private static void AddFittedAnchor(Transform root, in LadderFit fit)
        {
            var anchor = fit.Fit.Anchor;
            AddLadderAnchor(root, "LadderSpot_" + fit.Name, anchor.Foot, anchor.Top, anchor.Landing, anchor.Front);
        }

        private static bool TooClose(List<Vector3> feet, Vector3 foot)
        {
            foreach (var other in feet)
                if ((other - foot).sqrMagnitude < LadderSpacing * LadderSpacing) return true;
            return false;
        }
    }
}
