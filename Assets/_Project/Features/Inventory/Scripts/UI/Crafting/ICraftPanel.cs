using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>가방 창 왼쪽 제작 패널(맨손 "ㅁ + ㅁ = ㅇ" 패널, 작업대 조립 패널)이 가방 창과 주고받는 것.</summary>
    internal interface ICraftPanel
    {
        /// <summary>재료를 amount개 넣는다(가방에 있는 만큼까지). 처리했으면(안내만 했어도) true.</summary>
        bool Add(ResourceType type, int amount);

        /// <summary>마지막으로 그린 패널 자리에 p가 있는지(드래그를 패널에 놓았는지).</summary>
        bool Contains(Vector2 p);

        /// <summary>그리지 않는 탭이 됐을 때 부른다(놓기 판정에서 빠지고, 미리보기를 끈다).</summary>
        void Hide();

        /// <summary>패널을 그리고 커서가 올라간 곳의 설명을 돌려준다.</summary>
        string Draw(Rect area, float s, Font font);
    }
}
