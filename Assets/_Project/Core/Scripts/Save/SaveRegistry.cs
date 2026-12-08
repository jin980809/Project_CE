using System;
using System.Collections.Generic;

namespace ProjectCE.Core
{
    /// <summary>
    /// 지금 켜져 있는 저장 칸(<see cref="ISaveSection"/>) 목록. 기능은 OnEnable에서 Register, OnDisable에서 Unregister.
    /// 저장 시스템이 CaptureInto(저장)와 RestoreFrom(되살리기)으로 모든 칸을 한 번에 돌린다.
    /// 한 칸이 실패해도 다른 칸은 계속한다. 실패는 problems에 적어 돌려준다.
    /// </summary>
    public static class SaveRegistry
    {
        private static readonly Dictionary<string, ISaveSection> Registered = new Dictionary<string, ISaveSection>(StringComparer.Ordinal);

        public static IReadOnlyCollection<ISaveSection> Sections => Registered.Values;

        public static void Register(ISaveSection section)
        {
            if (section == null) throw new ArgumentNullException(nameof(section));
            if (string.IsNullOrEmpty(section.Id)) throw new ArgumentException("저장 칸 Id가 비어 있습니다.", nameof(section));
            if (Registered.TryGetValue(section.Id, out var existing) && !ReferenceEquals(existing, section))
            {
                throw new InvalidOperationException($"저장 칸 \"{section.Id}\"이 이미 등록되어 있습니다. 칸 Id는 기능마다 달라야 합니다.");
            }

            Registered[section.Id] = section;
        }

        public static void Unregister(ISaveSection section)
        {
            if (section == null) return;
            if (Registered.TryGetValue(section.Id ?? string.Empty, out var existing) && ReferenceEquals(existing, section))
            {
                Registered.Remove(section.Id);
            }
        }

        /// <summary>
        /// 모든 칸의 지금 상태를 save.Sections에 담는다. 등록되지 않은 칸과, 저장에 실패한 칸의 이전 내용은 그대로 둔다.
        /// </summary>
        public static void CaptureInto(WorldSaveData save, List<string> problems)
        {
            foreach (var section in Ordered())
            {
                try
                {
                    save.Sections[section.Id] = new SaveSectionData { Version = section.Version, Data = section.Capture() };
                }
                catch (Exception e)
                {
                    problems?.Add($"[{section.Id}] 저장 실패(이전 저장 내용 유지): {e.Message}");
                }
            }
        }

        /// <summary>
        /// 저장본대로 모든 칸을 되살린다. Order 순서. 저장본에 없는 칸은 Restore(null, 0).
        /// 한 칸이라도 되살리지 못했으면 false. (그래도 나머지 칸은 계속한다)
        /// </summary>
        public static bool RestoreFrom(WorldSaveData save, List<string> problems)
        {
            var ok = true;
            foreach (var section in Ordered())
            {
                save.Sections.TryGetValue(section.Id, out var data);
                if (data != null && data.Version > section.Version)
                {
                    problems?.Add($"[{section.Id}] 저장 형식 v{data.Version}이 이 게임(v{section.Version})보다 새것이라 되살리지 않았습니다. 게임을 업데이트하세요.");
                    ok = false;
                    continue;
                }

                try
                {
                    section.Restore(data?.Data, data?.Version ?? 0);
                }
                catch (Exception e)
                {
                    problems?.Add($"[{section.Id}] 되살리기 실패: {e.Message}");
                    ok = false;
                }
            }

            return ok;
        }

        /// <summary>테스트·씬 정리용.</summary>
        public static void Clear() => Registered.Clear();

        private static List<ISaveSection> Ordered()
        {
            var list = new List<ISaveSection>(Registered.Values);
            list.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            return list;
        }
    }
}
