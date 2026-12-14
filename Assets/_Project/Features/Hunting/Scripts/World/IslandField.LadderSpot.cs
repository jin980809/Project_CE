using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 사다리 놓기(12-14 결정): 사다리를 가진 채 정해진 자리(Core LadderAnchors) 발치에 다가가면 그 자리에 작게 "E 사다리 놓기"가 뜨고,
    // E를 누르면 정해진 모양대로 설치한다. 아무 벽에나 붙이던 방식은 모양이 제각각이라 없앴다.
    // 설치(아이템 쓰기·진행 막대·취소)는 가방의 놓기 화면이 한다(IFacilityInstaller).
    public sealed partial class IslandField
    {
        // 사다리 발 자리에서 이만큼(m, 평면) 안이면 놓을 수 있다.
        const float LadderSpotReach = 2.2f, LadderSpotHeight = 1.5f;

        IFacilityInstaller installer;
        LadderAnchor? nearLadderSpot;
        GUIStyle spotText, spotKey;

        // UpdateLadder에서: 움직일 수 있고 잡을 사다리가 앞에 없을 때만 부른다.
        void UpdateLadderSpot()
        {
            if (PlayerFocus.HandsFull || aiming || supplies == null || supplies.Get(ResourceType.LadderKit) <= 0) return;
            nearLadderSpot = NearestLadderSpot();
            if (!nearLadderSpot.HasValue || !HuntInput.InteractTapped) return;
            if (installer == null) installer = _player.GetComponent<IFacilityInstaller>();
            if (installer == null) return;
            HuntInput.ConsumeInteract();
            var spot = nearLadderSpot.Value;
            if (installer.InstallAt(ResourceType.LadderKit, spot.Foot, Quaternion.LookRotation(spot.Front))) nearLadderSpot = null;
        }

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
            var at = view.WorldToScreenPoint(nearLadderSpot.Value.Foot + Vector3.up * 1.2f);
            if (at.z <= 0) return;
            if (spotText == null)
            {
                spotText = new GUIStyle(hint) { alignment = TextAnchor.MiddleLeft };
                spotKey = new GUIStyle(hint) { alignment = TextAnchor.MiddleCenter };
                spotKey.normal.textColor = new Color(.1f, .11f, .11f);
                spotText.normal.textColor = Color.white;
            }
            spotText.fontSize = spotKey.fontSize = Mathf.RoundToInt(13 * unit);
            float key = 20 * unit, width = 112 * unit, height = 26 * unit;
            var box = new Rect(at.x - width * .5f, Screen.height - at.y - height * .5f, width, height);
            var old = GUI.color;
            GUI.color = new Color(.055f, .075f, .075f, .8f);
            GUI.DrawTexture(box, Texture2D.whiteTexture);
            var cap = new Rect(box.x + 4 * unit, box.y + (height - key) * .5f, key, key);
            GUI.color = new Color(.95f, .95f, .92f);
            GUI.DrawTexture(cap, Texture2D.whiteTexture);
            GUI.color = old;
            GUI.Label(cap, "E", spotKey);
            GUI.Label(new Rect(cap.xMax + 7 * unit, box.y, width, height), "사다리 놓기", spotText);
        }
    }
}
