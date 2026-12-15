using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    sealed class LookoutBuilder : IFacilityBuilder, IFacilityBuildTime, IFacilityReach
    {
        const string Model = "forest_lookout";
        /// <summary>모델을 키우는 배율(12-15 사용자: 좀 더 크게). 아래 치수는 모두 모델 원래 크기(m)이고 쓸 때 곱한다.</summary>
        internal const float Scale = 1.35f;
        // 망루 가운데에서 사다리 발까지, 바닥 윗면 높이, 사다리 꼭대기(바닥 앞 끝)까지, 올라서는 자리.
        const float Foot = 1.78f, Deck = 3.02f, Lip = .65f, Stand = .20f, Sink = .03f;
        readonly IslandField field;

        public LookoutBuilder(IslandField field) => this.field = field;
        public string Name => "정찰 망루";
        public float BuildSeconds => 5f;
        public float Reach => 6f;
        public GameObject BuildGhost() => WatercraftGhost.Create(Model, Scale);
        public void SetGhostColor(GameObject ghost, Color color) => WatercraftGhost.ColorGhost(ghost, color);
        public bool CheckSpot(Vector3 at, Quaternion rotation, Transform person, out Vector3 floor, out string reason) =>
            field.CheckLookoutFootprint(at, rotation, out floor, out reason);

        /// <summary>다리가 선 네모의 반 너비, 사다리 발에서 뒷다리까지(뒤가 음수). 회수할 거리를 잴 때 쓴다.</summary>
        internal static float HalfWidth => 1.05f * Scale;
        internal static float BackEdge => -(Foot + .95f) * Scale;

        public void Build(Vector3 position, Quaternion rotation)
        {
            var rise = new Vector2(Foot - Lip, Deck - Sink) * Scale;
            FieldLadder.Build(position + rotation * new Vector3(0f, Sink, Foot) * Scale, rotation,
                rise.magnitude, Mathf.Atan2(rise.x, rise.y) * Mathf.Rad2Deg,
                position + rotation * new Vector3(0f, Deck, Stand) * Scale, true);
        }

        /// <summary>망루 모양과 충돌체를 붙인다. 키우기 전에 저장된 망루는 사다리 길이로 알아보고 그때 크기 그대로 세운다.</summary>
        internal static void Attach(FieldLadder ladder)
        {
            var root = ladder.transform;
            float size = ladder.Length / new Vector2(Foot - Lip, Deck - Sink).magnitude;
            var model = WorldPropModels.Create(Model, root);
            if (model != null)
            {
                model.localPosition = new Vector3(0f, -Sink, -Foot) * size;
                model.localScale *= size;
                SpaceRungs(model, ladder);
            }
            void Solid(Vector3 center, Vector3 extent) => Box(root, (center + Vector3.back * Foot) * size, extent * size);
            Solid(new Vector3(0f, Deck - .095f, 0f), new Vector3(1.66f, .13f, 1.55f));
            Solid(new Vector3(-.72f, 3.25f, 0f), new Vector3(.13f, .66f, 1.45f));
            Solid(new Vector3(.72f, 3.25f, 0f), new Vector3(.13f, .66f, 1.45f));
            Solid(new Vector3(0f, 3.25f, -.65f), new Vector3(1.54f, .66f, .13f));
            // 다리 네 개와, 엇갈린 버팀목이 있는 세 면(사다리 쪽만 트임). 도끼로 겨눌 때도 여기에 맞는다.
            foreach (int x in new[] { -1, 1 })
                foreach (int z in new[] { -1, 1 })
                    Leg(root, new Vector3(x * .98f, 0f, z * .86f - Foot) * size, new Vector3(x * .72f, Deck, z * .67f - Foot) * size, .09f * size);
            Solid(new Vector3(-.85f, 1.85f, 0f), new Vector3(.12f, 1.7f, 1.5f));
            Solid(new Vector3(.85f, 1.85f, 0f), new Vector3(.12f, 1.7f, 1.5f));
            Solid(new Vector3(0f, 1.85f, -.77f), new Vector3(1.6f, 1.7f, .12f));
            ladder.gameObject.AddComponent<PlacedLookout>();
        }

        // 오르는 동작은 가로대를 RungStep 간격으로 짚는다. 모델을 키우면 가로대 사이도 벌어져 손발이 빈 곳을 짚으므로,
        // 맨 아래 가로대(와 그것을 묶은 덩굴) 한 벌을 복제해 꼭대기에서부터 동작의 간격대로 다시 놓는다.
        static void SpaceRungs(Transform model, FieldLadder ladder)
        {
            const int Rungs = 10, FirstRung = 27, TiesPerRung = 6;
            var parts = new Dictionary<string, Transform>();
            foreach (var part in model.GetComponentsInChildren<Transform>()) parts[part.name] = part;
            var template = new List<Transform>();
            var old = new List<Transform>();
            for (int i = 0; i < Rungs; i++)
            {
                if (!parts.TryGetValue("Trimmed forest timber." + (FirstRung + i).ToString("000"), out var rung)) return;
                old.Add(rung);
                if (i == 0) template.Add(rung);
                for (int k = 0; k < TiesPerRung; k++)
                {
                    int number = i * TiesPerRung + k;
                    if (!parts.TryGetValue(number == 0 ? "Vine lashing" : "Vine lashing." + number.ToString("000"), out var tie)) continue;
                    old.Add(tie);
                    if (i == 0) template.Add(tie);
                }
            }
            if (!template[0].TryGetComponent<Renderer>(out var first)) return;
            var from = first.bounds.center;
            for (float s = ladder.Length; s > .12f; s -= FieldLadder.RungStep)
            {
                var shift = ladder.Foot + ladder.Axis * s - from;
                foreach (var part in template)
                {
                    var copy = Object.Instantiate(part.gameObject, part.parent);
                    copy.name = "Rung part";
                    copy.transform.position = part.position + shift;
                }
            }
            foreach (var part in old) part.gameObject.SetActive(false);
        }

        static void Leg(Transform root, Vector3 foot, Vector3 head, float radius)
        {
            var leg = new GameObject("Leg");
            leg.layer = WorldLayers.Obstacle;
            leg.transform.SetParent(root, false);
            leg.transform.localPosition = (foot + head) * .5f;
            leg.transform.localRotation = Quaternion.FromToRotation(Vector3.up, head - foot);
            var capsule = leg.AddComponent<CapsuleCollider>();
            capsule.radius = radius;
            capsule.height = (head - foot).magnitude;
        }

        internal static void Box(Transform root, Vector3 center, Vector3 size)
        {
            root.gameObject.layer = WorldLayers.Obstacle;
            var box = root.gameObject.AddComponent<BoxCollider>();
            box.center = center;
            box.size = size;
        }
    }
}
