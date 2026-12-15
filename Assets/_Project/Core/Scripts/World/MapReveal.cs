using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 내 지도에서 밝힌 곳(기획서 9-3). 처음에는 섬 실루엣만 보이고, 지나간 곳 둘레가 밝혀진다.
    /// 지도 그림(UI), 섬 생성(WorldGen, 격자 크기·전망대), 저장(HostAuthority), 동료에게 보여 주기(LocalMulti)가
    /// 서로를 직접 참조하지 않도록 Core에 둔다. 이 PC의 내 생존자 것 하나만 들고 있다.
    ///
    /// 섬 그림 영역을 CellSize(m) 칸으로 나눈 비트 격자다. 칸 수가 같은 섬(같은 시드)에서만 주고받거나 되살린다.
    /// </summary>
    public static class MapReveal
    {
        /// <summary>격자 한 칸(m). 지도에서는 칸 사이를 부드럽게 이어 그리므로 가장자리가 이 정도로 번진다.</summary>
        public const float CellSize = 5f;

        /// <summary>걸어서 지나갈 때 밝히는 반경(m). 12-11 사용자 결정.</summary>
        public const float WalkRadius = 30f;

        // 저장·전송 형식 번호. 머리(형식 1바이트 + 가로 2바이트 + 세로 2바이트) 뒤에 비트가 온다.
        // (섬 밖에서 저장본을 읽는 MapRevealSnapshot도 쓴다)
        internal const byte Format = 1;
        internal const int HeaderSize = 5;

        private struct Lookout
        {
            public Vector2 Center;
            public float Reach;
            public float MinY;
            public float Radius;
        }

        private static readonly List<Lookout> Lookouts = new List<Lookout>();
        private static Rect _area;
        private static ulong _seed;
        private static int _width, _height;
        private static byte[] _bits;
        private static byte[] _pending;
        private static RectInt _dirty;
        private static bool _hasDirty;

        /// <summary>격자가 준비됐는지(섬이 만들어졌는지).</summary>
        public static bool Ready => _bits != null;

        /// <summary>밝힌 곳이 바뀔 때마다 오른다. 저장·지도 그림이 다시 읽을지 가르는 데 쓴다.</summary>
        public static int Version { get; private set; }

        public static Rect Area => _area;
        public static int Width => _width;
        public static int Height => _height;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnLoad() => Forget();

        /// <summary>섬을 떠나면 부른다. 다음 섬에서 지난 섬의 밝힌 곳이 남지 않게.</summary>
        public static void Forget()
        {
            Lookouts.Clear();
            _area = default;
            _seed = 0;
            _width = _height = 0;
            _bits = null;
            _pending = null;
            _hasDirty = false;
            _fading = null;
            Version++;
        }

        /// <summary>
        /// 섬 생성이 섬을 다 만들면 부른다. 같은 섬(시드·영역이 같음)을 다시 알리면 밝힌 곳을 그대로 둔다.
        /// 섬이 열리기 전에 저장본이 먼저 와 있었으면 여기서 적용한다.
        /// </summary>
        public static void Configure(Rect area, ulong seed)
        {
            if (area.width <= 0f || area.height <= 0f) return;
            Lookouts.Clear();
            if (_bits != null && area == _area && seed == _seed) return;
            // 다른 섬이면 그 전 섬에서 기다리던 저장본도 쓰지 않는다(같은 섬을 처음 여는 경우는 시드가 0에서 바뀜).
            if (_bits != null) _pending = null;
            _seed = seed;
            _area = area;
            _width = Mathf.Max(1, Mathf.CeilToInt(area.width / CellSize));
            _height = Mathf.Max(1, Mathf.CeilToInt(area.height / CellSize));
            _bits = new byte[(_width * _height + 7) / 8];
            _fading = null;
            MarkDirty(0, 0, _width - 1, _height - 1);
            Version++;
            if (_pending == null) return;
            var pending = _pending;
            _pending = null;
            Load(pending, false);
        }

        /// <summary>
        /// 올라서면 넓게 밝히는 곳(절벽 고원 꼭대기). center에서 수평 reach(m) 안이고 높이가 minY 이상이면
        /// 그 자리에서 radius(m)를 밝힌다. <see cref="Configure"/> 뒤에 섬 생성이 등록한다.
        /// </summary>
        public static void AddLookout(Vector3 center, float reach, float minY, float radius)
        {
            Lookouts.Add(new Lookout { Center = new Vector2(center.x, center.z), Reach = reach, MinY = minY, Radius = radius });
        }

        /// <summary>내 생존자가 지금 여기 있다. 둘레를 밝히고, 전망대 위면 넓게 밝힌다.</summary>
        public static void Visit(Vector3 position)
        {
            if (_bits == null) return;
            Reveal(position, WalkRadius);
            var flat = new Vector2(position.x, position.z);
            foreach (var lookout in Lookouts)
                if (position.y >= lookout.MinY && (flat - lookout.Center).sqrMagnitude <= lookout.Reach * lookout.Reach)
                    Reveal(position, lookout.Radius);
        }

        /// <summary>position 둘레 radius(m) 안의 칸을 밝힌다. 새로 밝힌 칸이 있으면 true.</summary>
        public static bool Reveal(Vector3 position, float radius)
        {
            if (_bits == null || radius <= 0f) return false;
            float cx = (position.x - _area.x) / CellSize, cy = (position.z - _area.y) / CellSize, r = radius / CellSize;
            int x0 = Mathf.Max(0, Mathf.FloorToInt(cx - r)), x1 = Mathf.Min(_width - 1, Mathf.CeilToInt(cx + r));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(cy - r)), y1 = Mathf.Min(_height - 1, Mathf.CeilToInt(cy + r));
            if (x0 > x1 || y0 > y1) return false;
            bool changed = false;
            int nx0 = int.MaxValue, ny0 = int.MaxValue, nx1 = -1, ny1 = -1;
            for (int y = y0; y <= y1; y++)
            {
                float dy = y + .5f - cy;
                for (int x = x0; x <= x1; x++)
                {
                    float dx = x + .5f - cx;
                    if (dx * dx + dy * dy > r * r) continue;
                    int i = y * _width + x;
                    byte bit = (byte)(1 << (i & 7));
                    if ((_bits[i >> 3] & bit) != 0) continue;
                    _bits[i >> 3] |= bit;
                    changed = true;
                    nx0 = Math.Min(nx0, x); ny0 = Math.Min(ny0, y); nx1 = Math.Max(nx1, x); ny1 = Math.Max(ny1, y);
                }
            }
            if (!changed) return false;
            MarkDirty(nx0, ny0, nx1, ny1);
            Version++;
            return true;
        }

        public static bool IsRevealed(int x, int y)
        {
            if (_bits == null || x < 0 || y < 0 || x >= _width || y >= _height) return false;
            int i = y * _width + x;
            return (_bits[i >> 3] & (1 << (i & 7))) != 0;
        }

        /// <summary>월드 XZ에서 밝힌 정도(0~1). 칸 가운데 사이를 이어 가장자리가 부드럽다.</summary>
        public static float Sample(float worldX, float worldZ)
        {
            if (_bits == null) return 0f;
            float fx = (worldX - _area.x) / CellSize - .5f, fy = (worldZ - _area.y) / CellSize - .5f;
            int x = Mathf.FloorToInt(fx), y = Mathf.FloorToInt(fy);
            float tx = fx - x, ty = fy - y;
            float a = Weight(x, y), b = Weight(x + 1, y), c = Weight(x, y + 1), d = Weight(x + 1, y + 1);
            return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty);
        }

        // ---------------- 공유받은 곳 서서히 드러내기 (12-11) ----------------

        /// <summary>공유받은 곳이 내 자리에서 가장 먼 곳까지 퍼져 나가는 데 걸리는 시간(초).</summary>
        public const float FadeSpread = 1.8f;
        /// <summary>한 칸이 빈 종이에서 지도로 다 드러나는 데 걸리는 시간(초).</summary>
        public const float FadeSeconds = .9f;

        // 이번에 공유받아 새로 밝혀진 칸(비트), 퍼지기 시작한 칸 좌표와 가장 먼 칸까지 거리, 그 칸들의 범위.
        private static byte[] _fading;
        private static float _fadeStart, _fadeElapsed, _fadeReach;
        private static Vector2 _fadeCenter;
        private static RectInt _fadeCells;

        /// <summary>동료에게서 지도를 받아 새로 밝혀진 곳이 생겼다. 지도 화면이 열리고 서서히 드러낸다.</summary>
        public static event Action Shared;

        /// <summary>
        /// 동료에게서 받은 지도를 더한다. 새로 밝혀진 칸은 바로 다 보이지 않고 from(내 자리)에서부터 퍼지며 서서히 드러난다.
        /// 새로 밝혀진 칸이 있으면 true.
        /// </summary>
        public static bool Share(byte[] data, Vector3 from)
        {
            if (_bits == null) return false;
            var before = (byte[])_bits.Clone();
            if (!Load(data, true)) return false;

            var fading = new byte[_bits.Length];
            int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;
            for (int b = 0; b < _bits.Length; b++)
            {
                byte added = (byte)(_bits[b] & ~before[b]);
                if (added == 0) continue;
                fading[b] = added;
                for (int k = 0; k < 8; k++)
                {
                    if ((added & (1 << k)) == 0) continue;
                    int i = b * 8 + k, x = i % _width, y = i / _width;
                    x0 = Math.Min(x0, x); y0 = Math.Min(y0, y); x1 = Math.Max(x1, x); y1 = Math.Max(y1, y);
                }
            }
            if (x1 < 0) return false;

            _fading = fading;
            _fadeCells = new RectInt(x0, y0, x1 - x0, y1 - y0);
            _fadeCenter = new Vector2((from.x - _area.x) / CellSize, (from.z - _area.y) / CellSize);
            float reach = 1f;
            foreach (var corner in new[] { new Vector2(x0, y0), new Vector2(x1, y0), new Vector2(x0, y1), new Vector2(x1, y1) })
                reach = Mathf.Max(reach, Vector2.Distance(corner, _fadeCenter));
            _fadeReach = reach;
            _fadeStart = Time.unscaledTime;
            _fadeElapsed = 0f;
            Shared?.Invoke();
            return true;
        }

        /// <summary>
        /// 지도 그림이 다시 그리기 전에 부른다. 드러내는 중이면 true와 다시 그릴 칸 범위를 준다.
        /// 다 드러났으면 한 번 더 true를 주고(마지막 모습), 그 뒤로는 false.
        /// </summary>
        public static bool UpdateFade(out RectInt cells)
        {
            cells = _fadeCells;
            if (_fading == null) return false;
            _fadeElapsed = Time.unscaledTime - _fadeStart;
            if (_fadeElapsed >= FadeSpread + FadeSeconds) _fading = null;
            return true;
        }

        // 칸의 밝힌 정도(0~1). 공유받아 드러나는 중인 칸은 내 자리에서 먼 곳일수록 늦게, 부드럽게 차오른다.
        private static float Weight(int x, int y)
        {
            if (!IsRevealed(x, y)) return 0f;
            if (_fading == null) return 1f;
            int i = y * _width + x;
            if ((_fading[i >> 3] & (1 << (i & 7))) == 0) return 1f;
            float delay = Vector2.Distance(new Vector2(x, y), _fadeCenter) / _fadeReach * FadeSpread;
            float t = Mathf.Clamp01((_fadeElapsed - delay) / FadeSeconds);
            return t * t * (3f - 2f * t);
        }

        /// <summary>지난번 뒤로 바뀐 칸 범위(칸 좌표, 양 끝 포함). 지도 그림이 그 부분만 다시 그린다.</summary>
        public static bool TakeDirty(out RectInt cells)
        {
            cells = _dirty;
            if (!_hasDirty) return false;
            _hasDirty = false;
            return true;
        }

        /// <summary>저장·전송용. 격자가 없으면 null.</summary>
        public static byte[] ToBytes()
        {
            if (_bits == null) return null;
            var data = new byte[HeaderSize + _bits.Length];
            data[0] = Format;
            data[1] = (byte)(_width & 255); data[2] = (byte)(_width >> 8);
            data[3] = (byte)(_height & 255); data[4] = (byte)(_height >> 8);
            Buffer.BlockCopy(_bits, 0, data, HeaderSize, _bits.Length);
            return data;
        }

        /// <summary>
        /// 받은 밝힌 곳을 적용한다. merge면 지금 것에 더하고(동료가 보여 준 지도), 아니면 그대로 바꾼다(저장본 되살리기).
        /// 섬이 아직 없으면 되살리기만 기억해 뒀다가 <see cref="Configure"/>에서 적용한다. 칸 수가 다르면(다른 섬) 버린다.
        /// 새로 밝혀진 칸이 있으면(merge) 또는 바뀌었으면 true.
        /// </summary>
        public static bool Load(byte[] data, bool merge)
        {
            if (data == null || data.Length < HeaderSize || data[0] != Format) return false;
            if (_bits == null)
            {
                if (!merge) _pending = data;
                return false;
            }
            if (!merge) _fading = null;
            int width = data[1] | (data[2] << 8), height = data[3] | (data[4] << 8);
            if (width != _width || height != _height || data.Length != HeaderSize + _bits.Length) return false;
            bool changed = false;
            for (int i = 0; i < _bits.Length; i++)
            {
                byte next = merge ? (byte)(_bits[i] | data[HeaderSize + i]) : data[HeaderSize + i];
                if (next == _bits[i]) continue;
                _bits[i] = next;
                changed = true;
            }
            if (!changed) return false;
            MarkDirty(0, 0, _width - 1, _height - 1);
            Version++;
            return true;
        }

        private static void MarkDirty(int x0, int y0, int x1, int y1)
        {
            if (!_hasDirty)
            {
                _dirty = new RectInt(x0, y0, x1 - x0, y1 - y0);
                _hasDirty = true;
                return;
            }
            int ax = Math.Min(_dirty.xMin, x0), ay = Math.Min(_dirty.yMin, y0);
            int bx = Math.Max(_dirty.xMax, x1), by = Math.Max(_dirty.yMax, y1);
            _dirty = new RectInt(ax, ay, bx - ax, by - ay);
        }
    }
}
