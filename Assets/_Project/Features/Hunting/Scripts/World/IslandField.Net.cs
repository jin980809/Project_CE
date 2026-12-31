using System;
using System.Collections.Generic;
using ProjectCE.Core;
using ProjectCE.Features.Survival;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 로컬 멀티에서 동물을 방장 기준으로 맞추는 부분. IslandField 본체는 싱글 그대로 두고, 네트워크를 모르는 채로
    // 이 파일의 이벤트·메서드만 바깥(LocalMulti의 LocalWildlifeSync)에 내준다. 혼자 플레이(Solo)면 아무것도 하지 않는다.
    //
    // 방장(Host): 동물을 만들면 번호를 붙여 AnimalSpawned, 죽으면 AnimalKilled, 치우면 AnimalRemoved를 알린다.
    //             동물은 나와 다른 참가자(Peers) 중 가까운 사람을 보고 움직이고, 멧돼지가 참가자를 들이받으면 PeerGored.
    // 참가자(Remote): 동물을 직접 만들지 않고 SpawnRemote로 받은 것만 둔다. 살아 있는 동안은 SetAnimalPose 위치를 따라가고,
    //             화살·칼로 맞히면 죽이지 않고 HitRequested로 방장에게 알린다(죽음은 KillRemote로 받음).
    // 줍기·손질(모두): 쓰러진 몸은 먼저 잡은 사람 것. 줍기 전에 ClaimRequested로 묻고, ApplyTaken으로 답을 받는다.
    //             다른 사람이 가져간 몸은 내 화면에서 사라지고, 가져간 사람의 가방에 고기가 들어간다.
    public sealed partial class IslandField
    {
        WildlifeRole wildlifeRole = WildlifeRole.Solo;

        /// <summary>이 PC에서 동물을 누가 움직이는지. Start 전에 정해야 한다.</summary>
        public WildlifeRole WildlifeRole
        {
            get => wildlifeRole;
            set => wildlifeRole = value;
        }

        internal bool RemoteWildlife => wildlifeRole == WildlifeRole.Remote;

        /// <summary>Start가 끝나 동물을 받을 준비가 됐는지.</summary>
        public bool WildlifeReady => camp != null;

        public event Action<WildlifeAnimal> AnimalSpawned;
        public event Action<long> AnimalRemoved;
        /// <summary>방장: 동물이 죽었다(번호, 맞은 방향, 맞은 자리).</summary>
        public event Action<long, Vector3, Vector3> AnimalKilled;
        /// <summary>방장: 멧돼지가 다른 참가자를 들이받았다(자리 번호, 멧돼지 위치, 미는 방향, 피해).</summary>
        public event Action<int, Vector3, Vector3, float, bool> PeerGored;
        /// <summary>참가자: 동물을 맞혔다(번호, 맞은 방향, 맞은 자리).</summary>
        public event Action<long, Vector3, Vector3> HitRequested;
        /// <summary>참가자: 화살·칼이 이 근처에 떨어져 동물이 놀랄 자리.</summary>
        public event Action<Vector3> StartleRequested;
        /// <summary>쓰러진 몸을 줍거나 손질하려 한다(번호).</summary>
        public event Action<long> ClaimRequested;
        /// <summary>모두(멀티일 때): 내가 손질을 끝내 그 자리에 뼈·피 웅덩이를 남겼다(사체 가운데, 크기, 모양 시드).</summary>
        public event Action<Vector3, float, int, CarcassRemains.Kind, bool> RemainsLeft;

        readonly List<WildlifePeer> peers = new List<WildlifePeer>();
        readonly Dictionary<long, object> netAnimals = new Dictionary<long, object>();
        // 누가 가져간 몸(모두), 내가 가져간 몸, 내가 달라고 한 몸.
        readonly HashSet<long> takenIds = new HashSet<long>(), ownedIds = new HashSet<long>(), claimedIds = new HashSet<long>();
        long nextAnimalId;
        object pendingTake;
        const float FollowSharpness = 12, FollowSnap = 4;

        /// <summary>다른 참가자 목록을 바꾼다(방장, 매 프레임).</summary>
        public void SetPeers(List<WildlifePeer> list)
        {
            peers.Clear();
            if (list != null) peers.AddRange(list);
        }

        internal void GetPlayerPositions(List<Vector3> list)
        {
            list.Clear();
            list.Add(_player.position);
            foreach (var p in peers) list.Add(p.Position);
        }

        internal Vector3 NearestPlayer(Vector3 from)
        {
            var best = _player.position;
            float gap = FlatGap(best, from);
            foreach (var p in peers)
            {
                float g = FlatGap(p.Position, from);
                if (g >= gap) continue;
                gap = g;
                best = p.Position;
            }
            return best;
        }

        // 멧돼지가 노릴 사람: 때릴 수 있는(쓰러지지 않은) 사람 중 가장 가까운 사람. 모두 쓰러졌으면 가장 가까운 사람.
        // 다른 참가자가 뛰는지는 모르므로 소리로는 알아채지 못한다(보고만 알아챔).
        // seek: 아직 알아채지 못한 짐승. 가려진 가까운 사람 때문에 훤히 보이는 다른 사람을 놓치지 않게, 가려지지 않은 사람을 먼저 고른다(12-23).
        Vector3 BoarTarget(Vector3 from, out bool running, out bool targetable, bool seek = false)
        {
            seek &= peers.Count > 0;
            var best = _player.position;
            running = playerRunning;
            targetable = Health.Alive;
            float gap = FlatGap(best, from);
            bool open = !seek || InOpen(from, best, gap);
            foreach (var p in peers)
            {
                bool can = !p.Down;
                float g = FlatGap(p.Position, from);
                if (can != targetable ? !can : !seek && g >= gap) continue;
                bool seen = !seek || InOpen(from, p.Position, g);
                if (can == targetable && (seen != open ? !seen : g >= gap)) continue;
                open = seen;
                best = p.Position;
                gap = g;
                running = false;
                targetable = can;
            }
            return best;
        }

        // 짐승이 알아챌 수 있는 거리(가장 먼 사슴 24m) 안에서 가려지지 않았는지. gap은 제곱 거리.
        bool InOpen(Vector3 from, Vector3 person, float gap) => gap < 24f * 24f && Aware(from, .6f, person);

        // DespawnBeyond: 모든 사람에게서 멀어야 치운다.
        bool FarFromAll(Vector3 point, Vector3 from, float r2)
        {
            if (FlatGap(point, from) <= r2) return false;
            foreach (var p in peers)
                if (FlatGap(point, p.Position) <= r2) return false;
            return true;
        }

        // 멧돼지가 노린 사람이 다른 참가자면 그 사람 PC에 피해를 넘긴다. 맞았는지(무적 시간)는 그쪽이 정한다.
        // charge: 멧돼지 돌진. 맞으면 들고 있던 연료통을 떨어뜨린다(GDD 4-1).
        internal bool Gore(Vector3 from, Vector3 push, float damage, Vector3 target, bool charge = false)
        {
            // 벽·목책 너머의 사람은 물거나 들이받지 못한다(12-22).
            if (WallBetween(from, target)) return false;
            foreach (var p in peers)
                if ((p.Position - target).sqrMagnitude < 1e-6f)
                {
                    PeerGored?.Invoke(p.Slot, from, push, damage, charge);
                    return true;
                }
            return GoreMe(from, push, damage, charge);
        }

        bool GoreMe(Vector3 from, Vector3 push, float damage, bool charge)
        {
            if (!Gore(from, push, damage)) return false;
            if (charge)
            {
                FuelCanRelease.DropMine?.Invoke();
                if (dishCarrier != null) dishCarrier.DropNow();
            }
            return true;
        }

        /// <summary>참가자: 방장 화면의 멧돼지에게 들이받혔다.</summary>
        public void ApplyGore(Vector3 from, Vector3 push, float damage, bool charge) => GoreMe(from, push, damage, charge);

        // 박치기 바위(GDD 4-1, Core RamTargets). 멧돼지는 방장에서만 움직이므로 방장에서만 불린다. 결과는 섬 생성 쪽이 모두에게 맞춘다.
        internal bool RamInto(Vector3 nose, Vector3 heading, float reach) => RamTargets.TryRam(nose, heading, reach);

        // 박치기 바위 유도(12-16): 바위 앞에서 기다리던 생존자를 향해 달려오면 바위를 노려 끝까지 들이받는다.
        internal bool RamLure(Vector3 nose, Vector3 heading, Vector3 player, float commitGap, float playerNear, float maxAngle, out Vector3 rock) =>
            RamTargets.TryLure(nose, heading, player, commitGap, playerNear, maxAngle, out rock);

        // 구조물에서 떨어진 것(둥지)이 땅에 부딪혔다(Core WorldHazards). 모든 PC에서 같이 일어나므로 내 생존자만 본다.
        void OnWorldImpact(Vector3 point, float radius, float damage)
        {
            if (_player == null || FlatGap(_player.position, point) > radius * radius) return;
            if (Mathf.Abs(_player.position.y - point.y) > 2.5f) return;
            Gore(point, Vector3.zero, damage, "떨어진 구조물(둥지)");
        }

        static long IdOf(object animal) =>
            animal is Hare h ? h.netId : animal is FieldRat r ? r.NetId : animal is FieldBoar b ? b.NetId : animal is FieldWolf w ? w.NetId : animal is FieldDeer d ? d.NetId : animal is FieldWolfPup p ? p.NetId
            : animal is PackCritters.Critter sc ? sc.NetId : animal is TreeCritters.Critter tc ? tc.netId : 0;

        // 방장: 새로 만든 동물에 번호를 붙여 알린다. 그 밖에는 0(번호 없음, 참가자는 SpawnRemote에서 받은 번호를 씀).
        long Announce(WildlifeKind kind, object animal, Transform body)
        {
            if (wildlifeRole != WildlifeRole.Host) return 0;
            long id = ++nextAnimalId;
            netAnimals[id] = animal;
            AnimalSpawned?.Invoke(new WildlifeAnimal { Id = id, Kind = kind, Position = body.position, Rotation = body.rotation });
            return id;
        }

        // 동물을 장면에서 치울 때. 방장은 아직 누구도 가져가지 않은 것이면 모두에게서 치우라고 알린다.
        void Forget(long id)
        {
            if (id == 0 || !netAnimals.Remove(id)) return;
            if (wildlifeRole == WildlifeRole.Host && !takenIds.Contains(id)) AnimalRemoved?.Invoke(id);
        }

        // ---- 맞히기

        // 화살·칼이 동물에 닿았다. 참가자는 방장에게 알리기만 하고, 방장·혼자는 바로 판정한다.
        void HitAnimal(object animal, Vector3 blow, Vector3 point)
        {
            // 맞힌 사람 화면에서 바로 깜빡인다(참가자도 방장 판정을 기다리지 않음).
            if (animal is FieldBoar fb && !fb.Dead) fb.Flash();
            else if (animal is FieldWolf fw && !fw.Dead) fw.Flash();
            else if (animal is FieldDeer fd && !fd.Dead) fd.Flash();
            else if (animal is FieldWolfPup fp && !fp.Dead) fp.Flash();
            else if (animal is PackCritters.Critter ps && !ps.Dead) ps.Flash();
            if (RemoteWildlife)
            {
                long id = IdOf(animal);
                if (id != 0) HitRequested?.Invoke(id, blow, point);
                return;
            }
            ApplyHitLocal(animal, blow, point);
        }

        void ApplyHitLocal(object animal, Vector3 blow, Vector3 point)
        {
            bool died = false;
            if (animal is Hare h)
            {
                if (h.state != HareState.Dead)
                {
                    Kill(h, blow, point);
                    died = true;
                }
            }
            else if (animal is FieldRat r)
            {
                if (!r.Dead)
                {
                    r.Kill(blow, point);
                    died = true;
                }
            }
            else if (animal is FieldBoar b) died = b.Hit(blow, point, MeleeDamage(blow));
            else if (animal is FieldWolf w) died = w.Hit(blow, point, MeleeDamage(blow));
            else if (animal is FieldDeer d) died = d.Hit(blow, point, MeleeDamage(blow));
            else if (animal is FieldWolfPup p)
            {
                died = p.Hit(blow, point);
                // 새끼가 다치면 달아났던 무리가 굴 입구로 몰려온다(GDD 4-1, WildlifeSpawner).
                if (died) RaisePupHurt(p);
            }
            // 새·다람쥐는 한 대에 떨어진다.
            else if (animal is TreeCritters.Critter critter)
            {
                died = !critter.Dead;
                critters.Kill(critter, blow);
                // 참가자 화면에서도 같은 자리에 떨어지게 맞은 자리 대신 누울 자리를 알린다.
                if (critter.bird) point = critter.land;
            }
            // 상어(12-17): 던진 창 2, 화살 1.
            else if (animal is PackCritters.Critter shark) died = packCritters != null && packCritters.HurtShark(shark, MeleeDamage(blow), blow);
            long id = IdOf(animal);
            if (died && id != 0 && wildlifeRole == WildlifeRole.Host) AnimalKilled?.Invoke(id, blow, point);
            if (died) WildKilled?.Invoke(animal);
            if (died && (animal is FieldDeer || animal is Hare)) NoteZoneKill(animal);
            // 늑대 굴 우두머리(GDD 4-1): 잡히면 남은 늑대가 달아나고 굴 안 통을 꺼낼 수 있게 된다(WildlifeSpawner).
            if (died && animal is FieldWolf killed && killed.Alpha) RaiseAlphaKilled(killed);
        }

        /// <summary>방장 판정용: 번호로 동물(살아 있거나 쓰러진 몸)의 지금 자리. 없으면 false.</summary>
        public bool TryGetAnimalPosition(long id, out Vector3 position)
        {
            position = default;
            if (!netAnimals.TryGetValue(id, out var animal)) return false;
            var body = BodyOf(animal);
            if (body == null) return false;
            position = body.position;
            return true;
        }

        /// <summary>방장 장부용: 이 동물을 손질하면 나오는 것(썩은 정도 반영). 모르는 번호면 false.</summary>
        public bool TryGetButcherYield(long id, List<(ResourceType Type, int Amount)> into)
        {
            into.Clear();
            if (!netAnimals.TryGetValue(id, out var animal)) return false;
            AddLedgerYield(animal, into);
            return true;
        }

        /// <summary>방장 판정용: 이 동물이 이미 죽었는지(쓰러진 몸). 모르는 번호면 false.</summary>
        public bool IsAnimalDead(long id) =>
            netAnimals.TryGetValue(id, out var animal) && (animal is Hare h ? h.state == HareState.Dead : animal is FieldRat r ? r.Dead
                : animal is FieldBoar b ? b.Dead : animal is FieldWolf w ? w.Dead : animal is FieldDeer d ? d.Dead : animal is FieldWolfPup p ? p.Dead
                : animal is PackCritters.Critter sc ? sc.Dead : animal is TreeCritters.Critter tc && tc.Dead);

        /// <summary>
        /// 참가자: 방장이 이 몸을 가져가지 못하게 했다(너무 멂 등). 다시 물을 수 있게 기다리던 것을 지운다.
        /// </summary>
        public void ApplyClaimDenied(long id)
        {
            claimedIds.Remove(id);
            if (pendingTake != null && IdOf(pendingTake) == id) pendingTake = null;
        }

        /// <summary>방장: 참가자가 동물을 맞혔다.</summary>
        public void ApplyHit(long id, Vector3 blow, Vector3 point)
        {
            if (netAnimals.TryGetValue(id, out var animal)) ApplyHitLocal(animal, blow, point);
        }

        /// <summary>방장: 참가자 쪽에서 화살·칼이 떨어진 자리 근처 동물을 놀라게 한다.</summary>
        public void ApplyStartle(Vector3 point)
        {
            if (!RemoteWildlife) Startle(point);
        }

        // ---- 방장 → 참가자

        /// <summary>방장: 살아 있는 동물의 번호·위치·방향.</summary>
        // acts: 동물마다 지금 동작(늑대·사슴은 상태 번호, 나머지는 0). 늑대·사슴·멧돼지·상어는 출혈 여부(AnimalWound.BleedBit)도 싣는다. 참가자 화면이 같은 동작을 하게 한다.
        public void CollectPoses(List<long> ids, List<Vector3> positions, List<Quaternion> rotations, List<byte> acts)
        {
            ids.Clear();
            positions.Clear();
            rotations.Clear();
            acts.Clear();
            foreach (var h in hares)
                if (h.netId != 0 && h.state != HareState.Dead) AddPose(h.netId, h.body, 0, ids, positions, rotations, acts);
            foreach (var r in rats)
                if (r.NetId != 0 && !r.Dead) AddPose(r.NetId, r.Body, 0, ids, positions, rotations, acts);
            foreach (var b in boars)
                if (b.NetId != 0 && !b.Dead) AddPose(b.NetId, b.Body, b.Act, ids, positions, rotations, acts);
            foreach (var w in wolves)
                if (w.NetId != 0 && !w.Dead) AddPose(w.NetId, w.Body, w.Act, ids, positions, rotations, acts);
            foreach (var d in deer)
                if (d.NetId != 0 && !d.Dead) AddPose(d.NetId, d.Body, d.Act, ids, positions, rotations, acts);
            foreach (var p in pups)
                if (p.NetId != 0 && !p.Dead) AddPose(p.NetId, p.Body, p.Act, ids, positions, rotations, acts);
            foreach (var c in critters?.All ?? System.Array.Empty<TreeCritters.Critter>())
                if (c.netId != 0 && !c.Dead) AddPose(c.netId, c.Root, TreeCritters.ActOf(c), ids, positions, rotations, acts);
            if (packCritters == null) return;
            packCritters.CollectSharks(netSharks);
            foreach (var s in netSharks)
                if (s.NetId != 0 && !s.Dead) AddPose(s.NetId, s.Body, s.Act, ids, positions, rotations, acts);
        }

        readonly List<PackCritters.Critter> netSharks = new List<PackCritters.Critter>();

        static void AddPose(long id, Transform body, byte act, List<long> ids, List<Vector3> positions, List<Quaternion> rotations, List<byte> acts)
        {
            ids.Add(id);
            positions.Add(body.position);
            rotations.Add(body.rotation);
            acts.Add(act);
        }

        /// <summary>방장: 늦게 들어온 사람에게 보낼 동물 전부(살아 있는 것과 아직 아무도 가져가지 않은 쓰러진 몸).</summary>
        public void CollectAnimals(List<WildlifeAnimal> list)
        {
            list.Clear();
            foreach (var h in hares)
            {
                if (h.netId == 0 || takenIds.Contains(h.netId)) continue;
                bool dead = h.state == HareState.Dead;
                list.Add(new WildlifeAnimal { Id = h.netId, Kind = WildlifeKind.Rabbit, Dead = dead,
                    Position = dead ? h.ragdoll.Center : h.body.position, Rotation = h.body.rotation });
            }
            foreach (var r in rats)
            {
                if (r.NetId == 0 || r.Carried || takenIds.Contains(r.NetId)) continue;
                list.Add(new WildlifeAnimal { Id = r.NetId, Kind = WildlifeKind.Rat, Dead = r.Dead,
                    Position = r.Dead ? r.Center : r.Body.position, Rotation = r.Body.rotation });
            }
            foreach (var b in boars)
            {
                if (b.NetId == 0 || takenIds.Contains(b.NetId)) continue;
                list.Add(new WildlifeAnimal { Id = b.NetId, Kind = b.Bald ? WildlifeKind.BaldBoar : WildlifeKind.Boar, Dead = b.Dead,
                    Position = b.Dead ? b.Center : b.Body.position, Rotation = b.Body.rotation });
            }
            foreach (var w in wolves)
            {
                if (w.NetId == 0 || takenIds.Contains(w.NetId)) continue;
                list.Add(new WildlifeAnimal { Id = w.NetId, Kind = WildlifeKind.Wolf, Dead = w.Dead,
                    Position = w.Dead ? w.Center : w.Body.position, Rotation = w.Body.rotation });
            }
            foreach (var d in deer)
            {
                if (d.NetId == 0 || takenIds.Contains(d.NetId)) continue;
                list.Add(new WildlifeAnimal { Id = d.NetId, Kind = d.Stag ? WildlifeKind.Stag : WildlifeKind.Deer, Dead = d.Dead,
                    Position = d.Dead ? d.Center : d.Body.position, Rotation = d.Body.rotation });
            }
            foreach (var p in pups)
            {
                if (p.NetId == 0 || takenIds.Contains(p.NetId)) continue;
                list.Add(new WildlifeAnimal { Id = p.NetId, Kind = WildlifeKind.WolfPup, Dead = p.Dead,
                    Position = p.Body.position, Rotation = p.Body.rotation });
            }
            foreach (var c in critters?.All ?? System.Array.Empty<TreeCritters.Critter>())
            {
                if (c.netId == 0 || c.carried || takenIds.Contains(c.netId)) continue;
                // 떨어지는 중이면 누울 자리를 보낸다(받는 쪽은 그 자리에 바로 눕힌다).
                list.Add(new WildlifeAnimal { Id = c.netId, Kind = c.chicken ? WildlifeKind.Chicken : WildlifeKind.Bird, Dead = c.Dead,
                    Position = c.falling ? c.land : c.Root.position, Rotation = c.Root.rotation });
            }
            for (int i = 0; i < list.Count; i++)
            {
                var a = list[i];
                if (!a.Dead || !netAnimals.TryGetValue(a.Id, out var body)) continue;
                a.DeadAge = RotAge(body);
                list[i] = a;
            }
            if (packCritters == null) return;
            packCritters.CollectSharks(netSharks);
            foreach (var s in netSharks)
            {
                if (s.NetId == 0 || takenIds.Contains(s.NetId)) continue;
                list.Add(new WildlifeAnimal { Id = s.NetId, Kind = WildlifeKind.Shark, Dead = s.Dead,
                    Position = s.Body.position, Rotation = s.Body.rotation });
            }
        }

        // ---- 참가자: 받은 것 적용

        /// <summary>참가자: 방장이 만든 동물을 같은 번호로 만든다.</summary>
        public void SpawnRemote(WildlifeAnimal a)
        {
            if (!RemoteWildlife || a.Id == 0 || netAnimals.ContainsKey(a.Id) || takenIds.Contains(a.Id)) return;
            object animal;
            switch (a.Kind)
            {
                case WildlifeKind.Rabbit:
                    var h = SpawnHareAt(a.Position, a.Rotation);
                    h.netId = a.Id;
                    h.netPos = a.Position;
                    h.netRot = a.Rotation;
                    h.netSet = true;
                    animal = h;
                    break;
                case WildlifeKind.Rat:
                    var r = AddRatAt(a.Position, a.Rotation, 0);
                    r.NetId = a.Id;
                    r.SetTarget(a.Position, a.Rotation);
                    animal = r;
                    break;
                case WildlifeKind.Wolf:
                    var w = AddWolfAt(a.Position, a.Rotation);
                    w.NetId = a.Id;
                    MarkRemoteAlpha(w);
                    w.SetTarget(a.Position, a.Rotation);
                    animal = w;
                    break;
                case WildlifeKind.Deer:
                case WildlifeKind.Stag:
                    var d = AddDeerAt(a.Position, a.Rotation, a.Kind == WildlifeKind.Stag);
                    d.NetId = a.Id;
                    d.SetTarget(a.Position, a.Rotation);
                    animal = d;
                    break;
                case WildlifeKind.Shark:
                    // 상어는 물 지도가 있는 섬(PackCritters)에서만 산다.
                    if (packCritters == null) return;
                    animal = packCritters.AddRemoteShark(a.Id, a.Position, a.Rotation, a.Dead);
                    break;
                case WildlifeKind.Chicken:
                    animal = critters.AddRemoteChicken(a.Id, a.Position, a.Rotation);
                    if (animal == null) return;
                    break;
                case WildlifeKind.Bird:
                    animal = critters.AddRemoteBird(a.Id, a.Position, a.Rotation);
                    if (animal == null) return;
                    break;
                case WildlifeKind.WolfPup:
                    var p = AddPupAt(a.Position, a.Rotation, a.Position);
                    if (p == null) return;
                    p.NetId = a.Id;
                    p.SetTarget(a.Position, a.Rotation);
                    animal = p;
                    break;
                default:
                    var b = AddBoarAt(a.Position, a.Rotation, a.Kind == WildlifeKind.BaldBoar);
                    b.NetId = a.Id;
                    b.SetTarget(a.Position, a.Rotation);
                    animal = b;
                    break;
            }
            netAnimals[a.Id] = animal;
            // 이미 쓰러진 몸이면 그 자리에 쓰러뜨린다(살짝 아래로 미는 정도).
            if (!a.Dead) return;
            KillRemote(a.Id, Vector3.down * .01f, a.Position);
            if (a.Kind != WildlifeKind.Shark) SetRotAge(animal, a.DeadAge);
        }

        /// <summary>참가자: 방장 쪽 위치·방향.</summary>
        public void SetAnimalPose(long id, Vector3 position, Quaternion rotation, byte act = 0)
        {
            if (!netAnimals.TryGetValue(id, out var animal)) return;
            if (animal is Hare h)
            {
                h.netPos = position;
                h.netRot = rotation;
                h.netSet = true;
            }
            else if (animal is FieldRat r) r.SetTarget(position, rotation);
            else if (animal is FieldBoar b)
            {
                b.SetTarget(position, rotation);
                b.SetAct(act);
            }
            else if (animal is FieldWolf w)
            {
                w.SetTarget(position, rotation);
                w.SetAct(act);
            }
            else if (animal is FieldDeer d)
            {
                d.SetTarget(position, rotation);
                d.SetAct(act);
            }
            else if (animal is FieldWolfPup p)
            {
                p.SetTarget(position, rotation);
                p.SetAct(act);
            }
            else if (animal is TreeCritters.Critter bird) TreeCritters.SetPose(bird, position, rotation, act);
            else if (animal is PackCritters.Critter shark) packCritters?.SetSharkPose(shark, position, rotation, act);
        }

        /// <summary>참가자: 방장이 이 동물이 죽었다고 알렸다.</summary>
        public void KillRemote(long id, Vector3 blow, Vector3 point)
        {
            if (!netAnimals.TryGetValue(id, out var animal)) return;
            if (animal is Hare h)
            {
                if (h.state != HareState.Dead) Kill(h, blow, point);
            }
            else if (animal is FieldRat r) r.Kill(blow, point);
            else if (animal is FieldBoar b) b.KillNow(blow, point);
            else if (animal is FieldWolf w) w.KillNow(blow, point);
            else if (animal is FieldDeer d) d.KillNow(blow, point);
            else if (animal is FieldWolfPup p) p.KillNow();
            else if (animal is TreeCritters.Critter bird) critters.Kill(bird, blow, point);
            else if (animal is PackCritters.Critter shark) packCritters?.KillShark(shark);
        }

        /// <summary>참가자: 방장이 이 동물을 치웠다(멀어졌거나 오래된 몸).</summary>
        public void RemoveRemote(long id)
        {
            if (netAnimals.TryGetValue(id, out var animal)) RemoveAnimal(animal);
        }

        void RemoveAnimal(object animal)
        {
            if (animal is Hare h)
            {
                // 허리에 매단 것은 목록에 없다. 그런 것은 번호만 지운다.
                if (hares.Contains(h)) RemoveHare(h);
                else Forget(h.netId);
            }
            else if (animal is FieldRat r)
            {
                if (r.Carried) Forget(r.NetId);
                else if (rats.Contains(r)) RemoveCarcass(r);
            }
            else if (animal is FieldBoar b && boars.Contains(b)) RemoveBoar(b);
            else if (animal is FieldWolf w && wolves.Contains(w)) RemoveWolf(w);
            else if (animal is FieldDeer d && deer.Contains(d)) RemoveDeer(d);
            else if (animal is FieldWolfPup p && pups.Contains(p)) RemovePup(p);
            else if (animal is TreeCritters.Critter bird)
            {
                if (bird.carried) Forget(bird.netId);
                else if (critters.Has(bird)) RemoveCarcass(bird);
            }
            // 상어를 치우면 PackCritters가 SharkGone으로 번호도 지운다(Forget).
            else if (animal is PackCritters.Critter shark)
            {
                if (packCritters != null && packCritters.Has(shark)) packCritters.RemoveShark(shark);
                else Forget(shark.NetId);
            }
        }

        // 살아 있는 토끼(참가자 화면): 방장 위치로 부드럽게 옮기고, 움직인 거리만큼 걷기·뛰기 애니메이션을 넘긴다.
        void Follow(Hare h, float dt)
        {
            if (dt <= 0) return;
            h.clock += dt;
            var before = h.body.position;
            if (h.netSet)
            {
                float k = 1 - Mathf.Exp(-FollowSharpness * dt);
                h.body.position = (h.netPos - before).sqrMagnitude > FollowSnap * FollowSnap ? h.netPos : Vector3.Lerp(before, h.netPos, k);
                h.body.rotation = Quaternion.Slerp(h.body.rotation, h.netRot, k);
            }
            var moved = h.body.position - before;
            h.velocity = moved / dt;
            moved.y = 0;
            float travel = moved.magnitude;
            h.speed = Mathf.Lerp(h.speed, travel / dt, 1 - Mathf.Exp(-10 * dt));
            h.state = h.speed > HareWalkSpeed * 1.3f ? HareState.Run : h.speed > .1f ? HareState.Walk : HareState.Idle;
            float stride = Mathf.Lerp(HareWalkStride, HareRunStride, RunBlend(h.speed)) * h.body.lossyScale.z;
            h.phase = Mathf.Repeat(h.phase + travel / stride, 1);
            Animate(h, dt);
        }

        // ---- 손에 든 것·화살 (다른 사람 아바타에 보이기, 12-08)
        // 아바타(LocalMulti의 NetworkSurvivor)는 GearState를 보내고, 받은 쪽은 SurvivorGear로 그 사람 손에 활·창·횃불을 그린다.
        // 화살은 쏜 순간(ArrowShot)만 보내고, 받은 PC는 같은 자리·속도로 보이기만 하는 화살(ShootRemote)을 날린다.

        /// <summary>내가 화살을 쐈다(촉 위치, 속도).</summary>
        public event Action<Vector3, Vector3> ArrowShot;

        // 근접 무기로 휘두른 횟수(받은 쪽은 바뀔 때마다 한 번 휘두르는 모양을 보인다). 돌칼은 짝수·홀수로 두 베기를 가른다.
        int swings;

        /// <summary>지금 손에 든 것과 활·창 상태(다른 사람에게 보낼 값).</summary>
        public SurvivorGear.State GearState
        {
            get
            {
                var look = cam != null ? cam.AimRotation.eulerAngles : _player.eulerAngles;
                bool fainted = Health.Fainted;
                return new SurvivorGear.State
                {
                    Held = torch != null && torch.Held ? SurvivorGear.Hand.Torch
                        : ShownTool == ResourceType.Spear && !SpearFlying && !swimming && !Climbing && !fainted ? SurvivorGear.Hand.Spear
                        : ShownTool == ResourceType.FishingRod && !swimming && !Climbing && !fainted ? SurvivorGear.Hand.Rod : SurvivorGear.Hand.None,
                    BowShown = heldItem == null || BowVisible,
                    BowOut = heldItem == null ? archer != null && !archer.Stowed : BowHeld,
                    Aiming = aiming,
                    SpearAiming = spearAiming,
                    SpearCaught = false,
                    AimPitch = Mathf.DeltaAngle(0, look.x),
                    AimYaw = look.y,
                    // 낚시대를 들었으면 찌 자리.
                    SpearTarget = RodHeld ? bobberAt : spearTarget,
                    RodLine = RodLineOut && BobberOnWater,
                    RodBite = RodBiting,
                    RodHooked = RodReeling && rodHooked,
                    Swings = swings,
                    Lean = leanWanted,
                    Weapon = heldItem != null && heldItem.TryGetHeld(out var weapon) ? weapon : (ResourceType?)null,
                    Hares = belt != null ? belt.Count : 0,
                    Rats = carriedRats.Count,
                };
            }
        }

        // 다른 사람 화살은 박힌 뒤 이 시간(초)만 남는다.
        const float GhostArrowSeconds = 6;

        /// <summary>다른 사람이 쏜 화살을 보이기만 한다(동물을 맞히지 않음).</summary>
        public void ShootRemote(Vector3 tip, Vector3 velocity)
        {
            if (archer == null || velocity.sqrMagnitude < 1e-4f) return;
            var arrow = new Arrow { body = archer.CreateArrow(), tip = tip, velocity = velocity, ghost = true, life = GhostArrowSeconds };
            arrows.Add(arrow);
            if (arrows.Count > MaxArrows)
            {
                if (arrows[0].body) Destroy(arrows[0].body.gameObject);
                arrows.RemoveAt(0);
            }
            Place(arrow);
            TrailArrow(arrow);
        }

        // ---- 던진 창 (12-10)
        // 던진 순간(SpearThrown), 박힌 자리(SpearSettled), 없어짐(SpearGone: 회수·잃어버림)을 보낸다. 받은 PC는 보이기만 하는 창을
        // 같은 자리·속도로 날리고(ThrowRemote), 박힌 자리 소식이 오면 거기로 옮겨 꽂고(SettleRemote), 없어지면 지운다.
        // 화살과 달리 박힌 창은 주인이 회수할 때까지 남는다. 다른 사람 창은 줍지 못한다. 번호는 던진 사람 PC 안에서만 유일하므로
        // 받는 쪽(NetworkSurvivor)이 그 사람 번호를 붙인 key로 찾는다.

        int nextSpearId;
        // 다른 사람 창이 이 PC 짐승에 꽂혀 있을 때, 주인이 알린 박힌 자리가 이만큼(m) 안이면 짐승에 꽂힌 채 둔다.
        const float GhostHostSnap = 1.5f;

        /// <summary>내가 창을 던졌다(창 번호, 창끝 위치, 속도).</summary>
        public event Action<int, Vector3, Vector3> SpearThrown;
        /// <summary>내 창이 멈췄다(창 번호, 창 자루 끝 위치, 방향, 창끝에 꿴 물고기 종류. 없으면 NoFish).</summary>
        public event Action<int, Vector3, Quaternion, int> SpearSettled;
        const int NoFish = -1;
        /// <summary>내 창이 없어졌다(회수했거나 잃어버림).</summary>
        public event Action<int> SpearGone;

        void NotifySpearThrown(ThrownSpear s)
        {
            if (wildlifeRole != WildlifeRole.Solo) SpearThrown?.Invoke(s.id, s.tip, s.velocity);
        }

        void NotifySpearSettled(ThrownSpear s)
        {
            if (wildlifeRole == WildlifeRole.Solo || !s.body) return;
            // 떨어지는 중이면 지금 모습이 아니라 누울 자리를 알린다.
            var rest = s.perch != null && s.perch.falling ? s.perch.to : new Pose(s.body.position, s.body.rotation);
            SpearSettled?.Invoke(s.id, rest.position, rest.rotation, s.fish ? (int)s.fishType : NoFish);
        }

        void NotifySpearGone(ThrownSpear s)
        {
            if (wildlifeRole != WildlifeRole.Solo) SpearGone?.Invoke(s.id);
        }

        ThrownSpear FindRemoteSpear(long key)
        {
            foreach (var s in spears)
                if (s.ghost && s.key == key) return s;
            return null;
        }

        /// <summary>다른 사람이 던진 창을 보이기만 한다(짐승·물고기를 맞히지 않음).</summary>
        public void ThrowRemote(long key, Vector3 tip, Vector3 velocity)
        {
            if (blade == null || velocity.sqrMagnitude < 1e-4f) return;
            RemoveRemoteSpear(key);
            var s = new ThrownSpear { body = blade.CreateThrown(), tip = tip, start = tip, velocity = velocity, ghost = true, paid = true, key = key };
            spears.Add(s);
            PlaceSpear(s);
            TrailSpear(s);
        }

        /// <summary>다른 사람 창이 멈춘 자리(자루 끝 위치·방향). 날아가던 모양과 조금 달라도 여기로 맞춘다.</summary>
        public void SettleRemote(long key, Vector3 position, Quaternion rotation, int fish)
        {
            var s = FindRemoteSpear(key);
            if (s == null || !s.body) return;
            bool wasStuck = s.stuck && s.host == null;
            s.stuck = true;
            // 이 PC에서도 짐승에 꽂혀 보이고 주인이 알린 자리와 가까우면 그대로 짐승을 따라가게 둔다(12-11).
            // 멀면(이 PC에서는 빗나갔거나, 주인이 짐승에서 뽑아 내려놓음) 몸에서 빼서 알린 자리로 옮긴다.
            if (s.host != null && (s.body.position - position).sqrMagnitude < GhostHostSnap * GhostHostSnap)
            {
                SurvivorBlade.ShowFish(s.body, fish != NoFish, (ResourceType)fish);
                return;
            }
            s.host = null;
            s.body.SetParent(null, true);
            // 박혀 있던 창이 아래로 옮겨졌다: 박힌 나무가 쓰러졌다. 순간이동하지 않고 떨어지게 한다.
            s.perch = wasStuck && s.body.position.y - position.y > .3f ? FallTo(s.body, new Pose(position, rotation), position) : null;
            if (s.perch == null) s.body.SetPositionAndRotation(position, rotation);
            s.tip = position + rotation * Vector3.forward * SurvivorBlade.Length;
            SurvivorBlade.ShowFish(s.body, fish != NoFish, (ResourceType)fish);
        }

        /// <summary>다른 사람 창이 없어졌다(회수·잃어버림).</summary>
        public void RemoveRemoteSpear(long key)
        {
            var s = FindRemoteSpear(key);
            if (s == null) return;
            if (s.body) Destroy(s.body.gameObject);
            spears.Remove(s);
        }

        /// <summary>그 사람이 나갔다: key 위 32비트가 owner인 다른 사람 창을 모두 지운다.</summary>
        public void RemoveRemoteSpears(uint owner)
        {
            for (int i = spears.Count - 1; i >= 0; i--)
            {
                var s = spears[i];
                if (!s.ghost || (uint)(s.key >> 32) != owner) continue;
                if (s.body) Destroy(s.body.gameObject);
                spears.RemoveAt(i);
            }
        }

        // ---- 쓰러진 몸 줍기·손질

        // 줍기 전에 묻는다. 내 것이 됐으면 true(바로 줍기), 아니면 방장에게 묻고 false(답이 오면 TakeGranted).
        bool MayTake(object body)
        {
            if (wildlifeRole == WildlifeRole.Solo) return true;
            long id = IdOf(body);
            if (id == 0 || ownedIds.Contains(id)) return true;
            pendingTake = body;
            if (claimedIds.Add(id)) ClaimRequested?.Invoke(id);
            return false;
        }

        void ClaimForButcher(object body)
        {
            if (wildlifeRole == WildlifeRole.Solo) return;
            long id = IdOf(body);
            if (id == 0 || ownedIds.Contains(id)) return;
            if (claimedIds.Add(id)) ClaimRequested?.Invoke(id);
        }

        /// <summary>쓰러진 몸 id를 누가 가져갔는지(mine = 나). 내가 아니면 내 화면에서 그 몸을 치운다.</summary>
        public void ApplyTaken(long id, bool mine)
        {
            takenIds.Add(id);
            claimedIds.Remove(id);
            netAnimals.TryGetValue(id, out var body);
            if (mine)
            {
                ownedIds.Add(id);
                if (body != null && body == pendingTake)
                {
                    pendingTake = null;
                    TakeGranted(body);
                }
                return;
            }
            if (body == null) return;
            if (body == pendingTake) pendingTake = null;
            if (Present(body)) RemoveCarcass(body);
            else netAnimals.Remove(id);
        }

        // 내가 줍겠다고 한 몸을 받았다. 아직 손 닿는 곳에 있고 다른 일을 하고 있지 않으면 줍는다.
        void TakeGranted(object body)
        {
            if (Picking || butchering || !Present(body)) return;
            float reach = PickRange * 1.5f;
            if (body is Hare h && !belt.Full && Gap(h.ragdoll.Center) < reach * reach) PickUp(h);
            else if (body is FieldRat r && carriedRats.Count < RatCapacity && Gap(r.TailTip) < reach * reach) PickUp(r);
            else if (body is TreeCritters.Critter bird && carriedCritters.Count < CritterCapacity && Gap(TreeCritters.Center(bird)) < reach * reach) PickUp(bird);
            else if (body is PackCritters.Critter shark && Gap(shark.Body.position) < PackCritters.SharkReach * PackCritters.SharkReach * 2.25f) TakeShark(shark);
        }

        // ================= 모닥불 =================

        /// <summary>섬의 모닥불 전부(본진 포함). 요리 동기화가 찾는다.</summary>
        public IReadOnlyList<Camp> Camps => camps;

        // ================= 덤불 열매 =================
        // 방장·혼자: 바로 딴다(방장은 BerryPicked로 모두에게 알림).
        // 참가자: BerryClaimRequested로 방장에게 묻고, 방장이 허락하면(ApplyBerryPicked의 mine) 그때 딴다.

        /// <summary>참가자: 이 덤불을 따도 되는지 방장에게 묻는다.</summary>
        public event Action<Vector3Int> BerryClaimRequested;
        /// <summary>방장: 덤불이 비었다(덤불 이름, 다시 열리기까지 초).</summary>
        public event Action<Vector3Int, float> BerryPicked;

        Vector3Int pendingBush = new Vector3Int(int.MinValue, 0, 0);

        /// <summary>딴 덤불이 다시 열리는 시간(초).</summary>
        public static float BerryRegrowSeconds => BerryBushes.RegrowSeconds;

        void TickBerries()
        {
            bushes ??= NewBushes();
            bushes.Tick(transform, paint);
            if (!RemoteWildlife && bushes.TryClearBare(out var key) && wildlifeRole == WildlifeRole.Host) BushCleared?.Invoke(key, BerryBushes.ClearSeconds);
        }

        // 손이 열매에 닿는 순간 딴다. 뻗는 사이 다른 사람이 먼저 땄으면 아무것도 얻지 못한다.
        void TryPickBerries(int bush)
        {
            var key = bushes.KeyOf(bush);
            ReachIntoBush(bush, () =>
            {
                int now = bushes.IndexOf(key);
                if (now >= 0 && bushes.Ready(now)) ClaimBerries(now);
            });
        }

        void ClaimBerries(int bush)
        {
            if (RemoteWildlife)
            {
                var key = bushes.KeyOf(bush);
                if (key == pendingBush) return;
                pendingBush = key;
                BerryClaimRequested?.Invoke(key);
                return;
            }
            PickBerries(bush);
            if (wildlifeRole == WildlifeRole.Host) BerryPicked?.Invoke(bushes.KeyOf(bush), BerryRegrowSeconds);
        }

        /// <summary>방장: 참가자가 이 덤불을 따겠다고 했다. 아직 열려 있으면 비우고 true(그 사람이 딴다).</summary>
        public bool ApplyBerryClaim(Vector3Int key)
        {
            bushes ??= NewBushes();
            int bush = bushes.IndexOf(key);
            if (bush < 0 || !bushes.Ready(bush)) return false;
            bushes.Pick(bush);
            return true;
        }

        /// <summary>방장 판정용: 그 이름의 덤불 가운데와 반지름. 없는 덤불이면 false.</summary>
        public bool TryGetBush(Vector3Int key, out Vector3 center, out float radius)
        {
            bushes ??= NewBushes();
            int bush = bushes.IndexOf(key);
            center = bush >= 0 ? bushes.Center(bush) : default;
            radius = bush >= 0 ? bushes.Radius(bush) : 0f;
            return bush >= 0;
        }

        /// <summary>한 번 딸 때 나오는 열매 최대 개수. 방장이 장부에 적을 양.</summary>
        public static int BerriesPerPickMax => BerryMax;

        // ---- 손질한 자리에 남는 뼈·피 웅덩이(CarcassRemains)

        // 내 화면에 남기고, 멀티면 다른 사람에게도 알린다. 시드를 같이 보내 모든 화면에서 같은 모양이 나온다.
        void LeaveRemains(Vector3 point, float size, CarcassRemains.Kind kind, bool dry = false)
        {
            int seed = UnityEngine.Random.Range(1, int.MaxValue);
            remains?.Leave(point, size, seed, kind, 0, dry);
            if (wildlifeRole != WildlifeRole.Solo) RemainsLeft?.Invoke(point, size, seed, kind, dry);
        }

        /// <summary>모두: 다른 사람이 손질한 자리(또는 늦게 들어왔을 때 이미 남아 있던 것, age초 지남)에 뼈·피 웅덩이를 남긴다.</summary>
        public void ApplyRemains(Vector3 point, float size, int seed, CarcassRemains.Kind kind, float age = 0, bool dry = false) => remains?.Leave(point, size, seed, kind, age, dry);

        /// <summary>방장: 늦게 들어온 사람에게 보낼, 지금 남아 있는 뼈 무더기.</summary>
        public void CollectRemains(List<CarcassRemains.Entry> list)
        {
            if (remains != null) remains.Collect(list);
            else list.Clear();
        }

        /// <summary>모두: 덤불이 비었다. mine이면 내가 따도 된다는 허락이라 따는 동작과 열매를 준다.</summary>
        public void ApplyBerryPicked(Vector3Int key, float left, bool mine)
        {
            bushes ??= NewBushes();
            if (mine && key == pendingBush)
            {
                pendingBush = new Vector3Int(int.MinValue, 0, 0);
                int bush = bushes.IndexOf(key);
                if (bush >= 0 && !Health.Fainted)
                {
                    PickBerries(bush);
                    return;
                }
            }
            bushes.PickKey(key, left);
        }

        /// <summary>참가자: 방장이 거절했다(다른 사람이 먼저 땄음).</summary>
        public void ApplyBerryDenied(Vector3Int key)
        {
            if (key != pendingBush) return;
            pendingBush = new Vector3Int(int.MinValue, 0, 0);
            camp?.Notify("다른 사람이 먼저 열매를 땄어요");
        }

        // ---- 생존 수치 보고·섬 세이브 (방장 판정 B2) ----

        /// <summary>내 생존 수치 한 장. 방장에게 보고하고, 방장이면 섬 저장본에 남긴다.</summary>
        public PlayerVitals CaptureVitals() => Vitals.Capture();

        /// <summary>방장이 보낸(저장본의) 수치로 맞춘다. 기절 값(체력 0)이면 기절 흐름을 처음부터 탄다.</summary>
        public bool RestoreVitals(PlayerVitals vitals)
        {
            if (!Vitals.Restore(vitals)) return false;
            hungerStage = Vitals.HungerNoticeStage;
            wasFainted = false;
            return true;
        }

        /// <summary>생존 수치 규칙(방장이 보고를 검사할 때 최대 변화량을 여기서 읽는다).</summary>
        public SurvivalTuning SurvivalRules => Vitals.Tuning;

        /// <summary>섬의 물 지도. 방장이 손으로 떠 마시기(아이템 없이 수분이 오름)를 물가에서만 인정할 때 쓴다. 없으면 null.</summary>
        public IWaterMap WaterMap => waterMap;

        /// <summary>손으로 떠 마실 수 있는 거리(m)와 한 번에 오르는 비율(그릇 한 잔 대비).</summary>
        public const float HandDrinkReach = WaterReach;
        public const float HandDrinkShare = HandSip;

        // ---- 다 딴 덤불 사라짐 (12-11): 사라지게 한 사람이 바로 적용하고 알린다. 방장은 모두에게, 참가자는 방장에게(방장이 모두에게 전함).

        /// <summary>
        /// 내가 덤불에서 잔가지·풀잎을 훑기 시작했다(덤불 이름, 지금까지 꺾은 횟수). 혼자일 때는 오지 않는다.
        /// 참가자 가방에 들어오는 잔가지·풀잎을 방장 장부에 올리고(안 알리면 "방장이 모르는 증가"로 남음), 줄어든 덤불을 모두에게 보이려고 알린다.
        /// </summary>
        public event Action<Vector3Int, int> BushStripped;

        /// <summary>방장: 참가자가 이 덤불을 한 번 꺾었다. 지금까지 꺾은 횟수를 돌려준다.</summary>
        public int CountBushStrip(Vector3Int key)
        {
            bushes ??= NewBushes();
            ShakeBush(key);
            return bushes.CountStrip(key);
        }

        /// <summary>모두: 이 덤불이 지금까지 count번 꺾였다.</summary>
        public void ApplyBushStrips(Vector3Int key, int count)
        {
            bushes ??= NewBushes();
            if (count > bushes.StripsOf(key)) ShakeBush(key);
            bushes.SetStrips(key, count);
        }

        /// <summary>방장: 늦게 들어온 사람에게 보낼, 조금이라도 꺾인 덤불 목록.</summary>
        public void CollectBushStrips(List<Vector3Int> keys, List<int> counts)
        {
            bushes ??= NewBushes();
            bushes.CollectStrips(keys, counts);
        }

        /// <summary>한 번 훑을 때 나오는 잔가지·풀잎 최대 개수. 방장이 장부에 적을 양.</summary>
        public const int TwigsPerStripMax = TwigMax, HerbsPerStripMax = GrassMax;

        /// <summary>내가 덤불을 사라지게 했다(덤불 이름, 다시 자라기까지 초). 혼자일 때는 오지 않는다.</summary>
        public event Action<Vector3Int, float> BushCleared;

        /// <summary>방장 판정: 참가자가 보낸 다시 자라는 시간의 위 한계(초).</summary>
        public const float BushClearSecondsMax = BerryBushes.ClearSeconds;

        /// <summary>모두: 다른 사람이 사라지게 한 덤불(또는 늦게 들어왔을 때 이미 사라져 있던 것)을 적용한다.</summary>
        public void ApplyBushCleared(Vector3Int key, float left)
        {
            bushes ??= NewBushes();
            bushes.ClearKey(key, left);
        }

        /// <summary>방장: 늦게 들어온 사람에게 보낼, 사라진 덤불 목록.</summary>
        public void CollectClearedBushes(List<Vector3Int> keys, List<float> lefts)
        {
            bushes ??= NewBushes();
            bushes.CollectCleared(keys, lefts);
        }

        /// <summary>손댄 덤불 전부(저장·아침 되돌리기용).</summary>
        public void CollectBushStates(List<BushState> states)
        {
            bushes ??= NewBushes();
            bushes.CollectStates(states);
        }

        /// <summary>덤불을 저장본의 상태로 통째로 맞춘다.</summary>
        public void RestoreBushStates(IReadOnlyList<BushState> states)
        {
            bushes ??= NewBushes();
            bushes.RestoreStates(states);
        }

        /// <summary>방장: 늦게 들어온 사람에게 보낼 빈 덤불 목록.</summary>
        public void CollectPickedBushes(List<Vector3Int> keys, List<float> lefts)
        {
            bushes ??= NewBushes();
            bushes.CollectPicked(keys, lefts);
        }
    }
}
