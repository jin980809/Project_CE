using System;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 저장된 밝힌 지도(<see cref="MapReveal.ToBytes"/> 형식) 하나를 읽기만 하는 사본.
    /// MapReveal은 지금 섬에 있는 내 지도 하나만 다루므로, 섬에 들어가기 전(대기실)에는 이것으로 읽는다.
    /// 바뀌지 않아서 다른 스레드에서 읽어도 된다.
    /// </summary>
    public sealed class MapRevealSnapshot
    {
        private readonly byte[] _data;
        private readonly int _width, _height;

        private MapRevealSnapshot(byte[] data, int width, int height)
        {
            _data = data;
            _width = width;
            _height = height;
        }

        /// <summary>형식이 다르거나 깨졌으면 null.</summary>
        public static MapRevealSnapshot Parse(byte[] data)
        {
            if (data == null || data.Length < MapReveal.HeaderSize || data[0] != MapReveal.Format)
            {
                return null;
            }

            int width = data[1] | (data[2] << 8), height = data[3] | (data[4] << 8);
            return width > 0 && height > 0 && data.Length == MapReveal.HeaderSize + (width * height + 7) / 8
                ? new MapRevealSnapshot((byte[])data.Clone(), width, height)
                : null;
        }

        /// <summary>이 크기(m)의 섬에서 만든 지도인지. 칸 수가 다르면 다른 섬의 것이다.</summary>
        public bool Fits(Rect area) =>
            _width == Mathf.CeilToInt(area.width / MapReveal.CellSize) && _height == Mathf.CeilToInt(area.height / MapReveal.CellSize);

        /// <summary>지도 왼쪽 아래에서 (x, z)m 떨어진 곳을 밝힌 정도(0~1). 인게임 지도처럼 칸 사이를 부드럽게 잇는다.</summary>
        public float Sample(float x, float z)
        {
            float fx = x / MapReveal.CellSize - .5f, fy = z / MapReveal.CellSize - .5f;
            int cx = (int)Math.Floor(fx), cy = (int)Math.Floor(fy);
            float tx = fx - cx, ty = fy - cy;
            float bottom = Mathf.Lerp(Weight(cx, cy), Weight(cx + 1, cy), tx);
            float top = Mathf.Lerp(Weight(cx, cy + 1), Weight(cx + 1, cy + 1), tx);
            return Mathf.Lerp(bottom, top, ty);
        }

        private float Weight(int x, int y)
        {
            if (x < 0 || y < 0 || x >= _width || y >= _height)
            {
                return 0f;
            }

            var i = y * _width + x;
            return (_data[MapReveal.HeaderSize + (i >> 3)] & (1 << (i & 7))) != 0 ? 1f : 0f;
        }
    }
}
