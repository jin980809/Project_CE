using System;
using ProjectCE.Core;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 박치기 바위 둥지에 앉은 흰 앵무새(CastEmber 27-3, GDD 4-1, 12-17). 둥지의 Bird_Perch에 발을 맞춰 앉아 있다가 가끔 볏을 세우고 울고(CALL),
    /// 둥지가 떨어지면 움츠렸다가 날아가 버린다(STARTLE_FLY). 모습만 있는 새라 사냥·네트워크와 상관없다(둥지가 떨어졌는지는 GimmickStates가 맞춤).
    /// 둥지 낙하 연출 중에는 시간이 멈춰 있을 수 있어 연출 시간(GimmickCutscene.DeltaTime)으로 움직인다.
    /// </summary>
    public sealed class NestBird : MonoBehaviour
    {
        private const string Model = "Hunting/Models/Cockatoo/CE_Cockatoo";
        // 우는 사이(초). 울음은 부리와 볏 동작뿐이다(소리 없음).
        private const float CallMin = 5f, CallMax = 11f;
        // STARTLE_FLY는 1.27초 동안 앞으로 1.55m, 위로 0.94m 오른다(클립에 이동 키가 들어 있음). 끝난 뒤에는 마지막 자세로
        // 앞으로 날아가며 FlySpeed까지 빨라지고 Climb 비율로 오르다가 FlyAwaySeconds 뒤에 사라진다.
        private const float FlySpeed = 7f, FlyAccel = 5f, Climb = .45f, FlyAwaySeconds = 5f;

        private PlayableGraph _graph;
        private AnimationClipPlayable _perch, _call, _fly;
        private AnimationMixerPlayable _mixer;
        private float _clock, _callAt, _callTime = -1f, _flyTime = -1f, _speed;
        private Vector3 _away;

        /// <summary>perch 자리에 바위(rock) 바깥쪽을 보게 새를 앉힌다. 모델이 없거나 플레이 중이 아니면 null.</summary>
        public static NestBird Perch(Transform perch, Vector3 rock)
        {
            if (perch == null || !Application.isPlaying) return null;
            var prefab = Resources.Load<GameObject>(Model);
            if (prefab == null)
            {
                Debug.LogWarning("[NestBird] 흰 앵무새 모델(" + Model + ")이 없어 둥지에 새를 앉히지 않습니다.");
                return null;
            }
            var go = Instantiate(prefab, perch, false);
            go.name = "Nest Bird";
            var t = go.transform;
            t.localPosition = Vector3.zero;
            t.localRotation = Quaternion.identity;
            // 바위 프리팹 배율과 상관없이 원래 크기(부리~꼬리 약 0.49m)로 보이게 한다.
            var parent = perch.lossyScale;
            t.localScale = new Vector3(1f / Mathf.Max(.001f, parent.x), 1f / Mathf.Max(.001f, parent.y), 1f / Mathf.Max(.001f, parent.z));
            var bird = go.AddComponent<NestBird>();
            if (!bird.Build(rock)) return null;
            return bird;
        }

        private bool Build(Vector3 rock)
        {
            var clips = Resources.LoadAll<AnimationClip>(Model);
            AnimationClip Find(string name) => Array.Find(clips, c => !c.name.StartsWith("__") &&
                (c.name.Equals(name, StringComparison.OrdinalIgnoreCase) || c.name.EndsWith("|" + name, StringComparison.OrdinalIgnoreCase)));
            var perch = Find("PERCH");
            var call = Find("CALL");
            var fly = Find("STARTLE_FLY");
            if (perch == null || call == null || fly == null)
            {
                Debug.LogWarning("[NestBird] 흰 앵무새 클립(PERCH·CALL·STARTLE_FLY)이 없습니다.", this);
                Destroy(gameObject);
                return false;
            }
            var animator = GetComponentInChildren<Animator>();
            if (animator == null) animator = gameObject.AddComponent<Animator>();
            animator.applyRootMotion = false;
            _graph = PlayableGraph.Create("NestBird");
            _graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            _mixer = AnimationMixerPlayable.Create(_graph, 3);
            _perch = AnimationClipPlayable.Create(_graph, perch);
            _call = AnimationClipPlayable.Create(_graph, call);
            _fly = AnimationClipPlayable.Create(_graph, fly);
            _graph.Connect(_perch, 0, _mixer, 0);
            _graph.Connect(_call, 0, _mixer, 1);
            _graph.Connect(_fly, 0, _mixer, 2);
            AnimationPlayableOutput.Create(_graph, "Pose", animator).SetSourcePlayable(_mixer);
            _graph.Play();
            FaceOut(rock);
            _clock = UnityEngine.Random.Range(0f, (float)perch.length);
            _callAt = UnityEngine.Random.Range(1f, CallMax);
            Evaluate();
            return true;
        }

        // 새가 바위 바깥쪽(둥지가 뻗은 쪽)을 보게 돌린다. 모델 앞쪽은 꼬리 → 머리 방향으로 잰다(FBX 축 설정과 상관없이).
        private void FaceOut(Vector3 rock)
        {
            Transform head = null, tail = null;
            foreach (var t in GetComponentsInChildren<Transform>())
            {
                if (t.name == "Head") head = t;
                else if (t.name == "Tail") tail = t;
            }
            if (head == null || tail == null) return;
            var ahead = head.position - tail.position;
            ahead.y = 0f;
            var outward = transform.position - rock;
            outward.y = 0f;
            if (ahead.sqrMagnitude < 1e-6f || outward.sqrMagnitude < 1e-6f) return;
            transform.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(ahead, outward, Vector3.up), Vector3.up) * transform.rotation;
        }

        /// <summary>둥지가 떨어졌다: from(바위) 반대쪽으로 날아간다.</summary>
        public void FlyOff(Vector3 from)
        {
            if (_flyTime >= 0f) return;
            transform.SetParent(null, true);
            transform.localScale = Vector3.one;
            _away = transform.position - from;
            _away.y = 0f;
            _away = _away.sqrMagnitude > 1e-4f ? _away.normalized : transform.forward;
            // 날아가는 쪽을 보고 뜬다.
            var forward = transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude > 1e-4f)
                transform.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(forward, _away, Vector3.up), Vector3.up) * transform.rotation;
            _flyTime = 0f;
            _speed = 0f;
        }

        private void Update()
        {
            if (!_graph.IsValid()) return;
            float dt = GimmickCutscene.DeltaTime;
            _clock += dt;
            if (_flyTime >= 0f)
            {
                _flyTime += dt;
                float lift = (float)_fly.GetAnimationClip().length;
                // 이륙 동작이 끝나면 마지막 자세로 앞으로 날아간다(클립 이동과 겹쳐 두 번 움직이지 않게 끝난 뒤에만 옮긴다).
                if (_flyTime > lift)
                {
                    _speed = Mathf.MoveTowards(_speed, FlySpeed, FlyAccel * dt);
                    transform.position += (_away + Vector3.up * Climb).normalized * (_speed * dt);
                }
                if (_flyTime > lift + FlyAwaySeconds)
                {
                    Destroy(gameObject);
                    return;
                }
            }
            else if (_callTime >= 0f)
            {
                _callTime += dt;
                if (_callTime > _call.GetAnimationClip().length) _callTime = -1f;
            }
            else if ((_callAt -= dt) <= 0f)
            {
                _callTime = 0f;
                _callAt = UnityEngine.Random.Range(CallMin, CallMax);
            }
            Evaluate();
        }

        private void Evaluate()
        {
            bool flying = _flyTime >= 0f, calling = !flying && _callTime >= 0f;
            double perchLength = Math.Max(.01, _perch.GetAnimationClip().length);
            _perch.SetTime(_clock % perchLength);
            if (calling) _call.SetTime(_callTime);
            if (flying) _fly.SetTime(Mathf.Min(_flyTime, _fly.GetAnimationClip().length));
            _mixer.SetInputWeight(0, flying || calling ? 0f : 1f);
            _mixer.SetInputWeight(1, calling ? 1f : 0f);
            _mixer.SetInputWeight(2, flying ? 1f : 0f);
            _graph.Evaluate(0f);
        }

        private void OnDestroy()
        {
            if (_graph.IsValid()) _graph.Destroy();
        }
    }
}
