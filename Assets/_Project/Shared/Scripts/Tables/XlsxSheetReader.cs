using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace ProjectCE.Shared.Tables
{
    /// <summary>
    /// .xlsx 파일에서 시트별 칸 문자열을 꺼냅니다. 엑셀 라이브러리를 추가하지 않으려고 zip 안의 XML을 직접 읽습니다.
    /// 값만 읽고 서식·수식은 보지 않습니다(수식 칸은 엑셀이 저장해 둔 마지막 계산값).
    /// 구글 시트는 "파일 → 다운로드 → Microsoft Excel(.xlsx)"로 받은 파일을 그대로 읽을 수 있습니다.
    /// </summary>
    public static class XlsxSheetReader
    {
        // 서버 업로드에서도 쓰므로, 작은 파일로 메모리를 다 쓰게 만드는 파일을 막습니다. 기획 시트는 이보다 훨씬 작습니다.
        private const int MaxRows = 20000, MaxColumns = 500;
        private const long MaxXmlCharacters = 30_000_000;

        private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        private static readonly XNamespace RelNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        private static readonly XNamespace PackageRel = "http://schemas.openxmlformats.org/package/2006/relationships";

        /// <summary>
        /// 시트 이름 → cells[행][열](0부터). 시트 순서는 통합 문서 순서 그대로.
        /// 빈 칸과 "읽지 못한 칸"(오류 값, 계산 결과 없는 수식, 깨진 글자 번호)을 구분하려고, 읽지 못한 것은 problems에 "시트 칸주소: 이유"로 넣습니다.
        /// </summary>
        public static List<KeyValuePair<string, string[][]>> Read(Stream stream, List<string> problems)
        {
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
                    // 시트 목록에는 있는데 내용을 못 찾으면 조용히 빠지지 않게 알립니다.
                    var xml = relId != null && targets.TryGetValue(relId, out var target) ? Load(zip, target) : null;
                    if (name == null || xml == null)
                    {
                        problems.Add($"시트 '{name ?? "(이름 없음)"}'의 내용을 찾지 못했습니다.");
                        continue;
                    }
                    result.Add(new KeyValuePair<string, string[][]>(name, ReadCells(name, xml, shared, problems)));
                }
                return result;
            }
        }

        private static XDocument Load(ZipArchive zip, string entryPath)
        {
            var entry = zip.GetEntry(entryPath);
            if (entry == null) return null;
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, MaxCharactersInDocument = MaxXmlCharacters };
            using (var s = entry.Open())
            using (var reader = XmlReader.Create(s, settings)) return XDocument.Load(reader);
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

        private static string[][] ReadCells(string sheetName, XDocument sheet, List<string> shared, List<string> problems)
        {
            var rows = new SortedDictionary<int, SortedDictionary<int, string>>();
            foreach (var c in sheet.Descendants(Main + "c"))
            {
                var reference = (string)c.Attribute("r");
                if (reference == null || !TryParseReference(reference, out var row, out var column)) continue;
                var value = CellValue(c, shared, out var problem);
                if (problem != null) problems.Add($"시트 '{sheetName}' {reference}: {problem}");
                if (string.IsNullOrEmpty(value)) continue;
                if (row >= MaxRows || column >= MaxColumns)
                    throw new InvalidDataException($"시트 '{sheetName}' {reference}: 표가 너무 큽니다(최대 {MaxRows}행, {MaxColumns}열).");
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

        private static string CellValue(XElement c, List<string> shared, out string problem)
        {
            problem = null;
            var type = (string)c.Attribute("t");
            if (type == "inlineStr")
            {
                var inline = c.Element(Main + "is");
                return inline == null ? null : TextOf(inline);
            }
            var v = c.Element(Main + "v")?.Value;
            if (v == null)
            {
                // 수식은 있는데 저장된 결과가 없으면 빈 칸으로 읽혀 표가 거기서 끝날 수 있어 알립니다.
                if (c.Element(Main + "f") != null) problem = "수식 결과가 파일에 저장돼 있지 않습니다. 시트를 다시 계산·저장한 뒤 받아 주세요.";
                return null;
            }
            switch (type)
            {
                case "s":
                    if (int.TryParse(v, out var index) && index >= 0 && index < shared.Count) return shared[index];
                    problem = $"글자 번호 {v}를 찾지 못했습니다(파일이 깨졌을 수 있음).";
                    return null;
                case "b":
                    return v == "1" ? "TRUE" : "FALSE";
                case "e":
                    problem = $"수식 오류 값({v})입니다.";
                    return null;
                default:
                    return v; // 숫자(n), 수식 문자열(str)
            }
        }

        // "AB12" → 행 11, 열 27 (0부터)
        private static bool TryParseReference(string reference, out int row, out int column)
        {
            row = column = 0;
            var i = 0;
            while (i < reference.Length && i < 4 && char.IsLetter(reference[i]))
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
