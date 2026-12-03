using System.Collections.Generic;

namespace ProjectCE.Core
{
    /// <summary>
    /// 인벤토리 창에 한 칸(제목 + 줄 목록)을 보여 주는 쪽. 재료(Inventory)와 식량·사냥감(Hunting)처럼
    /// 서로 다른 기능이 가진 물건을, 창이 각 기능을 몰라도 한 화면에 모을 수 있게 Core에 둡니다.
    /// </summary>
    public interface IInventorySection
    {
        /// <summary>창에서의 순서. 작을수록 위.</summary>
        int Order { get; }
        string Title { get; }

        /// <summary>지금 가진 것을 lines에 채웁니다(창이 비우고 넘깁니다). 없는 것은 넣지 않아도 됩니다.</summary>
        void Fill(List<InventoryLine> lines);
    }
}
