using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // What butchering gives (meat, hides, feathers), kept as simple counts, and a campfire with a spit
    // where raw meat roasts, turns brown when done and black when left too long.
    // 연료(기획서 5-3): 장작(나무) 1개 = 2분. 연료가 1분 아래로 내려가면 불꽃·빛이 점점 작아지고, 다 타면 꺼진다.
    // 본진 모닥불은 완전히 꺼지지 않고 작은 불씨로 남는다(빛만 줄고 고기는 굽지 못함).
    // 퀵슬롯이 있는 씬: E로 다 된 것을 꺼내고(TakeOut), 꺼낼 것이 없으면 들고 있는 나무·날고기·연못 물·바닷물을 넣는다(UseHeld, 12-11 E로 옮김). 없는 씬은 E 하나로 다 한다(Interact).
    // 가방(Store)이 있으면 고기·가죽 등은 가방에 넣고, 없는 씬(HuntingTest)에서는 예전처럼 여기서 센다.
    public sealed partial class Camp : System.IDisposable
    {
        public enum Item { Meat, SmallMeat, Hide, Feather, Roast, SmallRoast, Burnt, Fish, RoastFish }
        static readonly string[] Names = { "고기", "작은 고기", "가죽", "깃털", "구운 고기", "구운 작은 고기", "탄 고기", "날생선", "구운 생선" };

        // How close the player must stand to use the fire, and how close it may walk to the flames.
        public const float FireReach = 2.1f, FireBlock = .75f;
        // 12-31 사용자: 모닥불을 키운다. 화덕·불꽃·꼬치 수치는 모두 키우기 전 값이고 body에 이 배율을 준다.
        public const float Size = 1.5f;
        // Seconds on the spit until done, for a big and a small piece, and how long after that until it is burnt.
        // 큰 고기와 생선은 시트 GlobalConfig(초 x100)를 따른다. 작은 고기는 시트에 시간이 없어 코드 값.
        static float CookSeconds => Seconds(Tables.Config.MeatCookTime, 30);
        const float SmallCookSeconds = 9, BurnSeconds = 12;
        static float FishCookSeconds => Seconds(Tables.Config.FishCookTime, 20);
        static float Seconds(int? sheet, float fallback) => sheet.HasValue ? sheet.Value / 100f : fallback;
        // 꼬치(12-31 사용자): 가로대 대신, 고기를 올릴 때마다 돌 고리 밖 땅에 꼬치가 하나씩 불 쪽으로 비스듬히 꽂힌다.
        // 칸마다 방향이 정해져 있다(45도부터 90도씩). SkewerFoot: 불에서 꽂힌 자리까지(m), SkewerTilt: 땅과 이루는 각도,
        // SkewerMeat: 꼬치를 따라 고기가 꿰인 자리(m). 꼬치 모델은 원점이 땅에 닿는 곳, +y가 끝이고 땅 위로 .6m.
        const float SkewerFoot = .40f, SkewerTilt = 60f, SkewerMeat = .38f, SkewerLength = .6f;
        // 끓이는 물그릇은 꼬치에 꿸 수 없으니 그 칸 쪽 장작 위에 얹는다.
        const float VesselAway = .19f, VesselHeight = .06f, VesselSize = .14f;
        // 네 칸(Station)에 든 것의 크기(고기는 멀리서도 보이게 키우고, 생선은 꼬치 길이에 맞게 줄임).
        const float StationMeatScale = 1.3f, StationFishScale = .75f;
        static readonly Color Raw = new Color(.78f, .27f, .25f), Done = new Color(.55f, .32f, .15f), Black = new Color(.11f, .08f, .07f);

        sealed class Piece
        {
            public Transform body;
            // 고기를 꿴 꼬치. 물그릇은 없다(null).
            public Transform skewer;
            public Mesh mesh;
            public Color[] colors;
            public bool small, fish;
            public float heat;
            // 꼬치 방향(고기는 이 축으로 돈다).
            public Quaternion along;
            // 끓이는 물그릇: 돌지도 색이 바뀌지도 않는다.
            public bool vessel;
            // 날것일 때 색(고기는 붉고 생선은 은회색). 구울수록 갈색 → 검정으로 바뀐다.
            public Color raw;
            // 생선 모델(fish.fbx·roast_fish.fbx)을 쓸 때: 익는 동안 날것 모델을 갈색으로 물들이고, 다 익으면 구운 모델로 바꾸고, 타면 구운 모델 색을 검게.
            // 이때 mesh는 null이다(색을 꼭짓점마다 칠하지 않음).
            public Transform rawModel, roastModel;
            public Material[] rawMaterials, roastMaterials;
            public Color[] rawColors, roastColors;
        }

        // 다 익기 직전 날것 모델에 곱하는 색(12-31 사용자: 서서히 갈색으로). 구운 모델로 바뀌는 순간이 보이게 구운 색보다 옅게 둔다.
        static readonly Color Browned = new Color(.72f, .5f, .32f);

        // 물 끓이기·증류(docs/SURVIVAL_BALANCE.md 1·8장). 모닥불 가운데 그릇 하나를 올려 둔다.
        // 끓이기: 연못 물 1잔 → 20초 → 끓인 물 1잔. 증류: 증류 장치가 가방에 있으면 바닷물 2잔 → 90초 → 정제수 1잔 + 빈 그릇 1 + 소금 1.
        // 코코넛 껍데기에 담긴 연못 물(BoilShell)은 끓여도 껍데기에 담겨 나온다. 증류는 그릇에 담긴 바닷물만 받는다(12-21).
        enum Pot { None, Boil, Distill, BoilShell, BoilBottle }

        // 끓일 물을 담은 그릇과, 그 그릇에 담긴 물.
        static ResourceType VesselOf(Pot kind) => kind == Pot.BoilShell ? ResourceType.CoconutShell : kind == Pot.BoilBottle ? ResourceType.Bottle : ResourceType.Bowl;
        static ResourceType Filled(Pot kind, ResourceType water) => WaterVessels.Fill(VesselOf(kind), water);
        static readonly Pot[] Boils = { Pot.Boil, Pot.BoilShell, Pot.BoilBottle };
        const float BoilSeconds = 20, DistillSeconds = 90;
        Pot pot;
        float potHeat;
        readonly Transform potBody;
        // 불꽃을 뺀 화덕(돌·장작).
        readonly Transform pit;

        readonly int[] counts = new int[Names.Length];
        readonly Piece[] spit = new Piece[3];
        // 칸을 그대로 보여 주는 것. 굽기는 Station이 하고 여기서는 그리기만 한다.
        readonly Piece[] shown = new Piece[StationSlots];
        readonly ResourceType[] shownType = new ResourceType[StationSlots];
        readonly MealView mealView;
        readonly Transform root, body, flames;
        readonly Light glow;
        readonly Material paint, flameMaterial;
        readonly Mesh meatMesh, smallMeatMesh, fishMesh;
        Mesh stickMesh;
        readonly System.Collections.Generic.List<Mesh> meshes = new System.Collections.Generic.List<Mesh>();
        float clock;
        GUIStyle style;

        public Vector3 Fire => root.position;

        // 빛 반경(기획서 1단계 12m), 처음 연료와 최대 연료(초).
        public const float LightRadius = 12, HomeFuel = 360, KitFuel = 180, MaxFuel = 1200, WarnSeconds = 60;
        readonly FireSource fire;
        readonly FireWeather weather = new FireWeather();
        public FireSource Source => fire;
        public bool Home { get; }
        public string Title => Home ? "본진 모닥불" : "모닥불";
        // 고기·가죽을 넣을 가방. 없으면 counts에 센다.
        public IResourceStore Store { get; set; }

        /// <summary>로컬 멀티: 꼬치·그릇은 방장이 정한다(LocalCampSync). 혼자 플레이면 null이라 예전과 같다.</summary>
        public static ICampCookingNet Net;

        /// <summary>
        /// 날음식과 연못 물은 칸(ProcessStation)에 들어가고, 넣은 때부터 시간이 지나면 구운 음식이 된다. 바닷물 증류는 증류기(시설)로 옮겼다.
        /// 12-31 사용자: 전용 창을 없앴다. 날고기·연못 물·장작을 들고 E로 넣고, 다 되면 E로 꺼낸다.
        /// </summary>
        public static readonly bool StationCooking = true;
        /// <summary>모닥불 칸 수(둘레에 꽂는 꼬치 4개).</summary>
        public const int StationSlots = 4;
        /// <summary>끓인 물이 다 졸아 없어지기까지(초). 시트에 없는 값.</summary>
        public const float StationBurnSeconds = 20f;
        // 다 익은 뒤 타기까지(초). 시트 GlobalConfig MeatBurnTime·FishBurnTime.
        static float MeatBurnSeconds => Seconds(Tables.Config.MeatBurnTime, 60);
        static float FishBurnSeconds => Seconds(Tables.Config.FishBurnTime, 40);

        /// <summary>날음식을 넣어 굽는 칸.</summary>
        public ProcessStation Station { get; }
        const string WoodText = "불이 꺼졌어요 · 나무를 넣어 주세요", StormText = "폭풍우에 불이 꺼졌어요 · 쉼터 안에서만 피울 수 있어요";
        /// <summary>이번 폭풍우에 꺼진 것을 이미 알렸는지. 멀티에서 방장이 보낸 연료로 잠깐 되살아나도 또 알리지 않는다.</summary>
        public bool StormDoused { get; set; }
        public bool Retired { get; private set; }

        public Camp(Transform parent, Vector3 at, Vector3 normal, Material paint, bool home = true)
        {
            this.paint = paint;
            Home = home;
            fire = new FireSource(home ? "본진 모닥불" : "모닥불", home ? HomeFuel : KitFuel, MaxFuel, LightRadius, WarnSeconds, true, home);
            fire.Position = at;
            fire.Register();
            root = new GameObject("Campfire").transform;
            root.SetParent(parent, false);
            root.SetPositionAndRotation(at, Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(0, Random.Range(0f, 360f), 0));
            body = new GameObject("Body").transform;
            body.SetParent(root, false);
            body.localScale = Vector3.one * Size;
            Station = root.gameObject.AddComponent<ProcessStation>();
            Station.Setup(home ? "본진 모닥불" : "모닥불", "날음식(고기·생선), 연못 물, 장작(나무)을 넣을 수 있어요", StationSlots, StationRecipes());
            Station.UseRange = FireReach + .3f;
            Station.Style = ProcessStation.Look.Fire;
            Station.Kind = ProcessStation.NetKind.Campfire;
            // 12-11 사용자: 불이 꺼지면 굽기를 멈추고, 다시 붙으면 이어서 굽는다.
            Station.Running = () => fire.Burning;
            Station.PausedText = WoodText;
            Station.Meals = new MealSpots();

            var pit = WorldPropModels.Create("campfire", body);
            if (pit == null)
            {
                var s = new TreeCritters.Sculpt();
                // A ring of stones round a bed of ash, two crossed logs.
                s.Blob(new Vector3(0, .005f, 0), new Vector3(.24f, .02f, .24f), new Color(.22f, .20f, .19f), 8, 3);
                for (int i = 0; i < 9; i++)
                {
                    float a = i * Mathf.PI * 2 / 9 + .2f * Mathf.Sin(i * 2.3f);
                    float size = .07f + .025f * Mathf.Sin(i * 1.7f + 1);
                    s.Blob(new Vector3(Mathf.Cos(a) * .3f, size * .45f, Mathf.Sin(a) * .3f), new Vector3(size, size * .75f, size * 1.1f),
                        new Color(.50f, .50f, .46f) * (.85f + .15f * Mathf.Sin(i * 3.1f)), 5, 3);
                }
                var bark = new Color(.36f, .25f, .16f);
                s.Cone(new Vector3(-.22f, .04f, -.08f), new Vector3(.22f, .07f, .08f), .035f, bark, 5);
                s.Cone(new Vector3(.20f, .04f, -.12f), new Vector3(-.18f, .08f, .12f), .035f, bark * .9f, 5);
                pit = Part("Fire pit", Keep(s.Build("Campfire")), body, paint);
            }
            // E로 모닥불 칸을 열 수 있을 때 아웃라인은 화덕(돌·장작)만(불꽃 판까지 테두리가 생기면 어색하다).
            Station.OutlineBody = pit.gameObject;
            this.pit = pit;

            // The flames are drawn unlit and added on top, so they glow in shade too.
            var shader = Resources.Load<Shader>("Hunting/Shaders/CampFlame");
            flameMaterial = shader ? new Material(shader) : null;
            var f = new TreeCritters.Sculpt();
            for (int i = 0; i < 5; i++)
            {
                float a = i * 1.26f, r = i == 0 ? 0 : .07f;
                var foot = new Vector3(Mathf.Cos(a) * r, .04f, Mathf.Sin(a) * r);
                f.Cone(foot, foot + new Vector3(0, i == 0 ? .34f : .22f, 0), i == 0 ? .07f : .05f, i == 0 ? new Color(1, .72f, .25f) : new Color(1, .42f, .12f), 5);
            }
            flames = Part("Flames", Keep(f.Build("Flames")), body, flameMaterial ? flameMaterial : paint);
            if (flameMaterial) flames.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            glow = new GameObject("Fire light").AddComponent<Light>();
            glow.transform.SetParent(root, false);
            glow.transform.localPosition = new Vector3(0, .35f * Size, 0);
            glow.type = LightType.Point;
            glow.color = new Color(1, .62f, .3f);
            glow.range = LightRadius;
            glow.shadows = LightShadows.None;

            var m = new TreeCritters.Sculpt();
            m.Blob(Vector3.zero, new Vector3(.045f, .04f, .06f), Raw, 6, 4);
            m.Blob(new Vector3(0, .005f, .045f), new Vector3(.035f, .03f, .03f), Raw, 5, 3);
            meatMesh = Keep(m.Build("Meat"));
            var sm = new TreeCritters.Sculpt();
            sm.Blob(Vector3.zero, new Vector3(.03f, .027f, .04f), Raw, 6, 4);
            smallMeatMesh = Keep(sm.Build("Small meat"));
            fishMesh = Keep(FishSchool.BuildMesh(.75f));

            // 잿불 위에 얹은 그릇과 그 안의 물.
            var b = new TreeCritters.Sculpt();
            b.Blob(new Vector3(0, .035f, 0), new Vector3(.075f, .035f, .075f), new Color(.40f, .27f, .16f), 8, 3);
            b.Blob(new Vector3(0, .062f, 0), new Vector3(.062f, .008f, .062f), new Color(.35f, .58f, .72f), 8, 2);
            potBody = Part("Water bowl", Keep(b.Build("Water bowl")), body, paint);
            potBody.gameObject.SetActive(false);
            mealView = new MealView(root, flameMaterial);
        }

        Mesh Keep(Mesh mesh)
        {
            meshes.Add(mesh);
            return mesh;
        }

        static Transform Part(string name, Mesh mesh, Transform parent, Material material)
        {
            var part = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)).transform;
            part.SetParent(parent, false);
            part.GetComponent<MeshFilter>().sharedMesh = mesh;
            part.GetComponent<MeshRenderer>().sharedMaterial = material;
            return part;
        }

        // 모닥불에 올려 바꿀 수 있는 것.
        static ProcessStation.Recipe[] StationRecipes()
        {
            var recipes = new System.Collections.Generic.List<ProcessStation.Recipe>();
            // 12-11 사용자: 다 익은 뒤 더 두면 탄 고기. 종류별 날고기(12-29)도 원래 날것과 같은 시간에 같은 것이 된다.
            RawMeats.ForEach(raw =>
            {
                var from = ItemOf(raw);
                bool fish = from == Item.Fish, small = from == Item.SmallMeat;
                recipes.Add(ProcessStation.MakeBurnable(raw, fish ? FishCookSeconds : small ? SmallCookSeconds : CookSeconds,
                    new ResourceCost(RawMeats.Roasted(raw), 1),
                    fish ? FishBurnSeconds : MeatBurnSeconds, new ResourceCost(ResourceType.BurntMeat, 1)));
            });
            // 12-18 사용자: 연못 물을 넣으면 끓인 물이 되고, 다 끓은 뒤 StationBurnSeconds 더 두면 다 졸아 없어진다.
            recipes.Add(ProcessStation.MakeVanishing(ResourceType.PondWater, BoilSeconds, new ResourceCost(ResourceType.BoiledWater, 1), StationBurnSeconds));
            recipes.Add(ProcessStation.MakeVanishing(ResourceType.ShellPondWater, BoilSeconds, new ResourceCost(ResourceType.ShellBoiledWater, 1), StationBurnSeconds));
            recipes.Add(ProcessStation.MakeVanishing(ResourceType.BottlePondWater, BoilSeconds, new ResourceCost(ResourceType.BottleBoiledWater, 1), StationBurnSeconds));
            return recipes.ToArray();
        }

        // ---- Inventory

        /// <summary>손질해서 나온 것을 가방 없는 씬(HuntingTest)에서 셀 때와 꼬챙이 모양을 고를 때 쓰는 묶음.</summary>
        public static Item ItemOf(ResourceType type)
        {
            switch (RawMeats.Original(type))
            {
                case ResourceType.SmallMeat: return Item.SmallMeat;
                case ResourceType.Fish: return Item.Fish;
                case ResourceType.Hide: return Item.Hide;
                case ResourceType.Feather: return Item.Feather;
                default: return Item.Meat;
            }
        }

        public static ResourceType TypeOf(Item item)
        {
            switch (item)
            {
                case Item.Meat: return ResourceType.Meat;
                case Item.SmallMeat: return ResourceType.SmallMeat;
                case Item.Hide: return ResourceType.Hide;
                case Item.Feather: return ResourceType.Feather;
                case Item.Roast: return ResourceType.RoastMeat;
                case Item.SmallRoast: return ResourceType.SmallRoastMeat;
                case Item.Fish: return ResourceType.Fish;
                case Item.RoastFish: return ResourceType.RoastFish;
                default: return ResourceType.BurntMeat;
            }
        }

        public int Count(Item item) => Store != null ? Store.Get(TypeOf(item)) : counts[(int)item];

        public void Add(Item item, int amount)
        {
            if (Store == null)
            {
                counts[(int)item] += amount;
                return;
            }
            int added = Store.Add(TypeOf(item), amount);
            if (added < amount) Notify("가방이 가득 차 " + Names[(int)item] + " " + (amount - added) + "개를 버렸어요");
        }

        void Take(Item item)
        {
            if (Store == null) counts[(int)item]--;
            else Store.TrySpend(new[] { new ResourceCost(TypeOf(item), 1) }, null);
        }

        public static string Name(Item item) => Names[(int)item];

        // 가진 것을 모두 잃는다(생존자 기절). 꼬챙이에서 굽고 있는 고기는 모닥불에 그대로 남는다.
        public void Clear() => System.Array.Clear(counts, 0, counts.Length);

        // 12-21: 알림은 Shared GameNotice 한 곳에서 그린다(채집·건설·시설 알림과 같은 모양·자리, 최대 3줄).
        public void Notify(string text) => ProjectCE.Shared.UI.GameNotice.Post(text);

        // ---- The fire

        public bool Near(Vector3 player)
        {
            if (Retired) return false;
            var gap = player - root.position; gap.y = 0;
            return gap.sqrMagnitude < FireReach * FireReach;
        }

        // Keeps the player out of the flames.
        public bool Blocks(Vector3 point)
        {
            var gap = point - root.position; gap.y = 0;
            return gap.sqrMagnitude < FireBlock * FireBlock;
        }

        static float CookTime(Piece p) => p.fish ? FishCookSeconds : p.small ? SmallCookSeconds : CookSeconds;

        static bool Ready(Piece p) => p != null && p.heat >= CookTime(p);

        int FreeSlot()
        {
            for (int i = 0; i < spit.Length; i++) if (spit[i] == null) return i;
            return -1;
        }

        // 고기를 구울 수 있을 만큼 불이 있는지(불씨로는 굽지 못한다).
        public bool Cooking => fire.Burning;

        // What E does at the fire right now, and how much fuel is left.
        public string FireHint() => FireHint(false, null);

        // quickbar: 퀵슬롯이 있는 씬인지, held: 손에 든 것(맨손이면 null).
        // 퀵슬롯이 있는 씬에서는 E로 꺼내고, 꺼낼 것이 없으면 손에 든 아이템을 넣거나 올린다(12-11, 예전엔 들고 좌클릭).
        public string FireHint(bool quickbar, ResourceType? held)
        {
            // 남은 연료는 막대 없이 불꽃 크기로 보이고(12-31 사용자), 곧 꺼질 때만 말로 알린다.
            string fuel = Title + (!fire.Burning ? Home ? " 불씨만 남음" : " 꺼짐" : fire.Fuel < WarnSeconds ? " 곧 꺼짐" : "");
            string status = PotStatus();
            if (status != null) fuel += "   " + status;
            // 냄비나 프라이팬을 들었으면 요리하기가 E의 첫 동작이라 맨 앞에 쓴다(불 옆 동그란 E). 나머지는 화면 아래에 남는다.
            if (quickbar && CookHint(held) is string cook) return cook + "   " + fuel + (Station.Meals.Any ? "   [E 길게] 놓인 요리 들기 · 먹으려면 다른 것을 들어요" : "");
            string action;
            if (!quickbar)
            {
                // 퀵슬롯이 없는 씬(HuntingTest): 예전처럼 E 하나로 다 한다.
                action = CookAction();
                if (action == null)
                {
                    int wood = Store != null ? Store.Get(ResourceType.Wood) : 0;
                    action = fire.WoodSpace <= 0 ? fire.FullText
                        : wood > 0 ? "[E] 장작 넣기 (나무 " + wood + ")" : "장작(나무)이 없어요";
                }
                return fuel + "   " + action;
            }
            // E가 하는 일과 같은 순서: 땔감 넣기, 다 된 것 꺼내기, 든 것 올리기.
            if (held != null && FireSource.IsFuel(held.Value) && CanUseHeld(held.Value, out var feed)) action = feed;
            else action = TakeOutAction();
            if (action == null && held != null && CanUseHeld(held.Value, out var put)) action = put;
            // 할 일이 있으면 동그란 E로 뜨게 맨 앞에 쓰고, 불에 문제가 없으면 다른 말은 덧붙이지 않는다.
            if (action != null) return fuel == Title ? action : action + "   " + fuel;
            if (!fire.Burning || fire.Fuel < WarnSeconds) return fuel + "   " + (fire.WoodSpace > 0 ? "나무를 들고 [E] 장작 넣기" : fire.FullText);
            return fuel + "   " + (Station.HasFreeSlot() ? "날고기를 들고 [E] 굽기 · 나무를 들고 [E] 장작 넣기" : "굽는 중");
        }

        // 꼬챙이·그릇에서 할 일(꺼내기·올리기). 없으면 null.
        string CookAction()
        {
            var take = TakeOutAction();
            if (take != null) return take;
            bool raw = Count(Item.Meat) + Count(Item.SmallMeat) > 0;
            if (raw && FreeSlot() >= 0) return fire.Burning ? "[E] 꼬챙이에 고기 올리기" : null;
            if (pot == Pot.None && fire.Burning)
            {
                if (Has(ResourceType.PondWater, 1) || Has(ResourceType.ShellPondWater, 1) || Has(ResourceType.BottlePondWater, 1)) return "[E] 연못 물 끓이기";
                if (Has(ResourceType.DistillKit, 1) && Has(ResourceType.SeaWater, 2)) return "[E] 바닷물 2잔 증류하기";
            }
            return null;
        }

        // E로 꺼낼 것(다 구운 고기, 다 끓은 물). 없으면 null.
        public string TakeOutAction()
        {
            int done = StationTake();
            if (done >= 0)
            {
                Station.Peek(done, peeked);
                if (peeked.Count > 0) return "[E] " + ResourceTypeNames.Korean(peeked[0].Type) + " 꺼내기";
            }
            foreach (var p in spit) if (Ready(p)) return "[E] 다 구운 고기 꺼내기";
            if (PotReady) return pot != Pot.Distill ? "[E] 끓인 물 꺼내기" : "[E] 정제수와 소금 꺼내기";
            return null;
        }

        /// <summary>E: 다 구운 고기나 다 끓은 물을 꺼낸다(퀵슬롯이 있는 씬). 꺼냈으면 true.</summary>
        public bool TakeOut()
        {
            if (TakeOutAction() == null) return false;
            if (TakeStation()) return true;
            foreach (var p in spit)
                if (Ready(p))
                {
                    Use();
                    return true;
                }
            return UsePot();
        }

        readonly System.Collections.Generic.List<ResourceCost> peeked = new System.Collections.Generic.List<ResourceCost>();

        // E로 꺼낼 칸: 다 된 것 가운데 가장 많이 탄(먼저 탈) 것. 불이 꺼졌으면 덜 익은 것도 꺼낼 수 있다. 없으면 -1.
        int StationTake()
        {
            int best = -1;
            float most = -1;
            for (int i = 0; i < Station.SlotCount; i++)
            {
                if (Station.GetSlot(i).Empty || !Station.Done(i) && fire.Burning) continue;
                float cooked = Station.Progress(i) + Station.BurnProgress(i);
                if (cooked <= most) continue;
                most = cooked;
                best = i;
            }
            return best;
        }

        // 꺼낼 것이 있었으면 true(가방이 가득 차 그대로 둔 때도).
        bool TakeStation()
        {
            int slot = StationTake();
            if (slot < 0 || Store == null) return false;
            // 다 들어가지 않으면 불 위에 그대로 두고 알리기만 한다(12-23 사용자).
            Station.Peek(slot, peeked);
            var loads = new System.Collections.Generic.Dictionary<ResourceType, int>();
            foreach (var c in peeked) loads[c.Type] = c.Amount;
            if (!Store.FitsAll(loads))
            {
                Notify("가방이 가득 찼어요");
                return true;
            }
            if (ProcessStation.Net != null)
            {
                ProcessStation.Net.RequestTake(Station, slot);
                return true;
            }
            foreach (var c in Station.Take(slot))
            {
                PutInBag(c.Type, c.Amount);
                Notify("+" + ResourceTypeNames.Korean(c.Type) + " " + c.Amount);
            }
            return true;
        }

        // 날음식·연못 물을 빈 칸에 올린다. 가방에서 먼저 빼고, 멀티에서 못 올린 것은 방장이 돌려준다.
        bool PutOnStation(ResourceType held)
        {
            if (!Store.TrySpend(new[] { new ResourceCost(held, 1) }, null)) return false;
            if (ProcessStation.Net != null) ProcessStation.Net.RequestPut(Station, held, 1);
            else if (Station.Put(held, 1) <= 0) PutInBag(held, 1);
            return true;
        }

        /// <summary>손에 든 아이템으로 이 모닥불에서 할 수 있는 것(장작 넣기·고기 꽂기·물 끓이기). 있으면 true와 안내.</summary>
        public bool CanUseHeld(ResourceType held, out string hint)
        {
            hint = null;
            if (Store == null) return false;
            switch (held)
            {
                case ResourceType.Wood:
                case ResourceType.SpoiledFood:
                    if (fire.SpaceFor(held) <= 0) return false;
                    hint = held == ResourceType.Wood ? "[E] 장작 넣기" : "[E] 상한 음식을 땔감으로 넣기";
                    return true;
            }
            if (!fire.Burning || Station.RecipeFor(held) == null || !Station.HasFreeSlot()) return false;
            hint = IsWater(held) ? "[E] 연못 물 끓이기" : "[E] " + ResourceTypeNames.Korean(held) + " 꼬치에 꽂아 굽기";
            return true;
        }

        /// <summary>손에 든 아이템을 이 모닥불에 쓴다(CanUseHeld가 true일 때). 했으면 true.</summary>
        public bool UseHeld(ResourceType held)
        {
            if (!CanUseHeld(held, out _)) return false;
            switch (held)
            {
                case ResourceType.Wood:
                case ResourceType.SpoiledFood:
                    if (!Store.TrySpend(new[] { new ResourceCost(held, 1) }, null)) return false;
                    fire.Add(held, 1);
                    Notify(Title + (held == ResourceType.Wood ? "에 장작을 넣었어요" : "에 상한 음식을 넣었어요"));
                    return true;
                default:
                    return PutOnStation(held);
            }
        }

        // 재료는 이미 뺐다. 멀티면 방장에게 부탁하고(못 올리면 돌려받음), 아니면 바로 올린다.
        void BeginPot(Pot kind)
        {
            if (Net != null)
            {
                Net.RequestPot(this, (byte)kind);
                return;
            }
            StartPot(kind);
        }

        void StartPot(Pot kind)
        {
            pot = kind;
            potHeat = 0;
            potBody.gameObject.SetActive(true);
            potBody.localScale = Vector3.one * (pot == Pot.Distill ? 1.3f : 1);
        }

        bool Has(ResourceType type, int amount) => Store != null && Store.Get(type) >= amount;
        bool PotReady => pot != Pot.None && potHeat >= (pot == Pot.Distill ? DistillSeconds : BoilSeconds);

        // 그릇이 올라가 있으면 진행 상황, 아니면 null.
        string PotStatus()
        {
            if (pot == Pot.None || PotReady) return null;
            float need = pot == Pot.Distill ? DistillSeconds : BoilSeconds;
            return (pot == Pot.Distill ? "증류 중 " : "물 끓이는 중 ") + Mathf.RoundToInt(100 * potHeat / need) + "%";
        }

        // 그릇 일을 했으면 true.
        bool UsePot()
        {
            if (Store == null) return false;
            // 다 들어가지 않으면 그릇을 불 위에 그대로 두고 알리기만 한다(12-23 사용자).
            if (PotReady && !Store.FitsAll(PotLoads()))
            {
                Notify("가방이 가득 찼어요");
                return true;
            }
            if (PotReady && Net != null)
            {
                Net.RequestTakePot(this);
                return true;
            }
            if (PotReady)
            {
                if (pot != Pot.Distill)
                {
                    PutInBag(Filled(pot, ResourceType.BoiledWater), 1);
                    Notify("+끓인 물 1");
                }
                else
                {
                    PutInBag(ResourceType.PureWater, 1);
                    PutInBag(ResourceType.Bowl, 1);
                    PutInBag(ResourceType.Salt, 1);
                    Notify("+정제수 1, 소금 1, 빈 그릇 1");
                }
                pot = Pot.None;
                potBody.gameObject.SetActive(false);
                return true;
            }
            if (pot != Pot.None || !fire.Burning) return false;
            var kind = Pot.None;
            foreach (var boil in Boils)
                if (kind == Pot.None && Store.TrySpend(new[] { new ResourceCost(Filled(boil, ResourceType.PondWater), 1) }, null)) kind = boil;
            if (kind == Pot.None && !StationCooking && Has(ResourceType.DistillKit, 1)
                && Store.TrySpend(new[] { new ResourceCost(ResourceType.SeaWater, 2) }, null)) kind = Pot.Distill;
            if (kind == Pot.None) return false;
            BeginPot(kind);
            return true;
        }

        // 다 된 그릇을 내리면 가방에 들어올 것.
        System.Collections.Generic.Dictionary<ResourceType, int> PotLoads()
        {
            var loads = new System.Collections.Generic.Dictionary<ResourceType, int>();
            if (pot == Pot.Distill)
            {
                loads[ResourceType.PureWater] = 1;
                loads[ResourceType.Bowl] = 1;
                loads[ResourceType.Salt] = 1;
            }
            else loads[Filled(pot, ResourceType.BoiledWater)] = 1;
            return loads;
        }

        // 꺼내기 전에 자리를 보지만, 멀티에서 방장 답을 기다리는 사이 가방이 찰 수 있다. 그때는 사라지지 않게 불 옆에 떨어뜨린다.
        void PutInBag(ResourceType type, int amount)
        {
            int left = amount - Store.Add(type, amount);
            if (left <= 0) return;
            for (int i = 0; i < left; i++) GroundDrops.TryDrop(type, fire.Position + Vector3.up, Random.insideUnitSphere + Vector3.up * 2f);
            Notify("가방이 가득 찼어요");
        }

        // E: 꼬챙이 일이 있으면 그것을, 없으면 장작 1개를 넣는다.
        public void Interact()
        {
            if (CookAction() != null)
            {
                Use();
                return;
            }
            if (Store == null || fire.WoodSpace <= 0 || !Store.TrySpend(new[] { new ResourceCost(ResourceType.Wood, 1) }, null)) return;
            fire.AddWood(1);
            Notify(Title + "에 장작을 넣었어요");
        }

        // Takes off a finished piece if there is one, otherwise puts a raw piece on the spit.
        public void Use()
        {
            // 다 구운 고기가 먼저, 다음은 다 끓은 물. 날고기가 있으면 꼬챙이에 올리고, 없으면 물을 올린다.
            bool meatReady = false;
            foreach (var p in spit) if (Ready(p)) meatReady = true;
            bool raw = Count(Item.Meat) + Count(Item.SmallMeat) > 0 && FreeSlot() >= 0;
            if (!meatReady && (PotReady || !raw) && UsePot()) return;
            for (int i = 0; i < spit.Length; i++)
            {
                var p = spit[i];
                if (!Ready(p)) continue;
                // 자리가 없으면 꼬챙이에 그대로 두고 알리기만 한다(12-23 사용자).
                if (Store != null && Store.SpaceFor(TypeOf(Cooked(p))) < 1)
                {
                    Notify("가방이 가득 찼어요");
                    return;
                }
                if (Net != null)
                {
                    Net.RequestTakeMeat(this, i);
                    return;
                }
                var item = Cooked(p);
                Add(item, 1);
                Notify("+" + Names[(int)item] + " 1");
                RemovePiece(i);
                return;
            }
            PutOnSpit(Count(Item.Meat) > 0 ? Item.Meat : Item.SmallMeat);
        }

        // 날고기·날생선(from) 한 점을 꼬챙이 빈자리에 올린다. 올렸으면 true.
        bool PutOnSpit(Item from)
        {
            int slot = FreeSlot();
            if (slot < 0 || !fire.Burning) return false;
            if (Count(from) == 0) return false;
            Take(from);
            if (Net != null)
            {
                Net.RequestPut(this, from);
                return true;
            }
            PlacePiece(slot, from, 0);
            return true;
        }

        // 다 구운(또는 탄) 것이 무엇이 되는지.
        static Item Cooked(Piece p)
        {
            bool burnt = p.heat >= CookTime(p) + BurnSeconds;
            return burnt ? Item.Burnt : p.fish ? Item.RoastFish : p.small ? Item.SmallRoast : Item.Roast;
        }

        // from: 날고기(Meat)·작은 고기(SmallMeat)·날생선(Fish).
        void PlacePiece(int slot, Item from, float heat)
        {
            spit[slot] = MakePiece(from, slot, heat);
        }

        // look: 종류별 날고기면 그 모양과 색으로 보인다.
        Piece MakePiece(Item from, int place, float heat, ResourceType? look = null)
        {
            if (look.HasValue && IsWater(look.Value)) return MakeVessel(look.Value, place, heat);
            bool small = from == Item.SmallMeat, fish = from == Item.Fish;
            // 고기는 날것과 구운 것 모델이 둘 다 있을 때만 모델로 단다. 하나라도 없으면 예전 고기 덩어리 모양.
            if (fish || look.HasValue && OwnModel(look.Value) && OwnModel(RawMeats.Roasted(look.Value)))
            {
                var model = MakeWholeModel(place, heat, look ?? ResourceType.Fish);
                if (model != null) return model;
            }
            var mesh = Object.Instantiate(fish ? fishMesh : small ? smallMeatMesh : meatMesh);
            var piece = new Piece { mesh = mesh, colors = mesh.colors, small = small, fish = fish,
                raw = look.HasValue && RawMeatColors.TryGet(look.Value, out var tint) ? tint : fish ? FishSchool.Scales : Raw, heat = heat };
            piece.body = Part(fish ? "Fish" : small ? "Small meat" : "Meat", mesh, body, paint);
            Skewer(piece, place);
            return piece;
        }

        // 꼬치를 place 칸 자리에 꽂고 고기를 꿴다. 고기는 +z가 꼬치 끝을 본다.
        void Skewer(Piece piece, int place)
        {
            var side = Side(place);
            float tilt = SkewerTilt * Mathf.Deg2Rad;
            var along = Vector3.up * Mathf.Sin(tilt) - side * Mathf.Cos(tilt);
            var foot = side * SkewerFoot;
            piece.skewer = new GameObject("Skewer").transform;
            piece.skewer.SetParent(body, false);
            piece.skewer.localPosition = foot;
            piece.skewer.localRotation = Quaternion.FromToRotation(Vector3.up, along);
            if (WorldPropModels.Create("campfire_skewer", piece.skewer) == null) Part("Stick", StickMesh(), piece.skewer, paint);
            piece.body.localPosition = foot + along * SkewerMeat;
            piece.along = Quaternion.LookRotation(along);
            piece.body.localRotation = piece.along;
        }

        // 불에서 place 칸 쪽을 보는 방향.
        static Vector3 Side(int place) => Quaternion.Euler(0, 45 + place * 90, 0) * Vector3.forward;

        // 꼬치 모델이 없을 때 쓰는 막대.
        Mesh StickMesh()
        {
            if (stickMesh != null) return stickMesh;
            var s = new TreeCritters.Sculpt();
            s.Cone(new Vector3(0, -.05f, 0), new Vector3(0, SkewerLength, 0), .011f, new Color(.62f, .52f, .38f), 5);
            return stickMesh = Keep(s.Build("Stick"));
        }

        static bool IsWater(ResourceType type) => WaterVessels.Water(type) == ResourceType.PondWater;

        // 끓이는 물: 그 물이 담긴 그릇 모델. 없으면 예전 물그릇 모양.
        Piece MakeVessel(ResourceType type, int place, float heat)
        {
            var vessel = ItemModelShape.Resting(type, "Water", body, VesselSize)
                ?? Part("Water", potBody.GetComponent<MeshFilter>().sharedMesh, body, paint);
            vessel.localPosition = Side(place) * VesselAway + Vector3.up * VesselHeight;
            return new Piece { body = vessel, heat = heat, vessel = true };
        }

        // 원래 고기 모델을 빌려 쓰지 않고 자기 모델이 있는지.
        static bool OwnModel(ResourceType type)
        {
            var original = RawMeats.Original(type);
            var model = original != type ? ItemModels.Prefab(type) : null;
            return model != null && model != ItemModels.Prefab(original);
        }

        // 인벤토리의 날것·구운 것 모델을 꼬챙이에 꽂는다. 모델이 없으면 null(코드 모양을 씀).
        Piece MakeWholeModel(int place, float heat, ResourceType type)
        {
            bool fish = RawMeats.IsFish(type);
            var cooked = RawMeats.Roasted(type);
            var holder = new GameObject(type.ToString()).transform;
            holder.SetParent(body, false);
            var raw = fish ? ItemModelShape.Fish(type, "Raw", holder, .75f) : ItemModelShape.Whole(type, "Raw", holder);
            var roast = fish ? ItemModelShape.Fish(cooked, "Roast", holder, .75f) : ItemModelShape.Whole(cooked, "Roast", holder);
            if (raw == null || roast == null)
            {
                Object.Destroy(holder.gameObject);
                return null;
            }
            // 고기 모델은 x가 길다. 긴 쪽으로 꿰이게 꼬치 방향(+z)으로 돌린다. 생선은 이미 머리가 +z.
            if (!fish) raw.localRotation = roast.localRotation = Quaternion.Euler(0, 90, 0);
            // 익고 탈 때 이 꼬챙이 것만 색이 바뀌게 머티리얼을 복사해 둔다.
            var rawMaterials = OwnMaterials(raw, out var rawColors);
            var roastMaterials = OwnMaterials(roast, out var roastColors);
            var piece = new Piece
            {
                body = holder, fish = fish, small = ItemOf(type) == Item.SmallMeat, heat = heat, raw = FishSchool.Scales,
                rawModel = raw, roastModel = roast,
                rawMaterials = rawMaterials, rawColors = rawColors, roastMaterials = roastMaterials, roastColors = roastColors,
            };
            Skewer(piece, place);
            return piece;
        }

        static Material[] OwnMaterials(Transform model, out Color[] colors)
        {
            var materials = new System.Collections.Generic.List<Material>();
            foreach (var renderer in model.GetComponentsInChildren<Renderer>()) materials.AddRange(renderer.materials);
            colors = new Color[materials.Count];
            for (int i = 0; i < colors.Length; i++) colors[i] = BaseColor(materials[i]);
            return materials.ToArray();
        }

        static Color BaseColor(Material m) => m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.color;

        static void SetBaseColor(Material m, Color c)
        {
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            else m.color = c;
        }

        // 모델로 단 것: 익는 동안 점점 갈색으로, 다 익으면 구운 모델로, 다 익은 뒤 더 두면 검게 탄다.
        static void ShowFishModel(Piece p, float cook, float burnSeconds)
        {
            bool roasted = p.heat >= cook;
            if (p.rawModel.gameObject.activeSelf == roasted) p.rawModel.gameObject.SetActive(!roasted);
            if (p.roastModel.gameObject.activeSelf != roasted) p.roastModel.gameObject.SetActive(roasted);
            if (!roasted)
            {
                var tint = Color.Lerp(Color.white, Browned, p.heat / cook);
                for (int i = 0; i < p.rawMaterials.Length; i++) SetBaseColor(p.rawMaterials[i], p.rawColors[i] * tint);
                return;
            }
            float burn = Mathf.Clamp01((p.heat - cook) / burnSeconds);
            for (int i = 0; i < p.roastMaterials.Length; i++)
                SetBaseColor(p.roastMaterials[i], Color.Lerp(p.roastColors[i], Black, burn));
        }

        void RemovePiece(int slot)
        {
            Discard(spit[slot]);
            spit[slot] = null;
        }

        static void Discard(Piece p)
        {
            if (p == null) return;
            Object.Destroy(p.body.gameObject);
            if (p.skewer) Object.Destroy(p.skewer.gameObject);
            if (p.mesh) Object.Destroy(p.mesh);
            if (p.rawMaterials != null)
                foreach (var m in p.rawMaterials) Object.Destroy(m);
            if (p.roastMaterials != null)
                foreach (var m in p.roastMaterials) Object.Destroy(m);
        }

        // 칸에 든 것을 꼬챙이에 매단다. 칸 내용은 멀티에서도 모두 같으므로 다른 사람이 넣은 것도 보인다.
        void ShowStation()
        {
            for (int i = 0; i < shown.Length; i++)
            {
                var slot = Station.GetSlot(i);
                if (shown[i] != null && (slot.Empty || slot.Type != shownType[i]))
                {
                    Discard(shown[i]);
                    shown[i] = null;
                }
                if (slot.Empty) continue;
                if (shown[i] == null)
                {
                    var from = ItemOf(slot.Type);
                    shown[i] = MakePiece(from, i, slot.Elapsed, slot.Type);
                    shownType[i] = slot.Type;
                    if (!shown[i].vessel) shown[i].body.localScale = Vector3.one * (from == Item.Fish || shown[i].rawModel != null ? StationFishScale : StationMeatScale);
                }
                shown[i].heat = slot.Elapsed;
                ShowPiece(shown[i], slot.Recipe.BurnSeconds);
            }
        }


        // 익은 정도에 맞춰 색을 바꾸고 꼬챙이를 돌린다.
        void ShowPiece(Piece p, float burnSeconds)
        {
            if (p.vessel) return;
            float cook = CookTime(p);
            if (p.mesh == null) ShowFishModel(p, cook, burnSeconds);
            else
            {
                var color = p.heat < cook ? Color.Lerp(p.raw, Done, p.heat / cook) : Color.Lerp(Done, Black, (p.heat - cook) / burnSeconds);
                for (int i = 0; i < p.colors.Length; i++) p.colors[i] = color;
                p.mesh.colors = p.colors;
            }
            // 꼬치를 축으로 천천히 돈다.
            p.body.localRotation = p.along * Quaternion.Euler(0, 0, clock * 25);
        }

        // ---- 로컬 멀티(LocalCampSync). 방장만 Host…를 부르고, 모두가 방장이 보낸 상태를 Apply…로 받는다.

        public const int SpitSlots = 3;

        /// <summary>꼬치 칸: 0 비었음, 1 고기, 2 작은 고기, 3 생선.</summary>
        public byte SpitKind(int slot) => spit[slot] == null ? (byte)0 : spit[slot].fish ? (byte)3 : spit[slot].small ? (byte)2 : (byte)1;
        public float SpitHeat(int slot) => spit[slot] != null ? spit[slot].heat : 0;
        /// <summary>그릇: 0 없음, 1 끓이기, 2 증류, 3 코코넛 껍데기로 끓이기, 4 물통으로 끓이기.</summary>
        public byte PotKind => (byte)pot;

        /// <summary>그릇(<see cref="PotKind"/>)을 올릴 때 쓰는 물. 모르는 번호면 false.</summary>
        public static bool TryPotInput(byte kind, out ResourceCost input)
        {
            input = (Pot)kind == Pot.Distill ? new ResourceCost(ResourceType.SeaWater, 2)
                : new ResourceCost(Filled((Pot)kind, ResourceType.PondWater), 1);
            return kind > (byte)Pot.None && kind <= (byte)Pot.BoilBottle;
        }
        public float PotHeat => potHeat;

        /// <summary>방장: 꼬치에 날고기를 올린다. 자리가 없거나 불이 약하면 false(재료는 부탁한 사람에게 돌려줌).</summary>
        public bool HostPut(Item from)
        {
            int slot = FreeSlot();
            if (slot < 0 || !fire.Burning) return false;
            PlacePiece(slot, from, 0);
            return true;
        }

        /// <summary>방장: 꼬치 slot의 다 구운 고기를 뺀다. 덜 익었거나 이미 누가 가져갔으면 false.</summary>
        public bool HostTakeMeat(int slot, out ResourceType got)
        {
            got = ResourceType.RoastMeat;
            if (slot < 0 || slot >= spit.Length || !Ready(spit[slot])) return false;
            var p = spit[slot];
            got = TypeOf(Cooked(p));
            RemovePiece(slot);
            return true;
        }

        /// <summary>방장: 그릇을 올린다. 이미 있거나 불이 약하면 false.</summary>
        public bool HostStartPot(byte kind)
        {
            if (pot != Pot.None || !fire.Burning) return false;
            StartPot((Pot)kind);
            return true;
        }

        /// <summary>방장: 다 된 그릇을 내린다. 무엇이었는지(<see cref="PotKind"/>) 돌려준다. 아직이면 0.</summary>
        public byte HostTakePot()
        {
            if (!PotReady) return 0;
            byte kind = (byte)pot;
            pot = Pot.None;
            potBody.gameObject.SetActive(false);
            return kind;
        }

        /// <summary>모두: 방장이 보낸 꼬치 칸 상태로 맞춘다.</summary>
        public void ApplySpit(int slot, byte kind, float heat)
        {
            if (slot < 0 || slot >= spit.Length) return;
            var p = spit[slot];
            if (kind == 0)
            {
                RemovePiece(slot);
                return;
            }
            Item from = kind == 3 ? Item.Fish : kind == 2 ? Item.SmallMeat : Item.Meat;
            if (p == null || SpitKind(slot) != kind)
            {
                RemovePiece(slot);
                PlacePiece(slot, from, heat);
            }
            else p.heat = heat;
        }

        /// <summary>모두: 방장이 보낸 그릇 상태로 맞춘다.</summary>
        public void ApplyPot(byte kind, float heat)
        {
            var want = (Pot)kind;
            if (want == Pot.None)
            {
                pot = Pot.None;
                potBody.gameObject.SetActive(false);
                return;
            }
            if (pot != want) StartPot(want);
            potHeat = heat;
        }

        /// <summary>방장이 허락해 꺼낸 고기·그릇 결과를 내 가방에 넣는다.</summary>
        public void GiveMeat(ResourceType type)
        {
            if (Store == null) return;
            PutInBag(type, 1);
            Notify("+" + ResourceTypeNames.Korean(type) + " 1");
        }

        public void GivePot(byte kind)
        {
            if (Store == null) return;
            if ((Pot)kind != Pot.Distill)
            {
                PutInBag(Filled((Pot)kind, ResourceType.BoiledWater), 1);
                Notify("+끓인 물 1");
            }
            else
            {
                PutInBag(ResourceType.PureWater, 1);
                PutInBag(ResourceType.Bowl, 1);
                PutInBag(ResourceType.Salt, 1);
                Notify("+정제수 1, 소금 1, 빈 그릇 1");
            }
        }

        /// <summary>방장이 올리지 못한 재료를 돌려받는다.</summary>
        public void Refund(ResourceType type, int amount)
        {
            if (Store != null) PutInBag(type, amount);
            else if (type == ResourceType.Meat) counts[(int)Item.Meat] += amount;
            else if (type == ResourceType.SmallMeat) counts[(int)Item.SmallMeat] += amount;
            Notify("모닥불에 올리지 못했어요");
        }

        // 비바람을 막는 지붕·벽을 보기 시작하는 높이(m).
        internal const float RoofFrom = .6f, WallFrom = 1.3f;

        // 이번 프레임에 연료가 다 떨어졌으면 true(알림용).
        public bool Tick(float dt)
        {
            clock += dt;
            // 가방이 없는 씬(HuntingTest)은 장작을 넣을 수 없으니 연료가 줄지 않는다.
            if (Store == null) fire.SetFuel(MaxFuel);
            weather.Tick(dt, root.position, RoofFrom, WallFrom, root);
            if (fire.Battered != weather.Battered)
            {
                fire.Battered = weather.Battered;
                Station.PausedText = fire.Battered ? StormText : WoodText;
            }
            if (!fire.Battered) StormDoused = false;
            bool wentOut = fire.Battered ? fire.Batter(dt) : fire.Tick(dt * weather.BurnRate);
            fire.Position = root.position;
            float strength = fire.Strength;
            flames.gameObject.SetActive(strength > 0);
            glow.enabled = strength > 0;
            // Flames and light flicker together, and shrink as the fuel runs low.
            float flicker = .82f + .12f * Mathf.Sin(clock * 11) + .08f * Mathf.Sin(clock * 23.7f + 1.3f);
            flames.localScale = new Vector3(1 + .08f * Mathf.Sin(clock * 9.1f), flicker * 1.1f, 1 + .08f * Mathf.Cos(clock * 7.3f)) * Mathf.Lerp(.25f, 1, strength);
            flames.localRotation = Quaternion.Euler(0, clock * 40, 0);
            glow.intensity = 1.6f * flicker * strength;
            glow.range = Mathf.Max(2, fire.Radius);
            if (pot != Pot.None && fire.Burning) potHeat += dt;
            foreach (var p in spit)
            {
                if (p == null) continue;
                if (fire.Burning) p.heat += dt;
                ShowPiece(p, BurnSeconds);
            }
            ShowStation();
            mealView.Show(Station.Meals, clock, MealSpot);
            return wentOut;
        }

        // ---- On screen

        // The counts in the top left corner, and a short line about what was just gained.
        public void Draw(float unit)
        {
            if (style == null) style = new GUIStyle { font = ProjectCE.Shared.UI.GameUi.BoldFont };
            style.fontSize = Mathf.RoundToInt(17 * unit);
            float y = 12 * unit;
            for (int i = 0; i < counts.Length; i++)
            {
                // 가방이 있으면 가방 창·퀵슬롯이 보여 준다.
                if (Store != null || counts[i] == 0) continue;
                Line(new Rect(14 * unit, y, 400 * unit, 24 * unit), Names[i] + " " + counts[i], unit);
                y += 24 * unit;
            }
        }

        void Line(Rect rect, string text, float shadow)
        {
            style.normal.textColor = new Color(0, 0, 0, .7f);
            GUI.Label(new Rect(rect.x + shadow, rect.y + shadow, rect.width, rect.height), text, style);
            style.normal.textColor = Color.white;
            GUI.Label(rect, text, style);
        }

        /// <summary>
        /// 보이지도 쓰이지도 않게 치운다(12-10 사용자: 시작 구역에는 비행기·기장만). 알림·남은 수 표시는 그대로 이 모닥불이 맡는다.
        /// </summary>
        public void Retire()
        {
            Retired = true;
            fire.Unregister();
            root.gameObject.SetActive(false);
        }

        /// <summary>
        /// 이 모닥불을 섬에서 없앤다(멀티에서 방장이 거절한 모닥불, IslandField.RemoveCampfire).
        /// 모닥불 칸(ProcessStation)도 같은 오브젝트라 함께 사라진다.
        /// </summary>
        public void Remove()
        {
            Retired = true;
            Dispose();
            if (root == null) return;
            // 지우는 것은 프레임 끝이라, 그 전에 다른 쪽이 아직 있는 모닥불로 찾지 않게 먼저 끈다.
            root.gameObject.SetActive(false);
            Object.Destroy(root.gameObject);
        }

        /// <summary>도끼로 회수할 수 있게 한다(세트로 피운 모닥불).</summary>
        internal void MakeReclaimable(IslandField field) => pit.gameObject.AddComponent<PlacedCampfire>().Setup(field, this);

        /// <summary>올려 둔 것을 모두 비우고 돌려준다. 다 된 것은 나온 것으로, 아직이면 넣은 것 그대로.</summary>
        internal System.Collections.Generic.List<ResourceCost> TakeContents()
        {
            var all = Station.TakeAll();
            for (int i = 0; i < spit.Length; i++)
            {
                var p = spit[i];
                if (p == null) continue;
                bool done = Ready(p);
                all.Add(new ResourceCost(p.fish ? done ? ResourceType.RoastFish : ResourceType.Fish
                    : p.small ? done ? ResourceType.SmallRoastMeat : ResourceType.SmallMeat
                    : done ? ResourceType.RoastMeat : ResourceType.Meat, 1));
                Discard(p);
                spit[i] = null;
            }
            if (pot == Pot.None) return all;
            if (PotReady)
                foreach (var load in PotLoads()) all.Add(new ResourceCost(load.Key, load.Value));
            else if (pot == Pot.Distill) all.Add(new ResourceCost(ResourceType.SeaWater, 2));
            else all.Add(new ResourceCost(Filled(pot, ResourceType.PondWater), 1));
            pot = Pot.None;
            potBody.gameObject.SetActive(false);
            return all;
        }

        static void DisposePieces(Piece[] pieces)
        {
            foreach (var p in pieces)
            {
                if (p == null) continue;
                if (p.mesh) Object.Destroy(p.mesh);
                if (p.rawMaterials != null)
                    foreach (var m in p.rawMaterials) Object.Destroy(m);
                if (p.roastMaterials != null)
                    foreach (var m in p.roastMaterials) Object.Destroy(m);
            }
        }

        public void Dispose()
        {
            fire.Unregister();
            DisposePieces(spit);
            DisposePieces(shown);
            foreach (var mesh in meshes) if (mesh) Object.Destroy(mesh);
            mealView.Dispose();
            if (flameMaterial) Object.Destroy(flameMaterial);
        }
    }
}
