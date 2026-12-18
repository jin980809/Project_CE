using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 대기실에서 미리 계산한 섬 데이터(IslandMap) 한 개를 들고 있다가 섬 씬의 <see cref="IslandWorld.Build"/>에 넘긴다.
    ///
    /// - 씬이 바뀌어도 남아야 해서 static이다. 마지막 seed 한 개만 들고 있는다(섬 데이터가 커서 여러 개 쌓지 않는다).
    /// - 대기실 미니맵(<see cref="IslandMapPreviewPainter"/>)도 같은 계산을 쓰므로 같은 seed를 두 번 계산하지 않는다.
    /// - 설정·프로필 에셋이 다르면 같은 seed라도 다른 섬이 나오므로, 에셋까지 같을 때만 꺼내 준다.
    /// - 메인 스레드에서만 부른다. 계산만 다른 스레드에서 한다.
    /// </summary>
    internal static class IslandMapCache
    {
        private static ulong _seed;
        private static IslandSeedSettings _settings;
        private static IslandBiomeProfile _profile;
        private static Task<IslandMap> _task;
        // 섬 데이터를 읽는 다른 작업(미니맵 그림). 섬을 만들면서 데이터를 고치기 전에 끝나기를 기다린다.
        private static readonly List<Task> _readers = new List<Task>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay() => Forget();

        /// <summary>seed의 섬 데이터 계산을 시작한다. 같은 것을 이미 계산 중이거나 끝냈으면 그것을 돌려준다.</summary>
        public static Task<IslandMap> Start(ulong seed, IslandSeedSettings settings, IslandBiomeProfile profile)
        {
            if (settings == null || profile == null) return null;
            if (_task != null && !_task.IsFaulted && Matches(seed, settings, profile)) return _task;

            // 에셋은 메인 스레드에서만 읽는다. 다른 스레드에는 값 복사본만 넘긴다.
            var shape = settings.CreateParams();
            var rules = profile.CreateRules();
            _seed = seed;
            _settings = settings;
            _profile = profile;
            _readers.Clear();
            _task = Task.Run(() =>
            {
                var clock = Stopwatch.StartNew();
                var map = IslandMapGenerator.Generate(seed, shape, rules);
                Debug.Log($"[IslandMapCache] 시드 {seed} 섬 데이터 미리 계산 {clock.ElapsedMilliseconds}ms (체크섬 {map.Checksum:X8})");
                return map;
            });
            return _task;
        }

        /// <summary>
        /// <see cref="Start"/>로 받은 섬 데이터를 다른 스레드에서 읽는 작업을 알린다. 꺼내 가기 전에 그 작업이 끝나기를 기다린다.
        /// 그 사이 다른 seed로 바뀌었으면 무시한다.
        /// </summary>
        public static void AddReader(Task<IslandMap> source, Task reader)
        {
            if (reader == null || source == null || !ReferenceEquals(source, _task)) return;
            _readers.RemoveAll(r => r.IsCompleted);
            _readers.Add(reader);
        }

        /// <summary>
        /// 미리 계산한 섬 데이터가 있으면 꺼낸다(한 번만). 아직 계산 중이면 끝날 때까지 기다린다.
        /// 없거나 계산이 실패했으면 false → 부르는 쪽이 직접 계산한다.
        /// </summary>
        public static bool TryTake(ulong seed, IslandSeedSettings settings, IslandBiomeProfile profile, out IslandMap map, out long waitedMs)
        {
            map = null;
            waitedMs = 0;
            if (_task == null) return false;
            if (!Matches(seed, settings, profile))
            {
                // seed는 같은데 에셋이 다르면 미리 계산한 것을 못 쓴다. 씬마다 다른 설정을 연결했는지 확인할 수 있게 남긴다.
                if (_seed == seed)
                    Debug.LogWarning($"[IslandMapCache] 시드 {seed}를 미리 계산했지만 설정·프로필 에셋이 달라 다시 계산합니다. (미리 계산: {_settings?.name}/{_profile?.name}, 섬: {settings?.name}/{profile?.name})");
                return false;
            }

            var task = _task;
            var readers = _readers.ToArray();
            // 섬을 만들면서 데이터(바위 목록 등)를 고치므로 같은 것을 다시 내주지 않는다.
            Forget();
            try
            {
                var clock = Stopwatch.StartNew();
                // Task.Run은 메인 스레드로 돌아오지 않으므로 여기서 기다려도 서로 막히지 않는다.
                map = task.Result;
                // 미니맵 그림이 아직 이 데이터를 읽는 중이면 끝날 때까지 기다린다(그림이 실패해도 섬은 만든다).
                foreach (var r in readers)
                {
                    try { r.Wait(); }
                    catch (Exception) { }
                }
                waitedMs = clock.ElapsedMilliseconds;
                return map != null;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[IslandMapCache] 시드 {seed} 미리 계산이 실패해 다시 계산합니다: {(e as AggregateException)?.InnerException?.Message ?? e.Message}");
                map = null;
                return false;
            }
        }

        private static bool Matches(ulong seed, IslandSeedSettings settings, IslandBiomeProfile profile) =>
            _seed == seed && ReferenceEquals(_settings, settings) && ReferenceEquals(_profile, profile);

        private static void Forget()
        {
            _seed = 0;
            _settings = null;
            _profile = null;
            _task = null;
            _readers.Clear();
        }
    }
}
