using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 시작 위치에서 걸어가는 길의 길이(m)를 4m 격자로 잽니다(레벨 기획 L02: 거리대는 직선이 아니라 걷는 길 기준).
    /// 8방향으로 퍼지고, 대각선은 양옆 두 칸이 모두 걸을 수 있을 때만 지나갑니다(물가 모서리를 가로지르지 않게).
    /// minHeight보다 높은 칸만 걷습니다. 땅만이면 0.05, 얕은 물을 걸어 건너는 것까지 치면 음수(수심)를 줍니다.
    /// </summary>
    public sealed class IslandWalkDistance
    {
        public const float Step = 4f;
        /// <summary>땅만 걷기.</summary>
        public const float LandOnly = 0.05f;
        /// <summary>헤엄치지 않고 걸어 건널 수 있는 물(생존자는 수심 1.25m부터 헤엄침).</summary>
        public const float Wading = -1.0f;

        private readonly IslandHeightField _f;
        private readonly int _n;
        private readonly bool[] _walk;
        private readonly float[] _dist;
        private readonly int[] _from;

        /// <param name="blocked">걸을 수 없는 자리(연못 깊은 곳, 모델 밑). 없으면 높이만 봅니다.</param>
        public IslandWalkDistance(IslandHeightField f, Vector2 start, float minHeight, Func<Vector2, bool> blocked = null)
        {
            _f = f;
            _n = (int)Math.Ceiling(f.Size / Step) + 1;
            _walk = new bool[_n * _n];
            _dist = new float[_n * _n];
            _from = new int[_n * _n];
            for (int j = 0; j < _n; j++)
                for (int i = 0; i < _n; i++)
                {
                    var p = Cell(i, j);
                    int k = j * _n + i;
                    _walk[k] = f.Contains(p.x, p.y) && f.SampleHeight(p.x, p.y) > minHeight && (blocked == null || !blocked(p));
                    _dist[k] = float.PositiveInfinity;
                    _from[k] = -1;
                }
            int s = Nearest(start);
            if (s < 0) return;
            Spread(s);
        }

        /// <summary>p까지 걷는 길의 길이(m). 못 가면 무한대.</summary>
        public float At(Vector2 p)
        {
            int k = Nearest(p);
            if (k < 0) return float.PositiveInfinity;
            // 칸 가운데에서 p까지 남은 거리를 더합니다.
            return _dist[k] + Vector2.Distance(Cell(k % _n, k / _n), p);
        }

        public bool Reachable(Vector2 p) => !float.IsPositiveInfinity(At(p));

        /// <summary>목표에서 시작 위치까지 거꾸로 이은 길(목표 쪽이 0번). 못 가면 false.</summary>
        public bool PathTo(Vector2 target, List<Vector2> path)
        {
            path.Clear();
            int k = Nearest(target);
            if (k < 0 || float.IsPositiveInfinity(_dist[k])) return false;
            for (; k >= 0; k = _from[k]) path.Add(Cell(k % _n, k / _n));
            return true;
        }

        private Vector2 Cell(int i, int j) => new Vector2(_f.Origin + i * Step, _f.Origin + j * Step);

        /// <summary>p에 가장 가까운 걸을 수 있는 칸(바로 옆 칸까지 봄). 없으면 -1.</summary>
        private int Nearest(Vector2 p)
        {
            int ci = (int)Math.Round((p.x - _f.Origin) / Step), cj = (int)Math.Round((p.y - _f.Origin) / Step);
            int best = -1;
            float bestGap = float.MaxValue;
            for (int dj = -1; dj <= 1; dj++)
                for (int di = -1; di <= 1; di++)
                {
                    int i = ci + di, j = cj + dj;
                    if (i < 0 || j < 0 || i >= _n || j >= _n) continue;
                    int k = j * _n + i;
                    if (!_walk[k]) continue;
                    float gap = (Cell(i, j) - p).sqrMagnitude;
                    if (gap < bestGap)
                    {
                        bestGap = gap;
                        best = k;
                    }
                }
            return best;
        }

        private void Spread(int start)
        {
            const float Diagonal = Step * 1.41421356f;
            var heap = new MinHeap(_n * 4);
            _dist[start] = 0f;
            heap.Push(start, 0f);
            while (heap.Count > 0)
            {
                heap.Pop(out int k, out float d);
                if (d > _dist[k]) continue;
                int i = k % _n, j = k / _n;
                for (int dj = -1; dj <= 1; dj++)
                    for (int di = -1; di <= 1; di++)
                    {
                        if (di == 0 && dj == 0) continue;
                        int ii = i + di, jj = j + dj;
                        if (ii < 0 || jj < 0 || ii >= _n || jj >= _n) continue;
                        int q = jj * _n + ii;
                        if (!_walk[q]) continue;
                        bool diagonal = di != 0 && dj != 0;
                        if (diagonal && (!_walk[j * _n + ii] || !_walk[jj * _n + i])) continue;
                        float nd = d + (diagonal ? Diagonal : Step);
                        if (nd >= _dist[q]) continue;
                        _dist[q] = nd;
                        _from[q] = k;
                        heap.Push(q, nd);
                    }
            }
        }

        /// <summary>(칸 번호, 거리) 최소 힙. 같은 칸이 여러 번 들어갈 수 있고, 꺼낼 때 오래된 값은 건너뜁니다.</summary>
        internal sealed class MinHeap
        {
            private readonly List<int> _keys;
            private readonly List<float> _values;

            public MinHeap(int capacity)
            {
                _keys = new List<int>(capacity);
                _values = new List<float>(capacity);
            }

            public int Count => _keys.Count;

            public void Push(int key, float value)
            {
                _keys.Add(key);
                _values.Add(value);
                int c = _keys.Count - 1;
                while (c > 0)
                {
                    int p = (c - 1) / 2;
                    if (_values[p] <= _values[c]) break;
                    Swap(p, c);
                    c = p;
                }
            }

            public void Pop(out int key, out float value)
            {
                key = _keys[0];
                value = _values[0];
                int last = _keys.Count - 1;
                _keys[0] = _keys[last];
                _values[0] = _values[last];
                _keys.RemoveAt(last);
                _values.RemoveAt(last);
                int c = 0;
                while (true)
                {
                    int l = c * 2 + 1, r = l + 1, m = c;
                    if (l < _keys.Count && _values[l] < _values[m]) m = l;
                    if (r < _keys.Count && _values[r] < _values[m]) m = r;
                    if (m == c) break;
                    Swap(m, c);
                    c = m;
                }
            }

            private void Swap(int a, int b)
            {
                (_keys[a], _keys[b]) = (_keys[b], _keys[a]);
                (_values[a], _values[b]) = (_values[b], _values[a]);
            }
        }
    }
}
