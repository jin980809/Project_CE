using ProjectCE.Shared.Tables;

namespace CastEmber.Lobby.Api.Tests;

/// <summary>
/// 기획 시트 파서·검사기 테스트. 시트 모양은 기획 Survival.xlsx 그대로(1~5행 설명, 6행 머리글, 7행부터 데이터).
/// </summary>
public class SheetTableParserTests
{
    private const string StatRules = """
        한 행 = 생존 수치 하나.

        [추출 지정 규칙]
        @column Name=StatKey;Type=Text;AllowedValues=Fullness|Hydration|BodyTemp
        @column Name=TextID;Type=Integer;Minimum=1;ReferenceTable=Language
        @column Name=MaxValue;Type=Integer;Minimum=1;Optional=Y
        @column Name=ChangePerMin;Type=Integer;Unit=x100;Optional=Y
        """;

    private const string DebuffRules = """
        한 행 = 디버프 하나.

        [추출 지정 규칙]
        @column Name=SurvivalStatID;Type=Integer;Minimum=1;ReferenceTable=SurvivalStat
        @column Name=Condition;Type=Text;AllowedValues=Low|High
        @column Name=Rate;Type=Integer;Minimum=0;Maximum=10000;Unit=x100;Optional=Y
        """;

    private static string[][] Stat(params string[][] data) => Sheet(StatRules,
        ["ID", "Name", "StatKey", "TextID", "MaxValue", "ChangePerMin", "Note"], data);

    private static string[][] Debuff(params string[][] data) => Sheet(DebuffRules,
        ["ID", "Name", "SurvivalStatID", "Condition", "Rate", "Note"], data);

    private static string[][] Sheet(string rules, string[] header, string[][] data, string format = "JSON,설명", string excluded = "Name, Note") =>
    [
        ["규칙", rules],
        ["기능", format],
        ["역할", "호스트가 읽는다"],
        ["의도", "맞춰 보기 위해"],
        ["비고", excluded],
        header,
        .. data,
    ];

    private static (SheetTable? Table, List<TableIssue> Issues) Parse(string name, string[][] cells, bool strict = false)
    {
        var issues = new List<TableIssue>();
        return (SheetTableParser.Parse(name, cells, issues, strict), issues);
    }

    [Fact]
    public void 시트를_읽으면_비고_열은_빼고_정해진_형식으로_값을_만든다()
    {
        var (table, issues) = Parse("SurvivalStat", Stat(
            ["2001", "포만감", "Fullness", "30001", "10000", "500", "메모"],
            ["2003", "체온", "BodyTemp", "30003", "", "60.0"]));

        Assert.DoesNotContain(issues, i => i.IsError);
        Assert.NotNull(table);
        Assert.Equal(["ID", "StatKey", "TextID", "MaxValue", "ChangePerMin"], table.Columns.Select(c => c.Name));
        Assert.Equal(2, table.Rows.Count);
        Assert.Equal(2001L, table.Rows[0].Id);
        Assert.Equal(7, table.Rows[0].SheetRow);
        Assert.Equal("Fullness", table.Rows[0].Values["StatKey"]);
        Assert.Equal(10000L, table.Rows[0].Values["MaxValue"]);
        Assert.Null(table.Rows[1].Values["MaxValue"]);       // 빈 Optional 칸은 null
        Assert.Equal(60L, table.Rows[1].Values["ChangePerMin"]); // 엑셀이 준 "60.0"도 정수로
        Assert.False(table.Rows[0].Values.ContainsKey("Note"));
        Assert.Equal("x100", table.Columns.Single(c => c.Name == "ChangePerMin").Unit);
    }

    [Fact]
    public void ID가_처음_비는_행에서_표가_끝나고_아래에_ID가_더_있으면_경고한다()
    {
        var (table, issues) = Parse("SurvivalStat", Stat(
            ["2001", "포만감", "Fullness", "30001"],
            ["2002", "수분", "Hydration", "30002"],
            [],
            ["2003", "체온", "BodyTemp", "30003"]));

        Assert.DoesNotContain(issues, i => i.IsError);
        Assert.Equal([2001L, 2002L], table!.Rows.Select(r => r.Id));
        Assert.Contains(issues, i => !i.IsError && i.Row == 9 && i.Message.Contains("10행"));
    }

