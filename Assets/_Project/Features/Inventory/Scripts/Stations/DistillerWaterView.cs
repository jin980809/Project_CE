using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 정제기의 물(12-31 사용자): 위 항아리의 물이 줄고, 대나무 관 끝에서 방울이 떨어지고, 아래 그릇이 찬다.
    /// 칸 상태(ProcessStation)를 그대로 보여 주기만 해서 멀티에서도 모두 같게 보인다.
    /// 자리 수치는 water_purifier 모델에서 잰 값(키우기 전, m).
    /// </summary>
    public sealed class DistillerWaterView : MonoBehaviour
    {
        // 위 항아리: 가운데, 가득 찼을 때와 다 떨어졌을 때(자갈 아래) 물 높이, 물 반지름.
        private const float JarX = -.16f, JarFull = .69f, JarEmpty = .635f, JarRadius = .145f;
        // 아래 그릇.
        private const float BowlX = .315f, BowlZ = .017f, BowlFull = .128f, BowlEmpty = .088f, BowlTopRadius = .095f, BowlLowRadius = .074f;
        // 방울: 대나무 관 끝 높이, 방울 사이 시간, 떨어지는 시간(초).
        private const float SpoutX = .318f, SpoutY = .255f, DripEvery = .9f, FallSeconds = .22f, DropSize = .016f;
        private const float Thickness = .003f;
        private static readonly Color Sea = new Color(.2f, .47f, .58f), Pond = new Color(.36f, .47f, .3f), Pure = new Color(.45f, .72f, .85f);

        private ProcessStation _station;
        private Transform _jar, _bowl, _drop;
        private Material _jarWater, _pureWater;
        private float _side = 1f, _clock;

        public void Setup(ProcessStation station, Transform model)
        {
            _station = station;
            _side = SideOf(model);
            _jarWater = Water(Sea);
            _pureWater = Water(Pure);
            _jar = Part("Jar water", PrimitiveType.Cylinder, _jarWater);
            _bowl = Part("Bowl water", PrimitiveType.Cylinder, _pureWater);
            _drop = Part("Drop", PrimitiveType.Sphere, _pureWater);
            Show();
        }

        private void OnDestroy()
        {
            if (_jarWater != null) Destroy(_jarWater);
            if (_pureWater != null) Destroy(_pureWater);
        }

        private void Update()
        {
            if (_station == null) return;
            _clock += Time.deltaTime;
            Show();
        }

        private void Show()
        {
            bool working = _station.StillWorking, ready = _station.StillReady;
            float done = ready ? 1f : working ? _station.Progress(ProcessStation.StillWater) : 0f;
            Toggle(_jar, working);
            Toggle(_bowl, done > .01f);
            if (working)
            {
                _jarWater.color = WaterVessels.Water(_station.GetSlot(ProcessStation.StillWater).Type) == ResourceType.PondWater ? Pond : Sea;
                Disc(_jar, new Vector3(JarX * _side, Mathf.Lerp(JarFull, JarEmpty, done), 0f), JarRadius);
            }
            float level = Mathf.Lerp(BowlEmpty, BowlFull, done);
            if (done > .01f) Disc(_bowl, new Vector3(BowlX * _side, level, BowlZ), Mathf.Lerp(BowlLowRadius, BowlTopRadius, done));

            // 관 끝에 맺혀 커지다가 떨어진다.
            Toggle(_drop, working);
            if (!working) return;
            float t = Mathf.Repeat(_clock, DripEvery), hang = DripEvery - FallSeconds;
            float fall = Mathf.Clamp01((t - hang) / FallSeconds);
            _drop.localPosition = new Vector3(SpoutX * _side, Mathf.Lerp(SpoutY, level, fall * fall), BowlZ);
            _drop.localScale = new Vector3(1f, 1f + .5f * fall, 1f) * (DropSize * Mathf.Clamp01(t / hang));
        }

        private static void Disc(Transform disc, Vector3 at, float radius)
        {
            disc.localPosition = at;
            // 기본 원기둥은 지름 1, 높이 2.
            disc.localScale = new Vector3(radius * 2f, Thickness * .5f, radius * 2f);
        }

        private static void Toggle(Transform part, bool on)
        {
            if (part.gameObject.activeSelf != on) part.gameObject.SetActive(on);
        }

        private Transform Part(string name, PrimitiveType shape, Material material)
        {
            var part = RuntimeMaterials.CreatePrimitive(shape);
            part.name = name;
            // 설치 검사와 클릭에 걸리지 않게 바로 없앤다.
            DestroyImmediate(part.GetComponent<Collider>());
            part.transform.SetParent(transform, false);
            var renderer = part.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return part.transform;
        }

        private static Material Water(Color color)
        {
            var material = new Material(RuntimeMaterials.Lit) { name = "Distiller water", color = color };
            material.SetFloat("_Smoothness", .85f);
            return material;
        }

        // 아래 그릇이 있는 쪽(+1 또는 -1). 모델을 가져올 때 좌우가 뒤집힐 수 있어, 더 멀리 튀어나온 쪽(그릇)을 보고 정한다.
        private static float SideOf(Transform model)
        {
            float min = float.MaxValue, max = float.MinValue;
            foreach (var filter in model.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.sharedMesh == null) continue;
                var b = filter.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                    float x = model.InverseTransformPoint(filter.transform.TransformPoint(corner)).x;
                    min = Mathf.Min(min, x);
                    max = Mathf.Max(max, x);
                }
            }
            return min + max < 0f ? -1f : 1f;
        }
    }
}
