using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace ProjectCE.Features.Player
{
    /// <summary>
    /// 모델 테스트 씬 전용: 화면 왼쪽 목록에서 클립을 눌러 바로 재생해 본다.
    /// Animator Controller를 만들지 않고 Playable로 클립 하나만 돌리므로, 클립을 늘려도 설정할 것이 없다.
    /// 루트 모션은 쓰지 않는다(제자리에서 자세만 확인).
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class AnimationPreviewer : MonoBehaviour
    {
        [SerializeField] private AnimationClip[] _clips = new AnimationClip[0];
        [SerializeField] private float _speed = 1f;
        [SerializeField] private bool _holdAtEnd = true;

        private Animator _animator;
        private PlayableGraph _graph;
        private AnimationClipPlayable _playable;
        private int _index = -1;
        private float _yaw;
        private Vector2 _scroll;

        private void Awake()
        {
            _animator = GetComponent<Animator>();
            _animator.applyRootMotion = false;
            _yaw = transform.eulerAngles.y;
        }

        private void Start()
        {
            if (_clips.Length > 0)
            {
                Play(0);
            }
        }

        private void Update()
        {
            if (_index < 0 || !_graph.IsValid())
            {
                return;
            }

            // 반복하지 않는 클립: '끝에서 멈춤'이면 마지막 프레임에 세워 두고(던지기 준비 자세 확인 등),
            // 아니면 계속 돌려 보도록 처음으로 되감는다.
            AnimationClip clip = _clips[_index];
            bool holding = _holdAtEnd && !clip.isLooping;
            if (_playable.GetTime() >= clip.length)
            {
                if (holding)
                {
                    _playable.SetTime(clip.length);
                    _playable.SetSpeed(0);
                    return;
                }

                _playable.SetTime(0);
            }

            _playable.SetSpeed(_speed);
            transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
        }

        private void OnDestroy()
        {
            if (_graph.IsValid())
            {
                _graph.Destroy();
            }
        }

        private void Play(int index)
        {
            if (_clips[index] == null)
            {
                return;
            }

            if (_graph.IsValid())
            {
                _graph.Destroy();
            }

            _index = index;
            _graph = PlayableGraph.Create(name + " Preview");
            _graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            _playable = AnimationClipPlayable.Create(_graph, _clips[index]);
            // 변환한 클립에는 발 IK 목표 커브가 없어서, 발 IK를 켜면 발이 엉뚱한 곳으로 끌려간다.
            _playable.SetApplyFootIK(false);
            AnimationPlayableOutput.Create(_graph, "Preview", _animator).SetSourcePlayable(_playable);
            _graph.Play();
        }

        private void OnGUI()
        {
            GUILayout.BeginArea(new Rect(10, 10, 300, Screen.height - 20), GUI.skin.box);
            GUILayout.Label($"클립 {_clips.Length}개  (재생 중: {(_index >= 0 ? _clips[_index].name : "-")})");
            GUILayout.Label($"속도 {_speed:0.00}x");
            _speed = GUILayout.HorizontalSlider(_speed, 0f, 2f);
            GUILayout.Label($"회전 {_yaw:0}°");
            _yaw = GUILayout.HorizontalSlider(_yaw, 0f, 360f);
            using (new GUILayout.HorizontalScope())
            {
                _holdAtEnd = GUILayout.Toggle(_holdAtEnd, "한 번 재생 후 끝에서 멈춤");
                if (GUILayout.Button("다시", GUILayout.Width(50)) && _index >= 0)
                {
                    Play(_index);
                }
            }

            _scroll = GUILayout.BeginScrollView(_scroll);
            for (int i = 0; i < _clips.Length; i++)
            {
                if (_clips[i] == null)
                {
                    continue;
                }

                GUI.color = i == _index ? Color.yellow : Color.white;
                if (GUILayout.Button(_clips[i].name))
                {
                    Play(i);
                }
            }

            GUI.color = Color.white;
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }
    }
}
