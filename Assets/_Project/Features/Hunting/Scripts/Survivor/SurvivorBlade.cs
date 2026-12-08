using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 손에 드는 돌칼(기획서 6장 장비, R&D 10번 전투 기본). 모양만 맡고, 휘두르기 판정은 IslandField가 한다.
    // - 칼은 오른손. 휘두를 때는 팔 동작이 없어서 칼만 몸 앞을 오른쪽에서 왼쪽으로 크게 쓸고 지나간다.
    // - 나무 방패는 12-08 삭제.
    // 가져온 뼈대가 100배 크기라 손의 자식으로 두지 않고, 매 프레임 손 위치로 옮긴다(횃불과 같은 방식).
    public sealed class SurvivorBlade : System.IDisposable
    {
        public const float BladeLength = .62f;
        // 휘두르는 각도(몸 앞 기준, 오른쪽 + → 왼쪽 -).
        const float SwingFrom = 80, SwingTo = -85;

        readonly Transform sword;
        readonly Mesh swordMesh;

        public SurvivorBlade(Transform parent, Material paint)
        {
            var s = new TreeCritters.Sculpt();
            var grip = new Color(.32f, .22f, .13f);
            var stone = new Color(.56f, .58f, .6f);
            // 손잡이(손 아래로 조금) → 가로 막이 → 날(끝으로 갈수록 가늘어짐). 칼은 로컬 +z로 뻗는다.
            s.Cone(new Vector3(0, 0, -.1f), new Vector3(0, 0, .06f), .018f, grip, 5);
            s.Blob(new Vector3(0, 0, .07f), new Vector3(.07f, .02f, .02f), grip, 6, 3);
            s.Cone(new Vector3(0, 0, .08f), new Vector3(0, 0, BladeLength), .035f, stone, 4);
            swordMesh = s.Build("Sword");
            sword = Part("Sword", swordMesh, parent, paint);

            sword.gameObject.SetActive(false);
        }

        static Transform Part(string name, Mesh mesh, Transform parent, Material material)
        {
            var part = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)).transform;
            part.SetParent(parent, false);
            part.GetComponent<MeshFilter>().sharedMesh = mesh;
            part.GetComponent<MeshRenderer>().sharedMaterial = material;
            return part;
        }

        // swing: 휘두르는 중이면 0→1 진행도, 아니면 음수.
        public void Tick(bool showSword, Vector3 rightHand, Vector3 chest, Vector3 forward, float swing)
        {
            sword.gameObject.SetActive(showSword);
            var flat = forward;
            flat.y = 0;
            if (flat.sqrMagnitude < 1e-6f) flat = Vector3.forward;
            flat.Normalize();
            var side = Vector3.Cross(Vector3.up, flat);
            if (showSword)
            {
                if (swing >= 0)
                {
                    // 처음엔 빠르게, 끝에서 느려지게(휘두른 뒤 멈추는 느낌).
                    float t = 1 - (1 - swing) * (1 - swing);
                    float angle = Mathf.Lerp(SwingFrom, SwingTo, t);
                    var way = Quaternion.AngleAxis(angle, Vector3.up) * flat;
                    // 가슴 높이 앞쪽에서 수평으로 쓸고 지나간다.
                    sword.position = chest + way * .25f - Vector3.up * .1f;
                    sword.rotation = Quaternion.LookRotation(way, Vector3.up) * Quaternion.Euler(-8, 0, 90);
                }
                else
                {
                    // 평소: 오른손에 쥐고 앞으로 비스듬히 세운다.
                    sword.position = rightHand;
                    sword.rotation = Quaternion.LookRotation(Quaternion.AngleAxis(-35, side) * flat, Vector3.up);
                }
            }
        }

        public void Hide()
        {
            sword.gameObject.SetActive(false);
        }

        public void Dispose()
        {
            if (sword) Object.Destroy(sword.gameObject);
            Object.Destroy(swordMesh);
        }
    }
}
