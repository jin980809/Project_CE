using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 모델의 보이는 모양(정점·삼각형)을 읽는다. Read/Write가 꺼진 나무 모델도 읽으며, 메시 종류마다 한 번만 읽어 기억한다.
    /// 나무의 충돌체는 세운 캡슐이라 기울어진 줄기와 다르므로, 줄기 표면에 물건을 붙일 때 쓴다(사냥 쪽 횃불).
    /// </summary>
    public static class ModelGeometry
    {
        /// <summary>못 읽으면 false. 돌려준 배열은 같이 쓰는 것이라 고치면 안 된다. triangles는 서브메시별이고 빈 칸은 null이다.</summary>
        public static bool TryRead(Mesh mesh, out Vector3[] positions, out int[][] triangles) =>
            TreeStumpBuilder.TryReadShape(mesh, out positions, out triangles);
    }
}
