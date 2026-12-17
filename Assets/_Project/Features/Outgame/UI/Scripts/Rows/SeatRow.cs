using UnityEngine;

namespace ProjectCE.Features.Outgame
{
    /// <summary>
    /// 대기실 자리 칸을 최대 인원만큼 늘리고 고르게 놓는다. 씬에는 4칸만 있어서 마지막 칸을 복사해 채운다.
    /// 씬에 이미 최대 인원만큼 있으면 놓인 그대로 쓴다.
    /// </summary>
    public static class SeatRow
    {
        public static SeatView[] Fill(SeatView[] seats)
        {
            if (seats == null || seats.Length == 0 || seats.Length >= LobbySeatLayout.Count || System.Array.IndexOf(seats, null) >= 0)
            {
                return seats;
            }

            var filled = new SeatView[LobbySeatLayout.Count];
            var template = seats[seats.Length - 1];
            for (var i = 0; i < filled.Length; i++)
            {
                if (i < seats.Length)
                {
                    filled[i] = seats[i];
                }
                else
                {
                    filled[i] = Object.Instantiate(template, template.transform.parent);
                    filled[i].name = $"Seat{i + 1}";
                    // 맨 뒤에 두면 옷 고르기 창 위에 그려진다. 앞 자리 바로 다음에 둔다.
                    filled[i].transform.SetSiblingIndex(filled[i - 1].transform.GetSiblingIndex() + 1);
                }

                var rect = (RectTransform)filled[i].transform;
                rect.anchoredPosition = new Vector2(LobbySeatLayout.X(i), rect.anchoredPosition.y);
            }

            return filled;
        }
    }
}
