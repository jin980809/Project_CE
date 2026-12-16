using System;
using System.Collections.Generic;
using System.IO;

namespace ProjectCE.Shared.Tables
{
    /// <summary>
    /// 기획 엑셀 여러 개를 한 묶음으로 읽고 검사합니다. Unity 가져오기와 서버 업로드가 똑같이 검사하도록 여기 한곳에 둡니다.
    /// 전체를 같이 읽는 이유는 ID가 모든 표를 통틀어 하나여야 하고, ReferenceTable이 다른 파일의 표를 가리킬 수 있어서입니다.
    /// </summary>
    public static class SheetWorkbookSet
    {
        /// <param name="files">파일 이름(오류 문구에 씀) → 내용을 여는 함수.</param>
        /// <param name="issues">오류·경고가 여기에 쌓입니다. 오류가 하나라도 있으면 결과를 쓰지 마세요.</param>
        public static List<SheetTable> Read(IEnumerable<KeyValuePair<string, Func<Stream>>> files, List<TableIssue> issues, bool strict = false)
        {
            var tables = new List<SheetTable>();
            foreach (var file in files)
            {
                List<KeyValuePair<string, string[][]>> sheets;
                try
                {
                    var problems = new List<string>();
                    using (var stream = file.Value()) sheets = XlsxSheetReader.Read(stream, problems);
                    foreach (var problem in problems) issues.Add(new TableIssue(true, file.Key, 0, null, problem));
                }
                catch (Exception e) when (e is IOException || e is InvalidDataException || e is System.Xml.XmlException)
                {
                    issues.Add(new TableIssue(true, file.Key, 0, null, "파일을 읽지 못했습니다: " + e.Message));
                    continue;
                }

                foreach (var sheet in sheets)
                {
                    var table = SheetTableParser.Parse(sheet.Key, sheet.Value, issues, strict);
                    if (table != null) tables.Add(table);
                }
            }
            SheetTableValidator.Validate(tables, issues, strict);
            return tables;
        }
    }
}
