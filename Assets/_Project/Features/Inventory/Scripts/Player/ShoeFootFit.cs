using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 신발을 신었을 때 몸의 발이 신발 겉면을 뚫고 나오지 않게 한다.
    /// 신발과 몸은 같은 발 뼈를 따라 움직이는데, 발을 굽히거나 디딜 때 몸 쪽 발 메시가 신발 밖으로 나온다.
    /// 몸 메시의 발 부분을 지우려면 플레이어 모델을 "읽기 가능"으로 다시 가져와야 해서(플레이어 모델 설정 변경),
    /// 대신 몸 렌더러만 발목을 기준으로 조금 줄인 대리 뼈를 보게 해 발을 신발 안쪽으로 접어 넣는다.
    /// 실제 뼈와 신발은 그대로라 애니메이션, 손에 든 물건, 신발 모양에는 영향이 없다.
    /// 신발 오브젝트에 붙어, 신발이 켜져 있는 동안만 적용하고 꺼지면 원래 뼈로 돌려놓는다.
    /// </summary>
    // 발 뼈를 움직이는 다른 LateUpdate(발 맞춤 등)가 끝난 뒤에 대리 뼈를 맞춰야 한 프레임 늦지 않는다.
    [DefaultExecutionOrder(1000)]
    internal sealed class ShoeFootFit : MonoBehaviour
    {
        // 발목을 기준으로 발을 줄이는 배율. 작을수록 발이 신발 안쪽으로 더 들어가지만 발목 둘레도 조금 가늘어진다.
        // 발목 고리는 다리 뼈와 섞여 있어서 0.8이면 많아야 1cm쯤 가늘어진다.
        private const float FootScale = .8f;

        private sealed class Swap
        {
            public SkinnedMeshRenderer Skin;
            public Transform[] Original;
            public Transform[] Fitted;
        }

        private struct Proxy
        {
            public Transform Real;
            public Transform Fake;
            public Transform Ankle;
        }

        private readonly List<Swap> _swaps = new List<Swap>();
        private readonly List<Proxy> _proxies = new List<Proxy>();
        private bool _applied;

        internal void Init(Animator animator)
        {
            Transform left = null, right = null;
            if (animator.isHuman)
            {
                left = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
                right = animator.GetBoneTransform(HumanBodyBones.RightFoot);
            }
            if (left == null && right == null) return;

            var made = new Dictionary<Transform, Transform>();
            foreach (var skin in animator.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                // 신발 자신은 실제 뼈를 그대로 따라가야 한다.
                if (skin.transform.IsChildOf(transform)) continue;
                var bones = skin.bones;
                Transform[] fitted = null;
                for (int i = 0; i < bones.Length; i++)
                {
                    var ankle = AnkleOf(bones[i], left, right);
                    if (ankle == null) continue;
                    if (!made.TryGetValue(bones[i], out var fake))
                    {
                        fake = new GameObject(bones[i].name + " (Shoe Fit)").transform;
                        fake.SetParent(transform, false);
                        made.Add(bones[i], fake);
                        _proxies.Add(new Proxy { Real = bones[i], Fake = fake, Ankle = ankle });
                    }
                    fitted ??= (Transform[])bones.Clone();
                    fitted[i] = fake;
                }
                if (fitted != null) _swaps.Add(new Swap { Skin = skin, Original = bones, Fitted = fitted });
            }
            if (isActiveAndEnabled) Apply(true);
        }

        // 발 뼈 자신과 그 아래(발가락)만 대상. IsChildOf는 자기 자신도 참이다.
        private static Transform AnkleOf(Transform bone, Transform left, Transform right)
        {
            if (bone == null) return null;
            if (left != null && bone.IsChildOf(left)) return left;
            if (right != null && bone.IsChildOf(right)) return right;
            return null;
        }

        private void OnEnable() => Apply(true);

        private void OnDisable() => Apply(false);

        private void LateUpdate()
        {
            if (_applied) Refresh();
        }

        private void Apply(bool on)
        {
            if (on == _applied || _swaps.Count == 0) return;
            _applied = on;
            // 켜는 프레임에 대리 뼈가 아직 원점에 있으면 발이 한 프레임 튀므로 먼저 맞춘다.
            if (on) Refresh();
            foreach (var swap in _swaps)
                if (swap.Skin != null) swap.Skin.bones = on ? swap.Fitted : swap.Original;
        }

        // 대리 뼈 = (발목 기준 FootScale배 축소) × 실제 뼈. 발목 아래 모든 점이 발목 쪽으로 같은 비율만큼 당겨진다.
        private void Refresh()
        {
            float parentScale = transform.lossyScale.x;
            if (Mathf.Approximately(parentScale, 0f)) parentScale = 1f;
            foreach (var p in _proxies)
            {
                if (p.Real == null || p.Ankle == null) continue;
                var ankle = p.Ankle.position;
                p.Fake.SetPositionAndRotation(ankle + (p.Real.position - ankle) * FootScale, p.Real.rotation);
                p.Fake.localScale = p.Real.lossyScale * (FootScale / parentScale);
            }
        }
    }
}
