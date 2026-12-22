using ProjectCE.Shared.Tables;

namespace CastEmber.Lobby.Api.Tests;

/// <summary>
/// 표마다 C# 클래스를 자동 생성하는 SheetTableCodeGen 테스트. 생성된 코드가 실제로 컴파일되는지는 Unity에서 확인합니다.
/// </summary>
public class SheetTableCodeGenTests
{
    private static SheetTable Table(string name, string rules, string[] header, params string[][] data)
    {
        string[][] cells =
        [
            ["규칙", "[추출 지정 규칙]\n" + rules],
            ["기능", "JSON,테스트 표"],
            ["역할", ""],
            ["의도", ""],
            ["비고", "Name"],
            header,
            .. data,
        ];
        var issues = new List<TableIssue>();
        var table = SheetTableParser.Parse(name, cells, issues);
        Assert.DoesNotContain(issues, i => i.IsError);
        return table!;
    }

    private static SheetTable Stat() => Table("SurvivalStat", """
        @column Name=StatKey;Type=Text
        @column Name=TextID;Type=Integer;ReferenceTable=Language
        @column Name=StartValue;Type=Integer;Optional=Y
        @column Name=ChangePerMin;Type=Integer;Unit=x100
        @column Name=HPLossDelay;Type=Integer;Unit=ms;Optional=Y
        @column Name=Raw;Type=Flag;Optional=Y
        """, ["ID", "Name", "StatKey", "TextID", "StartValue", "ChangePerMin", "HPLossDelay", "Raw"],
        ["2001", "포만감", "Fullness", "30001", "8000", "500", "", "Y"]);

    private static SheetTable Debuff() => Table("SurvivalDebuff", """
        @column Name=SurvivalStatID;Type=Integer;ReferenceTable=SurvivalStat
        @column Name=ItemID;Type=Integer;Minimum=0;ReferenceTable=SurvivalStat;ZeroMeansNone=Y
        """, ["ID", "SurvivalStatID", "ItemID"], ["2101", "2001", "0"]);

    [Fact]
    public void 열마다_타입이_맞는_속성을_만들고_Optional은_nullable이다()
    {
        var files = SheetTableCodeGen.Generate([Stat(), Debuff()], []);
        var code = files["SurvivalStatRow.cs"];

        Assert.StartsWith(SheetTableCodeGen.Marker, code);
        Assert.Contains("public sealed partial class SurvivalStatRow", code);
        Assert.Contains("public int ID => checked((int)_row.Id);", code);
        Assert.Contains("public string StatKey => _row.Text(\"StatKey\");", code);
        Assert.Contains("public int? StartValue => _row.IntOrNull(\"StartValue\");", code);
        Assert.Contains("public int ChangePerMin => _row.Int(\"ChangePerMin\");", code);
        Assert.Contains("public bool? Raw => _row.FlagOrNull(\"Raw\");", code);
        Assert.Contains("테스트 표", code); // B2 설명이 주석으로
    }

    [Fact]
    public void 빌드에_넣는_구조_목록은_서버가_비교하는_목록과_같다()
    {
        var code = SheetTableCodeGen.Generate([Stat(), Debuff()], [])["TableStructure.cs"];
        foreach (var line in SheetTableStructure.Describe([Stat(), Debuff()])) Assert.Contains($"            \"{line}\",\n", code);
        Assert.Contains("\"SurvivalStat.HPLossDelay:Integer? ms\"", code);
    }

    [Fact]
    public void 단위와_참조가_있는_칸은_편의_속성을_더_만든다()
    {
        var files = SheetTableCodeGen.Generate([Stat(), Debuff()], []);
        var stat = files["SurvivalStatRow.cs"];
        var debuff = files["SurvivalDebuffRow.cs"];

        Assert.Contains("public float ChangePerMinValue => _row.Scaled(\"ChangePerMin\");", stat);
        Assert.Contains("public float? HPLossDelaySeconds => HPLossDelay is int ms ? ms / 1000f : (float?)null;", stat);
        Assert.Contains("public string Text => _row.Set.Text(TextID);", stat);
        Assert.Contains("public global::ProjectCE.Core.SurvivalStatRow SurvivalStat => new global::ProjectCE.Core.SurvivalStatRow(_row.Set.Row(\"SurvivalStat\", SurvivalStatID));", debuff);
        Assert.Contains("public global::ProjectCE.Core.SurvivalStatRow Item => ItemID != 0 ? new global::ProjectCE.Core.SurvivalStatRow(_row.Set.Row(\"SurvivalStat\", ItemID)) : null;", debuff);
    }