    [Fact]
    public void 비어_있는_필수_칸은_미정_값으로_null이고_엄격_모드에서는_막힌다()
    {
        var cells = Stat(["2001", "포만감", "Fullness", ""], ["2002", "수분", "Hydration", ""]);

        var (table, issues) = Parse("SurvivalStat", cells);
        Assert.Null(table!.Rows[0].Values["TextID"]);
        var warning = Assert.Single(issues, i => i.Column == "TextID");
        Assert.False(warning.IsError);
        Assert.Contains("7행, 8행", warning.Message);

        var (strictTable, strictIssues) = Parse("SurvivalStat", cells, strict: true);
        Assert.Null(strictTable);
        Assert.Contains(strictIssues, i => i.IsError && i.Column == "TextID");
    }

    [Fact]
    public void Flag는_YN을_bool로_읽고_한글은_AllowKorean이_있어야_한다()
    {
        const string rules = """
            [추출 지정 규칙]
            @column Name=Key;Type=Text
            @column Name=KO;Type=Text;AllowKorean=Y
            @column Name=Raw;Type=Flag;Optional=Y
            @column Name=Future;Type=Integer;Optional=Y;NewKey=Y
            """;
        string[] header = ["ID", "Key", "KO", "Raw", "Future"];
        var (table, issues) = Parse("T", Sheet(rules, header,
            [["1", "Apple", "사과", "Y"], ["2", "Pear", "배", "n"], ["3", "Plum", "자두", ""]]));

        Assert.DoesNotContain(issues, i => i.IsError);
        Assert.Contains(issues, i => !i.IsError && i.Message.Contains("NewKey")); // 모르는 키는 경고만
        Assert.Equal(new object?[] { true, false, null }, table!.Rows.Select(r => r.Values["Raw"]));
        Assert.Equal("사과", table.Rows[0].Values["KO"]);

        var (_, bad) = Parse("T", Sheet(rules, header, [["1", "사과", "사과", "maybe"]]));
        Assert.Contains(bad, i => i.IsError && i.Column == "Key" && i.Message.Contains("AllowKorean"));
        Assert.Contains(bad, i => i.IsError && i.Column == "Raw" && i.Message.Contains("Y/N"));
    }

    [Theory]
    [InlineData("abc", "TextID", "정수가 아닙니다")]
    [InlineData("0", "TextID", "최소값")]
    [InlineData("1.5", "TextID", "정수가 아닙니다")]
    public void 정수_열의_잘못된_값은_칸_위치와_함께_오류를_낸다(string textId, string column, string message)
    {
        var (table, issues) = Parse("SurvivalStat", Stat(["2001", "포만감", "Fullness", textId]));

        Assert.Null(table);
        var error = Assert.Single(issues, i => i.IsError);
        Assert.Equal(7, error.Row);
        Assert.Equal(column, error.Column);
        Assert.Contains(message, error.Message);
    }

    [Fact]
    public void 허용값과_최대값을_벗어나면_오류()
    {
        var (_, issues) = Parse("SurvivalDebuff", Debuff(
            ["2101", "x", "2001", "Middle", "100"],
            ["2102", "x", "2001", "Low", "10001"]));

        Assert.Contains(issues, i => i.IsError && i.Row == 7 && i.Column == "Condition" && i.Message.Contains("Low|High"));
        Assert.Contains(issues, i => i.IsError && i.Row == 8 && i.Column == "Rate" && i.Message.Contains("최대값"));
    }

    [Fact]
    public void 규칙_없는_열과_머리글_없는_규칙은_오류()
    {
        var cells = Sheet(StatRules, ["ID", "Name", "StatKey", "TextID", "MaxValue", "Extra", "Note"], [["2001", "a", "Fullness", "1"]]);

        var (table, issues) = Parse("SurvivalStat", cells);

        Assert.Null(table);
        Assert.Contains(issues, i => i.IsError && i.Column == "Extra" && i.Message.Contains("비고"));
        Assert.Contains(issues, i => i.IsError && i.Column == "ChangePerMin" && i.Message.Contains("머리글"));
    }

    [Fact]
    public void 규칙_줄이_잘못되면_오류()
    {
        const string rules = """
            [추출 지정 규칙]
            @column Name=A;Type=Float
            @column Name=B;Type=Integer;Minimum=5;Maximum=1
            @column Type=Text
            """;
        var (table, issues) = Parse("T", Sheet(rules, ["ID", "A", "B"], []));

        Assert.Null(table);
        Assert.Single(issues, i => i.IsError && i.Message.Contains("Float")); // "Type이 없습니다"가 겹쳐 나오지 않음
        Assert.Contains(issues, i => i.IsError && i.Message.Contains("Minimum(5)"));
        Assert.Contains(issues, i => i.IsError && i.Message.Contains("Name이 없습니다"));
    }

