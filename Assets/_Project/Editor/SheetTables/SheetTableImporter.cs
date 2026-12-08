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
    /// 기획 시트(.xlsx)를 읽어 검사한 뒤 표마다 JSON으로 내보냅니다.
    /// 폴더 안의 모든 xlsx·모든 시트를 한 번에 읽는 이유는, ID가 모든 표를 통틀어 하나여야 하고
    /// ReferenceTable이 다른 파일의 표를 가리킬 수 있어서 전체를 봐야 검사할 수 있기 때문입니다.
    /// 오류가 하나라도 있으면 아무 파일도 바꾸지 않습니다(이전 JSON을 그대로 씀).
    ///
    /// 기획 시트는 구글 드라이브에 있습니다. 드라이브에서 폴더를 우클릭 → 다운로드하면 구글 시트가 xlsx로 바뀐 zip이 받아지고,
    /// 그 압축을 푼 폴더를 고르면 됩니다. (구글 API로 바로 읽는 방법은 서비스 계정이 필요해 지금은 쓰지 않습니다)
    ///
    /// 기존 수치표(Data/Tables, TableImporter)와는 형식이 달라(문자열 id·중첩 배열 vs 정수 ID·평평한 열)
    /// 다른 폴더(Data/SheetTables/Resources/SheetTables)에 씁니다. 그래서 TableAutoImport도 건드리지 않습니다.
    /// </summary>
    internal static class SheetTableImporter
    {
        /// <summary>빌드에 들어가야 게임이 읽을 수 있어서 Resources 아래에 씁니다. GameTables가 여기서 기본 표를 읽습니다.</summary>
        public const string OutputDir = "Assets/_Project/Data/SheetTables/Resources/" + ProjectCE.Core.GameTables.ResourceFolder;
        private const string SourcePrefKey = "ProjectCE.SheetTables.SourceDir";
        private const string Log = "[기획 시트] ";

        [MenuItem("ProjectCE/Tables/기획 시트 폴더 선택 후 가져오기...")]
        private static void ImportWithPicker()
        {
            var start = EditorPrefs.GetString(SourcePrefKey, "");
            var dir = EditorUtility.OpenFolderPanel("기획 시트(.xlsx) 폴더", start, "");
            if (string.IsNullOrEmpty(dir)) return;
            EditorPrefs.SetString(SourcePrefKey, dir);
            Import(dir);
        }

        [MenuItem("ProjectCE/Tables/기획 시트 다시 가져오기")]
        private static void Reimport()
        {
            var dir = EditorPrefs.GetString(SourcePrefKey, "");
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
            {
                ImportWithPicker();
                return;
            }
            Import(dir);
        }

        /// <summary>폴더의 xlsx를 모두 읽어 내보냅니다. 성공하면 true.</summary>
        public static bool Import(string sourceDir)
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
                    sheets = XlsxSheetReader.Read(file);
                }
                catch (Exception e) when (e is IOException || e is InvalidDataException || e is System.Xml.XmlException)
                {
                    issues.Add(new TableIssue(true, Path.GetFileName(file), 0, null, "파일을 읽지 못했습니다: " + e.Message));
                    continue;
                }

                foreach (var sheet in sheets)
                {
                    var table = SheetTableParser.Parse(sheet.Key, sheet.Value, issues);
                    if (table != null) tables.Add(table);
                }
            }
            SheetTableValidator.Validate(tables, issues);

            foreach (var issue in issues.Where(i => !i.IsError)) Debug.LogWarning(Log + issue);
            var errors = issues.Where(i => i.IsError).ToList();
            if (errors.Count > 0)
            {
                foreach (var issue in errors) Debug.LogError(Log + issue);
                Debug.LogError(Log + $"오류 {errors.Count}개로 내보내기를 멈췄습니다. 이전 JSON을 그대로 씁니다.");
                return false;
            }

            Directory.CreateDirectory(OutputDir);
            var written = 0;
            foreach (var table in tables)
            {
                var path = $"{OutputDir}/{table.Name}.json";
                var json = SheetTableJson.Write(table);
                // 내용이 같으면 쓰지 않아 git에 불필요한 변경이 생기지 않게 합니다.
                if (File.Exists(path) && File.ReadAllText(path) == json) continue;
                File.WriteAllText(path, json, new System.Text.UTF8Encoding(false));
                written++;
            }

            // 시트를 지우거나 이름을 바꿨다면 옛 JSON이 남습니다. 자동으로 지우지 않고 알려만 줍니다.
            var names = new HashSet<string>(tables.Select(t => t.Name), StringComparer.Ordinal);
            foreach (var stale in Directory.GetFiles(OutputDir, "*.json").Select(Path.GetFileNameWithoutExtension).Where(n => !names.Contains(n)))
                Debug.LogWarning(Log + $"{OutputDir}/{stale}.json은 지금 시트에 없는 표입니다. 필요 없으면 지워 주세요.");

            AssetDatabase.Refresh();
            ProjectCE.Core.GameTables.ResetToBuiltin(); // 에디터에서 이미 읽어 둔 표가 있으면 새 JSON으로 다시 읽게
            Debug.Log(Log + $"가져오기 완료: 파일 {files.Length}개, 표 {tables.Count}개, 행 {tables.Sum(t => t.Rows.Count)}개, 바뀐 JSON {written}개");
            return true;
        }
    }
}