    [Fact]
    public void Tables_입구와_GlobalConfig_Key_속성을_만든다()
    {
        var config = Table("GlobalConfig", """
            @column Name=Key;Type=Text
            @column Name=Value;Type=Integer;Optional=Y
            """, ["ID", "Key", "Value"], ["1001", "InventoryBaseSlots", "4"], ["1002", "Bad Key", "1"]);
        var issues = new List<TableIssue>();

        var files = SheetTableCodeGen.Generate([Stat(), config], issues);

        Assert.Contains("public static readonly global::ProjectCE.Core.GameTableView<global::ProjectCE.Core.SurvivalStatRow> SurvivalStat = new global::ProjectCE.Core.GameTableView<global::ProjectCE.Core.SurvivalStatRow>(\"SurvivalStat\", row => new global::ProjectCE.Core.SurvivalStatRow(row));", files["Tables.cs"]);
        Assert.Contains("public static readonly global::ProjectCE.Core.GlobalConfigValues Config", files["Tables.cs"]);
        Assert.Contains("public int? InventoryBaseSlots => global::ProjectCE.Core.GameTables.ConfigOrNull(\"InventoryBaseSlots\");", files["GlobalConfigValues.cs"]);
        Assert.DoesNotContain("Bad Key =>", files["GlobalConfigValues.cs"]);
        Assert.Contains(issues, i => !i.IsError && i.Row == 8 && i.Message.Contains("Bad Key"));
    }

    [Fact]
    public void 곧_지울_것은_코드와_구조에서_빠져_지우기_전후_표를_모두_받는다()
    {
        static SheetTable[] Tables(bool deleted) =>
        [
            deleted
                ? Table("Buildable", "@column Name=BuildTime;Type=Integer", ["ID", "BuildTime"], ["9102", "550"])
                : Table("Buildable", "@column Name=BuildTime;Type=Integer\n@column Name=NeedHammer;Type=Flag",
                    ["ID", "BuildTime", "NeedHammer"], ["9102", "550", "N"]),
            Table("GlobalConfig", "@column Name=Key;Type=Text\n@column Name=Value;Type=Integer;Optional=Y", ["ID", "Key", "Value"],
                deleted ? [["1028", "EscapeCanCount", "4"]] : [["1028", "EscapeCanCount", "4"], ["1023", "FuelCanSmall", "100"]]),
            .. deleted ? Array.Empty<SheetTable>() : [Table("Workbench", "@column Name=Level;Type=Integer", ["ID", "Level"], ["8101", "1"])],
        ];

        var files = SheetTableCodeGen.Generate(Tables(deleted: false), []);

        Assert.DoesNotContain("WorkbenchRow.cs", files.Keys);
        Assert.DoesNotContain("Workbench", files["Tables.cs"]);
        Assert.DoesNotContain("NeedHammer", files["BuildableRow.cs"]);
        Assert.DoesNotContain("FuelCanSmall", files["GlobalConfigValues.cs"]);
        Assert.Contains("EscapeCanCount", files["GlobalConfigValues.cs"]);

        var needed = SheetTableStructure.Describe(SheetTableRetired.Without(Tables(deleted: false)));
        Assert.True(SheetTableStructure.IsCompatible(needed, SheetTableStructure.Describe(Tables(deleted: false))));
        Assert.True(SheetTableStructure.IsCompatible(needed, SheetTableStructure.Describe(Tables(deleted: true))));
    }

    [Fact]
    public void 코드_이름으로_못_쓰는_열이_있으면_오류이고_파일을_만들지_않는다()
    {
        var table = Table("T", """
            @column Name=class;Type=Integer
            """, ["ID", "class"], ["1", "2"]);
        var issues = new List<TableIssue>();

        var files = SheetTableCodeGen.Generate([table], issues);

        Assert.Empty(files);
        Assert.Contains(issues, i => i.IsError && i.Column == "class");
    }

    // ---- Codex 검토(12-08) 반영 ----

    [Theory]
    [InlineData("Version", "Key")]       // Tables.Version과 겹침
    [InlineData("Config", "Key")]
    [InlineData("GameTable", "Key")]     // GameTableRow 타입과 겹침
    [InlineData("Loot", "SourceRow")]    // 생성 속성과 겹침
    [InlineData("Loot", "ToString")]
    [InlineData("Loot", "LootRow")]      // 클래스 이름과 같은 멤버
    public void 생성_코드에서_겹치는_이름이면_오류이고_파일을_만들지_않는다(string tableName, string column)
    {
        var table = Table(tableName, $"@column Name={column};Type=Integer", ["ID", column], ["1", "2"]);
        var issues = new List<TableIssue>();

        var files = SheetTableCodeGen.Generate([table], issues);

        Assert.Empty(files);
        Assert.Contains(issues, i => i.IsError && i.Message.Contains("겹칩니다"));
    }

    [Fact]
    public void 타입은_전체_이름으로_쓰고_참조는_행이_속한_표_묶음에서_찾는다()
    {
        var files = SheetTableCodeGen.Generate([Stat(), Debuff()], []);

        Assert.Contains("public global::ProjectCE.Core.SurvivalStatRow SurvivalStat => new global::ProjectCE.Core.SurvivalStatRow(_row.Set.Row(\"SurvivalStat\", SurvivalStatID));", files["SurvivalDebuffRow.cs"]);
        Assert.Contains("public string Text => _row.Set.Text(TextID);", files["SurvivalStatRow.cs"]);
        Assert.DoesNotContain(" Tables.", files["SurvivalDebuffRow.cs"].Replace("global::ProjectCE.Core.Tables.", ""));
    }
}
