using System;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace ProjectCE.Features.Hunting
{
    // All clips share the FBX skeleton. Input 0 is the idle clip and runs on the clock.
    // Inputs 1 and 2 are gaits that share one movement phase (0..1), so they stay in step while blending.
    // Any further clip is a one-shot action that Act lays over the rest.
    public sealed class FieldMotion : IDisposable
    {
        readonly PlayableGraph graph;
        readonly Animator animator;
        readonly AnimationMixerPlayable mixer;
        readonly AnimationClipPlayable[] clips;
        readonly double[] durations;
        int action;
        float actionTime, actionWeight;

        public FieldMotion(GameObject model, string resource, string idle, params string[] others)
        {
            var loaded = Resources.LoadAll<AnimationClip>("Hunting/Models/" + resource);
            AnimationClip Find(string name)
            {
                var clip = Array.Find(loaded, c =>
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
            clips[0].SetTime(clock % durations[0]);
            float rest = 1 - actionWeight;
            mixer.SetInputWeight(0, Mathf.Clamp01(1 - first - second) * rest);
            float phase = Mathf.Repeat(stepPhase, 1);
            for (int i = 1; i < clips.Length; i++)
            {
                bool acting = i > 2 && i == action && actionWeight > 0;
                clips[i].SetTime((acting ? actionTime : phase) * durations[i]);
                mixer.SetInputWeight(i, i == 1 ? first * rest : i == 2 ? second * rest : acting ? actionWeight : 0);
            }
            graph.Evaluate(0);
        }

        // Leaves the skeleton as it is and stops driving it, so physics can take over.
        public void Stop()
        {
            graph.Stop();
            animator.enabled = false;
        }

        public void Dispose() { if (graph.IsValid()) graph.Destroy(); }
    }
}
