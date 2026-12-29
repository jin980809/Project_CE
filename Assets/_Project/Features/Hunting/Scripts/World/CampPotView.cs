using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 모닥불 꼬챙이에 걸거나 불 옆에 내려놓은 돌 냄비의 모습. 냄비 상태(<see cref="CookingPot"/>)를 그대로 보여 주기만 한다.
    /// 물을 부으면 국물이 차고, 넣은 재료가 칸마다 떠오르고, 끓는 동안과 요리가 남아 있는 동안 김이 오른다.
    /// 모델: WorldProps/cooking_pot(줄로 걸린 냄비), cooking_pot_down(불 옆에 내려놓은 냄비), cooking_stew(국물·건더기·국자). Tools/Blender/cooking_pot.py가 만든다.
    /// </summary>
    sealed class CampPotView
    {
        // 꼬챙이 막대 높이(campfire.fbx)와, 냄비 바닥에서 줄이 감긴 곳까지의 높이(cooking_pot.py의 BAR).
        const float SpitBar = .425f, BarHeight = .30f;
        // 그릇이 줄 때마다 국물이 내려가는 깊이(다 먹기 직전 기준, m).
        const float SoupDrop = .045f, SoupHeight = .152f;
        const int Puffs = 4;
        static readonly string[] Kinds = { "meat", "fish", "berry", "coconut" };
        static readonly Color Water = new Color(.35f, .58f, .72f);
        // 불꽃 재질은 더해 그리므로 어두운 회색이 옅은 김이 된다.
        static readonly Color Steam = new Color(.10f, .10f, .10f);

        readonly Transform body, stew;
        readonly GameObject soup, ladle, hung, laid, tinHung, tinLaid;
        readonly GameObject[,] bits = new GameObject[CookingPot.Ingredients, Kinds.Length];
        readonly Transform[] puffs = new Transform[0];
        readonly Material soupMaterial;
        readonly Color broth;
        readonly Mesh steamMesh;
        float tinted = -1;

        public CampPotView(Transform root, Material glow)
        {
            body = new GameObject("Cooking pot").transform;
            body.SetParent(root, false);
            body.localPosition = new Vector3(0, SpitBar - BarHeight, 0);
            var up = WorldPropModels.Create("cooking_pot", body);
            var down = WorldPropModels.Create("cooking_pot_down", body);
            hung = up != null ? up.gameObject : null;
            // 내려놓은 모델이 없으면 걸린 모델을 그대로 쓴다.
            laid = down != null ? down.gameObject : hung;
            // 양철 냄비(기념품점). 모델이 없으면 돌 냄비로 보인다.
            var tinUp = WorldPropModels.Create("tin_pot", body);
            var tinDown = WorldPropModels.Create("tin_pot_down", body);
            tinHung = tinUp != null ? tinUp.gameObject : hung;
            tinLaid = tinDown != null ? tinDown.gameObject : tinHung;
            stew = WorldPropModels.Create("cooking_stew", body);
            if (stew != null)
            {
                soup = Find("soup");
                ladle = Find("ladle");
                for (int i = 0; i < CookingPot.Ingredients; i++)
                    for (int k = 0; k < Kinds.Length; k++) bits[i, k] = Find("bit" + (i + 1) + "_" + Kinds[k]);
                if (soup != null && soup.TryGetComponent(out Renderer renderer))
                {
                    // 물에서 국물로 색이 바뀌므로 이 냄비만의 재질을 쓴다.
                    soupMaterial = renderer.material;
                    broth = soupMaterial.color;
                }
            }

            if (glow != null)
            {
                var puff = new TreeCritters.Sculpt();
                puff.Blob(Vector3.zero, Vector3.one * .05f, Steam, 8, 5);
                steamMesh = puff.Build("Steam");
                puffs = new Transform[Puffs];
                for (int i = 0; i < Puffs; i++)
                {
                    var part = new GameObject("Steam", typeof(MeshFilter), typeof(MeshRenderer));
                    part.GetComponent<MeshFilter>().sharedMesh = steamMesh;
                    var renderer = part.GetComponent<MeshRenderer>();
                    renderer.sharedMaterial = glow;
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    puffs[i] = part.transform;
                    puffs[i].SetParent(body, false);
                }
            }
            body.gameObject.SetActive(false);
        }

        GameObject Find(string name)
        {
            foreach (var part in stew.GetComponentsInChildren<Transform>(true))
                if (part.name == name) return part.gameObject;
            return null;
        }

        static void Set(GameObject part, bool on)
        {
            if (part != null && part.activeSelf != on) part.SetActive(on);
        }

        // 건더기 모양 번호. 바나나처럼 모양이 따로 없는 과일은 흰 과육으로 보인다.
        static int KindOf(ResourceType type)
        {
            switch (RawMeats.Original(type))
            {
                case ResourceType.Meat:
                case ResourceType.SmallMeat: return 0;
                case ResourceType.Fish: return 1;
                case ResourceType.Berry:
                case ResourceType.PoisonBerry: return 2;
                default: return 3;
            }
        }

        // spot은 내려놓은 자리(월드). 걸려 있으면 null.
        public void Show(CookingPot pot, bool burning, float clock, Vector3? spot)
        {
            bool shown = pot.Now != CookingPot.Phase.None;
            Set(body.gameObject, shown);
            if (!shown) return;
            bool tin = pot.Kind == ResourceType.TinPot;
            var now = spot.HasValue ? tin ? tinLaid : laid : tin ? tinHung : hung;
            foreach (var model in new[] { hung, laid, tinHung, tinLaid })
                if (model != now) Set(model, false);
            Set(now, true);
            if (spot.HasValue) body.SetPositionAndRotation(spot.Value, Quaternion.Euler(0, pot.Side * 45f, 0));
            else
            {
                body.localPosition = new Vector3(0, SpitBar - BarHeight, 0);
                body.localRotation = Quaternion.identity;
            }

            bool water = pot.Item(CookingPot.WaterSlot).HasValue, done = pot.Now == CookingPot.Phase.Done, boiling = pot.Now == CookingPot.Phase.Cooking && burning;
            Set(soup, water);
            Set(ladle, pot.HasContents);
            // 먹은 만큼 국물이 내려간다. 물을 붓기 전 재료는 바닥에 깔린다.
            float eaten = done ? 1f - pot.Left / (float)pot.Bowls : 0f;
            if (stew != null) stew.localPosition = Vector3.down * (water ? SoupDrop * eaten : SoupHeight - .05f);
            for (int i = 0; i < CookingPot.Ingredients; i++)
            {
                var item = pot.Item(CookingPot.FirstIngredient + i);
                int kind = item.HasValue ? KindOf(item.Value) : -1;
                for (int k = 0; k < Kinds.Length; k++)
                {
                    Set(bits[i, k], k == kind);
                    // 끓는 동안 건더기가 들썩인다.
                    if (k == kind && bits[i, k] != null)
                        bits[i, k].transform.localPosition = Vector3.up * (boiling ? .004f * Mathf.Sin(clock * 6f + i * 2.1f) : 0f);
                }
            }
            // 색은 조금씩만 바뀌므로 눈에 띌 만큼 달라졌을 때만 다시 칠한다.
            if (water && soupMaterial != null && Mathf.Abs(pot.Progress - tinted) > .02f)
            {
                tinted = pot.Progress;
                soupMaterial.color = Color.Lerp(Water, broth, tinted);
            }

            bool steaming = done || boiling;
            for (int i = 0; i < puffs.Length; i++)
            {
                Set(puffs[i].gameObject, steaming);
                if (!steaming) continue;
                float t = Mathf.Repeat(clock * .35f + i / (float)puffs.Length, 1);
                puffs[i].localPosition = new Vector3(Mathf.Sin(clock * .9f + i * 2.1f) * .05f, SoupHeight + .05f + t * .45f, Mathf.Cos(clock * .7f + i * 1.7f) * .05f);
                // 피어오르다 사라진다.
                puffs[i].localScale = Vector3.one * Mathf.Sin(t * Mathf.PI) * (1 + t);
            }
        }

        public void Dispose()
        {
            if (steamMesh) Object.Destroy(steamMesh);
            if (soupMaterial) Object.Destroy(soupMaterial);
        }
    }
}
