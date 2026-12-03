using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // What butchering gives (meat, hides, feathers), kept as simple counts, and a campfire with a spit
    // where raw meat roasts, turns brown when done and black when left too long.
    public sealed class Camp : System.IDisposable
    {
        public enum Item { Meat, SmallMeat, Hide, Feather, Roast, SmallRoast, Burnt }
        static readonly string[] Names = { "고기", "작은 고기", "가죽", "깃털", "구운 고기", "구운 작은 고기", "탄 고기" };

        // How close the player must stand to use the fire, and how close it may walk to the flames.
        public const float FireReach = 1.8f, FireBlock = .5f;
        // Seconds on the spit until done, for a big and a small piece, and how long after that until it is burnt.
        const float CookSeconds = 14, SmallCookSeconds = 9, BurnSeconds = 12;
        // The spit: height of the bar above the ground, and where the pieces sit along it.
        const float SpitHeight = .42f;
        static readonly float[] SpitPlaces = { -.16f, 0, .16f };
        static readonly Color Raw = new Color(.78f, .27f, .25f), Done = new Color(.55f, .32f, .15f), Black = new Color(.11f, .08f, .07f);
        const float NoticeSeconds = 2.5f;

        sealed class Piece
        {
            public Transform body;
            public Mesh mesh;
            public Color[] colors;
            public bool small;
            public float heat;
        }

        readonly int[] counts = new int[Names.Length];
        readonly Piece[] spit = new Piece[3];
        readonly Transform root, flames;
        readonly Light glow;
        readonly Material paint, flameMaterial;
        readonly Mesh meatMesh, smallMeatMesh;
        readonly System.Collections.Generic.List<Mesh> meshes = new System.Collections.Generic.List<Mesh>();
        float clock, noticeTime;
        string notice;
        GUIStyle style;

        public Vector3 Fire => root.position;

        public Camp(Transform parent, Vector3 at, Vector3 normal, Material paint)
        {
            this.paint = paint;
            root = new GameObject("Campfire").transform;
            root.SetParent(parent, false);
            root.SetPositionAndRotation(at, Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(0, Random.Range(0f, 360f), 0));

            var s = new TreeCritters.Sculpt();
            // A ring of stones round a bed of ash, two crossed logs, and two forked stakes holding the spit bar.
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
            for (int side = -1; side <= 1; side += 2)
            {
                var foot = new Vector3(side * .30f, 0, 0);
                var fork = new Vector3(side * .30f, SpitHeight, 0);
                s.Cone(foot, fork + Vector3.up * .03f, .013f, bark, 4);
                s.Cone(fork, fork + new Vector3(side * .03f, .07f, .04f), .008f, bark, 3);
                s.Cone(fork, fork + new Vector3(side * .03f, .07f, -.04f), .008f, bark, 3);
            }
            s.Cone(new Vector3(-.36f, SpitHeight + .02f, 0), new Vector3(.36f, SpitHeight + .02f, 0), .007f, new Color(.62f, .52f, .38f), 4);
            Part("Fire pit", Keep(s.Build("Campfire")), root, paint);

            // The flames are drawn unlit and added on top, so they glow in shade too.
            var shader = Resources.Load<Shader>("Hunting/CampFlame");
            flameMaterial = shader ? new Material(shader) : null;
            var f = new TreeCritters.Sculpt();
            for (int i = 0; i < 5; i++)
            {
                float a = i * 1.26f, r = i == 0 ? 0 : .07f;
                var foot = new Vector3(Mathf.Cos(a) * r, .04f, Mathf.Sin(a) * r);
                f.Cone(foot, foot + new Vector3(0, i == 0 ? .34f : .22f, 0), i == 0 ? .07f : .05f, i == 0 ? new Color(1, .72f, .25f) : new Color(1, .42f, .12f), 5);
            }
            flames = Part("Flames", Keep(f.Build("Flames")), root, flameMaterial ? flameMaterial : paint);
            if (flameMaterial) flames.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            glow = new GameObject("Fire light").AddComponent<Light>();
            glow.transform.SetParent(root, false);
            glow.transform.localPosition = new Vector3(0, .35f, 0);
            glow.type = LightType.Point;
            glow.color = new Color(1, .62f, .3f);
            glow.range = 5;
            glow.shadows = LightShadows.None;

            var m = new TreeCritters.Sculpt();
            m.Blob(Vector3.zero, new Vector3(.045f, .04f, .06f), Raw, 6, 4);
            m.Blob(new Vector3(0, .005f, .045f), new Vector3(.035f, .03f, .03f), Raw, 5, 3);
            meatMesh = Keep(m.Build("Meat"));
            var sm = new TreeCritters.Sculpt();
            sm.Blob(Vector3.zero, new Vector3(.03f, .027f, .04f), Raw, 6, 4);
            smallMeatMesh = Keep(sm.Build("Small meat"));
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

        // ---- Inventory

        public int Count(Item item) => counts[(int)item];

        public void Add(Item item, int amount) => counts[(int)item] += amount;

        public static string Name(Item item) => Names[(int)item];

        // 가진 것을 모두 잃는다(생존자 사망). 꼬챙이에서 굽고 있는 고기는 모닥불에 그대로 남는다.
        public void Clear() => System.Array.Clear(counts, 0, counts.Length);

        public void Notify(string text)
        {
            notice = text;
            noticeTime = NoticeSeconds;
        }

        // ---- The fire

        public bool Near(Vector3 player)
        {
            var gap = player - root.position; gap.y = 0;
            return gap.sqrMagnitude < FireReach * FireReach;
        }

        // Keeps the player out of the flames.
        public bool Blocks(Vector3 point)
        {
            var gap = point - root.position; gap.y = 0;
            return gap.sqrMagnitude < FireBlock * FireBlock;
        }

        static bool Ready(Piece p) => p != null && p.heat >= (p.small ? SmallCookSeconds : CookSeconds);

        int FreeSlot()
        {
            for (int i = 0; i < spit.Length; i++) if (spit[i] == null) return i;
            return -1;
        }

        // What F does at the fire right now.
        public string FireHint()
        {
            foreach (var p in spit) if (Ready(p)) return "[F] 다 구운 고기 꺼내기";
            bool raw = Count(Item.Meat) + Count(Item.SmallMeat) > 0;
            if (raw && FreeSlot() >= 0) return "[F] 꼬챙이에 고기 올리기";
            if (raw) return "꼬챙이가 가득 찼어요";
            foreach (var p in spit) if (p != null) return "굽는 중이에요";
            return "구울 고기가 없어요";
        }

        // Takes off a finished piece if there is one, otherwise puts a raw piece on the spit.
        public void Use()
        {
            for (int i = 0; i < spit.Length; i++)
            {
                var p = spit[i];
                if (!Ready(p)) continue;
                bool burnt = p.heat >= (p.small ? SmallCookSeconds : CookSeconds) + BurnSeconds;
                var item = burnt ? Item.Burnt : p.small ? Item.SmallRoast : Item.Roast;
                Add(item, 1);
                Notify("+" + Names[(int)item] + " 1");
                Object.Destroy(p.body.gameObject);
                Object.Destroy(p.mesh);
                spit[i] = null;
                return;
            }
            int slot = FreeSlot();
            if (slot < 0) return;
            bool small = Count(Item.Meat) == 0;
            var from = small ? Item.SmallMeat : Item.Meat;
            if (Count(from) == 0) return;
            counts[(int)from]--;
            var mesh = Object.Instantiate(small ? smallMeatMesh : meatMesh);
            var piece = new Piece { mesh = mesh, colors = mesh.colors, small = small };
            piece.body = Part(small ? "Small meat" : "Meat", mesh, root, paint);
            piece.body.localPosition = new Vector3(SpitPlaces[slot], SpitHeight, 0);
            piece.body.localRotation = Quaternion.Euler(0, 90, 0);
            spit[slot] = piece;
        }

        public void Tick(float dt)
        {
            clock += dt;
            noticeTime -= dt;
            // Flames and light flicker together.
            float flicker = .82f + .12f * Mathf.Sin(clock * 11) + .08f * Mathf.Sin(clock * 23.7f + 1.3f);
            flames.localScale = new Vector3(1 + .08f * Mathf.Sin(clock * 9.1f), flicker * 1.1f, 1 + .08f * Mathf.Cos(clock * 7.3f));
            flames.localRotation = Quaternion.Euler(0, clock * 40, 0);
            glow.intensity = 1.6f * flicker;
            foreach (var p in spit)
            {
                if (p == null) continue;
                p.heat += dt;
                float cook = p.small ? SmallCookSeconds : CookSeconds;
                var color = p.heat < cook ? Color.Lerp(Raw, Done, p.heat / cook) : Color.Lerp(Done, Black, (p.heat - cook) / BurnSeconds);
                for (int i = 0; i < p.colors.Length; i++) p.colors[i] = color;
                p.mesh.colors = p.colors;
                // The spit is turned now and then.
                p.body.localRotation = Quaternion.Euler(clock * 25, 90, 0);
            }
        }

        // ---- On screen

        // The counts in the top left corner, and a short line about what was just gained.
        public void Draw(float unit)
        {
            if (style == null) style = new GUIStyle { fontStyle = FontStyle.Bold };
            style.fontSize = Mathf.RoundToInt(17 * unit);
            float y = 12 * unit;
            for (int i = 0; i < counts.Length; i++)
            {
                if (counts[i] == 0) continue;
                Line(new Rect(14 * unit, y, 400 * unit, 24 * unit), Names[i] + " " + counts[i], unit);
                y += 24 * unit;
            }
            if (noticeTime > 0 && notice != null)
            {
                style.fontSize = Mathf.RoundToInt(20 * unit);
                style.alignment = TextAnchor.MiddleCenter;
                Line(new Rect(0, Screen.height * .64f, Screen.width, 30 * unit), notice, unit);
                style.alignment = TextAnchor.UpperLeft;
            }
        }

        void Line(Rect rect, string text, float shadow)
        {
            style.normal.textColor = new Color(0, 0, 0, .7f);
            GUI.Label(new Rect(rect.x + shadow, rect.y + shadow, rect.width, rect.height), text, style);
            style.normal.textColor = Color.white;
            GUI.Label(rect, text, style);
        }

        public void Dispose()
        {
            foreach (var p in spit) if (p != null && p.mesh) Object.Destroy(p.mesh);
            foreach (var mesh in meshes) if (mesh) Object.Destroy(mesh);
            if (flameMaterial) Object.Destroy(flameMaterial);
        }
    }
}
