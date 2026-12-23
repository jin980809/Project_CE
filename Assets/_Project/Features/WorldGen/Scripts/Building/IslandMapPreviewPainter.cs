using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using ProjectCE.Core;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 섬을 만들지 않고 지도 그림만 그린다(대기실 미니맵). 생성 데이터(IslandMap)는 순수 계산이라 다른 스레드에서 돌려 화면이 멈추지 않는다.
    /// 설정·프로필은 인게임 섬과 같은 에셋이어야 같은 그림이 나온다. 씬에는 아웃게임 씬 빌더가 둔다.
    ///
    /// 대기실에서 섬 데이터를 미리 계산해 두는 일(<see cref="IslandPrebuild"/>)도 맡는다. 계산 결과는 <see cref="IslandMapCache"/>에 두고
    /// 섬 씬이 꺼내 쓴다. 미니맵과 미리 계산이 같은 결과를 함께 써서 같은 seed를 두 번 계산하지 않는다.
    /// </summary>
    public sealed class IslandMapPreviewPainter : MonoBehaviour, IIslandMapPreview, IIslandPrebuilder
    {
        [SerializeField] private IslandSeedSettings _settings;
        [SerializeField] private IslandBiomeProfile _profile;

        // 같은 방을 나갔다 들어와도 다시 계산하지 않게 마지막 것만 기억한다.
        private long _seed;
        private Task<IslandMapPicture> _last;

        private void OnEnable()
        {
            IslandMapPreview.Painter = this;
            IslandPrebuild.Builder = this;
        }

        private void OnDisable()
        {
            if (ReferenceEquals(IslandMapPreview.Painter, this)) IslandMapPreview.Painter = null;
            if (ReferenceEquals(IslandPrebuild.Builder, this)) IslandPrebuild.Builder = null;
        }

        public void Prebuild(long seed)
        {
            if (seed <= 0) return;
            IslandMapCache.Start((ulong)seed, _settings, _profile);
        }

        public float Progress(long seed) => IslandMapCache.Progress((ulong)seed);

        public Task<IslandMapPicture> PaintAsync(long seed)
        {
            if (_last == null || _seed != seed || _last.IsFaulted)
            {
                _seed = seed;
                _last = Paint(seed);
            }
            return _last;
        }

        // 섬 카드 그림. 내 섬은 3개까지라 다 기억해도 작다(한 장 4MB 이하).
        private readonly Dictionary<long, Task<IslandMapPicture>> _cards = new Dictionary<long, Task<IslandMapPicture>>();
        private Task _cardQueue = Task.CompletedTask;

        public Task<IslandMapPicture> PaintOnlyAsync(long seed)
        {
            if (_last != null && _seed == seed && !_last.IsFaulted) return _last;
            if (_cards.TryGetValue(seed, out var known) && !known.IsFaulted) return known;
            if (_settings == null || _profile == null)
                throw new System.InvalidOperationException("IslandMapPreviewPainter에 Settings와 Profile을 연결하세요.");
            // 에셋은 메인 스레드에서만 읽고 다른 스레드에는 값 복사본만 넘긴다(IslandMapCache와 같음).
            var shape = _settings.CreateParams();
            var rules = _profile.CreateRules();
            // 한꺼번에 계산하면 화면이 버벅여서 앞 섬이 끝난 뒤에 다음 섬을 시작한다. 앞 섬이 실패해도 이어서 한다.
            var painting = _cardQueue.ContinueWith(_ => Picture(IslandMapGenerator.Generate((ulong)seed, shape, rules)), TaskScheduler.Default);
            _cardQueue = painting;
            _cards[seed] = painting;
            return painting;
        }

        private static IslandMapPicture Picture(IslandMap map)
        {
            var pixels = IslandMapPainter.PaintPixels(map, out int size);
            var f = map.Field;
            return new IslandMapPicture(pixels, size, new Rect(f.Origin, f.Origin, f.Size, f.Size));
        }

        private async Task<IslandMapPicture> Paint(long seed)
        {
            var clock = Stopwatch.StartNew();
            // 미리 계산 중인 섬 데이터가 있으면 그걸 기다려 쓴다(없으면 여기서 계산을 시작한다).
            var source = IslandMapCache.Start((ulong)seed, _settings, _profile);
            if (source == null) throw new System.InvalidOperationException("IslandMapPreviewPainter에 Settings와 Profile을 연결하세요.");
            var painting = source.ContinueWith(t => Picture(t.Result), TaskScheduler.Default);
            // 섬 씬이 이 데이터를 꺼내 고치기 전에 그림이 끝나기를 기다리게 알린다.
            IslandMapCache.AddReader(source, painting);
            var picture = await painting;
            Debug.Log($"[IslandMapPreview] 시드 {seed} 지도 그림 {clock.ElapsedMilliseconds}ms");
            return picture;
        }
    }
}
