using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace ProjectCE.Features.Hunting
{
    // 배낭의 도구를 넣고 꺼내는 오른팔 동작(12-23 요청서 G6). 오른팔만 덮어서 걷고 달리면서도 한다. 순서와 시간은 ToolSwap이 정한다.
    public sealed partial class SurvivorMotion
    {
        const int SwapLayer = 7;
        const string PutClip = "HumanM@SheatheBack01_R", TakeClip = "HumanM@UnsheatheBack01_R";
        // 클립에서 손이 등에 닿는 때(초). 앞뒤를 이 순간에 맞춰 ToolSwap의 시간으로 늘이거나 줄인다.
        const float PutTouch = .31f, TakeTouch = .42f;
        const float SwapIn = .1f, SwapOut = .15f, SwapCross = .08f;

        AnimationMixerPlayable swapMixer;
        AnimationClipPlayable putClip, takeClip;
        ToolSwap swap;
        float swapWeight, swapTaking;

        /// <summary>다음 Tick에 덮을 넣고 꺼내기 동작.</summary>
        public void Swap(ToolSwap tools) => swap = tools;

        void ConnectSwap()
        {
            if (!library.TryGetValue(PutClip, out var put) || !library.TryGetValue(TakeClip, out var take))
            {
                Debug.LogWarning("SurvivorMotion: 등에 넣고 꺼내는 클립이 없어 도구를 동작 없이 바꿉니다.");
                return;
            }
            putClip = LayerClip(put);
            takeClip = LayerClip(take);
            swapMixer = AnimationMixerPlayable.Create(graph, 2);
            graph.Connect(putClip, 0, swapMixer, 0);
            graph.Connect(takeClip, 0, swapMixer, 1);
            graph.Connect(swapMixer, 0, layers, SwapLayer);
            layers.SetLayerMaskFromAvatarMask(SwapLayer, RightArmMask());
            layers.SetInputWeight(SwapLayer, 0);
        }

        void TickSwap(float dt)
        {
            if (!swapMixer.IsValid()) return;
            bool playing = swap != null && swap.Playing;
            if (playing)
            {
                float taking = swap.Taking ? 1 : 0;
                swapTaking = swapWeight <= 0 ? taking : Mathf.MoveTowards(swapTaking, taking, dt / SwapCross);
                swapMixer.SetInputWeight(0, 1 - swapTaking);
                swapMixer.SetInputWeight(1, swapTaking);
                putClip.SetTime(SwapTime(swap.Time, PutTouch, putClip.GetAnimationClip().length));
                takeClip.SetTime(SwapTime(swap.Time, TakeTouch, takeClip.GetAnimationClip().length));
            }
            // 끝나갈 때는 클립이 다 돌기 전에 섞어 빼서 원래 팔 자세로 돌아간다.
            bool ending = playing && swap.Time > ToolSwap.Seconds - SwapOut;
            swapWeight = Mathf.MoveTowards(swapWeight, playing && !ending ? 1 : 0, dt / (playing && !ending ? SwapIn : SwapOut));
            layers.SetInputWeight(SwapLayer, Mathf.SmoothStep(0, 1, swapWeight));
        }

        static float SwapTime(float time, float touch, float length) => time < ToolSwap.TouchAt
            ? Mathf.Lerp(0, touch, time / ToolSwap.TouchAt)
            : Mathf.Lerp(touch, length, (time - ToolSwap.TouchAt) / (ToolSwap.Seconds - ToolSwap.TouchAt));
    }
}
