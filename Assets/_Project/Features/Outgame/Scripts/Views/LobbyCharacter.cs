using ProjectCE.Core;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace ProjectCE.Features.Outgame
{
    /// <summary>
    /// 대기실에 서 있는 캐릭터 한 명의 동작: 서 있기를 반복하다가, 시키면 몸짓(인사·환호)을 한 번 하고 돌아온다.
    /// 클립 두 개만 섞으면 돼서 Animator Controller 에셋 없이 코드로 연결한다.
    /// </summary>
    public sealed class LobbyCharacter : MonoBehaviour, ITravelWear
    {
        // 서 있기 ↔ 몸짓이 넘어가는 시간(초)
        private const float Blend = .25f;

        private Animator _animator;
        private PlayableGraph _graph;
        private AnimationMixerPlayable _mixer;
        private AnimationClipPlayable _gesture;
        private float _gestureTime;
        private float _gestureLength;
        private GameObject _shoes;

        /// <summary>입고 있는 옷. 모자·셔츠·바지는 모델의 옷(SurvivorOutfit)이 이 값을 보고 스스로 켜고 끈다.</summary>
        public TravelWear WornTravelGear { get; private set; }

        /// <summary>벗을 수 있게 따로 받아 두는 신발. 못 만들었으면 null.</summary>
        public void SetShoes(GameObject shoes) => _shoes = shoes;

        public void Wear(TravelWear wear)
        {
            WornTravelGear = wear;
            if (_shoes != null)
            {
                _shoes.SetActive(wear.Has(TravelWear.Shoes));
            }
        }

        /// <summary>서 있는 동작을 시작한다. offset(초)만큼 앞선 곳부터 틀어 여러 명이 똑같이 움직이지 않게 한다.</summary>
        public void Init(Animator animator, AnimationClip idle, float offset)
        {
            if (animator == null || idle == null || _graph.IsValid())
            {
                return;
            }

            _animator = animator;
            _animator.applyRootMotion = false; // 클립이 자리를 옮기지 못하게
            _graph = PlayableGraph.Create("LobbyCharacter");
            _graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            _mixer = AnimationMixerPlayable.Create(_graph, 2);
            AnimationPlayableOutput.Create(_graph, "Pose", _animator).SetSourcePlayable(_mixer);

            var stand = AnimationClipPlayable.Create(_graph, idle);
            // 인게임(SurvivorMotion)과 같은 자세가 나오게 발 IK를 끈다.
            stand.SetApplyFootIK(false);
            stand.SetApplyPlayableIK(false);
            stand.SetTime(offset);
            _graph.Connect(stand, 0, _mixer, 0);
            _mixer.SetInputWeight(0, 1f);
            _graph.Play();
        }

        /// <summary>몸짓을 한 번 한다. 하는 중이면 새것으로 바꾼다.</summary>
        public void Play(AnimationClip clip)
        {
            if (clip == null || !_graph.IsValid())
            {
                return;
            }

            StopGesture();
            _gesture = AnimationClipPlayable.Create(_graph, clip);
            _gesture.SetApplyFootIK(false);
            _gesture.SetApplyPlayableIK(false);
            _graph.Connect(_gesture, 0, _mixer, 1);
            _gestureTime = 0f;
            _gestureLength = clip.length;
        }

        private void Update()
        {
            if (!_gesture.IsValid())
            {
                return;
            }

            _gestureTime += Time.deltaTime;
            if (_gestureTime >= _gestureLength)
            {
                StopGesture();
                return;
            }

            // 들어갈 때와 나올 때 부드럽게. 나오기는 클립이 끝나기 전에 시작한다.
            var weight = Mathf.Clamp01(Mathf.Min(_gestureTime, _gestureLength - _gestureTime) / Blend);
            weight = Mathf.SmoothStep(0f, 1f, weight);
            _mixer.SetInputWeight(0, 1f - weight);
            _mixer.SetInputWeight(1, weight);
        }

        private void StopGesture()
        {
            if (_gesture.IsValid())
            {
                _graph.Disconnect(_mixer, 1);
                _gesture.Destroy();
            }

            _mixer.SetInputWeight(0, 1f);
            _mixer.SetInputWeight(1, 0f);
        }

        private void OnDestroy()
        {
            if (_graph.IsValid())
            {
                _graph.Destroy();
            }
        }
    }
}
