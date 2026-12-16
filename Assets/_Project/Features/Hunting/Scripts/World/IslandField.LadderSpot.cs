using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 사다리 놓기(12-14 결정).
    // - 퀵슬롯에서 사다리 칸을 선택했을 때만 안내가 뜬다. 놓기는 다른 설치물처럼 좌클릭이다(퀵슬롯 → UseHeld → PlaceLadder).
    // - 바라보는 벽 어디든, 오를 수 있는 가장 높은 가장자리에 꼭대기를 맞춰 놓는다(Core LadderFitter).
    // - 절벽 위에서 아래를 보고 있으면 발 앞 가장자리에 걸쳐 아래로 내려 놓는다(12-16 사용자, 내려갈 길 만들기).
    // - 벽에서 못 찾으면 섬이 정해 둔 자리(Core LadderAnchors, 큰 나무 등)가 발치에 있는지 본다. 나무에는 그 자리 말고는 놓지 않는다.
    // 놓일 모양을 윤곽으로 미리 보여 주고, 설치(아이템 쓰기·진행 막대·취소)는 가방의 놓기 화면이 한다(IFacilityInstaller).
    public sealed partial class IslandField
    {
        // 사다리 발 자리에서 이만큼(m, 평면) 안이면 놓을 수 있다.
        const float LadderSpotReach = 2.2f, LadderSpotHeight = 1.5f;

        // 벽을 다시 살피는 기준: 이만큼(m, 도) 움직였을 때. 새 사다리는 있는 사다리에서 이만큼(m) 떨어진 곳에만.
        const float WallProbeMove = .3f, WallProbeTurn = 12f, LadderClearance = 1.5f;
        static readonly Color LadderPreviewColor = new Color(.35f, 1f, .45f, .35f);

        IFacilityInstaller installer;
        LadderAnchor? wallSpot, shownSpot;
        // wallSpot이 절벽 위에서 아래로 내려 놓는 자리인지(아니면 벽 앞에서 올려 놓는 자리).
        bool wallFromTop;
        Vector3 probeFeet, probeLook;
        int probeSide;
        bool probeAgain = true;
        GameObject ladderPreview;
        LadderAnchor? nearLadderSpot;
        GUIStyle spotText, spotKey;

        // UpdateLadder에서: 움직일 수 있고 잡을 사다리가 앞에 없을 때만 부른다.
        void UpdateLadderSpot()
        {
            if (PlayerFocus.HandsFull || aiming || !Holding(ResourceType.LadderKit) || supplies == null || supplies.Get(ResourceType.LadderKit) <= 0)
            {
                ForgetWall();
                return;
            }
            ProbeWall();
            nearLadderSpot = wallSpot ?? NearestLadderSpot();
        }

        // 사다리를 든 채 좌클릭(UseHeld): 지금 윤곽이 보이는 자리에 설치를 시작한다.
        bool PlaceLadder()
        {
            if (!nearLadderSpot.HasValue) return false;
            if (installer == null) installer = _player.GetComponent<IFacilityInstaller>();
            if (installer == null) return false;
            var spot = nearLadderSpot.Value;
            ladderBuilder.Offer(spot);
            if (!installer.InstallAt(ResourceType.LadderKit, spot.Foot, Quaternion.LookRotation(spot.Front))) return false;
            nearLadderSpot = null;
            ForgetWall();
            return true;
        }

        // 바라보는 벽에서 놓을 자리를 찾는다. 레이를 많이 쏘므로 움직였을 때만, 한 프레임에 한 곳(정면 → 좌우)씩 본다.
        void ProbeWall()
        {
            var feet = _player.position;
            var look = Vector3.ProjectOnPlane(_player.forward, Vector3.up).normalized;
            if (wallSpot.HasValue)
            {
                var spot = wallSpot.Value;
                // 벽 앞에서는 사다리 발이 가까이 있고 벽을 봐야 한다. 위에서 내려 놓을 때는 꼭대기가 가까이 있고 절벽 아래쪽(사다리 앞쪽)을 봐야 한다.
                bool stillOk = wallFromTop
                    ? FlatGap(spot.Top, feet) <= LadderFitter.Reach * LadderFitter.Reach && Vector3.Dot(spot.Front, look) >= .25f
                    : FlatGap(spot.Foot, feet) <= LadderFitter.Reach * LadderFitter.Reach && Vector3.Dot(spot.Front, look) <= -.25f;
                if (!stillOk || FieldLadder.Occupied(spot.Foot, LadderClearance)) ForgetWall();
            }
            if (probeAgain || (feet - probeFeet).sqrMagnitude > WallProbeMove * WallProbeMove || Vector3.Angle(look, probeLook) > WallProbeTurn)
            {
                probeAgain = false;
                probeFeet = feet;
                probeLook = look;
                probeSide = 0;
            }
            if (probeSide >= LadderFitter.Sides.Count) return;
            // 벽 앞에서 올려 놓을 자리를 먼저 보고, 없으면 절벽 위에서 아래로 내려 놓을 자리를 본다(12-16 사용자).
            float side = LadderFitter.Sides[probeSide];
            bool fromTop = false;
            bool hit = LadderFitter.TryFindAt(probeFeet, probeLook, side, out var found) && !FieldLadder.Occupied(found.Foot, LadderClearance);
            if (!hit) hit = fromTop = LadderFitter.TryFindFromTop(probeFeet, probeLook, side, out found) && !FieldLadder.Occupied(found.Foot, LadderClearance);
            if (hit)
            {
                wallSpot = found;
                wallFromTop = fromTop;
                probeSide = LadderFitter.Sides.Count;
            }
            // 다 봤는데 없으면 앞에서 찾은 자리도 지운다. 그 전까지는 남겨 둬야 걸을 때 안내가 깜빡이지 않는다.
            else if (++probeSide >= LadderFitter.Sides.Count) wallSpot = null;
        }

        void ForgetWall()
        {
            wallSpot = null;
            // 가만히 서 있어도 지금 자리에서 처음부터 다시 찾게 한다.
            probeAgain = true;
        }

        // UpdateLadder 바로 뒤에서: 놓일 모양을 윤곽으로 보여 준다.
        void UpdateLadderPreview()
        {
            bool show = nearLadderSpot.HasValue && !PlayerFocus.CursorWanted && ladderBuilder != null;
            if (!show)
            {
                if (ladderPreview != null && ladderPreview.activeSelf) ladderPreview.SetActive(false);
                shownSpot = null;
                return;
            }
            var spot = nearLadderSpot.Value;
            if (shownSpot.HasValue && shownSpot.Value.Foot == spot.Foot && shownSpot.Value.Top == spot.Top) return;
            shownSpot = spot;
            ladderBuilder.Offer(spot);
            ladderBuilder.CheckSpot(spot.Foot, Quaternion.identity, _player, out _, out _);
            if (ladderPreview == null) ladderPreview = ladderBuilder.BuildGhost();
            ladderPreview.SetActive(true);
            ladderPreview.transform.SetPositionAndRotation(spot.Foot, ladderBuilder.SpotRotation);
            ladderBuilder.SetGhostColor(ladderPreview, LadderPreviewColor);
        }

        // 놓을 자리를 보여 주는 동안 카메라가 담을 높이(발 → 꼭대기). 위에서 내려 놓을 때는 LadderSpotDrop이 맡는다.
        float? LadderSpotHeightAbove() =>
            nearLadderSpot.HasValue && !PlayerFocus.CursorWanted && !LadderSpotFromTop ? nearLadderSpot.Value.Top.y - _player.position.y : (float?)null;

        // 절벽 위에서 내려 놓을 자리를 보여 주는 동안 카메라가 담을 것: 걸치는 가장자리와 그 아래 사다리 발까지의 깊이.
        (Vector3 edge, float depth)? LadderSpotDrop() =>
            nearLadderSpot.HasValue && !PlayerFocus.CursorWanted && LadderSpotFromTop
                ? (nearLadderSpot.Value.Top, nearLadderSpot.Value.Top.y - nearLadderSpot.Value.Foot.y)
                : ((Vector3, float)?)null;

        // 지금 보여 주는 자리가 절벽 위에서 내려 놓는 자리인지.
        bool LadderSpotFromTop => wallFromTop && wallSpot.HasValue && nearLadderSpot.HasValue && wallSpot.Value.Foot == nearLadderSpot.Value.Foot;

        LadderAnchor? NearestLadderSpot()
        {
            LadderAnchor? best = null;
            float bestGap = LadderSpotReach * LadderSpotReach;
            var feet = _player.position;
            foreach (var spot in LadderAnchors.All)
            {
                if (Mathf.Abs(spot.Foot.y - feet.y) > LadderSpotHeight) continue;
                float gap = FlatGap(spot.Foot, feet);
                // 벽(걸치는 곳) 쪽을 보고 있어야 한다.
                if (gap >= bestGap || !Facing(spot.Top) || FieldLadder.Occupied(spot.Foot)) continue;
                bestGap = gap;
                best = spot;
            }
            return best;
        }

        // 사다리 자리 위에 작게 띄우는 안내.
        void DrawLadderSpot(float unit)
        {
            if (!nearLadderSpot.HasValue || PlayerFocus.CursorWanted || view == null) return;
            // 위에서 내려 놓을 때는 사다리 발이 절벽 아래라 화면 밖일 수 있어, 걸치는 가장자리 위에 띄운다.
            var spot = nearLadderSpot.Value;
            var at = view.WorldToScreenPoint((LadderSpotFromTop ? spot.Top : spot.Foot) + Vector3.up * 1.2f);
            if (at.z <= 0) return;
            if (spotText == null)
            {
                spotText = new GUIStyle(hint) { alignment = TextAnchor.MiddleLeft };
                spotKey = new GUIStyle(hint) { alignment = TextAnchor.MiddleCenter };
                spotKey.normal.textColor = new Color(.1f, .11f, .11f);
                spotText.normal.textColor = Color.white;
            }
            spotText.fontSize = spotKey.fontSize = Mathf.RoundToInt(13 * unit);
            float key = 20 * unit, capWidth = 46 * unit, width = 138 * unit, height = 26 * unit;
            var box = new Rect(at.x - width * .5f, Screen.height - at.y - height * .5f, width, height);
            var old = GUI.color;
            GUI.color = new Color(.055f, .075f, .075f, .8f);
            GUI.DrawTexture(box, Texture2D.whiteTexture);
            var cap = new Rect(box.x + 4 * unit, box.y + (height - key) * .5f, capWidth, key);
            GUI.color = new Color(.95f, .95f, .92f);
            GUI.DrawTexture(cap, Texture2D.whiteTexture);
            GUI.color = old;
            GUI.Label(cap, "좌클릭", spotKey);
            GUI.Label(new Rect(cap.xMax + 7 * unit, box.y, width, height), "사다리 놓기", spotText);
        }
    }
}
