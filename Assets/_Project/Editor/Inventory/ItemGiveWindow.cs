using System;
using System.Collections.Generic;
using System.Reflection;
using ProjectCE.Core;
using ProjectCE.Features.Inventory;
using UnityEditor;
using UnityEngine;

namespace ProjectCE.Editor.Inventory
{
    /// <summary>
    /// Play 중에 내 가방에 아이템을 하나씩 골라 넣는 테스트 창(12-18, 예전 F9 묶음 대신).
    /// 목록은 ResourceType 전체에서 지운 아이템([Obsolete])만 빼고 items.json 분류별로 묶는다.
    /// 참가자로 써도 된다: 가방은 내 PC에 있고 방장에게는 가방 보고로 전해진다.
    /// </summary>
    public sealed class ItemGiveWindow : EditorWindow
    {
        private struct Entry
        {
            public ResourceType Type;
            public string Label;
            public string Search;
        }

        private static readonly (ItemCategory? Category, string Name)[] Groups =
        {
            (ItemCategory.Material, "재료"),
            (ItemCategory.Tool, "도구"),
            (ItemCategory.Equipment, "장비·옷"),
            (ItemCategory.Food, "음식"),
            (ItemCategory.Drink, "마실 것"),
            (ItemCategory.Placeable, "설치물"),
            (ItemCategory.Misc, "기타"),
            (null, "items.json에 없음"),
        };

        private readonly Dictionary<string, List<Entry>> _groups = new Dictionary<string, List<Entry>>();
        private readonly HashSet<string> _closed = new HashSet<string>();
        private PlayerInventory _bag;
        private string _search = "";
        private int _amount = 10;
        private Vector2 _scroll;
        private string _message;

        [MenuItem("ProjectCE/Test/아이템 넣기")]
        private static void Open() => GetWindow<ItemGiveWindow>("아이템 넣기");

        private void OnInspectorUpdate() => Repaint();

        private void OnGUI()
        {
            if (!Application.isPlaying)
            {
                _bag = null;
                _message = null;
                EditorGUILayout.HelpBox("Play를 눌러 섬이 열리면 아이템을 넣을 수 있습니다.", MessageType.Info);
                return;
            }
            // 가방은 섬 씬의 내 생존자에게만 있다(대기실·타이틀에는 없음).
            if (_bag == null) _bag = FindFirstObjectByType<PlayerInventory>();
            if (_bag == null)
            {
                EditorGUILayout.HelpBox("내 가방(PlayerInventory)을 찾지 못했습니다. 섬에 들어간 뒤 다시 보세요.", MessageType.Warning);
                return;
            }
            if (_groups.Count == 0) Collect();

            EditorGUILayout.LabelField($"가방 {_bag.UsedSlots} / {_bag.SlotCount}칸 사용 중");
            _search = EditorGUILayout.TextField("찾기", _search);
            _amount = Mathf.Max(1, EditorGUILayout.IntField("넣을 개수", _amount));
            if (!string.IsNullOrEmpty(_message)) EditorGUILayout.HelpBox(_message, MessageType.None);

            string filter = _search.Trim().ToLowerInvariant();
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            foreach (var (_, name) in Groups)
            {
                if (!_groups.TryGetValue(name, out var entries)) continue;
                bool searching = filter.Length > 0;
                if (!searching)
                {
                    bool open = EditorGUILayout.Foldout(!_closed.Contains(name), $"{name} ({entries.Count})", true, EditorStyles.foldoutHeader);
                    if (open) _closed.Remove(name);
                    else _closed.Add(name);
                    if (!open) continue;
                }
                foreach (var entry in entries)
                    if (!searching || entry.Search.Contains(filter)) DrawRow(entry);
            }
            EditorGUILayout.EndScrollView();
        }

        private void DrawRow(in Entry entry)
        {
            int stack = _bag.StackFor(entry.Type);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(entry.Label, GUILayout.MinWidth(120));
                EditorGUILayout.LabelField($"가진 {_bag.Get(entry.Type)}", GUILayout.Width(60));
                if (GUILayout.Button("+1", GUILayout.Width(36))) Give(entry, 1);
                // 한 칸에 하나만 들어가는 도구·장비는 개수만큼 칸을 차지하므로 그대로 넣는다.
                if (GUILayout.Button("+" + _amount, GUILayout.Width(48))) Give(entry, _amount);
                using (new EditorGUI.DisabledScope(stack <= 1))
                    if (GUILayout.Button("한 칸(" + stack + ")", GUILayout.Width(72))) Give(entry, stack);
            }
        }

        private void Give(in Entry entry, int amount)
        {
            int added = _bag.Add(entry.Type, amount);
            _message = added == amount ? $"{entry.Label} {added}개를 넣었습니다."
                : added > 0 ? $"가방이 차서 {entry.Label} {amount}개 중 {added}개만 넣었습니다."
                : $"가방에 빈 칸이 없어 {entry.Label}을(를) 넣지 못했습니다.";
        }

        private void Collect()
        {
            _groups.Clear();
            foreach (ResourceType type in Enum.GetValues(typeof(ResourceType)))
            {
                // 지운 아이템은 번호 자리만 남아 있다.
                var field = typeof(ResourceType).GetField(type.ToString(), BindingFlags.Public | BindingFlags.Static);
                if (field == null || field.IsDefined(typeof(ObsoleteAttribute), false)) continue;
                var def = ItemDatabase.Find(type);
                string group = Array.Find(Groups, g => g.Category == def?.Category).Name;
                string korean = ResourceTypeNames.Korean(type);
                string label = korean == type.ToString() ? korean : $"{korean} ({type})";
                if (!_groups.TryGetValue(group, out var list)) _groups[group] = list = new List<Entry>();
                list.Add(new Entry { Type = type, Label = label, Search = label.ToLowerInvariant() });
            }
        }
    }
}
