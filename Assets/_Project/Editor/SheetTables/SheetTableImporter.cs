using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectCE.Shared.Tables;
using UnityEditor;
using UnityEngine;

namespace ProjectCE.Editor
{
    /// <summary>
    /// 기획 시트(.xlsx)를 읽어 검사한 뒤 표마다 JSON과 C# 클래스를 만듭니다.
    /// 폴더 안의 모든 xlsx·모든 시트를 한 번에 읽는 이유는, ID가 모든 표를 통틀어 하나여야 하고
    /// ReferenceTable이 다른 파일의 표를 가리킬 수 있어서 전체를 봐야 검사할 수 있기 때문입니다.
    /// 오류가 하나라도 있으면 아무 파일도 바꾸지 않습니다(이전 JSON을 그대로 씀).
    ///
    /// 기획 시트는 구글 드라이브에 있습니다. 드라이브에서 폴더를 우클릭 → 다운로드하면 구글 시트가 xlsx로 바뀐 zip이 받아지고,
    /// 그 압축을 푼 폴더를 고르면 됩니다. (구글 API로 바로 읽는 방법은 서비스 계정이 필요해 지금은 쓰지 않습니다)
    ///
    /// 출력 폴더 두 곳(JSON, 생성 코드)은 이 가져오기만 쓰는 곳이라, 시트에서 사라진 표의 파일은 지웁니다.
    /// 시트 이름을 바꿨을 때 옛 JSON이 남으면 같은 ID가 두 번 있어 게임이 표를 아예 못 읽기 때문입니다.
    ///
    /// 기존 수치표(Data/Tables, TableImporter)와는 형식이 달라(문자열 id·중첩 배열 vs 정수 ID·평평한 열)
    /// 다른 폴더(Data/SheetTables/Resources/SheetTables)에 씁니다. 그래서 TableAutoImport도 건드리지 않습니다.
    /// </summary>
    internal static class SheetTableImporter
    {
        /// <summary>빌드에 들어가야 게임이 읽을 수 있어서 Resources 아래에 씁니다. GameTables가 여기서 기본 표를 읽습니다.</summary>
        public const string OutputDir = "Assets/_Project/Data/SheetTables/Resources/" + ProjectCE.Core.GameTables.ResourceFolder;
        /// <summary>표마다 자동 생성하는 C# 클래스(SurvivalStatRow 등)와 Tables 입구가 들어가는 곳. Features에서 바로 쓸 수 있게 Core 아래.</summary>
        public const string GeneratedCodeDir = "Assets/_Project/Core/Scripts/Tables/Generated";
        private const string SourcePrefKey = "ProjectCE.SheetTables.SourceDir";
        private const string Log = "[기획 시트] ";

        [MenuItem("ProjectCE/Tables/기획 시트 폴더 선택 후 가져오기...")]
        private static void ImportWithPicker() => PickAndImport(false);

        [MenuItem("ProjectCE/Tables/기획 시트 다시 가져오기")]
        private static void Reimport() => ImportRemembered(false);

        /// <summary>시연·제출용. 미정 값(빈 필수 칸)과 없는 표를 가리키는 참조도 오류로 막습니다.</summary>
        [MenuItem("ProjectCE/Tables/기획 시트 다시 가져오기 (제출용 엄격 검사)")]
        private static void ReimportStrict() => ImportRemembered(true);

        private static void PickAndImport(bool strict)
        {
            var start = EditorPrefs.GetString(SourcePrefKey, "");
            var dir = EditorUtility.OpenFolderPanel("기획 시트(.xlsx) 폴더", start, "");
            if (string.IsNullOrEmpty(dir)) return;
            EditorPrefs.SetString(SourcePrefKey, dir);
            Import(dir, strict);
        }

        private static void ImportRemembered(bool strict)
        {
            var dir = EditorPrefs.GetString(SourcePrefKey, "");
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
            {
                PickAndImport(strict);
                return;
            }
            Import(dir, strict);
        }

