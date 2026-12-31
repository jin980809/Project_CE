using System;
using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;
using Random = System.Random;

namespace ProjectCE.Features.Farming
{
    /// <summary>밭·작물·먹이통의 표시. 리소스 누락 시 기존 임시 메시를 사용한다.</summary>
    internal static class FarmModels
    {
        /// <summary>작물 모습 단계 수. 마지막 단계가 다 자란 것.</summary>
        public const int Stages = 4;

        public static readonly Vector3 TroughSize = new Vector3(1.3f, .45f, .55f);

        private static readonly Color DrySoil = new Color(.45f, .31f, .19f), WetSoil = new Color(.25f, .16f, .1f);
        private static readonly Color Leaf = new Color(.3f, .55f, .2f), DarkLeaf = new Color(.2f, .42f, .17f), Stem = new Color(.42f, .5f, .22f);
        private static readonly Color Wood = new Color(.5f, .35f, .2f), DarkWood = new Color(.38f, .26f, .15f), Straw = new Color(.78f, .66f, .36f);
        private static readonly Color Orange = new Color(.94f, .46f, .1f), Red = new Color(.84f, .14f, .1f), Unripe = new Color(.55f, .68f, .25f);
        private static readonly Color Tan = new Color(.76f, .6f, .36f), Flower = new Color(.95f, .93f, .85f);

        private static readonly Dictionary<string, (Mesh Mesh, Material[] Materials)> Made = new Dictionary<string, (Mesh, Material[])>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Made.Clear();

        private static GameObject Model(Transform parent, string name)
        {
            var prefab = Resources.Load<GameObject>("CEFarm/Ready/" + name);
            return prefab != null ? UnityEngine.Object.Instantiate(prefab, parent, false) : null;
        }

        private static string EffectOf(FarmOp op) => op switch
        {
            FarmOp.Till or FarmOp.Untill => "TillFX",
            FarmOp.Plant => "PlantFX",
            FarmOp.Water => "WaterFX",
            FarmOp.Harvest => "HarvestFX",
            _ => null
        };

        public static bool HasEffect(FarmOp op) => EffectOf(op) != null;

        internal static void Effect(FarmRequest request)
        {
            string effect = EffectOf(request.Op);
            if (effect == null) return;
            var prefab = Resources.Load<GameObject>("CEFarm/Ready/" + effect);
            var at = request.Op == FarmOp.Till ? FarmField.Snap(request.Position) : request.Position;
            if (prefab != null) UnityEngine.Object.Instantiate(prefab, at + Vector3.up * (request.Op == FarmOp.Water ? .65f : .11f), Quaternion.identity);
        }

        /// <summary>1m 밭 한 칸: 낮은 흙 바닥과 이랑 셋.</summary>
        public static GameObject Plot(Transform parent, bool wet) =>
            Model(parent, wet ? "PlotWet" : "PlotDry") ?? Create(parent, wet ? "plot wet" : "plot", shape =>
        {
            var soil = wet ? WetSoil : DrySoil;
            shape.Box(new Vector3(0, -.06f, 0), new Vector3(.96f, .2f, .96f), soil * .85f);
            for (int i = -1; i <= 1; i++) shape.Box(new Vector3(i * .31f, .05f, 0), new Vector3(.2f, .1f, .9f), soil);
        });

        /// <summary>밭 한 칸에 심은 작물 네 포기.</summary>
        public static GameObject Crop(Transform parent, ResourceType crop, int stage) =>
            Model(parent, $"Bed_{crop}_{stage}") ?? Create(parent, crop + " " + stage, shape =>
        {
            // 단계마다 모양은 같고 크기만 커지도록 늘 같은 씨로 흩는다.
            var random = new Random((int)crop);
            foreach (float x in new[] { -.31f, .31f })
                foreach (float z in new[] { -.24f, .24f })
                    Plant(shape, new Vector3(x, .09f, z), crop, stage, random);
        });

        /// <summary>들에 저절로 난 작물 한 포기.</summary>
        public static GameObject Wild(Transform parent, ResourceType crop) =>
            Model(parent, $"Wild_{crop}_{Stages - 1}") ?? Create(parent, "wild " + crop, shape =>
        {
            var random = new Random((int)crop + 7);
            shape.Ball(new Vector3(0, 0, 0), new Vector3(.4f, .08f, .4f), DrySoil);
            Plant(shape, Vector3.zero, crop, Stages - 1, random, 1.25f);
        });

