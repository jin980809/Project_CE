using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace ProjectCE.Features.Hunting
{
    // 확인용 씬(AnimalPackPreview)에서 모델 하나에 클립 하나를 계속 반복해 보여 준다.
    // 반복하지 않는 클립(죽기·공격)도 끝나면 처음부터 다시 틀어서, 씬을 켜 두기만 하면 모든 동작을 볼 수 있게 한다.
    public sealed class PackClipPreview : MonoBehaviour
    {
        [SerializeField] private AnimationClip _clip;
        [SerializeField] private float _pause = .6f;

        PlayableGraph graph;
        AnimationClipPlayable playable;
        float wait;

        public void Setup(AnimationClip clip) => _clip = clip;

        void OnEnable()
        {
            if (!_clip) return;
            var animator = GetComponentInChildren<Animator>();
            if (!animator) animator = gameObject.AddComponent<Animator>();
            animator.applyRootMotion = false;
            graph = PlayableGraph.Create(name);
            playable = AnimationClipPlayable.Create(graph, _clip);
            AnimationPlayableOutput.Create(graph, "Preview", animator).SetSourcePlayable(playable);
            graph.Play();
        }

        void Update()
        {
            if (!graph.IsValid() || _clip.isLooping) return;
            if (playable.GetTime() < _clip.length) return;
            // 마지막 자세로 잠깐 멈췄다가 처음부터.
            wait += Time.deltaTime;
            if (wait < _pause) return;
            wait = 0;
            playable.SetTime(0);
        }

        void OnDisable()
        {
            if (graph.IsValid()) graph.Destroy();
        }
    }
}
