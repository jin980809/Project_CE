using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 도끼·곡괭이로 찍을 때와 쓰러진 나무가 땅에 닿을 때 튀는 작은 조각(12-15).
    /// 찍은 것의 재질(나무껍질·바위)을 입힌 작은 상자를 몇 개 던지고 1초 안에 없앤다.
    /// 파티클 셰이더는 빌드에서 빠져 분홍색으로 보일 수 있어서, 이미 쓰고 있는 모델 재질을 그대로 쓴다.
    /// </summary>
    internal sealed class StrikeChips : MonoBehaviour
    {
        private const float Life = .9f, ShrinkFrom = .55f;
        private static Mesh _cube;

        private Transform[] _chips;
        private Vector3[] _velocity;
        private Vector3[] _spin;
        private Vector3[] _size;
        private float _age;

        /// <summary>at에서 away 쪽(과 위)으로 count개를 튀긴다. size는 조각 한 변(m).</summary>
        public static void Burst(Vector3 at, Vector3 away, Material material, int count, float size)
        {
            if (material == null || count <= 0) return;
            if (_cube == null)
            {
                // 기본 상자 메시를 한 번만 빌려 온다(충돌체는 필요 없어 오브젝트째 지운다).
                var probe = GameObject.CreatePrimitive(PrimitiveType.Cube);
                _cube = probe.GetComponent<MeshFilter>().sharedMesh;
                Destroy(probe);
            }
            var go = new GameObject("StrikeChips");
            go.transform.position = at;
            go.AddComponent<StrikeChips>().Spawn(away, material, count, size);
        }

        private void Spawn(Vector3 away, Material material, int count, float size)
        {
            away.y = 0f;
            away = away.sqrMagnitude > 1e-4f ? away.normalized : Vector3.zero;
            _chips = new Transform[count];
            _velocity = new Vector3[count];
            _spin = new Vector3[count];
            _size = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                var chip = new GameObject("Chip");
                chip.transform.SetParent(transform, false);
                chip.transform.localRotation = Random.rotation;
                _size[i] = new Vector3(Random.Range(.6f, 1.4f), Random.Range(.3f, .7f), Random.Range(.6f, 1.2f)) * size;
                chip.transform.localScale = _size[i];
                chip.AddComponent<MeshFilter>().sharedMesh = _cube;
                var meshRenderer = chip.AddComponent<MeshRenderer>();
                meshRenderer.sharedMaterial = material;
                meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _chips[i] = chip.transform;
                _velocity[i] = away * Random.Range(1f, 2.5f) + Random.insideUnitSphere * 1.2f + Vector3.up * Random.Range(1.5f, 3f);
                _spin[i] = Random.insideUnitSphere * 720f;
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _age += dt;
            if (_age >= Life)
            {
                Destroy(gameObject);
                return;
            }
            float shrink = _age <= ShrinkFrom ? 1f : 1f - (_age - ShrinkFrom) / (Life - ShrinkFrom);
            for (int i = 0; i < _chips.Length; i++)
            {
                _velocity[i] += Physics.gravity * dt;
                var chip = _chips[i];
                chip.position += _velocity[i] * dt;
                chip.rotation = Quaternion.Euler(_spin[i] * dt) * chip.rotation;
                chip.localScale = _size[i] * shrink;
            }
        }
    }
}
