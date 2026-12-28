using System.Collections.Generic;
using ProjectCE.Core;
using ProjectCE.Features.Survival;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 늑대(FieldWolf)를 섬에 두고 움직이는 부분. 멧돼지와 같은 방식이라 맞히기·손질·멀티 동기화는 멧돼지 옆에 한 줄씩 붙어 있고,
    // 늑대만의 목록·만들기·치우기는 여기에 모은다. IslandField.cs가 길어서 나눴다.
    public sealed partial class IslandField
    {
        // preview/animal(12-15): Animal pack 늑대. 예전 CastEmber 모델은 "Hunting/Models/FieldWolf".
        const string WolfModel = "Hunting/Models/Pack/Wolf/Wolf_Rig";
        // 늑대 굴 우두머리 모델(CastEmber 우두머리 늑대 156cm, 12-17). 없으면 보통 늑대를 키우고 털만 칠한다.
        const string AlphaWolfModel = "Hunting/Models/AlphaWolf/CastEmber_AlphaWolf_156cm";

        GameObject AlphaModel()
        {
            var prefab = Resources.Load<GameObject>(AlphaWolfModel);
            if (!prefab)
            {
                Debug.LogWarning("[Wolf] 우두머리 모델(" + AlphaWolfModel + ")이 없어 보통 늑대를 키워 씁니다.");
                return null;
            }
            return Instantiate(prefab);
        }
        // CastEmber 늑대는 원본 크기가 작아서(어깨 약 0.45m) 1.5배로 키운다. 걸음 박자·화살 판정·랙돌은 몸 크기를 따라간다.
        const float WolfScale = 1.5f;

        readonly List<FieldWolf> wolves = new List<FieldWolf>();
        Transform wolfRoot;
        int wolfCount;

        // 장면에 둔 늑대 자리(HuntSpot Wolf)마다 한 마리. 서식지 모드에서는 WildlifeSpawner가 가끔 내보낸다.
        void SpawnWolves()
        {
            if (!Resources.Load<GameObject>(WolfModel)) throw new System.InvalidOperationException("FieldWolf model missing");
            wolfRoot = new GameObject("Field wolves").transform;
            wolfRoot.SetParent(transform, false);
            if (RemoteWildlife) return;
            foreach (var (centre, radius) in Spots(HuntSpot.Kind.Wolf))
            {
                var offset = Random.insideUnitCircle * radius;
                if (OpenGround(centre + new Vector3(offset.x, 0, offset.y), out var ground, out var normal))
                    AddWolf(ground, Random.Range(0f, 360f));
            }
        }

        void TickWolves(float dt)
        {
            foreach (var wolf in wolves)
            {
                if (RemoteWildlife && !wolf.Dead)
                {
                    wolf.Follow(dt);
                    continue;
                }
                // 굴 도입 연출에 맞춰 걸어 나오는 중. 혼자면 연출 동안 시간이 멈추므로 연출 시간으로 움직인다.
                if (wolf.Emerging)
                {
                    wolf.TickEmerge(GimmickCutscene.DeltaTime);
                    continue;
                }
                // 굴 안에 숨은 우두머리: 굴 BossChaseRange 안에 사람이 오면 달려 나온다.
                if (wolf.Lurking)
                {
                    if (BossTarget(wolf, out _, out _)) wolf.Emerge(true);
                    else wolf.TickLurk(dt);
                    continue;
                }
                // 노릴 사람 고르기는 멧돼지와 같다(쓰러지지 않은 사람 중 가장 가까운 사람). 굴 우두머리는 굴을 지키는 규칙을 따른다(IslandField.Boss).
                bool targetRunning, targetable;
                Vector3 target;
                if (wolf.Alpha && BossTarget(wolf, out target, out targetRunning)) { targetable = true; wolf.Hunt(true); }
                else
                {
                    target = BoarTarget(wolf.Body.position, out targetRunning, out targetable, wolf.Unaware);
                    if (wolf.Alpha) wolf.Hunt(false);
                }
                wadeDeep = !wolf.Unaware;
                wolf.Tick(dt, target, targetRunning, targetable);
                wadeDeep = false;
            }
            TickBossHealth();
        }

        void AddWolf(Vector3 point, float yaw)
        {
            var forward = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
            AddWolfAt(point, Quaternion.LookRotation(Vector3.ProjectOnPlane(forward, Vector3.up), Vector3.up));
        }

        FieldWolf AddWolfAt(Vector3 point, Quaternion rotation)
        {
            var body = new GameObject("Wolf " + (++wolfCount)).transform;
            body.SetParent(wolfRoot, false);
            body.SetPositionAndRotation(point, rotation);
            body.localScale = Vector3.one * WolfScale;
            // 늑대는 자기 머티리얼(PackWolf, 텍스처 털)을 그대로 쓴다. 팔레트 머티리얼로 바꾸지 않는다.
            var model = Instantiate(Resources.Load<GameObject>(WolfModel), body, false);
            var wolf = new FieldWolf(this, body, model, fur);
            wolves.Add(wolf);
            wolf.NetId = Announce(WildlifeKind.Wolf, wolf, body);
            return wolf;
        }

        // 무리 한 떼: point 둘레에 count마리. 첫 마리가 우두머리. home·radius는 무리가 돌아다니는 영역.
        // alpha면 첫 마리를 늑대 굴 우두머리(크고 털 색이 다름, GDD 4-1)로 만들고 참가자에게 번호를 알린다.
        internal int AddWolfPack(Vector3 point, Vector3 home, float radius, int count, bool resident = false, bool alpha = false, float nightRadius = 0) =>
            MakeWolfPack(point, home, radius, count, resident, alpha, nightRadius).Members.Count;

        WolfPack MakeWolfPack(Vector3 point, Vector3 home, float radius, int count, bool resident, bool alpha, float nightRadius = 0)
        {
            var pack = new WolfPack(home, radius, nightRadius) { Resident = resident };
            float yaw = Random.Range(0f, 360f);
            for (int i = 0; i < count; i++)
            {
                var at = i == 0 ? point : point + Quaternion.Euler(0, yaw + i * 120, 0) * Vector3.forward * PackSpread;
                if (!OpenGround(at, out var ground, out _)) continue;
                var wolf = AddWolfAt(ground, Quaternion.Euler(0, yaw + Random.Range(-25f, 25f), 0));
                wolf.Pack = pack;
                pack.Members.Add(wolf);
                if (!alpha || pack.Members.Count != 1) continue;
                wolf.MakeAlpha(AlphaModel());
                wolf.ScaleBossHealth(1 + peers.Count);
                GimmickStates.Set(GimmickKeys.WolfAlphaHurt, 0);
                // 혼자 플레이는 번호가 0이라 알릴 것이 없다.
                if (wolf.NetId != 0) GimmickStates.Set(GimmickKeys.WolfAlphaId, (int)wolf.NetId);
            }
            return pack;
        }

        // ---- 늑대 굴 우두머리 (GDD 4-1, 12-16) ----

        /// <summary>방장(혼자): 우두머리 늑대가 잡혔다.</summary>
        internal event System.Action<FieldWolf> AlphaKilled;
        /// <summary>방장에서 동물이 잡혔다(늑대·멧돼지·사슴 등). 서식지 아침 리스폰이 잡힌 수를 센다(12-17).</summary>
        internal event System.Action<object> WildKilled;

        void RaiseAlphaKilled(FieldWolf wolf) => AlphaKilled?.Invoke(wolf);

        /// <summary>살아 있는 우두머리 늑대가 있는지.</summary>
        internal bool AlphaAlive()
        {
            foreach (var w in wolves)
                if (w.Alpha && !w.Dead) return true;
            return false;
        }

        /// <summary>
        /// 우두머리가 잡혔다: den에서 radius 안의 살아 있는 늑대가 모두 굴에서 멀어지는 쪽으로 달아난다.
        /// 달아난 늑대는 굴에서 FleeHome(m) 떨어진 곳을 새 영역으로 삼아 머물고, 멀리 떠나면 보통 동물처럼 치운다. fled에 담는다.
        /// </summary>
        internal void ScatterWolves(Vector3 den, float radius, List<FieldWolf> fled)
        {
            const float FleeSeconds = 7f, FleeCalm = 45f, FleeHome = 130f, FleeHomeRadius = 40f;
            fled.Clear();
            var packs = new Dictionary<WolfPack, WolfPack>();
            foreach (var w in wolves)
            {
                if (w.Dead || FlatGap(w.Body.position, den) > radius * radius) continue;
                w.Flee(den, FleeSeconds, FleeCalm);
                fled.Add(w);
                // 무리째 굴 반대쪽 새 영역으로 옮긴다(우두머리가 다시 굴로 데려가지 않게).
                var old = w.Pack;
                if (old == null || !packs.TryGetValue(old, out var moved))
                {
                    var away = w.Body.position - den; away.y = 0;
                    away = away.sqrMagnitude > 1e-4f ? away.normalized : Vector3.forward;
                    moved = new WolfPack(den + away * FleeHome, FleeHomeRadius);
                    if (old != null) packs[old] = moved;
                }
                old?.Members.Remove(w);
                w.Pack = moved;
                moved.Members.Add(w);
            }
        }

        /// <summary>around에서 radius 안의 살아 있는 늑대를 into에 담는다(새끼가 다쳐 굴 둘레 무리를 부를 때).</summary>
        internal void CollectWolves(Vector3 around, float radius, List<FieldWolf> into)
        {
            into.Clear();
            foreach (var w in wolves)
                if (!w.Dead && FlatGap(w.Body.position, around) <= radius * radius) into.Add(w);
        }

        /// <summary>
        /// 늑대 굴 통을 든 사람을 쫓는 무리를 point 근처에 count마리 내보낸다(영역 = 굴 둘레 radius). 내보낸 늑대를 into에 더한다.
        /// </summary>
        internal void SpawnChasers(Vector3 point, Vector3 den, float radius, int count, List<FieldWolf> into)
        {
            if (!OpenGround(point, out var ground, out _)) return;
            into.AddRange(MakeWolfPack(ground, den, radius, count, true, false).Members);
        }

        // 참가자: 방장이 정한 우두머리 번호가 오면 그 늑대를 우두머리 모습으로 바꾼다.
        void OnGimmickChanged(string key, int value, bool live)
        {
            if (key != GimmickKeys.WolfAlphaId || value == 0 || !RemoteWildlife) return;
            foreach (var w in wolves)
                if (w.NetId == value && !w.Alpha) w.MakeAlpha(AlphaModel());
        }

        void MarkRemoteAlpha(FieldWolf wolf)
        {
            int alpha = GimmickStates.Get(GimmickKeys.WolfAlphaId);
            if (alpha != 0 && wolf.NetId == alpha && !wolf.Alpha) wolf.MakeAlpha(AlphaModel());
        }

        // 무리를 처음 둘 때 늑대 사이 거리(m).
        const float PackSpread = 2.5f;
        // 늑대가 들어가지 않는 곳: 켜진 불(모닥불·횃불 등 FireSource)에서 FireRepel(m) 안.
        const float FireRepel = 8;

        /// <summary>늑대가 다가가지 않는 자리(켜진 불 곁, 짐승이 못 들어가는 깊은 연못 물)면 true.</summary>
        internal bool Repels(Vector3 point)
        {
            if (DeepWater(point)) return true;
            var fires = FireSource.All;
            for (int i = 0; i < fires.Count; i++)
                if (fires[i].Lit && FlatGap(fires[i].Position, point) < FireRepel * FireRepel) return true;
            return false;
        }

        // 다른 PC 생존자들의 핏자국(로컬 멀티의 아바타가 넣고 뺀다). 짐승을 움직이는 방장이 늑대에게 맡게 한다(12-28).
        readonly List<BloodTrail> peerTrails = new List<BloodTrail>();

        public void AddPeerTrail(BloodTrail trail)
        {
            if (trail != null && !peerTrails.Contains(trail)) peerTrails.Add(trail);
        }

        public void RemovePeerTrail(BloodTrail trail) => peerTrails.Remove(trail);

        /// <summary>
        /// 생존자들이 남긴 핏방울 중 around에서 range 안, youngerThan초보다 새로운 것 가운데 가장 새로운 방울(기획 시트 Animal: 늑대 TrackBlood).
        /// trail이 null이면 모두의 핏자국에서 찾아 그 주인의 자국을 trail에 담고, 아니면 그 자국만 이어서 본다. 불 곁·깊은 물의 방울은 무시한다.
        /// </summary>
        internal bool BloodScent(Vector3 around, float range, float youngerThan, ref BloodTrail trail, out Vector3 point, out float age)
        {
            point = default;
            age = float.MaxValue;
            if (trail != null) return trail.Freshest(around, range, youngerThan, out point, out age) && !Repels(point);
            for (int i = -1; i < peerTrails.Count; i++)
            {
                var one = i < 0 ? bloodTrail : peerTrails[i];
                if (one == null || !one.Freshest(around, range, youngerThan, out var at, out float old) || old >= age || Repels(at)) continue;
                trail = one;
                point = at;
                age = old;
            }
            return trail != null;
        }

        /// <summary>
        /// around에서 range 안의 가장 가까운 동물 사체나 손질한 자리(피가 마르기 전). 늑대 사체는 동족이라 뺀다. 허리에 맨 것, 불 곁, 깊은 물,
        /// 이미 다녀간 자리(seen에서 seenGap 안)도 뺀다.
        /// </summary>
        internal bool CarcassScent(Vector3 around, float range, List<Vector3> seen, float seenGap, out Vector3 point)
        {
            var best = default(Vector3);
            float bestGap = range * range;
            void Consider(Vector3 at)
            {
                float gap = FlatGap(at, around);
                if (gap >= bestGap) return;
                foreach (var s in seen)
                    if (FlatGap(at, s) < seenGap * seenGap) return;
                if (Repels(at)) return;
                bestGap = gap;
                best = at;
            }
            foreach (var d in deer) if (d.Lying) Consider(d.Center);
            foreach (var b in boars) if (b.Lying) Consider(b.Center);
            foreach (var h in hares) if (h.state == HareState.Dead) Consider(h.ragdoll.Center);
            foreach (var r in rats) if (r.Lying) Consider(r.Center);
            if (remains != null)
            {
                scentPiles.Clear();
                remains.CollectFresh(scentPiles);
                foreach (var p in scentPiles) Consider(p);
            }
            point = best;
            return bestGap < range * range;
        }

        readonly List<Vector3> scentPiles = new List<Vector3>();

        void RemoveWolf(FieldWolf w)
        {
            w.Pack?.Members.Remove(w);
            for (int i = arrows.Count - 1; i >= 0; i--)
                if (arrows[i].wolf == w) arrows.RemoveAt(i);
            wolves.Remove(w);
            Forget(w.NetId);
            w.Dispose();
            // 박힌 화살은 뼈의 자식이라 같이 사라진다.
            Destroy(w.Body.gameObject);
        }

        /// <summary>늑대 서식지에 사는 살아 있는 늑대 수. 사람을 쫓아 멀리 간 것도 세고, 방장이 바뀌어 소속을 잃은 것은 굴 둘레에서 센다.</summary>
        internal int CountResidentWolves(Vector3 den, float radius)
        {
            int count = 0;
            foreach (var w in wolves)
                if (!w.Dead && (w.Pack != null && w.Pack.Resident || FlatGap(w.Body.position, den) < radius * radius)) count++;
            return count;
        }

        /// <summary>살아 있는 늑대 수 (평면 거리 radius 안).</summary>
        internal int CountWolves(Vector3 around, float radius)
        {
            int count = 0;
            foreach (var w in wolves)
                if (!w.Dead && FlatGap(w.Body.position, around) < radius * radius) count++;
            return count;
        }

        /// <summary>point 근처의 탁 트인 땅에 늑대를 내보낸다. 자리가 없으면 false.</summary>
        internal bool SpawnWolfNear(Vector3 point)
        {
            if (!OpenGround(point, out var ground, out _)) return false;
            AddWolf(ground, Random.Range(0f, 360f));
            return true;
        }

        /// <summary>point 근처에 count마리 무리를 내보낸다(영역 home·radius, resident면 늑대 서식지 상주 무리). 한 마리도 못 두면 false.</summary>
        internal bool SpawnWolfPackNear(Vector3 point, Vector3 home, float radius, int count, bool resident = false, bool alpha = false, float nightRadius = 0)
        {
            if (!OpenGround(point, out var ground, out _)) return false;
            return AddWolfPack(ground, home, radius, count, resident, alpha, nightRadius) > 0;
        }

        /// <summary>point 근처에 count마리 상주 무리를 내보내고 그 무리를 돌려준다(늑대 굴 순찰 구역). 자리가 없으면 null.</summary>
        internal WolfPack SpawnWolfPackAt(Vector3 point, Vector3 home, float radius, int count, float nightRadius)
        {
            if (!OpenGround(point, out var ground, out _)) return null;
            var pack = MakeWolfPack(ground, home, radius, count, true, false, nightRadius);
            return pack.Members.Count > 0 ? pack : null;
        }

        void DespawnWolvesBeyond(Vector3 from, float r2)
        {
            for (int i = wolves.Count - 1; i >= 0; i--)
            {
                var w = wolves[i];
                // 상주 무리는 더 멀리 떠나야 치운다(서식지에 늘 늑대가 보이게).
                float limit = w.Pack != null && w.Pack.Resident ? Mathf.Max(r2, WolfPack.ResidentKeep * WolfPack.ResidentKeep) : r2;
                if (!w.Dead && FarFromAll(w.Body.position, from, limit) && !InView(w.Body.position)) RemoveWolf(w);
            }
        }

        // 쓰러진 늑대 중 손이 닿는 가장 가까운 것. 멧돼지처럼 몸이 커서 몸통 중심이 조금 멀어도 닿는다.
        void NearestWolfCarcass(ref object best, ref float bestGap)
        {
            foreach (var w in wolves)
            {
                if (!w.Lying || Mathf.Abs(w.Center.y - _player.position.y) > PickHeight) continue;
                float reach = Mathf.Max(0, Mathf.Sqrt(Gap(w.Center)) - BoarReachBonus), gap = reach * reach;
                if (!Facing(w.Center, reach)) continue;
                if (gap >= bestGap) continue;
                bestGap = gap;
                best = w;
            }
        }

        // 창 찌르기가 닿는 늑대. 멧돼지처럼 몸통·코 중 가까운 쪽으로 재고, 몸통 쪽 점으로 맞힌다(창은 몸통 1).
        bool MeleeHitWolves(Vector3 origin, Vector3 ahead, Vector3 blow, ref Vector3 struck)
        {
            bool any = false;
            for (int i = 0; i < wolves.Count; i++)
            {
                var w = wolves[i];
                if (w.Dead) continue;
                var at = (w.Nose - origin).sqrMagnitude < (w.Body.position - origin).sqrMagnitude ? w.Nose : w.Body.position;
                if (!InSwing(at, origin, ahead)) continue;
                struck = w.Body.position + Vector3.up * .4f;
                HitAnimal(w, blow, struck);
                any = true;
            }
            return any;
        }
    }
}
