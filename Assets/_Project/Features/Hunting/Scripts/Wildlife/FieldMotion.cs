using System;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace ProjectCE.Features.Hunting
{
    // All clips share the FBX skeleton. Input 0 is the idle clip and runs on the clock.
    // Inputs 1..gaits (two by default) are gaits that share one movement phase (0..1), so they stay in step while blending.
    // Any further clip is a one-shot action that Act lays over the rest.
    public sealed class FieldMotion : IDisposable
    {
        readonly PlayableGraph graph;
        readonly Animator animator;
        readonly AnimationMixerPlayable mixer;
        readonly AnimationClipPlayable[] clips;
        readonly double[] durations;
        readonly int gaits = 2;
        readonly float[] gaitWeights;
        int action;
        float actionTime, actionWeight;

        // 늑대처럼 걸음 클립이 둘보다 많을 때(걷기·속보·질주). 걸음 가중치는 Pose(clock, phase, weights)로 준다.
        public FieldMotion(GameObject model, string resource, int gaits, string idle, params string[] others)
            : this(model, resource, idle, others)
        {
            this.gaits = Mathf.Clamp(gaits, 0, others.Length);
        }

        public FieldMotion(GameObject model, string resource, string idle, params string[] others)
        {
            gaitWeights = new float[others.Length + 1];
            var loaded = Resources.LoadAll<AnimationClip>("Hunting/Models/" + resource);
            AnimationClip Find(string name)
            {
                // 이름이 딱 맞는 클립을 먼저 찾는다. 끝만 맞추면 우두머리 늑대의 "IDLE"이 "COMBAT_IDLE"에 걸린다(12-17).
                var clip = Array.Find(loaded, c => !c.name.StartsWith("__") &&
                    (c.name.Equals(name, StringComparison.OrdinalIgnoreCase) || c.name.EndsWith("|" + name, StringComparison.OrdinalIgnoreCase)));
                if (!clip)
                    clip = Array.Find(loaded, c =>
                        !c.name.StartsWith("__") && c.name.EndsWith(name, StringComparison.OrdinalIgnoreCase));
                if (!clip) throw new InvalidOperationException("Missing " + resource + " clip: " + name);
                return clip;
            }

            var sources = new AnimationClip[others.Length + 1];
            sources[0] = Find(idle);
            for (int i = 0; i < others.Length; i++) sources[i + 1] = Find(others[i]);

            animator = model.GetComponentInChildren<Animator>();
            if (!animator) animator = model.AddComponent<Animator>();
            animator.applyRootMotion = false;
            graph = PlayableGraph.Create(resource);
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            mixer = AnimationMixerPlayable.Create(graph, sources.Length);
            clips = new AnimationClipPlayable[sources.Length];
            durations = new double[sources.Length];
            for (int i = 0; i < sources.Length; i++)
            {
                clips[i] = AnimationClipPlayable.Create(graph, sources[i]);
                durations[i] = System.Math.Max(.01, sources[i].length);
                graph.Connect(clips[i], 0, mixer, i);
            }
            AnimationPlayableOutput.Create(graph, "Pose", animator).SetSourcePlayable(mixer);
            graph.Play();
        }

        // Sets the action shown by the next Pose: its clip index, normalized time and weight over everything else.
        public void Act(int clip, float time, float weight)
        {
            action = clip;
            actionTime = Mathf.Clamp01(time);
            actionWeight = Mathf.Clamp01(weight);
        }

        // first and second are the weights of the first and second gait clip; idle takes the remainder.
        public void Pose(float clock, float stepPhase, float first, float second = 0)
        {
            Array.Clear(gaitWeights, 0, gaitWeights.Length);
            if (gaitWeights.Length > 1) gaitWeights[1] = first;
            if (gaitWeights.Length > 2) gaitWeights[2] = second;
            Evaluate(clock, stepPhase);
        }

        // weights[k]는 k번째 걸음 클립(입력 k+1)의 가중치. 나머지는 idle이 채운다.
        public void Pose(float clock, float stepPhase, params float[] weights)
        {
            Array.Clear(gaitWeights, 0, gaitWeights.Length);
            for (int k = 0; k < weights.Length && k + 1 < gaitWeights.Length; k++) gaitWeights[k + 1] = weights[k];
            Evaluate(clock, stepPhase);
        }

        void Evaluate(float clock, float stepPhase)
        {
            clips[0].SetTime(clock % durations[0]);
            float rest = 1 - actionWeight, moving = 0;
            for (int i = 1; i <= gaits && i < clips.Length; i++) moving += gaitWeights[i];
            mixer.SetInputWeight(0, Mathf.Clamp01(1 - moving) * rest);
            float phase = Mathf.Repeat(stepPhase, 1);
            for (int i = 1; i < clips.Length; i++)
            {
                bool gait = i <= gaits;
                bool acting = !gait && i == action && actionWeight > 0;
                clips[i].SetTime((acting ? actionTime : phase) * durations[i]);
                mixer.SetInputWeight(i, gait ? gaitWeights[i] * rest : acting ? actionWeight : 0);
            }
            graph.Evaluate(0);
        }

        // 입력 input 클립의 길이(초).
        public float Seconds(int input) => (float)durations[input];

        // Leaves the skeleton as it is and stops driving it, so physics can take over.
        public void Stop()
        {
            graph.Stop();
            animator.enabled = false;
        }

        public void Dispose() { if (graph.IsValid()) graph.Destroy(); }
    }
}