    [Fact]
    public void 기능_칸이_JSON이_아니면_내보내지_않고_README_같은_안내_시트는_조용히_넘어간다()
    {
        var (table, issues) = Parse("Memo", Sheet(StatRules, ["ID"], [], format: "설명용 시트"));

        Assert.Null(table);
        Assert.DoesNotContain(issues, i => i.IsError);
        Assert.Contains(issues, i => !i.IsError && i.Row == 2);

        var (readme, readmeIssues) = Parse("README", [["CAST EMBER DATATABLE"], ["작성 방식", "A1~A5 = 규칙/기능/..."]]);
        Assert.Null(readme);
        Assert.Empty(readmeIssues);
    }

    [Fact]
    public void ID는_모든_표를_통틀어_겹치면_안_된다()
    {
        var stat = Parse("SurvivalStat", Stat(["2001", "a", "Fullness", "1"])).Table!;
        var debuff = Parse("SurvivalDebuff", Debuff(["2001", "a", "2001", "Low"])).Table!;
        var issues = new List<TableIssue>();

        SheetTableValidator.Validate([stat, debuff], issues);

        var error = Assert.Single(issues, i => i.IsError);
        Assert.Equal("SurvivalDebuff", error.Table);
        Assert.Contains("SurvivalStat 7행", error.Message);
    }

    [Fact]
    public void 참조_ID가_없으면_오류이고_참조_표가_아직_없으면_경고만_한다()
    {
        var stat = Parse("SurvivalStat", Stat(["2001", "a", "Fullness", "1"])).Table!;
        var debuff = Parse("SurvivalDebuff", Debuff(["2101", "a", "2001", "Low"], ["2102", "a", "2009", "High"])).Table!;
        var issues = new List<TableIssue>();

        SheetTableValidator.Validate([stat, debuff], issues);

        var error = Assert.Single(issues, i => i.IsError);
        Assert.Equal((8, "SurvivalStatID"), (error.Row, error.Column));
        Assert.Contains(issues, i => !i.IsError && i.Column == "TextID" && i.Message.Contains("Language"));
    }

    [Fact]
    public void JSON은_행마다_한_줄이고_null과_특수문자를_처리한다()
    {
        var table = Parse("SurvivalStat", Stat(["2001", "a", "Full\"ness", "1"])).Table;
        Assert.Null(table); // 허용값 밖이라 실패해야 함

        const string rules = """
            [추출 지정 규칙]
            @column Name=Key;Type=Text;AllowKorean=Y
            @column Name=Value;Type=Integer;Optional=Y
            """;
        table = Parse("T", Sheet(rules, ["ID", "Key", "Value"], [["1", "a\"b\\c", ""], ["2", "줄\n바꿈", "-3"]])).Table!;

        var json = SheetTableJson.Write(table);

        Assert.Equal(
            "{\n  \"table\": \"T\",\n  \"rows\": [\n" +
            "    { \"ID\": 1, \"Key\": \"a\\\"b\\\\c\", \"Value\": null },\n" +
            "    { \"ID\": 2, \"Key\": \"줄\\n바꿈\", \"Value\": -3 }\n  ]\n}\n", json);
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        Assert.Equal("줄\n바꿈", doc.RootElement.GetProperty("rows")[1].GetProperty("Key").GetString());
    }

    [Fact]
    public void ZeroMeansNone이면_참조_열의_0은_없음으로_본다()
    {
        const string rules = """
            [추출 지정 규칙]
            @column Name=ItemID;Type=Integer;Minimum=0;ReferenceTable=Item;ZeroMeansNone=Y
            @column Name=OtherID;Type=Integer;Minimum=0;ReferenceTable=Item
            """;
        const string itemRules = """
            [추출 지정 규칙]
            @column Name=Key;Type=Text
            """;
        var item = Parse("Item", Sheet(itemRules, ["ID", "Key"], [["6001", "Wood"]])).Table!;
        var animal = Parse("Animal", Sheet(rules, ["ID", "ItemID", "OtherID"], [["3001", "0", "0"], ["3002", "6001", "6001"]])).Table!;
        var issues = new List<TableIssue>();

        SheetTableValidator.Validate([item, animal], issues);

        var error = Assert.Single(issues, i => i.IsError);
        Assert.Equal((7, "OtherID"), (error.Row, error.Column));
    }

