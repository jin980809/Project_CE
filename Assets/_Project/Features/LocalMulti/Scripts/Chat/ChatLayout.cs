using System;
using System.Collections.Generic;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 여러 사람의 말풍선이 겹치지 않게 자리를 정한다(12-21). 겹치면 겹친 만큼만 좌우로 나누고, 옆자리가 없으면 먼 사람 것부터 위로 올린다.
    /// 좌우 순서를 기억해 두므로 두 사람이 화면에서 똑같이 겹쳐도 왼쪽·오른쪽이 번갈아 바뀌지 않는다.
    /// </summary>
    internal sealed class ChatLayout
    {
        // 묶음 사이 틈, 좌우 순서를 바꾸려면 넘어서야 하는 거리, 한 번 나뉜 것이 다시 붙지 않게 두는 세로 여유, 옆으로 가장 멀리 가는 거리(배율 1 기준 픽셀).
        private const float Gap = 6f, Swap = 24f, Sticky = 14f, MaxShift = 300f;
        // 위로 올라간 것이 옆으로 돌아오려면 이만큼 넉넉해야 하고, 먼 사람을 고를 때는 이만큼(m) 더 멀다고 친다. 경계에서 오르내리지 않게.
        private const float RaisedMargin = .85f, RaisedDistance = 1.5f;
        private const double FixedWeight = 1e6;

        // 왼쪽부터 오른쪽 순서.
        private readonly List<ChatSpot> _order = new List<ChatSpot>();
        private readonly List<ChatSpot> _group = new List<ChatSpot>(), _raised = new List<ChatSpot>(), _left = new List<ChatSpot>();
        private readonly List<Block> _blocks = new List<Block>();
        private double[] _at = new double[8], _offset = new double[8];

        private struct Block
        {
            public double Sum, Weight;
            public int Count;
        }

        /// <summary>spots의 ShiftX·ShiftY·Raised를 정한다. s는 화면 배율(ChatArt.Scale).</summary>
        internal void Arrange(List<ChatSpot> spots, float screenWidth, float s)
        {
            Reorder(spots, Swap * s);
            _left.Clear();
            _left.AddRange(_order);
            while (_left.Count > 0)
            {
                TakeGroup(s);
                Place(screenWidth, s);
            }
        }

        private void Reorder(List<ChatSpot> spots, float swap)
        {
            for (int i = _order.Count - 1; i >= 0; i--)
                if (!spots.Contains(_order[i])) _order.RemoveAt(i);
            foreach (var spot in spots)
            {
                if (_order.Contains(spot)) continue;
                spot.ShiftX = spot.ShiftY = 0f;
                spot.Raised = false;
                int at = 0;
                while (at < _order.Count && _order[at].X <= spot.X) at++;
                _order.Insert(at, spot);
            }
            for (int pass = 1; pass < _order.Count; pass++)
                for (int i = 1; i < _order.Count; i++)
                    if (_order[i - 1].X > _order[i].X + swap) (_order[i - 1], _order[i]) = (_order[i], _order[i - 1]);
        }

        // 세로로 이어져 겹치는 것끼리 한 묶음으로 꺼낸다. 좌우 순서는 그대로 둔다.
        private void TakeGroup(float s)
        {
            _group.Clear();
            _group.Add(_left[0]);
            for (int i = 0; i < _group.Count; i++)
                foreach (var other in _left)
                    if (!_group.Contains(other) && Level(_group[i], other, s)) _group.Add(other);
            _group.Sort(ByOrder);
            foreach (var spot in _group) _left.Remove(spot);
        }

        private int ByOrder(ChatSpot a, ChatSpot b) => _order.IndexOf(a).CompareTo(_order.IndexOf(b));

        private static bool Level(ChatSpot a, ChatSpot b, float s)
        {
            float slack = (Moved(a) || Moved(b) ? Sticky : 0f) * s;
            return a.Top < b.Bottom + slack && b.Top < a.Bottom + slack;
        }

        private static bool Moved(ChatSpot spot) => spot.Raised || Math.Abs(spot.ShiftX) > .5f;

        private void Place(float screenWidth, float s)
        {
            _raised.Clear();
            while (_group.Count > 1 && !Spread(screenWidth, s))
            {
                int far = -1;
                for (int i = 0; i < _group.Count; i++)
                    if (!_group[i].Fixed && (far < 0 || Reach(_group[i]) > Reach(_group[far]))) far = i;
                if (far < 0) break;
                if (OtherSide(far, screenWidth, s)) break;
                _raised.Add(_group[far]);
                _group.RemoveAt(far);
            }
            for (int i = 0; i < _group.Count; i++)
            {
                _group[i].ShiftX = _group.Count > 1 ? (float)(_at[i] - _group[i].X) : 0f;
                _group[i].ShiftY = 0f;
            }
            // 가까운 사람 것부터 차례로 쌓는다.
            for (int i = _raised.Count - 1; i >= 0; i--) Raise(_raised[i], s);
            foreach (var spot in _group) spot.Raised = false;
            foreach (var spot in _raised) spot.Raised = true;
        }

        // 한쪽에만 몰려 자리가 없으면 먼 사람 것을 반대쪽 끝으로 보내 본다. 그래도 안 되면 원래대로 두고 false.
        private bool OtherSide(int index, float screenWidth, float s)
        {
            var spot = _group[index];
            bool toLeft = index * 2 >= _group.Count - 1;
            _group.RemoveAt(index);
            _group.Insert(toLeft ? 0 : _group.Count, spot);
            if (Spread(screenWidth, s))
            {
                _order.Remove(spot);
                _order.Insert(toLeft ? _order.IndexOf(_group[1]) : _order.IndexOf(_group[_group.Count - 2]) + 1, spot);
                return true;
            }
            _group.Remove(spot);
            _group.Insert(index, spot);
            return false;
        }

        private static float Reach(ChatSpot spot) => spot.Distance + (spot.Raised ? RaisedDistance : 0f);

        // 순서를 지키면서 가장 조금씩만 옮기는 자리(_at)를 구한다. 옆자리가 모자라면 false.
        private bool Spread(float screenWidth, float s)
        {
            int n = _group.Count;
            if (_at.Length < n)
            {
                _at = new double[n * 2];
                _offset = new double[n * 2];
            }
            _blocks.Clear();
            for (int i = 0; i < n; i++)
            {
                _offset[i] = i == 0 ? 0 : _offset[i - 1] + Between(i, s);
                double weight = _group[i].Fixed ? FixedWeight : 1;
                var block = new Block { Sum = (_group[i].X - _offset[i]) * weight, Weight = weight, Count = 1 };
                // 앞 덩어리와 겹치면 하나로 붙여 함께 가운데를 맞춘다.
                while (_blocks.Count > 0 && _blocks[_blocks.Count - 1].Sum / _blocks[_blocks.Count - 1].Weight > block.Sum / block.Weight)
                {
                    var last = _blocks[_blocks.Count - 1];
                    _blocks.RemoveAt(_blocks.Count - 1);
                    block = new Block { Sum = last.Sum + block.Sum, Weight = last.Weight + block.Weight, Count = last.Count + block.Count };
                }
                _blocks.Add(block);
            }
            int index = 0;
            foreach (var block in _blocks)
                for (int k = 0; k < block.Count; k++, index++) _at[index] = block.Sum / block.Weight + _offset[index];

            // 화면 밖으로 밀려나지 않게 한다. 머리가 이미 화면 끝에 있으면 그 자리까지는 둔다.
            for (int i = 0; i < n; i++)
            {
                _at[i] = Math.Max(_at[i], Math.Min(_group[i].Width * .5f, _group[i].X));
                if (i > 0) _at[i] = Math.Max(_at[i], _at[i - 1] + Between(i, s));
            }
            for (int i = n - 1; i >= 0; i--)
            {
                _at[i] = Math.Min(_at[i], Math.Max(screenWidth - _group[i].Width * .5f, _group[i].X));
                if (i < n - 1) _at[i] = Math.Min(_at[i], _at[i + 1] - Between(i + 1, s));
            }

            for (int i = 0; i < n; i++)
            {
                var spot = _group[i];
                double shift = Math.Abs(_at[i] - spot.X);
                if (spot.Fixed ? shift > 1 : shift > MaxShift * s * (spot.Raised ? RaisedMargin : 1f)) return false;
                if (_at[i] < Math.Min(spot.Width * .5f, spot.X) - 1) return false;
            }
            return true;
        }

        private double Between(int i, float s) => (_group[i - 1].Width + _group[i].Width) * .5 + Gap * s;

        private void Raise(ChatSpot spot, float s)
        {
            float bottom = spot.Bottom;
            // 하나를 피해 올라간 자리에 다른 것이 있을 수 있으므로 걸리는 것이 없을 때까지 올린다.
            for (bool hit = true; hit;)
            {
                hit = false;
                foreach (var other in _order)
                {
                    bool placed = _group.Contains(other) || _raised.IndexOf(other) > _raised.IndexOf(spot);
                    if (!placed) continue;
                    if (Math.Abs(other.X + other.ShiftX - spot.X) >= (other.Width + spot.Width) * .5f) continue;
                    float otherBottom = other.Bottom + other.ShiftY, otherTop = otherBottom - other.Height;
                    if (bottom <= otherTop || bottom - spot.Height >= otherBottom) continue;
                    bottom = otherTop - Gap * s;
                    hit = true;
                }
            }
            spot.ShiftX = 0f;
            // 화면 위로 나가 안 보이는 것보다는 조금 겹치는 편이 낫다.
            spot.ShiftY = Math.Max(bottom, Math.Min(spot.Bottom, spot.Height)) - spot.Bottom;
        }
    }
}
