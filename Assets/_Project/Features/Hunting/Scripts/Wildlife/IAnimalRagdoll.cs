using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 짐승 물리 몸의 공통 모습. 같은 종이라도 모델이 다를 수 있어서(사슴 무리의 수사슴, 늑대 굴 우두머리, 박치기 바위 대머리 멧돼지, 12-17)
    // 짐승 클래스는 어떤 랙돌인지 몰라도 되게 이걸로 다룬다.
    public interface IAnimalRagdoll
    {
        /// <summary>몸통의 무게 중심. 손질할 때 다가가는 자리이고, 쓰러진 몸을 찾는 기준이다.</summary>
        Vector3 Center { get; }

        /// <summary>point에 가장 가까운 부위(박힌 화살을 붙일 뼈).</summary>
        Transform Nearest(Vector3 point);

        /// <summary>죽음: 애니메이션을 놓고 물리로 쓰러뜨린다.</summary>
        void Drop(Vector3 velocity, Vector3 spin, Vector3 point, Vector3 impulse);

        /// <summary>쓰러진 몸이 멈췄으면 true.</summary>
        bool AtRest(float dt);

        /// <summary>얼린 몸을 다시 물리로 움직이게 한다.</summary>
        void Wake();

        /// <summary>멈춘 몸을 얼려 물리 비용을 없앤다.</summary>
        void Freeze();
    }
}