        /// <summary>폴더의 xlsx를 모두 읽어 내보냅니다. 성공하면 true.</summary>
        public static bool Import(string sourceDir, bool strict = false)
        {
            var files = Directory.GetFiles(sourceDir, "*.xlsx")
                .Where(f => !Path.GetFileName(f).StartsWith("~$", StringComparison.Ordinal)) // 엑셀이 열려 있을 때 생기는 잠금 파일
                .OrderBy(f => f, StringComparer.Ordinal)
                .ToArray();
            if (files.Length == 0)
            {
                Debug.LogWarning(Log + $"'{sourceDir}'에 xlsx 파일이 없습니다.");
                return false;
            }

            var issues = new List<TableIssue>();
            var tables = new List<SheetTable>();
            foreach (var file in files)
            {
                List<KeyValuePair<string, string[][]>> sheets;
                try
                {
                    var problems = new List<string>();
                    sheets = XlsxSheetReader.Read(file, problems);
                    foreach (var problem in problems) issues.Add(new TableIssue(true, Path.GetFileName(file), 0, null, problem));
                }
                catch (Exception e) when (e is IOException || e is InvalidDataException || e is System.Xml.XmlException)
                {
                    issues.Add(new TableIssue(true, Path.GetFileName(file), 0, null, "파일을 읽지 못했습니다: " + e.Message));
                    continue;
                }

                foreach (var sheet in sheets)
                {
                    var table = SheetTableParser.Parse(sheet.Key, sheet.Value, issues, strict);
                    if (table != null) tables.Add(table);
                }
            }
            SheetTableValidator.Validate(tables, issues, strict);
            var code = SheetTableCodeGen.Generate(tables, issues);

            // 쓰기 전에 무엇을 쓰고 지울지 모두 정합니다. 여기서 문제가 나오면 아무것도 바꾸지 않습니다.
            var writes = new List<KeyValuePair<string, string>>();
            var deletes = new List<string>();
            foreach (var table in tables) PlanWrite(writes, $"{OutputDir}/{table.Name}.json", SheetTableJson.Write(table));
            foreach (var pair in code) PlanWrite(writes, $"{GeneratedCodeDir}/{pair.Key}", pair.Value);
            PlanJsonDeletes(deletes, tables);
            PlanCodeDeletes(deletes, code, issues);

            foreach (var issue in issues.Where(i => !i.IsError)) Debug.LogWarning(Log + issue);
            var errors = issues.Where(i => i.IsError).ToList();
            if (errors.Count > 0)
            {
                foreach (var issue in errors) Debug.LogError(Log + issue);
                Debug.LogError(Log + $"오류 {errors.Count}개로 내보내기를 멈췄습니다. 이전 JSON·코드를 그대로 씁니다.");
                return false;
            }

            var done = 0;
            try
            {
                Directory.CreateDirectory(OutputDir);
                Directory.CreateDirectory(GeneratedCodeDir);
                foreach (var pair in writes)
                {
                    File.WriteAllText(pair.Key, pair.Value, new System.Text.UTF8Encoding(false));
                    done++;
                }
                foreach (var path in deletes)
                {
                    if (!AssetDatabase.DeleteAsset(path)) throw new IOException($"{path}를 지우지 못했습니다.");
                    Debug.Log(Log + $"시트에 없는 표의 파일 {path}를 지웠습니다.");
                    done++;
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // 파일은 모두 git에 있으므로 되돌리기는 git으로 합니다.
                Debug.LogError(Log + $"쓰는 도중 실패했습니다: {e.Message}\n" +
                               $"바꿀 파일 {writes.Count + deletes.Count}개 중 {done}개만 바뀌었을 수 있습니다. " +
                               "git status로 확인하고 git restore로 되돌린 뒤 원인(파일 잠금·권한)을 해결하고 다시 가져와 주세요.");
                AssetDatabase.Refresh();
                return false;
            }

            AssetDatabase.Refresh();
            ProjectCE.Core.GameTables.ResetToBuiltin(); // 에디터에서 이미 읽어 둔 표가 있으면 새 JSON으로 다시 읽게
            var jsonChanged = writes.Count(w => w.Key.EndsWith(".json", StringComparison.Ordinal));
            Debug.Log(Log + $"가져오기 완료{(strict ? "(제출용 엄격 검사)" : "")}: 파일 {files.Length}개, 표 {tables.Count}개, 행 {tables.Sum(t => t.Rows.Count)}개, " +
                      $"바뀐 JSON {jsonChanged}개, 바뀐 코드 {writes.Count - jsonChanged}개, 지운 파일 {deletes.Count}개");
            return true;
        }

        // 내용이 같으면 쓰지 않아 git에 불필요한 변경이 생기지 않고, 생성 코드가 바뀌지 않았으면 다시 컴파일하지 않게 합니다.
        private static void PlanWrite(List<KeyValuePair<string, string>> writes, string path, string content)
        {
            if (File.Exists(path) && File.ReadAllText(path) == content) return;
            writes.Add(new KeyValuePair<string, string>(path, content));
        }

        // JSON 폴더는 이 가져오기만 쓰므로, 지금 시트에 없는 표의 JSON은 지웁니다(시트 이름을 바꾼 경우 등).
        private static void PlanJsonDeletes(List<string> deletes, List<SheetTable> tables)
        {
            if (!Directory.Exists(OutputDir)) return;
            var names = new HashSet<string>(tables.Select(t => t.Name + ".json"), StringComparer.OrdinalIgnoreCase);
            foreach (var path in Directory.GetFiles(OutputDir, "*.json"))
            {
                var file = Path.GetFileName(path);
                if (!names.Contains(file)) deletes.Add($"{OutputDir}/{file}");
            }
        }

        // 생성 코드 폴더에서 자동 생성 표시가 없는 파일은 사람이 넣은 것으로 보고 덮어쓰지도 지우지도 않습니다.
        private static void PlanCodeDeletes(List<string> deletes, Dictionary<string, string> code, List<TableIssue> issues)
        {
            if (!Directory.Exists(GeneratedCodeDir)) return;
            var generated = new HashSet<string>(code.Keys, StringComparer.OrdinalIgnoreCase);
            foreach (var path in Directory.GetFiles(GeneratedCodeDir, "*.cs"))
            {
                var file = Path.GetFileName(path);
                var isGenerated = File.ReadAllText(path).StartsWith(SheetTableCodeGen.Marker, StringComparison.Ordinal);
                if (generated.Contains(file))
                {
                    if (!isGenerated)
                        issues.Add(new TableIssue(true, file, 0, null, $"{GeneratedCodeDir}/{file}는 자동 생성 파일이 아닌데 같은 이름으로 만들어야 합니다. 그 파일을 다른 곳으로 옮겨 주세요."));
                    continue;
                }
                if (isGenerated) deletes.Add($"{GeneratedCodeDir}/{file}");
            }
        }
    }
}
