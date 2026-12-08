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
    /// TODO(인벤토리 담당 확인): GroundItem의 남은 수명을 읽을 통로가 없어서, 되살린 아이템은 수명(3분)을 처음부터 다시 센다.
    /// </summary>
    public sealed class GroundItemSaveSection : ISaveSection
    {
        public static readonly GroundItemSaveSection Instance = new GroundItemSaveSection();

        public string Id => "world.items";

        public int Version => 1;

        public int Order => SaveOrder.World;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void RegisterOnLoad() => SaveRegistry.Register(Instance);

        public JToken Capture()
        {
            var save = new ItemsSave();
            foreach (var item in GroundItem.All)
            {
                if (item == null || item.Flying || item.Amount <= 0) continue;
                var p = item.transform.position;
                save.Items.Add(new SavedItem { Type = item.Type.ToString(), Amount = item.Amount, X = p.x, Y = p.y, Z = p.z });
            }

            return JToken.FromObject(save);
        }

        public void Restore(JToken data, int version)
        {
            // 먼저 저장본을 다 읽고 검사한다. 읽다가 실패하면(예외) 지금 바닥 아이템은 그대로 남는다.
            var restore = new List<(ResourceType Type, int Amount, Vector3 At)>();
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

                    var at = new Vector3(saved.X, saved.Y, saved.Z);
                    if (float.IsNaN(at.x) || float.IsNaN(at.y) || float.IsNaN(at.z) ||
                        float.IsInfinity(at.x) || float.IsInfinity(at.y) || float.IsInfinity(at.z))
                    {
                        Debug.LogWarning($"[GroundItemSaveSection] 위치가 이상해서 건너뜀: {saved.Type}");
                        continue;
                    }

                    restore.Add((type, saved.Amount, at));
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

            foreach (var (type, amount, at) in restore)
            {
                GroundItem.Spawn(type, amount, at, Vector3.zero);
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
        }
    }
}
