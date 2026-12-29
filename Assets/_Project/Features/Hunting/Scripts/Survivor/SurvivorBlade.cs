using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 손에 드는 돌 창(12-08, 돌칼·나무 방패 대신). 모양만 맡고, 찌르기·낚시 판정은 IslandField가 한다.
    // - 평소(Tick): 오른손에 자루 가운데쯤을 쥐고 촉을 위로 비스듬히 세워 든다. 땅에서 찌를 때는 촉을 앞으로 눕히고, 내지르는 것은 두 손 찌르기 클립(SurvivorMotion.Attack)이 한다.
    // - 낚시 클립이 도는 동안(Hold): 두 손을 잇는 선을 따라 쥔다(클립의 손 동작에 붙어 움직임). 촉은 겨누는 물속 쪽.
    // - 던진 뒤(Plant): 손을 떠나 겨눈 곳 물속에 꽂혀 있다가, 거두는 클립에서 다시 손으로 돌아온다.
    // 가져온 뼈대가 100배 크기라 손의 자식으로 두지 않고, 매 프레임 손 위치로 옮긴다(횃불과 같은 방식).
    public sealed class SurvivorBlade : System.IDisposable
    {
        // 창 길이, 쥐는 곳(자루 끝에서, m).
        public const float Length = 1.5f;
        const float Grip = .65f;
        // 평소 촉을 세우는 각도(수평에서 위로, 도).
        const float CarryRaise = 60;
        // 찌를 때 촉을 내리는 각도(도).
        const float StabLower = 5;
        // 두 손이 이보다 가까우면(m) 두 손 선으로 방향을 정하지 못한다.
        const float HandsApart = .1f;
        // 잡힌 물고기 크기(바다 물고기 기본 크기 대비). 창 끝에서 너무 커 보이지 않게 조금 줄인다.
        const float CaughtScale = .8f;

        readonly Transform spear, fishOnTip;
        readonly Mesh spearMesh, fishMesh;

        public SurvivorBlade(Transform parent, Material paint)
        {
            // 인벤토리의 창·물고기 모델(stone_spear.fbx, fish.fbx)이 있으면 그것을 쓰고, 없으면 아래 코드 모양을 쓴다.
            spear = ItemModelShape.Spear("Spear", parent, Length);
            if (spear != null)
            {
                // 잡힌 물고기는 바다 물고기와 같은 Animal pack 모델(preview/animal 12-15), 없으면 인벤토리 모델.
                fishOnTip = PackModels.Caught("Speared fish", spear, CaughtScale)
                            ?? ItemModelShape.Fish(ProjectCE.Core.ResourceType.Fish, "Speared fish", spear)
                            ?? Part("Speared fish", fishMesh = FishSchool.BuildMesh(1), spear, paint);
                fishOnTip.localPosition = new Vector3(0, 0, Length - .22f);
                fishOnTip.localRotation = Quaternion.Euler(0, 90, 0);
                spear.gameObject.SetActive(false);
                return;
            }

            var s = new TreeCritters.Sculpt();
            var wood = new Color(.45f, .32f, .18f);
            var stone = new Color(.52f, .54f, .56f);
            var lashing = new Color(.7f, .62f, .45f);
            // 자루(로컬 +z로 뻗음) → 끈으로 묶은 자리 → 돌 촉.
            s.Cone(Vector3.zero, new Vector3(0, 0, Length - .14f), .018f, wood, 5);
            s.Blob(new Vector3(0, 0, Length - .16f), new Vector3(.026f, .026f, .05f), lashing, 5, 3);
            s.Cone(new Vector3(0, 0, Length - .16f), new Vector3(0, 0, Length), .035f, stone, 4);
            spearMesh = s.Build("Spear");
            spear = Part("Spear", spearMesh, parent, paint);

            fishMesh = FishSchool.BuildMesh(1);
            fishOnTip = Part("Speared fish", fishMesh, spear, paint);
            fishOnTip.localPosition = new Vector3(0, 0, Length - .22f);
            fishOnTip.localRotation = Quaternion.Euler(0, 90, 0);

            spear.gameObject.SetActive(false);
        }

        static Transform Part(string name, Mesh mesh, Transform parent, Material material)
        {
            var part = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)).transform;
            part.SetParent(parent, false);
            part.GetComponent<MeshFilter>().sharedMesh = mesh;
            part.GetComponent<MeshRenderer>().sharedMaterial = material;
            return part;
        }

        /// <summary>평소 들기(촉을 위로 세움)와 찌르기. level: 찌르느라 촉을 앞으로 눕힌 정도(0~1). 손 동작은 공격 클립이 한다.</summary>
        // turn: 상체를 시선 쪽으로 돌린 회전(Archer.LeanTurn). 두 손과 같이 돌아야 창이 손에서 벗어나지 않는다.
        public void Tick(bool show, Vector3 rightHand, Vector3 forward, float level, Quaternion turn)
        {
            if (!Show(show, false)) return;
            var dir = Direction(forward, level);
            dir = turn * dir;
            Place(rightHand - dir * Grip, dir);
        }

        /// <summary>창이 향하는 쪽. 찌를 때는 살짝 아래를 겨눈다. Archer가 왼손을 자루에 얹을 때도 쓴다.</summary>
        public static Vector3 Direction(Vector3 forward, float level)
        {
            var flat = Flat(forward);
            return Quaternion.AngleAxis(Mathf.Lerp(-CarryRaise, StabLower, level), Vector3.Cross(Vector3.up, flat)) * flat;
        }

        /// <summary>
        /// 낚시 클립(겨누기·던지기·거두기) 동안: 두 손을 잇는 선을 따라 오른손에 쥔다. 촉은 toward 쪽 끝.
        /// caught면 촉에 물고기를 꽂아 보인다.
        /// </summary>
        public void Hold(Vector3 rightHand, Vector3 leftHand, Vector3 toward, bool caught)
        {
            if (!Show(true, caught)) return;
            var along = leftHand - rightHand;
            var dir = along.sqrMagnitude > HandsApart * HandsApart ? along.normalized : Toward(toward, Vector3.forward);
            if (Vector3.Dot(dir, toward) < 0) dir = -dir;
            Place(rightHand - dir * Grip, dir);
        }

        /// <summary>던지려고 젖혀 든 창(12-10): 주먹(grip)에 쥐고 촉은 dir(겨누는 곳) 쪽.</summary>
        public void Aim(Vector3 grip, Vector3 dir)
        {
            if (!Show(true, false)) return;
            dir = Toward(dir, Vector3.forward);
            Place(grip - dir * Grip, dir);
        }

        /// <summary>날아가는·꽂힌 창 모양(손에 든 창의 복사본). 자루 끝이 원점, 촉이 +z. 촉의 물고기는 숨겨져 있다.</summary>
        public Transform CreateThrown()
        {
            var copy = Object.Instantiate(spear.gameObject).transform;
            copy.name = "Thrown spear";
            copy.gameObject.SetActive(true);
            ShowFish(copy, false);
            return copy;
        }

        /// <summary>CreateThrown으로 만든 창 끝에 잡은 물고기를 보이거나 숨긴다.</summary>
        public static void ShowFish(Transform thrown, bool show, ProjectCE.Core.ResourceType type = ProjectCE.Core.ResourceType.Salmon)
        {
            var fish = thrown ? thrown.Find("Speared fish") : null;
            if (!fish) return;
            fish.gameObject.SetActive(show);
            if (show) PackModels.ShowCaught(fish, type);
        }

        /// <summary>던진 창: 촉이 tip(물속)에 꽂혀 from(던진 사람 머리) 쪽으로 자루가 기운다.</summary>
        public void Plant(Vector3 tip, Vector3 from)
        {
            if (!Show(true, false)) return;
            var dir = Toward(tip - from, Vector3.down);
            Place(tip - dir * Length, dir);
        }

        bool Show(bool show, bool caught)
        {
            spear.gameObject.SetActive(show);
            if (show) fishOnTip.gameObject.SetActive(caught);
            return show;
        }

        void Place(Vector3 position, Vector3 dir)
        {
            // 손 위치가 잘못 들어와도(NaN) 창이 사라지거나 오류가 쌓이지 않게 그 프레임은 그대로 둔다.
            if (float.IsNaN(position.x + position.y + position.z) || float.IsNaN(dir.x + dir.y + dir.z)) return;
            spear.position = position;
            spear.rotation = Quaternion.LookRotation(dir, Mathf.Abs(dir.y) > .99f ? Vector3.forward : Vector3.up);
        }

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0;
            return v.sqrMagnitude < 1e-6f ? Vector3.forward : v.normalized;
        }

        static Vector3 Toward(Vector3 v, Vector3 fallback) => v.sqrMagnitude > 1e-4f ? v.normalized : fallback;

        /// <summary>창끝이 닿는 곳(지금 위치).</summary>
        public Vector3 Tip => spear.position + spear.forward * Length;

        public void Hide() => spear.gameObject.SetActive(false);

        public void Dispose()
        {
            if (spear) Object.Destroy(spear.gameObject);
            if (spearMesh) Object.Destroy(spearMesh);
            if (fishMesh) Object.Destroy(fishMesh);
        }
    }
}
