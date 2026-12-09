using System;

namespace ProjectCE.Features.HostAuthority
{
    /// <summary>
    /// 방장이 믿는 참가자 한 명의 위치(B1). 참가자 위치는 그 사람 PC가 보내는 값(NetworkTransform 클라이언트 권한)이라,
    /// 그대로 쓰면 순간이동으로 모든 거리 판정을 넘을 수 있다.
    ///
    /// 그래서 방장은 보고된 위치를 바로 따르지 않고, 수평으로는 한 프레임에 <see cref="MaxSpeed"/>만큼만 따라간다.
    /// 높이는 그대로 따른다(떨어지기·사다리·물에 들어가기). 거리 판정은 이 위치로 한다.
    /// 게임 안의 짧은 이동(텐트 드나들기, 쓰러졌다 깨기)은 몇 초 안에 따라잡으므로 따로 알려 줄 필요가 없다.
    ///
    /// Unity 없이 도는 순수 코드다(서버 테스트 프로젝트에서 자동 테스트).
    /// </summary>
    public sealed class TrustedPosition
    {
        /// <summary>방장이 따라가는 최대 수평 속도(m/s). 달리기 5.6m/s + 접속이 느려 한 번에 몰려 오는 것 대비 여유.</summary>
        public const float MaxSpeed = 9f;

        /// <summary>보고 위치가 믿는 위치보다 이만큼(m) 넘게 앞서면 순간이동으로 보고 한 번 기록한다.</summary>
        public const float JumpWarn = 15f;

        public bool Known { get; private set; }
        public float X { get; private set; }
        public float Y { get; private set; }
        public float Z { get; private set; }

        /// <summary>지금 보고 위치가 믿는 위치보다 수평으로 얼마나 앞서 있는지(m).</summary>
        public float Lag { get; private set; }

        private bool _warned;

        /// <summary>
        /// 새 보고 위치를 받는다. 처음이면 그 자리를 믿는다(섬에 들어온 자리).
        /// 순간이동으로 보이는 순간(앞서기 시작함)에만 true를 돌려준다(로그를 한 번만 남기려고).
        /// </summary>
        public bool Follow(float x, float y, float z, float dt)
        {
            if (float.IsNaN(x) || float.IsNaN(y) || float.IsNaN(z) || float.IsInfinity(x) || float.IsInfinity(y) || float.IsInfinity(z))
                return false;
            if (!Known)
            {
                Set(x, y, z);
                return false;
            }
            float dx = x - X, dz = z - Z;
            float gap = (float)Math.Sqrt(dx * dx + dz * dz);
            float step = MaxSpeed * Math.Max(0f, dt);
            if (gap <= step)
            {
                X = x;
                Z = z;
            }
            else
            {
                X += dx / gap * step;
                Z += dz / gap * step;
            }
            Y = y;
            Lag = Math.Max(0f, gap - step);
            bool jumped = Lag > JumpWarn && !_warned;
            if (Lag > JumpWarn) _warned = true;
            else if (Lag < 1f) _warned = false;
            return jumped;
        }

        /// <summary>방장이 아는 이동(섬 입장 자리 등)으로 바로 옮긴다.</summary>
        public void Set(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
            Lag = 0f;
            Known = true;
            _warned = false;
        }
    }
}
