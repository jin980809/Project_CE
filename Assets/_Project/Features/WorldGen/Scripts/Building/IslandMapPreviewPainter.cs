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
    /// </summary>
    public sealed class IslandMapPreviewPainter : MonoBehaviour, IIslandMapPreview
    {
        [SerializeField] private IslandSeedSettings _settings;
        [SerializeField] private IslandBiomeProfile _profile;

        // 같은 방을 나갔다 들어와도 다시 계산하지 않게 마지막 것만 기억한다.
        private long _seed;
        private Task<IslandMapPicture> _last;

        private void OnEnable() => IslandMapPreview.Painter = this;

        private void OnDisable()
        {
            if (ReferenceEquals(IslandMapPreview.Painter, this)) IslandMapPreview.Painter = null;
        }

        public Task<IslandMapPicture> PaintAsync(long seed)
        {
            if (_last == null || _seed != seed || _last.IsFaulted)
            {
                _seed = seed;
                _last = Paint(seed);
            }
            return _last;
        }

        private async Task<IslandMapPicture> Paint(long seed)
        {
            // 에셋은 메인 스레드에서만 읽는다. 넘기는 것은 값 복사본이다.
            var shape = _settings.CreateParams();
            var rules = _profile.CreateRules();
            var clock = Stopwatch.StartNew();
            var picture = await Task.Run(() =>
            {
                var map = IslandMapGenerator.Generate((ulong)seed, shape, rules);
                var pixels = IslandMapPainter.PaintPixels(map, out int size);
                var f = map.Field;
                return new IslandMapPicture(pixels, size, new Rect(f.Origin, f.Origin, f.Size, f.Size));
            });
            Debug.Log($"[IslandMapPreview] 시드 {seed} 지도 그림 {clock.ElapsedMilliseconds}ms");
            return picture;
        }
    }
}