    // ---- Codex 검토(12-08) 반영 ----

    [Fact]
    public void ID가_A6이_아니거나_머리글_없는_열에_값이_있으면_오류()
    {
        const string rules = """
            [추출 지정 규칙]
            @column Name=Key;Type=Text
            """;
        var (_, moved) = Parse("T", Sheet(rules, ["", "ID", "Key", ""], [["99", "1", "Item", "extra"]], excluded: ""));
        Assert.Contains(moved, i => i.IsError && i.Column == "ID" && i.Message.Contains("A6"));

        var (_, blank) = Parse("T", Sheet(rules, ["ID", "Key", ""], [["1", "Item", "extra"]], excluded: ""));
        Assert.Contains(blank, i => i.IsError && i.Row == 7 && i.Message.Contains("C7") && i.Message.Contains("C6"));
    }

    [Theory]
    [InlineData("2147483648")]
    [InlineData("-2147483649")]
    public void int_범위를_넘는_정수는_오류(string value)
    {
        var (_, issues) = Parse("SurvivalStat", Stat(["2001", "a", "Fullness", value]));
        Assert.Contains(issues, i => i.IsError && i.Column == "TextID" && i.Message.Contains("범위"));
    }

    [Theory]
    [InlineData("1E-40")]
    [InlineData("2001.00000000000000000000000000001")]
    [InlineData("1E+4")]
    [InlineData("12a")]
    public void 정확한_정수가_아니면_반올림하지_않고_오류(string value)
    {
        var (_, issues) = Parse("SurvivalStat", Stat(["2001", "a", "Fullness", value]));
        Assert.Contains(issues, i => i.IsError && i.Column == "TextID" && i.Message.Contains("정수가 아닙니다"));
    }

    [Fact]
    public void 한_줄에_같은_규칙_키가_두_번이면_오류이고_참조는_정수_열에만()
    {
        const string rules = """
            [추출 지정 규칙]
            @column Name=A;Type=Integer;Maximum=100;Maximum=1000
            @column Name=B;Type=Text;ReferenceTable=Item
            """;
        var (_, issues) = Parse("T", Sheet(rules, ["ID", "A", "B"], [["1", "1", "x"]]));
        Assert.Contains(issues, i => i.IsError && i.Message.Contains("Maximum가 한 줄에 두 번"));
        Assert.Contains(issues, i => i.IsError && i.Message.Contains("Type=Integer 열에만"));
    }

    [Fact]
    public void Flag도_AllowedValues를_지킨다()
    {
        const string rules = """
            [추출 지정 규칙]
            @column Name=OnlyYes;Type=Flag;AllowedValues=Y
            """;
        var (_, ok) = Parse("T", Sheet(rules, ["ID", "OnlyYes"], [["1", "true"]]));
        Assert.DoesNotContain(ok, i => i.IsError);
        var (_, bad) = Parse("T", Sheet(rules, ["ID", "OnlyYes"], [["1", "N"]]));
        Assert.Contains(bad, i => i.IsError && i.Column == "OnlyYes");
    }

    [Fact]
    public void 대소문자만_다른_표_이름과_오타_난_참조_표()
    {
        const string rules = """
            [추출 지정 규칙]
            @column Name=Key;Type=Text
            """;
        const string refRules = """
            [추출 지정 규칙]
            @column Name=ItemID;Type=Integer;ReferenceTable=Itme
            """;
        var upper = Parse("Loot", Sheet(rules, ["ID", "Key"], [["1", "A"]])).Table!;
        var lower = Parse("loot", Sheet(rules, ["ID", "Key"], [["2", "B"]])).Table!;
        var typo = Parse("Food", Sheet(refRules, ["ID", "ItemID"], [["3", "1"]])).Table!;

        var issues = new List<TableIssue>();
        SheetTableValidator.Validate([upper, lower, typo], issues);
        Assert.Contains(issues, i => i.IsError && i.Table == "loot" && i.Message.Contains("대소문자"));
        Assert.Contains(issues, i => !i.IsError && i.Column == "ItemID" && i.Message.Contains("Itme"));

        var strictIssues = new List<TableIssue>();
        SheetTableValidator.Validate([typo], strictIssues, strict: true);
        Assert.Contains(strictIssues, i => i.IsError && i.Column == "ItemID");
    }
}
