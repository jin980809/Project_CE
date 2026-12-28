using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 저장 칸 "world.items": 바닥에 떨어진 아이템(종류·개수·위치).
    ///
    /// - 종류는 이름(Wood 등)으로 저장한다. ResourceType 중간에 새 종류가 끼어도 번호가 밀리지 않게.
    /// - 되살릴 때는 지금 바닥 아이템을 모두 치우고 <see cref="GroundItem.Spawn"/>으로 다시 놓는다.
    ///   Spawn이라서 멀티에서는 LocalWorldSync가 새 번호를 붙여 참가자에게도 알린다(옛 번호와 겹치지 않음).
    /// - 줍히는 중(날아가는 중)인 아이템은 저장하지 않는다.
    /// - 남은 수명(<see cref="GroundItem.RemainingLife"/>, 초)도 저장해 되살릴 때 이어서 센다. 거의 다 된 것은 되살리지 않는다.
    ///   수명이 없는 옛 저장본은 처음부터(3분) 센다.
    ///   멀티 참가자 화면은 새 아이템 알림에 수명이 없어 처음부터 센다. 방장 쪽이 먼저 사라지면 줍기를 거절해 참가자 화면에서도 없어진다.
    /// </summary>
    public sealed class GroundItemSaveSection : ISaveSection
    {
        public static readonly GroundItemSaveSection Instance = new GroundItemSaveSection();

        public string Id => "world.items";

        public int Version => 1;

        public int Order => SaveOrder.World;

        // 이보다 적게 남은 아이템은 되살리지 않는다(되살리자마자 사라지는 것을 참가자에게 알리지 않게).
        private const float MinLife = 1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void RegisterOnLoad() => SaveRegistry.Register(Instance);

        public JToken Capture()
        {
            var save = new ItemsSave();
            foreach (var item in GroundItem.All)
            {
                if (item == null || item.Flying || item.Amount <= 0) continue;
                var p = item.transform.position;
                save.Items.Add(new SavedItem { Type = item.Type.ToString(), Amount = item.Amount, X = p.x, Y = p.y, Z = p.z, Life = item.RemainingLife,
                    Durability = item.Durability > 0 ? item.Durability : (int?)null });
            }

            return JToken.FromObject(save);
        }

        public void Restore(JToken data, int version)
        {
            // 먼저 저장본을 다 읽고 검사한다. 읽다가 실패하면(예외) 지금 바닥 아이템은 그대로 남는다.
            var restore = new List<(ResourceType Type, int Amount, Vector3 At, float Life, int Durability)>();
            if (data != null)
            {
                foreach (var saved in data.ToObject<ItemsSave>()?.Items ?? new List<SavedItem>())
                {
                    if (saved == null || saved.Amount <= 0) continue;
                    // 이름만 받는다. "3" 같은 숫자 글자나 없어진 이름은 건너뛴다.
                    if (string.IsNullOrEmpty(saved.Type) || char.IsDigit(saved.Type[0]) ||
                        !Enum.TryParse(saved.Type, out ResourceType type) || !Enum.IsDefined(typeof(ResourceType), type))
                    {
                        Debug.LogWarning($"[GroundItemSaveSection] 모르는 아이템 종류라 건너뜀: {saved.Type}");
                        continue;
                    }

                    if (ResourceTypeNames.Removed(type)) continue;

                    var at = new Vector3(saved.X, saved.Y, saved.Z);
                    if (float.IsNaN(at.x) || float.IsNaN(at.y) || float.IsNaN(at.z) ||
                        float.IsInfinity(at.x) || float.IsInfinity(at.y) || float.IsInfinity(at.z))
                    {
                        Debug.LogWarning($"[GroundItemSaveSection] 위치가 이상해서 건너뜀: {saved.Type}");
                        continue;
                    }

                    // 수명: 없으면(옛 저장본) 0 → Spawn 기본(3분). 이상한 값도 기본으로. 거의 다 된 것은 버린다.
                    float life = saved.Life ?? 0f;
                    if (float.IsNaN(life) || float.IsInfinity(life) || life < 0f) life = 0f;
                    if (saved.Life.HasValue && life < MinLife) continue;

                    // 저장한 뒤 한 칸 개수가 줄었으면 나눠 놓는다(한 칸보다 큰 묶음은 줍지 못한다).
                    int stack = Math.Max(1, ResourceTypeNames.StackLimit(type, saved.Amount));
                    for (int left = saved.Amount; left > 0; left -= stack) restore.Add((type, Math.Min(left, stack), at, life, saved.Durability ?? 0));
                }
            }

            // 지금 있는 것을 모두 치운다(아침 되감기에서도 불리므로). 목록을 돌면서 지우면 목록이 바뀌어서 복사해 둔다.
            // Destroy는 프레임 끝에 일어나므로 먼저 끈다. 꺼지면(OnDisable) 바로 GroundItem.All에서 빠져서, 같은 프레임에 저장해도 옛것이 섞이지 않는다.
            foreach (var item in new List<GroundItem>(GroundItem.All))
            {
                if (item == null) continue;
                item.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(item.gameObject);
            }

            foreach (var (type, amount, at, life, durability) in restore)
            {
                if (life > 0f) GroundItem.Spawn(type, amount, at, Vector3.zero, lifeSeconds: life, durability: durability);
                else GroundItem.Spawn(type, amount, at, Vector3.zero, durability: durability);
            }
        }

        /// <summary>파일 모양: {"items":[{"type":"Wood","amount":3,"x":1.0,"y":2.0,"z":3.0}]}</summary>
        private sealed class ItemsSave
        {
            [JsonProperty("items")]
            public List<SavedItem> Items { get; set; } = new List<SavedItem>();
        }

        private sealed class SavedItem
        {
            [JsonProperty("type")]
            public string Type { get; set; }

            [JsonProperty("amount")]
            public int Amount { get; set; }

            [JsonProperty("x")]
            public float X { get; set; }

            [JsonProperty("y")]
            public float Y { get; set; }

            [JsonProperty("z")]
            public float Z { get; set; }

            /// <summary>남은 수명(초). 옛 저장본에는 없다(null).</summary>
            [JsonProperty("life", NullValueHandling = NullValueHandling.Ignore)]
            public float? Life { get; set; }

            /// <summary>남은 내구도. 닳지 않는 것과 옛 저장본에는 없다(null = 새것).</summary>
            [JsonProperty("durability", NullValueHandling = NullValueHandling.Ignore)]
            public int? Durability { get; set; }
        }
    }
}
