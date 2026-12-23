using UnityEngine;

namespace ProjectCE.Features.Dock
{
    /// <summary>
    /// 내 캐릭터 발 둘레에서 목적지(출발 안내판) 쪽을 가리키는 반투명 화살표. 내 화면에만 있고 부딪히지 않는다.
    /// 켜고 끄는 때는 DockCrew가 정한다.
    /// </summary>
    public sealed class DockGuideArrow : MonoBehaviour
    {
        // 몸 가운데에서 화살표까지, 발에서 띄우는 높이(m). 낮으면 문턱과 비탈에 파묻힌다.
        private const float Radius = 1.1f, Lift = .15f;
        // 가리키는 쪽으로 살짝 오가는 폭(m)과 빠르기.
        private const float Sway = .12f, SwaySpeed = 3.5f;
        private const float FadeSpeed = 4f, TurnRate = 10f, Alpha = .55f;

        private static readonly Color Tint = new Color(1f, .8f, .3f);

        private Transform _body, _target;
        private DockSite _site;
        private Mesh _mesh;
        private Material _material;
        private MeshRenderer _renderer;
        private float _shown;

        /// <summary>보일지. 바뀌면 부드럽게 나타나고 사라진다.</summary>
        public bool Visible { get; set; }

        public static DockGuideArrow Create(Transform parent, Transform body, Transform target, DockSite site)
        {
            var go = new GameObject("GuideArrow");
            go.transform.SetParent(parent, false);
            var arrow = go.AddComponent<DockGuideArrow>();
            arrow._body = body;
            arrow._target = target;
            arrow._site = site;
            return arrow;
        }

        private void Awake()
        {
            // 빌드에 늘 들어가는 셰이더라 재질 에셋 없이 써도 분홍색이 되지 않는다. 앞뒤가 다 보이고 반투명하다.
            _material = new Material(Shader.Find("Sprites/Default"));
            _mesh = BuildMesh();
            gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _renderer = gameObject.AddComponent<MeshRenderer>();
            _renderer.sharedMaterial = _material;
            _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.enabled = false;
        }

        private void OnDestroy()
        {
            Destroy(_mesh);
            Destroy(_material);
        }

        // 캐릭터가 움직인 뒤에 따라간다.
        private void LateUpdate()
        {
            bool visible = Visible && _body != null && _target != null && _body.gameObject.activeInHierarchy;
            bool wasHidden = _shown <= 0f;
            _shown = Mathf.MoveTowards(_shown, visible ? 1f : 0f, FadeSpeed * Time.deltaTime);
            _renderer.enabled = _shown > 0f;
            if (_shown <= 0f || _body == null || _target == null) return;

            var way = _target.position - _body.position;
            way.y = 0f;
            if (way.sqrMagnitude > .01f)
            {
                var facing = Quaternion.LookRotation(way);
                transform.rotation = wasHidden ? facing : Quaternion.Slerp(transform.rotation, facing, 1f - Mathf.Exp(-TurnRate * Time.deltaTime));
            }

            var at = _body.position + transform.forward * (Radius + Mathf.Sin(Time.time * SwaySpeed) * Sway);
            at.y = _body.position.y + Lift;
            // 헤엄칠 때는 발이 물속이라 물 위에 띄운다.
            if (_site != null) at.y = Mathf.Max(at.y, _site.SeaLevel + Lift);
            transform.position = at;
            _material.color = new Color(Tint.r, Tint.g, Tint.b, Alpha * _shown);
        }

        // 바닥에 누운 납작한 화살표(길이 0.8m, +Z가 앞).
        private static Mesh BuildMesh()
        {
            var mesh = new Mesh { name = "GuideArrow" };
            mesh.vertices = new[]
            {
                new Vector3(-.1f, 0f, -.4f), new Vector3(-.1f, 0f, .02f), new Vector3(.1f, 0f, .02f), new Vector3(.1f, 0f, -.4f),
                new Vector3(-.28f, 0f, .02f), new Vector3(0f, 0f, .4f), new Vector3(.28f, 0f, .02f),
            };
            // 이 셰이더는 꼭짓점 색을 곱하므로, 꼬리는 옅고 촉은 진하게 한다.
            var tail = new Color(1f, 1f, 1f, .25f);
            mesh.colors = new[] { tail, Color.white, Color.white, tail, Color.white, Color.white, Color.white };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3, 4, 5, 6 };
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