        public static GameObject Trough(Transform parent) =>
            Model(parent, "Trough") ?? Create(parent, "trough", shape =>
        {
            var s = TroughSize;
            const float t = .06f;
            shape.Box(new Vector3(0, .16f, 0), new Vector3(s.x, t, s.z), DarkWood);
            shape.Box(new Vector3(0, .3f, s.z * .5f - t * .5f), new Vector3(s.x, .3f, t), Wood);
            shape.Box(new Vector3(0, .3f, -s.z * .5f + t * .5f), new Vector3(s.x, .3f, t), Wood);
            shape.Box(new Vector3(s.x * .5f - t * .5f, .3f, 0), new Vector3(t, .3f, s.z), Wood);
            shape.Box(new Vector3(-s.x * .5f + t * .5f, .3f, 0), new Vector3(t, .3f, s.z), Wood);
            foreach (float x in new[] { -.5f, .5f }) shape.Box(new Vector3(x, .08f, 0), new Vector3(.1f, .16f, s.z), DarkWood);
        });

        /// <summary>먹이통에 담긴 먹이(count 1~10).</summary>
        public static GameObject Feed(Transform parent, int count) =>
            Model(parent, $"Feed_{count}") ?? Create(parent, "feed " + count, shape =>
        {
            var random = new Random(3);
            var colors = new[] { Orange, Red, Tan };
            for (int i = 0; i < count; i++)
                shape.Ball(new Vector3(-.5f + i * .11f, .24f + (float)random.NextDouble() * .05f, ((float)random.NextDouble() - .5f) * .26f), Vector3.one * .15f, colors[i % 3]);
        });

        private static void Plant(ShapeMesh shape, Vector3 at, ResourceType crop, int stage, Random random, float scale = 1f)
        {
            float grown = Mathf.Lerp(.25f, 1f, stage / (Stages - 1f)) * scale;
            bool ripe = stage == Stages - 1;
            float Any(float low, float high) => Mathf.Lerp(low, high, (float)random.NextDouble());
            switch (crop)
            {
                case ResourceType.Tomato:
                    shape.Box(at + Vector3.up * .3f * grown, new Vector3(.025f, .6f * grown, .025f), Stem);
                    for (int i = 0; i < 6; i++)
                    {
                        float y = (.14f + i * .085f) * grown, turn = i * 137;
                        var out1 = Quaternion.Euler(0, turn, 0) * Vector3.forward * .1f * grown;
                        shape.Box(at + out1 + Vector3.up * y, new Vector3(.1f, .015f, .19f) * grown, i % 2 == 0 ? Leaf : DarkLeaf, Quaternion.Euler(Any(5, 25), turn, 0));
                    }
                    if (stage < Stages - 2) break;
                    for (int i = 0; i < 3; i++)
                        shape.Ball(at + Quaternion.Euler(0, i * 120 + 40, 0) * Vector3.forward * .09f + Vector3.up * (.2f + i * .12f) * grown, Vector3.one * (ripe ? .1f : .065f) * scale, ripe ? Red : Unripe);
                    break;
                case ResourceType.Potato:
                    for (int i = 0; i < 7; i++)
                    {
                        float turn = i * 137, lean = i == 0 ? 0 : Any(25, 55);
                        shape.Box(at + Quaternion.Euler(lean, turn, 0) * Vector3.up * .13f * grown, new Vector3(.12f, .25f, .02f) * grown, i % 2 == 0 ? DarkLeaf : Leaf, Quaternion.Euler(lean, turn, 0));
                    }
                    if (!ripe) break;
                    shape.Ball(at + Vector3.up * .29f * grown, Vector3.one * .05f, Flower);
                    shape.Ball(at + new Vector3(.12f, .0f, .05f), new Vector3(.13f, .1f, .1f), Tan).Ball(at + new Vector3(-.09f, 0, -.1f), new Vector3(.11f, .09f, .1f), Tan);
                    break;
                default:
                    for (int i = 0; i < 6; i++)
                    {
                        float turn = i * 137, lean = Any(8, 32);
                        shape.Box(at + Quaternion.Euler(lean, turn, 0) * Vector3.up * .16f * grown, new Vector3(.045f, .32f, .012f) * grown, i % 2 == 0 ? Leaf : DarkLeaf, Quaternion.Euler(lean, turn, 0));
                    }
                    if (ripe) shape.Ball(at + Vector3.up * .01f, new Vector3(.09f, .1f, .09f) * scale, Orange);
                    break;
            }
        }

        private static GameObject Create(Transform parent, string key, Action<ShapeMesh> draw)
        {
            if (!Made.TryGetValue(key, out var made) || made.Mesh == null)
            {
                var shape = new ShapeMesh();
                draw(shape);
                made.Mesh = shape.Build(key, out made.Materials);
                Made[key] = made;
            }
            var go = new GameObject(key);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = made.Mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = made.Materials;
            return go;
        }
    }
}
