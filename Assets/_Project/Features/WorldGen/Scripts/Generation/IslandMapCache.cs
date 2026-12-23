using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 대기실에서 미리 계산한 섬 한 개(<see cref="IslandPrebuilt"/>: 섬 데이터·검증·지형 배열)를 들고 있다가 섬 씬의 <see cref="IslandWorld.Build"/>에 넘긴다.
    ///
    /// - 씬이 바뀌어도 남아야 해서 static이다. 마지막 seed 한 개만 들고 있는다(지형 배열까지 80MB쯤이라 여러 개 쌓지 않는다).
    /// - 계산은 두 단계다: 섬 데이터 → 검증·지형 배열. 대기실 미니맵(<see cref="IslandMapPreviewPainter"/>)은 첫 단계만 기다려 바로 그린다.
    /// - 설정·프로필 에셋이 다르면 같은 seed라도 다른 섬이 나오므로, 에셋까지 같을 때만 꺼내 준다.
    /// - 메인 스레드에서만 부른다. 계산만 다른 스레드에서 한다.
    /// </summary>
    internal static class IslandMapCache
    {
        private static ulong _seed;
        private static IslandSeedSettings _settings;
        private static IslandBiomeProfile _profile;
        private static Task<IslandMap> _mapTask;
        private static Task<IslandPrebuilt> _task;
        // 섬 데이터를 읽는 다른 작업(미니맵 그림). 섬을 만들면서 데이터를 고치기 전에 끝나기를 기다린다.
        private static readonly List<Task> _readers = new List<Task>();
        // 진행률 어림용: 계산을 시작한 시각과 섬 데이터 단계가 끝난 것을 처음 본 시각(초).
        private static float _startedAt;
        private static float _mapDoneAt = -1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay() => Forget();

        /// <summary>
        /// seed의 섬 계산을 시작한다. 같은 것을 이미 계산 중이거나 끝냈으면 그것을 쓴다.
        /// 돌려주는 것은 첫 단계(섬 데이터)다. 미니맵처럼 섬 데이터만 필요한 쪽이 기다린다.
        /// </summary>
        public static Task<IslandMap> Start(ulong seed, IslandSeedSettings settings, IslandBiomeProfile profile)
        {
            if (settings == null || profile == null) return null;
            if (_task != null && !_task.IsFaulted && Matches(seed, settings, profile)) return _mapTask;

            // 에셋은 메인 스레드에서만 읽는다. 다른 스레드에는 값 복사본만 넘긴다.
            var shape = settings.CreateParams();
            var rules = profile.CreateRules();
            int alphaResolution = settings.AlphamapResolution;
            int detailResolution = settings.DetailResolution;
            bool paintAlphas = profile.Layers != null && profile.Layers.Length > 0;
            _seed = seed;
            _settings = settings;
            _profile = profile;
            _readers.Clear();
            _startedAt = Time.realtimeSinceStartup;
            _mapDoneAt = -1f;
            _mapTask = Task.Run(() =>
            {
                var clock = Stopwatch.StartNew();
                var map = IslandMapGenerator.Generate(seed, shape, rules);
                Debug.Log($"[IslandMapCache] 시드 {seed} 섬 데이터 미리 계산 {clock.ElapsedMilliseconds}ms (체크섬 {map.Checksum:X8})");
                return map;
            });
            _task = _mapTask.ContinueWith(t =>
            {
                var clock = Stopwatch.StartNew();
                var prebuilt = IslandPrebuilt.Compute(t.Result, alphaResolution, paintAlphas, detailResolution);
                Debug.Log($"[IslandMapCache] 시드 {seed} 검증·지형 배열 미리 계산 {clock.ElapsedMilliseconds}ms");
                return prebuilt;
            }, TaskScheduler.Default);
            return _mapTask;
        }

        /// <summary>
        /// 이 seed의 계산 진행률(0~1). 계산하고 있지 않거나 실패했으면 1.
        /// 계산 속은 들여다볼 수 없어서, 끝난 단계(섬 데이터 60%, 지형 배열 100%) 사이는 지난 시간으로 어림해 채운다. 1은 정말 끝났을 때만 나온다.
        /// </summary>
        public static float Progress(ulong seed)
        {
            if (_task == null || _seed != seed || _task.IsCompleted) return 1f;
            float now = Time.realtimeSinceStartup;
            if (!_mapTask.IsCompleted) return .6f * Ease(now - _startedAt);
            if (_mapDoneAt < 0f) _mapDoneAt = now;
            return .6f + .39f * Ease(now - _mapDoneAt);
        }

        // 처음에는 빨리, 뒤로 갈수록 천천히 1에 다가간다(8초에 63%).
        private static float Ease(float seconds) => 1f - Mathf.Exp(-seconds / 8f);

        /// <summary>
        /// <see cref="Start"/>로 받은 섬 데이터를 다른 스레드에서 읽는 작업을 알린다. 꺼내 가기 전에 그 작업이 끝나기를 기다린다.
        /// 그 사이 다른 seed로 바뀌었으면 무시한다.
        /// </summary>
        public static void AddReader(Task<IslandMap> source, Task reader)
        {
            if (reader == null || source == null || !ReferenceEquals(source, _mapTask)) return;
            _readers.RemoveAll(r => r.IsCompleted);
            _readers.Add(reader);
        }

        /// <summary>
        /// 미리 계산한 섬이 있으면 꺼낸다(한 번만). 아직 계산 중이면 끝날 때까지 기다린다.
        /// 없거나 계산이 실패했으면 false → 부르는 쪽이 직접 계산한다.
        /// </summary>
        public static bool TryTake(ulong seed, IslandSeedSettings settings, IslandBiomeProfile profile, out IslandPrebuilt prebuilt)
        {
            prebuilt = null;
            var task = Take(seed, settings, profile);
            if (task == null) return false;
            // Task.Run은 메인 스레드로 돌아오지 않으므로 여기서 기다려도 서로 막히지 않는다.
            prebuilt = Result(seed, task);
            return prebuilt != null;
        }

        /// <summary>
        /// 미리 계산한 섬을 기다리지 않고 꺼낸다(한 번만). 미니맵 그림이 끝나야 끝나는 작업을 돌려준다. 없으면 null.
        /// 섬을 여러 프레임에 나눠 만들 때 쓴다: 끝날 때까지 화면을 그리며 기다린 뒤 <see cref="Result"/>로 받는다.
        /// </summary>
        public static Task<IslandPrebuilt> Take(ulong seed, IslandSeedSettings settings, IslandBiomeProfile profile)
        {
            if (_task == null) return null;
            if (!Matches(seed, settings, profile))
            {
                // seed는 같은데 에셋이 다르면 미리 계산한 것을 못 쓴다. 씬마다 다른 설정을 연결했는지 확인할 수 있게 남긴다.
                if (_seed == seed)
                    Debug.LogWarning($"[IslandMapCache] 시드 {seed}를 미리 계산했지만 설정·프로필 에셋이 달라 다시 계산합니다. (미리 계산: {_settings?.name}/{_profile?.name}, 섬: {settings?.name}/{profile?.name})");
                return null;
            }

            var task = _task;
            var readers = _readers.ToArray();
            // 섬을 만들면서 데이터(바위 목록 등)를 고치므로 같은 것을 다시 내주지 않는다.
            Forget();
            if (readers.Length == 0) return task;
            // 미니맵 그림이 아직 이 데이터를 읽는 중이면 끝날 때까지 기다린다(그림이 실패해도 섬은 만든다).
            return task.ContinueWith(t =>
            {
                foreach (var r in readers)
                {
                    try { r.Wait(); }
                    catch (Exception) { }
                }
                return t.Result;
            }, TaskScheduler.Default);
        }

        /// <summary>꺼낸 작업의 결과. 실패했으면 경고를 남기고 null(부르는 쪽이 직접 계산한다). 끝나지 않았으면 끝날 때까지 기다린다.</summary>
        public static IslandPrebuilt Result(ulong seed, Task<IslandPrebuilt> task)
        {
            try
            {
                return task.Result;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[IslandMapCache] 시드 {seed} 미리 계산이 실패해 다시 계산합니다: {(e as AggregateException)?.InnerException?.Message ?? e.Message}");
                return null;
            }
        }

        private static bool Matches(ulong seed, IslandSeedSettings settings, IslandBiomeProfile profile) =>
            _seed == seed && ReferenceEquals(_settings, settings) && ReferenceEquals(_profile, profile);

        private static void Forget()
        {
            _seed = 0;
            _settings = null;
            _profile = null;
            _mapTask = null;
            _task = null;
            _readers.Clear();
        }
    }
}
