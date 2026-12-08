using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;

namespace ProjectCE.Editor
{
    /// <summary>
    /// .xlsx 파일에서 시트별 칸 문자열을 꺼냅니다. 엑셀 라이브러리를 추가하지 않으려고 zip 안의 XML을 직접 읽습니다.
    /// 값만 읽고 서식·수식은 보지 않습니다(수식 칸은 엑셀이 저장해 둔 마지막 계산값).
    /// 구글 시트는 "파일 → 다운로드 → Microsoft Excel(.xlsx)"로 받은 파일을 그대로 읽을 수 있습니다.
    /// </summary>
    internal static class XlsxSheetReader
    {
        private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        private static readonly XNamespace RelNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        private static readonly XNamespace PackageRel = "http://schemas.openxmlformats.org/package/2006/relationships";

        /// <summary>시트 이름 → cells[행][열](0부터). 시트 순서는 통합 문서 순서 그대로.</summary>
        public static List<KeyValuePair<string, string[][]>> Read(string path)
        {
            // 엑셀이 파일을 열고 있어도 읽을 수 있게 공유 모드로 엽니다.
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
            {
                var shared = ReadSharedStrings(zip);
                var targets = ReadRelationships(zip);
                var workbook = Load(zip, "xl/workbook.xml") ?? throw new InvalidDataException("xl/workbook.xml이 없습니다. xlsx 파일이 맞는지 확인해 주세요.");

                var result = new List<KeyValuePair<string, string[][]>>();
                foreach (var sheet in workbook.Descendants(Main + "sheet"))
                {
                    var name = (string)sheet.Attribute("name");
                    var relId = (string)sheet.Attribute(RelNs + "id");
                    if (name == null || relId == null || !targets.TryGetValue(relId, out var target)) continue;
                    var xml = Load(zip, target);
                    if (xml == null) continue;
                    result.Add(new KeyValuePair<string, string[][]>(name, ReadCells(xml, shared)));
                }
                return result;
            }
        }

        private static XDocument Load(ZipArchive zip, string entryPath)
        {
            var entry = zip.GetEntry(entryPath);
            if (entry == null) return null;
            using (var s = entry.Open()) return XDocument.Load(s);
        }

        private static List<string> ReadSharedStrings(ZipArchive zip)
        {
            var doc = Load(zip, "xl/sharedStrings.xml");
            if (doc == null) return new List<string>();
            // 한 칸 안에서 글자 서식이 바뀌면 <r><t>로 쪼개져 있으므로 t를 모두 이어 붙입니다.
            return doc.Root.Elements(Main + "si").Select(TextOf).ToList();
        }

        private static string TextOf(XElement si) =>
            string.Concat(si.Descendants(Main + "t").Where(t => t.Parent?.Name != Main + "rPh").Select(t => t.Value));

        private static Dictionary<string, string> ReadRelationships(ZipArchive zip)
        {
            var map = new Dictionary<string, string>();
            var doc = Load(zip, "xl/_rels/workbook.xml.rels");
            if (doc == null) return map;
            foreach (var rel in doc.Root.Elements(PackageRel + "Relationship"))
            {
                var id = (string)rel.Attribute("Id");
                var target = (string)rel.Attribute("Target");
                if (id == null || target == null) continue;
                // Target은 보통 "worksheets/sheet1.xml"(xl/ 기준)이고, 가끔 "/xl/worksheets/..." 절대 경로입니다.
                map[id] = target.StartsWith("/", StringComparison.Ordinal) ? target.Substring(1) : "xl/" + target;
            }
            return map;
        }

        private static string[][] ReadCells(XDocument sheet, List<string> shared)
        {
            var rows = new SortedDictionary<int, SortedDictionary<int, string>>();
            foreach (var c in sheet.Descendants(Main + "c"))
            {
                var reference = (string)c.Attribute("r");
                if (reference == null || !TryParseReference(reference, out var row, out var column)) continue;
                var value = CellValue(c, shared);
                if (string.IsNullOrEmpty(value)) continue;
                if (!rows.TryGetValue(row, out var line)) rows[row] = line = new SortedDictionary<int, string>();
                line[column] = value;
            }

            var count = rows.Count == 0 ? 0 : rows.Keys.Max() + 1;
            var cells = new string[count][];
            for (var r = 0; r < count; r++)
            {
                if (!rows.TryGetValue(r, out var line))
                {
                    cells[r] = Array.Empty<string>();
                    continue;
                }
                var array = new string[line.Keys.Max() + 1];
                foreach (var pair in line) array[pair.Key] = pair.Value;
                cells[r] = array;
            }
            return cells;
        }

        private static string CellValue(XElement c, List<string> shared)
        {
            var type = (string)c.Attribute("t");
            if (type == "inlineStr")
            {
                var inline = c.Element(Main + "is");
                return inline == null ? null : TextOf(inline);
            }
            var v = c.Element(Main + "v")?.Value;
            if (v == null) return null;
            if (type == "s") return int.TryParse(v, out var index) && index >= 0 && index < shared.Count ? shared[index] : null;
            if (type == "b") return v == "1" ? "TRUE" : "FALSE";
            return v; // 숫자(n), 수식 문자열(str), 오류(e)
        }

        // "AB12" → 행 11, 열 27 (0부터)
        private static bool TryParseReference(string reference, out int row, out int column)
        {
            row = column = 0;
            var i = 0;
            while (i < reference.Length && char.IsLetter(reference[i]))
            {
                column = column * 26 + (char.ToUpperInvariant(reference[i]) - 'A' + 1);
                i++;
            }
            if (i == 0 || i == reference.Length || !int.TryParse(reference.Substring(i), out row)) return false;
            row -= 1;
            column -= 1;
            return row >= 0 && column >= 0;
        }
    }
}
