using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 모닥불 꼬챙이에 걸거나 불 옆에 내려놓은 돌 냄비의 모습. 냄비 상태(<see cref="CookingPot"/>)를 그대로 보여 주기만 한다.
    /// 물을 부으면 국물이 차고, 넣은 재료가 칸마다 떠오르고, 끓는 동안과 요리가 남아 있는 동안 김이 오른다.
    /// 프라이팬(12-29)은 장작 위에 올라가고, 넣은 재료가 그대로 놓였다가 다 되면 구운 모양이 된다.
    /// 대표 요리는 불 옆에 내려놓으면 그 요리를 담은 그릇(WorldProps/Dishes)이 냄비 옆에 놓인다.
    /// 모델: WorldProps/frying_pan, WorldProps/cooking_pot(줄로 걸린 냄비), cooking_pot_down(불 옆에 내려놓은 냄비), cooking_stew(국물·건더기·국자). Tools/Blender/cooking_pot.py가 만든다.
    /// </summary>
    sealed class CampPotView
    {
        // 꼬챙이 막대 높이(campfire.fbx)와, 냄비 바닥에서 줄이 감긴 곳까지의 높이(cooking_pot.py의 BAR).
        const float SpitBar = .425f, BarHeight = .30f;
        // 그릇이 줄 때마다 국물이 내려가는 깊이(다 먹기 직전 기준, m).
        const float SoupDrop = .045f, SoupHeight = .152f;
        // 프라이팬 바닥이 놓이는 높이(모은 장작 꼭대기)와, 손잡이가 걸이 기둥에 닿지 않게 돌리는 각도.
        const float PanHeight = .262f, PanTurn = 62f;
        // 팬 안쪽 바닥, 그 위에 놓는 고기·과일의 크기(m).
        const float PanFloor = .014f, MeatSize = .13f, FruitSize = .06f;
        static readonly Vector3[] PanPlaces = { new Vector3(-.045f, PanFloor, .035f), new Vector3(.045f, PanFloor, .025f), new Vector3(0, PanFloor, -.05f) };
        // 대표 요리 그릇을 놓는 자리: 냄비에서 불을 돌아 옆으로(m).
        const float DishAway = .30f;
        const int Puffs = 4;
        static readonly string[] Kinds = { "meat", "fish", "berry", "coconut" };
        static readonly Color Water = new Color(.35f, .58f, .72f);
        // 불꽃 재질은 더해 그리므로 어두운 회색이 옅은 김이 된다.
        static readonly Color Steam = new Color(.10f, .10f, .10f);

        readonly Transform body, stew;
        readonly GameObject soup, ladle, hung, laid, tinHung, tinLaid, pan;
        readonly GameObject[] models;
        // 프라이팬에 놓인 재료: 보이는 아이템이 바뀔 때만 다시 만든다.
        readonly Transform[] pieces = new Transform[CookingPot.Ingredients];
        readonly ResourceType?[] pieceTypes = new ResourceType?[CookingPot.Ingredients];
        readonly Transform dishSpot;
        SignatureDishes.Dish dishShown;
        Transform dish;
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
            var frying = WorldPropModels.Create("frying_pan", body);
            if (frying != null) frying.localRotation = Quaternion.Euler(0, -PanTurn, 0) * frying.localRotation;
            pan = frying != null ? frying.gameObject : null;
            models = new[] { hung, laid, tinHung, tinLaid, pan };
            dishSpot = new GameObject("Dish").transform;
            dishSpot.SetParent(body, false);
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

        // 프라이팬 위 재료. 다 되면 날고기가 구운 고기로 바뀐다.
        void ShowPieces(CookingPot pot, bool done)
        {
            for (int i = 0; i < pieces.Length; i++)
            {
                var item = pot.Pan ? pot.Item(CookingPot.FirstIngredient + i) : null;
                bool meat = item.HasValue && RawMeats.Is(item.Value);
                if (done && meat) item = RawMeats.Roasted(item.Value);
                if (item == pieceTypes[i]) continue;
                pieceTypes[i] = item;
                if (pieces[i] != null) Object.Destroy(pieces[i].gameObject);
                pieces[i] = item.HasValue ? ItemModelShape.Resting(item.Value, "Pan food", body, meat ? MeatSize : FruitSize) : null;
                if (pieces[i] == null) continue;
                pieces[i].localPosition = PanPlaces[i];
                pieces[i].localRotation = Quaternion.Euler(0, i * 120f, 0);
            }
        }

        // 내려놓은 대표 요리의 상차림. 마지막 그릇을 먹으면 같이 없어진다.
        void ShowDish(SignatureDishes.Dish now)
        {
            if (now == dishShown) return;
            dishShown = now;
            if (dish != null) Object.Destroy(dish.gameObject);
            dish = now != null ? WorldPropModels.Create("Dishes/" + now.Id, dishSpot) : null;
        }

        // spot은 내려놓은 자리(월드), dishAt은 그 옆에 요리 그릇을 놓을 자리. 불 위에 있으면 null.
        public void Show(CookingPot pot, bool burning, float clock, Vector3? spot, Vector3? dishAt)
        {
            bool shown = pot.Now != CookingPot.Phase.None;
            Set(body.gameObject, shown);
            if (!shown) return;
            bool tin = pot.Kind == ResourceType.TinPot;
            var now = pot.Pan ? pan : spot.HasValue ? tin ? tinLaid : laid : tin ? tinHung : hung;
            foreach (var model in models)
                if (model != now) Set(model, false);
            Set(now, true);
            if (spot.HasValue) body.SetPositionAndRotation(spot.Value, Quaternion.Euler(0, pot.Side * 45f, 0));
            else
            {
                body.localPosition = new Vector3(0, pot.Pan ? PanHeight : SpitBar - BarHeight, 0);
                body.localRotation = Quaternion.identity;
            }

            bool water = pot.Item(CookingPot.WaterSlot).HasValue, done = pot.Now == CookingPot.Phase.Done, boiling = pot.Now == CookingPot.Phase.Cooking && burning;
            ShowPieces(pot, done);
            ShowDish(dishAt.HasValue && done ? pot.Dish : null);
            if (dishAt.HasValue) dishSpot.position = dishAt.Value;
            Set(soup, water);
            Set(ladle, pot.HasContents && !pot.Pan);
            // 먹은 만큼 국물이 내려간다. 물을 붓기 전 재료는 바닥에 깔린다.
            float eaten = done ? 1f - pot.Left / (float)pot.Bowls : 0f;
            if (stew != null) stew.localPosition = Vector3.down * (water ? SoupDrop * eaten : SoupHeight - .05f);
            for (int i = 0; i < CookingPot.Ingredients; i++)
            {
                var item = pot.Item(CookingPot.FirstIngredient + i);
                int kind = item.HasValue && !pot.Pan ? KindOf(item.Value) : -1;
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
            float steamFrom = pot.Pan ? PanFloor + .03f : SoupHeight + .05f;
            for (int i = 0; i < puffs.Length; i++)
            {
                Set(puffs[i].gameObject, steaming);
                if (!steaming) continue;
                float t = Mathf.Repeat(clock * .35f + i / (float)puffs.Length, 1);
                puffs[i].localPosition = new Vector3(Mathf.Sin(clock * .9f + i * 2.1f) * .05f, steamFrom + t * .45f, Mathf.Cos(clock * .7f + i * 1.7f) * .05f);
                // 피어오르다 사라진다.
                puffs[i].localScale = Vector3.one * Mathf.Sin(t * Mathf.PI) * (1 + t);
            }
        }

        /// <summary>내려놓은 냄비 옆, 불을 돌아 한 걸음 옆의 요리 그릇 자리(높이는 부르는 쪽이 땅에 맞춘다).</summary>
        public static Vector3 DishSpot(Vector3 fire, Vector3 pot)
        {
            var outward = pot - fire;
            outward.y = 0;
            return pot + Vector3.Cross(Vector3.up, outward.normalized) * DishAway;
        }

        public void Dispose()
        {
            if (steamMesh) Object.Destroy(steamMesh);
            if (soupMaterial) Object.Destroy(soupMaterial);
        }
    }
}
