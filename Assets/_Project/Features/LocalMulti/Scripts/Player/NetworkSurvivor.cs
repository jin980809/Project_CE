using Mirror;
using ProjectCE.Features.Hunting;
using UnityEngine;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 접속한 사람마다 하나씩 생기는 네트워크 아바타(플레이어 프리팹).
    ///
    /// 왜 생존자(Survivor) 자체를 네트워크 오브젝트로 만들지 않았나:
    /// 생존자는 IslandField·인벤토리·생존 등 여러 기능이 붙은 싱글 구성이라, 지금 바꾸면 다른 담당 기능이 모두 흔들린다.
    /// 1단계에서는 각 PC가 자기 생존자를 싱글처럼 그대로 조작하고, 이 아바타가 그 위치·방향을 따라가서 다른 사람에게 보낸다.
    /// - 내 아바타(isLocalPlayer): 보이지 않음. 매 프레임 내 생존자 위치를 복사 → NetworkTransform(클라이언트 권한)이 보냄
    /// - 남의 아바타: 생존자 모델을 만들고, 움직인 거리로 걷기·달리기 애니메이션을 붙이고, 머리 위에 닉네임을 띄운다.
    /// 채집·건축·동물·낮밤 같은 상태는 아직 맞추지 않는다(다음 단계).
    /// </summary>
    [RequireComponent(typeof(NetworkIdentity))]
    public sealed class NetworkSurvivor : NetworkBehaviour
    {
        [SerializeField] private Font _font;
        [Tooltip("닉네임이 보이는 최대 거리(m).")]
        [SerializeField, Min(1f)] private float _nameDistance = 45f;

        // IslandField의 걷기·달리기 속도와 한 걸음 주기(m). 남의 아바타 다리 박자를 내 화면과 비슷하게 맞추려고 같은 값을 쓴다.
        private const float WalkSpeed = 2.6f, RunSpeed = 5.6f, WalkStride = 1.5f, RunStride = 2.8f;
        private const float NameHeight = 2.15f;

        [SyncVar] private string _nickname = "";
        [SyncVar] private int _slot;

        public string Nickname => _nickname;
        public int Slot => _slot;

        private FieldMotion _motion;
        private Material _skin;
        private Vector3 _lastPosition;
        private float _speed, _gait, _blend, _runBlend;
        private GUIStyle _nameStyle, _shadowStyle;

        public override void OnStartServer()
        {
            if (connectionToClient != null && connectionToClient.authenticationData is LocalPlayerInfo info)
            {
                _nickname = info.Nickname;
                _slot = info.Slot;
            }
            name = "NetworkSurvivor [" + _nickname + "]";
        }

        public override void OnStartClient()
        {
            if (!isLocalPlayer) BuildModel();
            _lastPosition = transform.position;
        }

        public override void OnStartLocalPlayer()
        {
            // 내 아바타는 그리지 않는다. 화면에는 내 생존자가 이미 있다.
            FollowLocalSurvivor();
        }

        private void LateUpdate()
        {
            if (isLocalPlayer)
            {
                FollowLocalSurvivor();
                return;
            }
            Animate(Time.deltaTime);
        }

        private void FollowLocalSurvivor()
        {
            var survivor = LocalIslandBootstrap.LocalSurvivor;
            if (survivor == null) return;
            transform.SetPositionAndRotation(survivor.position, survivor.rotation);
        }

        // ---- 남의 아바타 ----

        private void BuildModel()
        {
            var prefab = Resources.Load<GameObject>("Hunting/Models/Survivor");
            if (prefab == null)
            {
                Debug.LogWarning("[LocalMulti] 생존자 모델(Resources/Hunting/Models/Survivor)을 찾지 못해 다른 사람이 보이지 않습니다.", this);
                return;
            }
            var model = Instantiate(prefab, transform, false);
            model.name = "Model";

            // IslandField가 내 생존자에 입히는 것과 같은 재질.
            var shader = Resources.Load<Shader>("Hunting/Shaders/SurvivorSkin");
            if (shader != null)
            {
                _skin = new Material(shader);
                _skin.SetTexture("_MainTex", Resources.Load<Texture2D>("Hunting/Textures/Survivor_Color"));
                _skin.SetTexture("_BumpMap", Resources.Load<Texture2D>("Hunting/Textures/Survivor_Normal"));
                _skin.SetTexture("_OrmMap", Resources.Load<Texture2D>("Hunting/Textures/Survivor_ORM"));
                foreach (var renderer in model.GetComponentsInChildren<Renderer>()) renderer.sharedMaterial = _skin;
            }

            try
            {
                _motion = new FieldMotion(model, "Survivor", "Idle", "Walk", "Run");
                _motion.Pose(0, 0, 0);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[LocalMulti] 다른 사람 애니메이션을 붙이지 못했습니다: " + e.Message, this);
            }
        }

        // 받은 위치가 움직인 거리로 걷기·달리기를 고른다. (입력은 받지 않으므로 속도만 본다)
        private void Animate(float dt)
        {
            if (_motion == null || dt <= 0f) return;
            var delta = transform.position - _lastPosition;
            _lastPosition = transform.position;
            delta.y = 0f;
            float distance = delta.magnitude;
            // 순간이동(기절 뒤 깨어남 등)은 걸음으로 치지 않는다.
            if (distance > RunSpeed * 3f * Mathf.Max(dt, 0.02f)) distance = 0f;
            _speed = Mathf.Lerp(_speed, distance / dt, 1f - Mathf.Exp(-dt * 10f));

            bool walking = _speed > 0.3f;
            float runTarget = Mathf.InverseLerp(WalkSpeed + 0.4f, RunSpeed - 0.6f, _speed);
            _runBlend = Mathf.MoveTowards(_runBlend, walking ? runTarget : 0f, dt * 6f);
            _blend = Mathf.MoveTowards(_blend, walking ? 1f : 0f, dt * 8f);
            float stride = Mathf.Lerp(WalkStride, RunStride, _runBlend);
            float sign = Vector3.Dot(delta, transform.forward) < -0.1f * distance ? -1f : 1f;
            _gait = Mathf.Repeat(_gait + sign * distance / stride, 1f);
            _motion.Pose(Time.time, _gait, _blend * (1f - _runBlend), _blend * _runBlend);
        }

        private void OnGUI()
        {
            if (isLocalPlayer || string.IsNullOrEmpty(_nickname)) return;
            var cam = Camera.main;
            if (cam == null) return;
            var head = transform.position + Vector3.up * NameHeight;
            if ((cam.transform.position - head).sqrMagnitude > _nameDistance * _nameDistance) return;
            var screen = cam.WorldToScreenPoint(head);
            if (screen.z <= 0f) return;

            float scale = Mathf.Clamp(Screen.height / 720f, .7f, 1.6f);
            if (_nameStyle == null)
            {
                _nameStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                if (_font != null) _nameStyle.font = _font;
                _nameStyle.normal.textColor = Color.white;
                _shadowStyle = new GUIStyle(_nameStyle);
                _shadowStyle.normal.textColor = new Color(0f, 0f, 0f, .75f);
            }
            _nameStyle.fontSize = _shadowStyle.fontSize = Mathf.RoundToInt(15 * scale);
            var rect = new Rect(screen.x - 120f * scale, Screen.height - screen.y - 14f * scale, 240f * scale, 28f * scale);
            GUI.Label(new Rect(rect.x + 1.5f, rect.y + 1.5f, rect.width, rect.height), _nickname, _shadowStyle);
            GUI.Label(rect, _nickname, _nameStyle);
        }

        private void OnDestroy()
        {
            _motion?.Dispose();
            if (_skin != null) Destroy(_skin);
        }
    }
}
