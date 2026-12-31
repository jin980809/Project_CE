using System;
using ProjectCE.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 모닥불 옆에 놓인 요리들의 모습. 요리 상태(<see cref="MealSpots"/>)를 그대로 보여 주기만 한다.
    /// 자리마다 그 요리를 담은 그릇(WorldProps/Dishes)이 놓이고, 먹은 만큼 줄고, 김이 오른다.
    /// </summary>
    sealed class MealView
    {
        // 멀리서 내려다보는 화면에서도 무슨 요리인지 보이게 실제보다 키운다(12-29 피드백: 너무 작고 안 보임).
        internal const float Scale = 1.75f;
        const float SteamHeight = .12f;
        const int Puffs = 3;
        // 불꽃 재질은 더해 그리므로 어두운 회색이 옅은 김이 된다.
        static readonly Color Steam = new Color(.10f, .10f, .10f);

        sealed class Place
        {
            public string Id;
            public Transform Root;
            public DishModel Model;
            public Transform[] Puffs;
        }

        readonly Transform parent;
        readonly Material glow;
        readonly Place[] places = new Place[MealSpots.Sides];
        Mesh steamMesh;

        public MealView(Transform parent, Material glow)
        {
            this.parent = parent;
            this.glow = glow;
        }

        /// <summary>spot은 자리 번호의 월드 위치.</summary>
        public void Show(MealSpots meals, float clock, Func<int, Vector3> spot)
        {
            for (int side = 0; side < places.Length; side++)
            {
                var meal = meals.At(side);
                if (places[side] != null && places[side].Id != meal?.ArtId)
                {
                    Object.Destroy(places[side].Root.gameObject);
                    places[side] = null;
                }
                if (meal == null) continue;
                places[side] ??= Make(meal.ArtId, side, spot(side));
                places[side].Model.Show(meal.Left / (float)meal.Bowls);
                for (int i = 0; i < places[side].Puffs.Length; i++)
                {
                    float t = Mathf.Repeat(clock * .35f + i / (float)Puffs + side * .13f, 1);
                    var puff = places[side].Puffs[i];
                    puff.localPosition = new Vector3(Mathf.Sin(clock * .9f + i * 2.1f) * .03f, SteamHeight + t * .25f, Mathf.Cos(clock * .7f + i * 1.7f) * .03f);
                    // 피어오르다 사라진다.
                    puff.localScale = Vector3.one * (Mathf.Sin(t * Mathf.PI) * (1 + t));
                }
            }
        }

        // 땅 높이를 재는 일은 새로 놓을 때 한 번만 한다.
        Place Make(string id, int side, Vector3 at)
        {
            var root = new GameObject("Meal").transform;
            root.SetParent(parent, false);
            root.SetPositionAndRotation(at, Quaternion.Euler(0, side * 360f / MealSpots.Sides, 0));
            root.localScale = Vector3.one * Scale;
            var puffs = new Transform[glow != null ? Puffs : 0];
            for (int i = 0; i < puffs.Length; i++)
            {
                if (steamMesh == null)
                {
                    var puff = new TreeCritters.Sculpt();
                    puff.Blob(Vector3.zero, Vector3.one * .03f, Steam, 8, 5);
                    steamMesh = puff.Build("Steam");
                }
                var part = new GameObject("Steam", typeof(MeshFilter), typeof(MeshRenderer));
                part.GetComponent<MeshFilter>().sharedMesh = steamMesh;
                var renderer = part.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = glow;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                puffs[i] = part.transform;
                puffs[i].SetParent(root, false);
            }
            return new Place { Id = id, Root = root, Model = new DishModel(id, root), Puffs = puffs };
        }

        public void Dispose()
        {
            if (steamMesh) Object.Destroy(steamMesh);
        }
    }
}
