using System;
using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 로컬 멀티에서 헤엄치는 물고기(FishSchool)를 방장 기준으로 맞추는 부분(12-09). 동물과 같은 역할(WildlifeRole)을 따른다.
    // 방장(Host): 나와 다른 참가자 둘레에 물고기를 만들고 움직인다. 만들면 FishSpawned, 없애면 FishRemoved.
    //             참가자가 낚시 중인 자리(SetPeerLure)로도 물고기가 모여든다.
    // 참가자(Remote): 물고기를 만들지 않고 받은 것만 둔다. 잡으면 내 화면에서 바로 없애고 FishCaught로 방장에게 묻는다.
    //             방장이 허락하면(ApplyFishLanded) 그때 가방에 넣는다(방장 판정).
    //             빗나간 창은 FishScareRequested로 방장에게 알린다. 내 낚시 자리(FishLure)는 바깥이 방장에게 보낸다.
    public sealed partial class IslandField
    {
        // 참가자의 낚시 자리는 이만큼(초) 새 소식이 없으면 그만둔 것으로 본다.
        const float PeerLureSeconds = .6f;

        /// <summary>방장: 물고기를 만들었다(번호, 위치, 방향).</summary>
        public event Action<long, Vector3, Quaternion> FishSpawned;
        /// <summary>방장: 물고기를 없앴다(번호).</summary>
        public event Action<long> FishRemoved;
        /// <summary>참가자: 물고기를 잡았으니 가방에 넣어도 되는지 묻는다(물고기 번호, 잡은 자리, 낚싯대인지).
        /// 낚싯대는 물고기 무리와 상관없이 입질로도 잡히므로 번호가 0일 수 있다.</summary>
        public event Action<long, Vector3, bool> FishCaught;

        // TryCatch가 방금 잡은 물고기 번호(참가자). 잡지 못했으면 0.
        long caughtFishId;
        /// <summary>참가자: 빗나간 창이 놀라게 한 자리와 둘레(m).</summary>
        public event Action<Vector3, float> FishScareRequested;

        readonly Dictionary<int, (Vector3 point, float until)> peerLures = new Dictionary<int, (Vector3, float)>();
        readonly List<Vector3> fishPlayers = new List<Vector3>();
        readonly List<Vector3> fishLures = new List<Vector3>();

        /// <summary>지금 내가 낚시 중인 자리(물 위의 찌). 아니면 null. 던지는 창은 물고기를 꾀지 않는다.</summary>
        public Vector3? FishLure => RodLure;

        // Start에서 물고기 무리를 만든 뒤 부른다.
        void HookFishSchool()
        {
            if (fishSchool == null) return;
            fishSchool.Remote = RemoteWildlife;
            fishSchool.Spawned += (id, at, facing) => FishSpawned?.Invoke(id, at, facing);
            fishSchool.Removed += id => FishRemoved?.Invoke(id);
            fishSchool.Caught += id => caughtFishId = id;
            fishSchool.ScareRequested += (at, radius) => FishScareRequested?.Invoke(at, radius);
        }

        // 매 프레임: 방장은 모든 생존자와 낚시 자리를 넘기고, 혼자·참가자는 나만.
        void TickFish(float dt)
        {
            if (fishSchool == null) return;
            GetPlayerPositions(fishPlayers);
            fishLures.Clear();
            var mine = FishLure;
            if (mine.HasValue) fishLures.Add(mine.Value);
            if (wildlifeRole == WildlifeRole.Host)
                foreach (var lure in peerLures.Values)
                    if (Time.time < lure.until) fishLures.Add(lure.point);
            fishSchool.Tick(dt, fishPlayers, fishLures);
        }

        /// <summary>방장: 참가자(자리 번호)가 낚시 중인 자리. null이면 그만둠.</summary>
        public void SetPeerLure(int slot, Vector3? point)
        {
            if (point.HasValue) peerLures[slot] = (point.Value, Time.time + PeerLureSeconds);
            else peerLures.Remove(slot);
        }

        /// <summary>방장: 지금 있는 물고기(위치 보내기, 늦게 들어온 사람).</summary>
        public void CollectFish(List<long> ids, List<Vector3> positions, List<Quaternion> rotations)
        {
            if (fishSchool != null) fishSchool.Collect(ids, positions, rotations);
            else
            {
                ids.Clear();
                positions.Clear();
                rotations.Clear();
            }
        }

        /// <summary>참가자: 방장이 만든 물고기.</summary>
        public void SpawnFishRemote(long id, Vector3 position, Quaternion rotation) => fishSchool?.SpawnRemote(id, position, rotation);

        /// <summary>참가자: 방장이 보낸 물고기 위치.</summary>
        public void SetFishPose(long id, Vector3 position, Quaternion rotation) => fishSchool?.SetPose(id, position, rotation);

        /// <summary>방장이 없앤 물고기(참가자) 또는 참가자가 잡은 물고기(방장, 없애고 FishRemoved로 모두에게 알림).</summary>
        public void RemoveFish(long id) => fishSchool?.RemoveById(id);

        /// <summary>방장 판정용: 그 번호 물고기의 지금 자리. 모르는 물고기면 false.</summary>
        public bool TryGetFishPosition(long id, out Vector3 position)
        {
            position = default;
            return fishSchool != null && fishSchool.TryGetPosition(id, out position);
        }

        /// <summary>방장: 참가자가 잡은 물고기의 종류. 번호를 모르면(입질로만 잡음) 그 물에 사는 종 하나.</summary>
        public ResourceType CaughtSpecies(long id, Vector3 at) =>
            fishSchool == null ? ResourceType.Salmon : fishSchool.TryGetSpecies(id, out var type) ? type : fishSchool.AnySpecies(at);

        // 물고기를 잡았다. 혼자·방장은 바로 가방에 넣고, 참가자는 방장에게 묻는다.
        void LandFish(Vector3 at, bool rod, ResourceType type)
        {
            if (RemoteWildlife)
            {
                FishCaught?.Invoke(caughtFishId, at, rod);
                caughtFishId = 0;
                return;
            }
            AddCaughtFish(rod, type);
        }

        void AddCaughtFish(bool rod, ResourceType type)
        {
            int added = supplies != null ? supplies.Add(type, 1) : 0;
            string name = ResourceTypeNames.Korean(type);
            if (rod) camp.Notify(added > 0 ? "+" + name + " 1 (낚시)" : "가방이 가득 차 물고기를 놓아줬어요");
            else camp.Notify(added > 0 ? "+" + name + " 1" : "가방이 가득 차 물고기를 놓쳤어요");
            // 낚싯대는 낚을 때마다 닳는다. 창은 박힐 때 이미 닳았다(Settle).
            if (rod) heldWear?.Wear(ResourceType.FishingRod, ItemDurability.WeaponHit);
        }

        /// <summary>참가자: 방장이 잡은 물고기를 가방에 넣어도 된다고(ok) 또는 안 된다고 답했다. type: 방장이 정한 물고기 종류.</summary>
        public void ApplyFishLanded(bool ok, bool rod, ResourceType type)
        {
            // 창으로 잡은 물고기는 창을 회수할 때 넣는다(12-11). 이미 회수한 창이면 아래에서 바로 넣는다.
            if (!rod && SpearFishAnswered(ok, type)) return;
            if (ok) AddCaughtFish(rod, type);
            else camp.Notify("물고기를 놓쳤어요");
        }

        /// <summary>방장: 참가자의 빗나간 창.</summary>
        public void ApplyFishScare(Vector3 point, float radius) => fishSchool?.Scare(point, Mathf.Clamp(radius, 0, 5));
    }
}
