using System;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace ProjectCE.Features.Hunting
{
    // Animal pack 동물 하나의 동작 재생. 이름으로 클립을 골라 짧게 섞어 넘어간다(Animator Controller 없이).
    // 클립 이름은 PackAnimalImport 표의 이름(IDLE, WALK, RUN, SWIM, DASH, DIE ...).
    // 섬의 시간 흐름과 맞추려고 Tick에서 직접 시간을 넘긴다(일시정지·시간 가속이 그대로 먹힘).
    public sealed class PackMotion : IDisposable
    {
        const float Fade = .2f;

        readonly PlayableGraph graph;
        readonly AnimationMixerPlayable mixer;
        readonly AnimationClipPlayable[] playables;
        readonly AnimationClip[] clips;
        readonly float[] weights;
        int current = -1;

        /// <summary>지금 틀고 있는 클립 이름(없으면 null).</summary>
        public string Current => current >= 0 ? clips[current].name : null;

        /// <summary>반복하지 않는 클립을 끝까지 틀었으면 true.</summary>
        public bool Finished => current >= 0 && !clips[current].isLooping && playables[current].GetTime() >= clips[current].length;

        /// <summary>재생 빠르기 배율(걸음 빠르기에 맞출 때).</summary>
        public float Speed { get; set; } = 1;

        public PackMotion(GameObject model, PackSpecies species)
        {
            var loaded = Resources.LoadAll<AnimationClip>("Hunting/Models/" + PackModels.Folder(species));
            clips = Array.FindAll(loaded, c => !c.name.StartsWith("__"));
            var animator = model.GetComponentInChildren<Animator>();
            if (!animator) animator = model.AddComponent<Animator>();
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.CullCompletely;
            graph = PlayableGraph.Create("Pack " + species);
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            mixer = AnimationMixerPlayable.Create(graph, clips.Length);
            playables = new AnimationClipPlayable[clips.Length];
            weights = new float[clips.Length];
            for (int i = 0; i < clips.Length; i++)
            {
                playables[i] = AnimationClipPlayable.Create(graph, clips[i]);
                graph.Connect(playables[i], 0, mixer, i);
            }
            AnimationPlayableOutput.Create(graph, "Pose", animator).SetSourcePlayable(mixer);
            graph.Play();
        }

        public bool Has(string name) => Find(name) >= 0;

        int Find(string name) => Array.FindIndex(clips, c => string.Equals(c.name, name, StringComparison.OrdinalIgnoreCase));

        /// <summary>name 클립으로 넘어간다. 이미 그 클립이면 restart일 때만 처음부터. 없는 이름이면 그대로 둔다.</summary>
        public void Play(string name, bool restart = false, float startAt = 0)
        {
            int index = Find(name);
            if (index < 0) return;
            if (index == current && !restart) return;
            current = index;
            playables[index].SetTime(startAt * clips[index].length);
            if (Array.TrueForAll(weights, w => w <= 0)) weights[index] = 1;
        }

        public void Tick(float dt)
        {
            if (current < 0) return;
            float step = dt / Fade;
            for (int i = 0; i < weights.Length; i++)
            {
                weights[i] = Mathf.MoveTowards(weights[i], i == current ? 1 : 0, step);
                mixer.SetInputWeight(i, weights[i]);
                if (weights[i] <= 0) continue;
                var time = playables[i].GetTime() + dt * Speed;
                // 반복하지 않는 클립은 끝 자세에 멈춰 있게 한다.
                if (!clips[i].isLooping) time = Math.Min(time, clips[i].length);
                playables[i].SetTime(time);
            }
            graph.Evaluate(0);
        }

        public void Dispose()
        {
            if (graph.IsValid()) graph.Destroy();
        }
    }
}
