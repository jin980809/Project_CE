using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 말풍선이 서로, 그리고 화면 UI와 겹치지 않게 자리를 정한다(제안서 12-22).
    /// 조금 겹치면 자기 폭의 절반까지 옆으로 밀고, 더 밀어야 하면 겹친 사람들 것을 한 묶음으로 쌓는다(남은 왼쪽, 나는 오른쪽). 묶음에 닿은 것은 그 묶음에 합친다.
    /// 그래도 자리가 없으면 오래된 말부터 치운다. 겹쳐서 보여 주는 일은 없다.
    /// 매 프레임 처음부터 다시 정하되, 지난 프레임에 묶여 있던 사람끼리는 더 넉넉히 떨어져야 풀어 경계에서 깜빡이지 않게 한다.
    /// </summary>
    internal sealed class ChatLayout
    {
        // 말풍선 사이 틈, 좌우 순서를 바꾸려면 넘어서야 하는 거리, 묶음이 풀리려면 더 필요한 틈, 화면 끝·UI와의 틈,
        // 숨은 것이 다시 나오려면 더 필요한 틈(배율 1 기준 픽셀).
        private const float Gap = 6f, Swap = 24f, Sticky = 14f, Edge = 4f, Return = 10f;
        // 묶음이 풀리려면 절반의 이만큼 안에서 비킬 수 있어야 한다.
        private const float ReleaseShare = .75f;
        // 묶음을 가장 넓은 말보다 이만큼 넓게 잡아, 폭이 비슷한 말끼리도 왼쪽·오른쪽이 구분되게 한다.
        private const float BundleSpare = 60f;
        // "..."의 주인은 다른 사람이 이만큼(m) 더 가까워져야 바꾼다.
        private const float WriterHold = 1f;

        private static readonly Comparison<ChatSpot> NewestFirst = (a, b) => b.At.CompareTo(a.At);

        // 왼쪽부터 오른쪽 순서. 프레임이 바뀌어도 기억해, 두 사람이 똑같이 겹쳐도 좌우가 번갈아 바뀌지 않는다.
        private readonly List<ChatSpot> _order = new List<ChatSpot>();
        private readonly List<ChatSpot> _solo = new List<ChatSpot>(), _left = new List<ChatSpot>(), _row = new List<ChatSpot>();
        private readonly List<ChatGroup> _groups = new List<ChatGroup>();
        private readonly Stack<ChatGroup> _pool = new Stack<ChatGroup>();
        private readonly List<Block> _blocks = new List<Block>();
        private readonly List<Vector2> _free = new List<Vector2>();
        private readonly Func<ChatSpot, ChatSpot, Vector2> _lineSize, _cloudSize;
        private readonly Comparison<ChatSpot> _byOrder;
        private double[] _want = new double[8], _low = new double[8], _high = new double[8];
        private int[] _start = new int[8];
        private List<Rect> _hud;
        private float _width, _s;
        private int _lastBundle;

        private struct Block
        {
            public double Sum, Weight;
            public int Count;
        }

        /// <summary>화면에 띄울 덩어리들. Arrange가 채운다.</summary>
        internal List<ChatGroup> Groups => _groups;

        /// <param name="lineSize">묶음 안에서 이름표를 포함한 한 사람의 말 크기. (말한 사람, 가장 가까운 사람)</param>
        /// <param name="cloudSize">묶음 안에서 이름표를 포함한 "..."의 크기. (쓰는 사람, 가장 가까운 사람)</param>
        internal ChatLayout(Func<ChatSpot, ChatSpot, Vector2> lineSize, Func<ChatSpot, ChatSpot, Vector2> cloudSize)
        {
            _cloudSize = cloudSize;
            _lineSize = lineSize;
            _byOrder = (a, b) => _order.IndexOf(a).CompareTo(_order.IndexOf(b));
        }

        /// <summary>이번 프레임의 자리를 정한다. hud는 UI가 차지한 자리, s는 화면 배율, slide는 이번 프레임에 목표로 다가가는 비율(0~1).</summary>
        internal void Arrange(List<ChatSpot> spots, List<Rect> hud, float screenWidth, float s, float slide)
        {
            foreach (var group in _groups) Free(group);
            _groups.Clear();
            _hud = hud;
            _width = screenWidth;
            _s = s;
            Reorder(spots);
            _solo.Clear();
            foreach (var spot in _order)
                if (FindRange(spot)) _solo.Add(spot);

            // 하나 묶일 때마다 덩어리가 줄어들므로 반드시 끝난다.
            while (SpreadAll() || JoinTouching()) { }

            foreach (var spot in _solo)
            {
                var group = Take();
                group.Members.Add(spot);
                group.Anchor = group.Nearest = spot;
                group.Center = spot.X;
                group.Area = SoloArea(spot);
                group.Bottom = spot.Bottom;
                _groups.Add(group);
            }
            Remember();
            SlideAll(slide);
        }

        private void Reorder(List<ChatSpot> spots)
        {
            for (int i = _order.Count - 1; i >= 0; i--)
            {
                var spot = _order[i];
                if (spots.Contains(spot)) continue;
                spot.Bundle = 0;
                spot.Anchor = spot.Writer = spot.Hidden = spot.Shown = false;
                _order.RemoveAt(i);
            }
            foreach (var spot in spots)
            {
                if (_order.Contains(spot)) continue;
                int at = 0;
                while (at < _order.Count && _order[at].X <= spot.X) at++;
                _order.Insert(at, spot);
            }
            for (int pass = 1; pass < _order.Count; pass++)
                for (int i = 1; i < _order.Count; i++)
                    if (_order[i - 1].X > _order[i].X + Swap * _s) (_order[i - 1], _order[i]) = (_order[i], _order[i - 1]);
        }

        // ---- 혼자 뜨는 말풍선

        // 옆으로 갈 수 있는 범위를 구한다. 화면 안에도, UI 옆에도 자리가 없으면 false(이번에는 숨김).
        private bool FindRange(ChatSpot spot)
        {
            float margin = (spot.Hidden ? Edge + Return : Edge) * _s;
            if (spot.Top < margin) return false;
            float half = spot.Width * .5f;
            if (!FindFree(spot.X, half, spot.Width, spot.Top, spot.Bottom, margin, out spot.Low, out spot.High)) return false;
            // 내 것은 남에게 밀리지 않는다. 화면 끝이나 UI만 비킨다.
            if (spot.Mine) spot.Low = spot.High = Mathf.Clamp(spot.X, spot.Low, spot.High);
            else if (spot.Bundle != 0 && FindFree(spot.X, half * ReleaseShare, spot.Width, spot.Top, spot.Bottom, margin, out float low, out float high))
            {
                spot.Low = low;
                spot.High = high;
            }
            spot.Place = Mathf.Clamp(spot.X, spot.Low, spot.High);
            return true;
        }

        // 가운데가 x에서 reach 안에 있으면서 화면과 UI에 걸리지 않는 범위 중 x에 가장 가까운 것.
        private bool FindFree(float x, float reach, float width, float top, float bottom, float margin, out float low, out float high)
        {
            float half = width * .5f + margin;
            low = Mathf.Max(x - reach, half);
            high = Mathf.Min(x + reach, _width - half);
            if (low > high) return false;
            _free.Clear();
            _free.Add(new Vector2(low, high));
            foreach (var rect in _hud)
            {
                if (rect.yMin >= bottom + margin || rect.yMax <= top - margin) continue;
                float from = rect.xMin - half, to = rect.xMax + half;
                for (int i = _free.Count - 1; i >= 0; i--)
                {
                    var range = _free[i];
                    if (range.y <= from || range.x >= to) continue;
                    _free.RemoveAt(i);
                    if (range.x <= from) _free.Add(new Vector2(range.x, from));
                    if (range.y >= to) _free.Add(new Vector2(to, range.y));
                }
            }
            float best = float.MaxValue;
            foreach (var range in _free)
            {
                float away = Mathf.Abs(Mathf.Clamp(x, range.x, range.y) - x);
                if (away >= best) continue;
                best = away;
                low = range.x;
                high = range.y;
            }
            return best < float.MaxValue;
        }

        // 혼자 뜨는 것들을 옆으로 나눈다. 절반 안에서 안 되는 것이 있으면 그것들을 묶고 true.
        private bool SpreadAll()
        {
            _left.Clear();
            _left.AddRange(_solo);
            while (_left.Count > 0)
            {
                TakeRow();
                if (Spread(out int from, out int to)) continue;
                var group = Take();
                group.Bundled = true;
                for (int i = from; i <= to; i++)
                {
                    group.Members.Add(_row[i]);
                    _solo.Remove(_row[i]);
                }
                PlaceBundle(group);
                _groups.Add(group);
                return true;
            }
            return false;
        }

        // 세로로 이어져 겹치는 것끼리 한 줄로 꺼낸다. 좌우 순서는 그대로 둔다.
        private void TakeRow()
        {
            _row.Clear();
            _row.Add(_left[0]);
            for (int i = 0; i < _row.Count; i++)
                foreach (var other in _left)
                    if (!_row.Contains(other) && Level(_row[i], other)) _row.Add(other);
            _row.Sort(_byOrder);
            foreach (var spot in _row) _left.Remove(spot);
        }

        private bool Level(ChatSpot a, ChatSpot b)
        {
            float gap = GapOf(a, b);
            return a.Top < b.Bottom + gap && b.Top < a.Bottom + gap;
        }

        private static bool WereTogether(ChatSpot a, ChatSpot b) => a.Bundle != 0 && a.Bundle == b.Bundle;

        private float GapOf(ChatSpot a, ChatSpot b) => (WereTogether(a, b) ? Gap + Sticky : Gap) * _s;

        // 순서와 범위를 지키면서 가장 조금씩만 옮기는 자리를 구한다. 안 되면 서로 밀어서 자리가 모자란 from~to를 알려 준다.
        private bool Spread(out int from, out int to)
        {
            int n = _row.Count;
            from = to = 0;
            if (_want.Length < n)
            {
                _want = new double[n * 2];
                _low = new double[n * 2];
                _high = new double[n * 2];
                _start = new int[n * 2];
            }
            for (int i = 0; i < n; i++)
            {
                _low[i] = _row[i].Low;
                _start[i] = i;
                if (i > 0 && _low[i - 1] + Between(i) > _low[i])
                {
                    _low[i] = _low[i - 1] + Between(i);
                    _start[i] = _start[i - 1];
                }
                if (_low[i] <= _row[i].High + .01) continue;
                from = _start[i];
                to = i;
                return false;
            }
            for (int i = n - 1; i >= 0; i--)
                _high[i] = i < n - 1 ? Math.Min(_row[i].High, _high[i + 1] - Between(i + 1)) : _row[i].High;

            _blocks.Clear();
            double offset = 0;
            for (int i = 0; i < n; i++)
            {
                if (i > 0) offset += Between(i);
                var block = new Block { Sum = _row[i].X - offset, Weight = 1, Count = 1 };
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
            offset = 0;
            foreach (var block in _blocks)
                for (int k = 0; k < block.Count; k++, index++)
                {
                    if (index > 0) offset += Between(index);
                    _want[index] = block.Sum / block.Weight + offset;
                }
            // 두 한계 모두 틈을 지키고 있어 그 안으로 자르기만 해도 서로 겹치지 않는다.
            for (int i = 0; i < n; i++) _row[i].Place = (float)Math.Min(Math.Max(_want[i], _low[i]), _high[i]);
            return true;
        }

        private double Between(int i) => (_row[i - 1].Width + _row[i].Width) * .5 + GapOf(_row[i - 1], _row[i]);

        private static Rect SoloArea(ChatSpot spot) => new Rect(spot.Place - spot.Width * .5f, spot.Top, spot.Width, spot.Height);

        // ---- 묶음

        // 묶음에 닿은 말풍선이나 다른 묶음을 하나로 합친다. 합친 것이 있으면 true.
        private bool JoinTouching()
        {
            for (int g = 0; g < _groups.Count; g++)
            {
                var group = _groups[g];
                if (group.Hidden) continue;
                foreach (var spot in _solo)
                {
                    bool together = false;
                    foreach (var member in group.Members) together |= WereTogether(member, spot);
                    if (!Near(group.Area, SoloArea(spot), together)) continue;
                    _solo.Remove(spot);
                    group.Members.Add(spot);
                    PlaceBundle(group);
                    return true;
                }
                for (int i = g + 1; i < _groups.Count; i++)
                {
                    var other = _groups[i];
                    if (other.Hidden) continue;
                    bool together = false;
                    foreach (var a in group.Members)
                        foreach (var b in other.Members) together |= WereTogether(a, b);
                    if (!Near(group.Area, other.Area, together)) continue;
                    group.Members.AddRange(other.Members);
                    _groups.RemoveAt(i);
                    Free(other);
                    PlaceBundle(group);
                    return true;
                }
            }
            return false;
        }

        private bool Near(Rect a, Rect b, bool together)
        {
            float gap = (together ? Gap + Sticky : Gap) * _s;
            return a.xMin < b.xMax + gap && b.xMin < a.xMax + gap && a.yMin < b.yMax + gap && b.yMin < a.yMax + gap;
        }

        private void PlaceBundle(ChatGroup group)
        {
            PickAnchor(group);
            var anchor = group.Anchor;
            var near = group.Nearest;
            group.Lines.Clear();
            group.Writer = null;
            float bottom = float.MaxValue, left = float.MaxValue, right = float.MinValue;
            foreach (var member in group.Members)
            {
                if (member.HasText) group.Lines.Add(member);
                if (member.Writing && (group.Writer == null || WriterDistance(member) < WriterDistance(group.Writer))) group.Writer = member;
                // 묶인 사람들의 이름표를 모두 피해 그 위에서 시작한다.
                bottom = Mathf.Min(bottom, member.Bottom - member.Lift);
                left = Mathf.Min(left, member.X);
                right = Mathf.Max(right, member.X);
            }
            // 한 사람 위에 뜨면 그 사람 말처럼 보이므로 묶인 사람들의 가운데에 띄운다.
            group.Center = (left + right) * .5f;
            group.Lines.Sort(NewestFirst);
            group.Bottom = bottom;

            float s = near.Scale, cloudBottom = anchor.Lift > 0f ? anchor.Bottom : bottom;
            float margin = (anchor.Hidden ? Edge + Return : Edge) * _s;
            int least = group.Writer != null || anchor.Lift > 0f ? 0 : 1;
            // 자리가 없으면 가장 오래된 말부터 뺀다.
            for (int count = Mathf.Min(group.Lines.Count, ChatRules.BundleLines); count >= least; count--)
            {
                float width = anchor.LiftWidth, top = bottom;
                if (group.Writer != null)
                {
                    var size = _cloudSize(group.Writer, near);
                    width = Mathf.Max(width, size.x);
                    top -= size.y + (count > 0 ? ChatArt.LineGap(s) : 0f);
                }
                for (int i = 0; i < count; i++)
                {
                    var size = _lineSize(group.Lines[i], near);
                    width = Mathf.Max(width, size.x);
                    top -= size.y + (i > 0 ? ChatArt.LineGap(s) : 0f);
                }
                width += BundleSpare * s;
                if (top < margin || !FindFree(group.Center, width * .5f, width, top, cloudBottom, margin, out float low, out float high)) continue;
                float x = Mathf.Clamp(group.Center, low, high);
                group.Area = new Rect(x - width * .5f, top, width, cloudBottom - top);
                group.Lines.RemoveRange(count, group.Lines.Count - count);
                group.Hidden = false;
                return;
            }
            group.Hidden = true;
        }

        private static float WriterDistance(ChatSpot spot) => spot.Distance - (spot.Writer ? WriterHold : 0f);

        // 미끄러지던 자리를 이어 갈 사람. 내가 있으면 나, 없으면 가장 가까운 사람. 이미 기준이던 사람이 있으면 묶음이 풀릴 때까지 그대로 둬 튀지 않게 한다.
        private static void PickAnchor(ChatGroup group)
        {
            ChatSpot near = null, kept = null;
            foreach (var member in group.Members)
            {
                if (near == null || member.Distance < near.Distance) near = member;
                if (member.Anchor && (kept == null || member.Distance < kept.Distance)) kept = member;
            }
            group.Nearest = near;
            group.Anchor = near.Mine || kept == null ? near : kept;
        }

        // ---- 다음 프레임을 위해 적어 두기

        private void Remember()
        {
            foreach (var spot in _order)
            {
                spot.Bundle = 0;
                spot.Anchor = spot.Writer = false;
                spot.Hidden = true;
            }
            for (int g = _groups.Count - 1; g >= 0; g--)
            {
                var group = _groups[g];
                if (group.Bundled)
                {
                    _lastBundle++;
                    foreach (var member in group.Members)
                    {
                        member.Bundle = _lastBundle;
                        // 화면에 자리가 아예 없어 숨은 묶음은 자리가 나면 다시 나온다. 밀려난 말만 아주 치운다.
                        if (!group.Hidden && member.HasText && !group.Lines.Contains(member)) member.Dropped = true;
                    }
                    group.Anchor.Anchor = true;
                    if (group.Writer != null) group.Writer.Writer = true;
                }
                if (group.Hidden)
                {
                    _groups.RemoveAt(g);
                    Free(group);
                    continue;
                }
                foreach (var member in group.Members) member.Hidden = false;
            }
            foreach (var spot in _order)
                if (spot.Hidden) spot.Shown = false;
        }

        // ---- 미끄러지기

        // 새 자리로 부드럽게 옮긴다. 가는 길에 다른 말풍선이나 UI와 겹치면 바로 새 자리로 보낸다.
        private void SlideAll(float slide)
        {
            foreach (var group in _groups)
            {
                var anchor = group.Anchor;
                float target = Target(group);
                bool same = anchor.Shown && anchor.ShownBundled == group.Bundled;
                anchor.Slide = same ? Mathf.Lerp(anchor.Slide, target, slide) : target;
                if (group.Bundled) continue;
                // 말이 바뀌어 폭이 줄면 미끄러지는 동안에도 절반을 넘지 않게 한다.
                float half = group.Area.width * .5f;
                anchor.Slide = Mathf.Clamp(anchor.Slide, -half, half);
            }
            for (bool moved = true; moved;)
            {
                moved = false;
                foreach (var group in _groups)
                {
                    if (group.Anchor.Slide == Target(group)) continue;
                    var area = SlidArea(group);
                    bool hit = area.xMin < 0f || area.xMax > _width;
                    foreach (var rect in _hud) hit |= area.Overlaps(rect);
                    foreach (var other in _groups)
                    {
                        if (other == group || !area.Overlaps(SlidArea(other))) continue;
                        hit = true;
                        other.Anchor.Slide = Target(other);
                    }
                    if (!hit) continue;
                    group.Anchor.Slide = Target(group);
                    moved = true;
                }
            }
            foreach (var group in _groups)
            {
                foreach (var member in group.Members) member.Shown = false;
                group.Anchor.Shown = true;
                group.Anchor.ShownBundled = group.Bundled;
            }
        }

        private static float Target(ChatGroup group) => group.Area.center.x - group.Anchor.X;

        /// <summary>지금 실제로 그릴 자리.</summary>
        internal static Rect SlidArea(ChatGroup group)
        {
            var area = group.Area;
            area.x = group.Anchor.X + group.Anchor.Slide - area.width * .5f;
            return area;
        }

        private ChatGroup Take() => _pool.Count > 0 ? _pool.Pop() : new ChatGroup();

        private void Free(ChatGroup group)
        {
            group.Members.Clear();
            group.Lines.Clear();
            group.Anchor = group.Nearest = group.Writer = null;
            group.Bundled = group.Hidden = false;
            _pool.Push(group);
        }
    }
}
