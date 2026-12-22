using System.Threading.Tasks;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 섬에 들어가지 않고 seed만으로 섬 지도 그림을 얻는 창구(대기실 미니맵).
    /// 그리는 법은 WorldGen이 알고 쓰는 곳은 아웃게임이라, 서로 직접 참조하지 않게 Core에 둔다.
    /// </summary>
    public static class IslandMapPreview
    {
        /// <summary>그리는 쪽이 켜질 때 채운다. 씬에 없으면 null.</summary>
        public static IIslandMapPreview Painter { get; set; }
    }

    public interface IIslandMapPreview
    {
        /// <summary>섬 데이터를 계산해 지도 그림을 만든다. 오래 걸리므로 다른 스레드에서 한다. 메인 스레드에서 부른다.</summary>
        Task<IslandMapPicture> PaintAsync(long seed);

        /// <summary>
        /// 그림만 만든다(방 생성 화면의 섬 카드). 출발용 미리 계산을 건드리지 않고, 여러 섬을 부르면 하나씩 차례로 계산한다.
        /// 메인 스레드에서 부른다.
        /// </summary>
        Task<IslandMapPicture> PaintOnlyAsync(long seed);
    }

    /// <summary>섬 전체 지도 그림(정사각형). 다른 스레드에서 만들 수 있게 텍스처가 아니라 색 배열로 둔다.</summary>
    public sealed class IslandMapPicture
    {
        public IslandMapPicture(Color32[] pixels, int size, Rect area)
        {
            Pixels = pixels;
            Size = size;
            Area = area;
        }

        /// <summary>왼쪽 아래부터 한 줄씩. 위쪽이 북쪽. 함께 쓰므로 바꾸지 않는다.</summary>
        public Color32[] Pixels { get; }

        /// <summary>한 변 픽셀 수.</summary>
        public int Size { get; }

        /// <summary>그림이 덮는 월드 XZ 범위(m).</summary>
        public Rect Area { get; }
    }
}
