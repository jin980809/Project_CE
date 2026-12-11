using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 저장 파일에 위치·회전을 짧은 숫자 배열로 적고 읽는다. 위치 [x,y,z], 회전 [x,y,z,w].
    /// 읽을 때 개수가 모자라거나 NaN·무한대가 있으면 false → 그 줄은 건너뛴다(망가진 값으로 건물을 놓지 않게).
    /// </summary>
    public static class SaveVectors
    {
        public static float[] Write(Vector3 v) => new[] { v.x, v.y, v.z };

        public static float[] Write(Quaternion q) => new[] { q.x, q.y, q.z, q.w };

        public static bool TryRead(float[] a, out Vector3 v)
        {
            v = default;
            if (a == null || a.Length != 3 || !Finite(a)) return false;
            v = new Vector3(a[0], a[1], a[2]);
            return true;
        }

        public static bool TryRead(float[] a, out Quaternion q)
        {
            q = Quaternion.identity;
            if (a == null || a.Length != 4 || !Finite(a)) return false;
            var raw = new Quaternion(a[0], a[1], a[2], a[3]);
            float length = Mathf.Sqrt(raw.x * raw.x + raw.y * raw.y + raw.z * raw.z + raw.w * raw.w);
            if (length < .5f || length > 1.5f) return false;
            q = new Quaternion(raw.x / length, raw.y / length, raw.z / length, raw.w / length);
            return true;
        }

        public static bool Finite(float f) => !float.IsNaN(f) && !float.IsInfinity(f);

        private static bool Finite(float[] a)
        {
            foreach (var f in a)
                if (!Finite(f)) return false;
            return true;
        }
    }
}
