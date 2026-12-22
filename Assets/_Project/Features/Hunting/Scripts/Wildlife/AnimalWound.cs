using ProjectCE.Features.Survival;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 늑대·사슴·멧돼지의 체력과 출혈.
    /// - 맞고 살아남으면 출혈이 걸린다(이미 걸렸으면 시간이 처음으로). BleedSeconds 동안 최대 체력의 BleedShare(10%)가 천천히 줄고,
    ///   그동안 움직이면 생존자처럼 바닥에 핏자국(BloodTrail)이 남는다.
    /// - 출혈이 끝나면 생존자처럼 저절로 체력이 찬다(생존자는 최대 100에 초당 0.5 → 같은 비율로 초당 최대 체력의 RegenShare).
    /// - 출혈만으로는 죽지 않는다. 죽음은 방장이 Hit에서만 판정해 참가자에게 알리기 때문에, 저절로 죽으면 참가자 화면과 어긋난다.
    /// 체력 계산은 방장(혼자 플레이 포함)만 한다. 참가자 화면은 방장이 동작 번호에 실어 보낸 출혈 여부(BleedBit)로 핏자국만 그린다.
    /// </summary>
    public sealed class AnimalWound : System.IDisposable
    {
        /// <summary>네트워크로 보내는 동작 번호(Act)에서 출혈 여부를 싣는 비트. 상태 번호는 이보다 작아야 한다.</summary>
        public const byte BleedBit = 0x80;

        // 수치는 아직 기획 확정 전이라 임시값. 확정되면 기획 시트 Animal/StatusEffect로 옮긴다.
        const float BleedShare = .1f, BleedSeconds = 10f;
        const float RegenShare = .005f;
        // 출혈로 줄어도 최대 체력의 이만큼은 남긴다(위 이유로 출혈로는 죽지 않게).
        const float MinShare = .05f;

        readonly IslandField island;
        readonly float max;
        BloodTrail trail;
        float bleedLeft;
        bool shownBleeding;

        public AnimalWound(IslandField island, float max)
        {
            this.island = island;
            this.max = max;
            Health = max;
        }

        public float Health { get; private set; }
        public bool Bleeding => bleedLeft > 0 || shownBleeding;

        /// <summary>시트 Animal 표의 HP(x100). 줄이 없거나 비어 있으면 fallback.</summary>
        public static int SheetHealth(int animalId, int fallback) =>
            ProjectCE.Core.Tables.Animal.TryGet(animalId, out var row) && row.HP > 0 ? Mathf.RoundToInt(row.HP.Value / 100f) : fallback;

        /// <summary>방장: 맞음. 살아남으면 출혈이 처음부터 다시 시작된다. 죽었으면 true.</summary>
        public bool Hurt(float amount)
        {
            Health -= amount;
            if (Health <= 0)
            {
                Kill();
                return true;
            }
            bleedLeft = BleedSeconds;
            return false;
        }

        public void Kill()
        {
            Health = 0;
            bleedLeft = 0;
            shownBleeding = false;
        }

        /// <summary>참가자: 방장이 알려 준 출혈 여부(핏자국만 그린다).</summary>
        public void ShowBleeding(bool bleeding) => shownBleeding = bleeding;

        /// <summary>참가자: 방장에게서 받은 동작 번호에서 출혈 비트를 읽고 떼어 낸 상태 번호를 돌려준다.</summary>
        public byte ReadAct(byte act)
        {
            ShowBleeding((act & BleedBit) != 0);
            return (byte)(act & ~BleedBit);
        }

        /// <summary>방장: 상태 번호에 출혈 비트를 실어 보낸다.</summary>
        public byte WriteAct(byte state) => (byte)(Bleeding ? state | BleedBit : state);

        /// <summary>매 프레임 부른다(죽은 뒤에도: 남은 핏자국이 흐려져야 한다). feet는 발 위치.</summary>
        public void Tick(float dt, Vector3 feet, bool alive)
        {
            if (alive && bleedLeft > 0)
            {
                float lost = max * BleedShare / BleedSeconds * Mathf.Min(dt, bleedLeft);
                bleedLeft -= dt;
                // 이미 바닥값 아래면 더 줄이지 않는다.
                Health = Mathf.Max(Mathf.Min(Health, max * MinShare), Health - lost);
            }
            else if (alive && Health < max) Health = Mathf.Min(max, Health + max * RegenShare * dt);

            bool drip = alive && Bleeding;
            if (trail == null)
            {
                // 피를 한 번도 안 흘린 동물은 핏자국 메시를 만들지 않는다.
                if (!drip) return;
                trail = new BloodTrail(island.StandMask);
            }
            trail.Tick(dt, feet, drip, true);
        }

        public void Dispose() => trail?.Dispose();
    }
}
