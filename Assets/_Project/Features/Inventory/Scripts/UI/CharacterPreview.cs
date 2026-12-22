using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 가방 창 왼쪽에 보이는 내 캐릭터. 창을 여는 순간의 모습을 복사해 섬 아래 먼 곳에 세워 두고,
    /// 그것만 보는 카메라로 RenderTexture에 그립니다. 드래그하면 돌려 볼 수 있습니다.
    /// 살아 있는 플레이어 모델을 직접 찍지 않는 까닭: 주변 지형·풀이 같이 찍히고, 레이어를 바꾸면 사냥 쪽 레이 판정이 달라지기 때문입니다.
    /// 모델은 사냥 기능(IslandField)이 플레이어 오브젝트 밑에 넣으므로, 기능을 직접 참조하지 않고 자식의 렌더러로 찾습니다.
    /// </summary>
    public sealed class CharacterPreview
    {
        // 미리보기 전용 레이어(이름 없는 빈 번호). 복사본과 미리보기 카메라만 쓴다.
        private const int Layer = 31;
        // 섬 카메라의 시야(먼 거리) 밖. 여기 세운 복사본은 게임 화면에 보이지 않는다.
        private static readonly Vector3 StagePosition = new Vector3(0, -5000, 0);
        // 뗏목 시안의 노을빛 모래색(12-22). 위에 GameUi.Vignette로 가장자리를 어둡게 덮는다.
        private static readonly Color Background = new Color(.6f, .42f, .25f, 1);

        private readonly Transform _owner;
        private GameObject _rig, _stage;
        private Camera _camera;
        private RenderTexture _texture;
        private Transform _copy;
        private Vector3 _focus;
        private float _yaw;

        public CharacterPreview(Transform owner) => _owner = owner;

        public Texture Texture => _texture;
        public bool Ready => _copy != null;

        /// <summary>지금 모습을 복사해 보여 줍니다. 캐릭터 모델이 없으면 false.</summary>
        public bool Show(int width, int height)
        {
            Hide();
            var model = FindModel();
            if (model == null) return false;
            EnsureStage();
            EnsureTexture(Mathf.Max(16, width), Mathf.Max(16, height));

            // 플레이어 기준 자리 그대로 복사해, 무대에서도 발이 무대 원점에 오게 한다.
            _copy = Object.Instantiate(model.gameObject, _stage.transform, false).transform;
            _copy.localPosition = model.localPosition;
            _copy.localRotation = model.localRotation;
            Strip(_copy.gameObject);

            // 살아 있는 모델의 크기로 카메라 거리를 정한다(복사본의 스킨 메시 경계는 한 번 그리기 전까지 정확하지 않다).
            var bounds = WorldBounds(model);
            var offset = Quaternion.Inverse(_owner.rotation) * (bounds.center - _owner.position);
            float height3d = Mathf.Max(.5f, bounds.size.y);
            _focus = StagePosition + offset;
            _yaw = 0;
            Place(height3d);
            _camera.enabled = true;
            return true;
        }

        public void Hide()
        {
            if (_copy != null) Object.Destroy(_copy.gameObject);
            _copy = null;
            if (_camera != null) _camera.enabled = false;
        }

        /// <summary>좌우로 끈 만큼 돌린다(도).</summary>
        public void Rotate(float degrees)
        {
            if (_stage == null) return;
            _yaw += degrees;
            _stage.transform.localRotation = Quaternion.Euler(0, _yaw, 0);
        }

        public void Dispose()
        {
            Hide();
            if (_rig != null) Object.Destroy(_rig);
            if (_texture != null)
            {
                _texture.Release();
                Object.Destroy(_texture);
            }
        }

        // 플레이어 밑에서 캐릭터 모델(스킨 메시가 든 자식)을 찾는다. 손에 든 도구가 뼈에 붙어 있으면 같이 복사된다.
        private Transform FindModel()
        {
            if (_owner == null) return null;
            Renderer found = _owner.GetComponentInChildren<SkinnedMeshRenderer>();
            if (found == null) return null;
            var t = found.transform;
            while (t.parent != null && t.parent != _owner) t = t.parent;
            return t.parent == _owner ? t : null;
        }

        // 무대(_stage)는 복사본을 들고 드래그에 따라 돈다. 카메라와 조명(_rig)은 돌지 않는다.
        private void EnsureStage()
        {
            if (_stage != null) return;
            _rig = new GameObject("InventoryCharacterPreview");
            _rig.transform.position = StagePosition;
            _rig.hideFlags = HideFlags.DontSave;
            _stage = new GameObject("Turntable");
            _stage.transform.SetParent(_rig.transform, false);

            var cameraObject = new GameObject("PreviewCamera");
            cameraObject.transform.SetParent(_rig.transform, false);
            _camera = cameraObject.AddComponent<Camera>();
            _camera.cullingMask = 1 << Layer;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = Background;
            _camera.fieldOfView = 28;
            _camera.nearClipPlane = .05f;
            _camera.farClipPlane = 20;
            _camera.depth = -50;
            _camera.enabled = false;

            // 낮·밤과 상관없이 잘 보이게 무대에 조명을 따로 둔다(주변 수천 m 안에 다른 물체가 없어 다른 것을 비추지 않는다).
            AddLight(new Vector3(.8f, 2.2f, 1.6f), 2.5f);
            AddLight(new Vector3(-1.4f, 1.4f, -1.2f), 1f);
        }

        private void AddLight(Vector3 local, float intensity)
        {
            var go = new GameObject("PreviewLight");
            go.transform.SetParent(_rig.transform, false);
            go.transform.localPosition = local;
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = 8;
            light.intensity = intensity;
            light.color = new Color(1f, .96f, .9f);
            light.shadows = LightShadows.None;
            light.cullingMask = 1 << Layer;
        }

        private void EnsureTexture(int width, int height)
        {
            if (_texture != null && _texture.width == width && _texture.height == height) return;
            if (_texture != null)
            {
                _texture.Release();
                Object.Destroy(_texture);
            }
            _texture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { name = "InventoryCharacterPreview", antiAliasing = 2 };
            _camera.targetTexture = _texture;
        }

        // 앞(모델의 +Z)에서 몸 전체가 들어오게 카메라를 둔다.
        private void Place(float bodyHeight)
        {
            _stage.transform.localRotation = Quaternion.identity;
            float distance = bodyHeight * .62f / Mathf.Tan(_camera.fieldOfView * .5f * Mathf.Deg2Rad);
            _camera.transform.position = _focus + new Vector3(0, bodyHeight * .06f, distance);
            _camera.transform.LookAt(_focus);
        }

        // 복사본이 게임에 영향을 주지 않게: 레이어를 바꾸고, 충돌체·물리·스크립트·애니메이터를 끈다.
        private static void Strip(GameObject root)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
            foreach (var c in root.GetComponentsInChildren<Collider>(true)) Object.Destroy(c);
            foreach (var b in root.GetComponentsInChildren<Rigidbody>(true)) Object.Destroy(b);
            foreach (var a in root.GetComponentsInChildren<Animator>(true)) a.enabled = false;
            foreach (var m in root.GetComponentsInChildren<MonoBehaviour>(true)) m.enabled = false;
            foreach (var l in root.GetComponentsInChildren<Light>(true)) l.enabled = false;
            foreach (var p in root.GetComponentsInChildren<ParticleSystem>(true)) p.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            foreach (var r in root.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            foreach (var s in root.GetComponentsInChildren<SkinnedMeshRenderer>(true)) s.updateWhenOffscreen = true;
        }

        private static Bounds WorldBounds(Transform model)
        {
            var renderers = model.GetComponentsInChildren<SkinnedMeshRenderer>();
            var bounds = renderers[0].bounds;
            foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            return bounds;
        }
    }
}
