using System.Text.Json;

namespace CastEmber.Lobby.Api.SheetTables;

/// <summary>두 버전의 표를 비교해 기획자가 읽을 수 있는 "무엇이 바뀌었나"를 만든다.</summary>
public static class TableComparer
{
    private const int MaxChanges = 300;

    public static TableDiff Compare(
        long baseVersion, string beforeJson, IReadOnlyCollection<string> beforeStructure,
        string afterJson, IReadOnlyCollection<string> afterStructure)
    {
        var before = Read(beforeJson);
        var after = Read(afterJson);
        var changes = new List<TableChange>();
        foreach (var table in before.Keys.Union(after.Keys).Order(StringComparer.Ordinal))
        {
            var oldRows = before.GetValueOrDefault(table) ?? [];
            var newRows = after.GetValueOrDefault(table) ?? [];
            foreach (var id in oldRows.Keys.Union(newRows.Keys).Order())
            {
                var oldRow = oldRows.GetValueOrDefault(id);
                var newRow = newRows.GetValueOrDefault(id);
                var label = LabelOf(newRow ?? oldRow!);
                if (oldRow is null || newRow is null)
                {
                    changes.Add(new TableChange(table, id, label, oldRow is null ? "added" : "removed", null, null, null));
                    continue;
                }

                // 열 자체가 생기거나 없어진 것은 구조 변화로 따로 보여 주므로, 양쪽에 다 있는 열만 비교한다.
                changes.AddRange(newRow
                    .Where(cell => oldRow.TryGetValue(cell.Key, out var old) && old != cell.Value)
                    .Select(cell => new TableChange(table, id, label, "changed", cell.Key, oldRow[cell.Key].Text, cell.Value.Text)));
            }
        }

        return new TableDiff(baseVersion, changes.Take(MaxChanges).ToList(), changes.Count,
            afterStructure.Except(beforeStructure).ToList(), beforeStructure.Except(afterStructure).ToList());
    }

    private static Dictionary<string, Dictionary<long, Dictionary<string, Cell>>> Read(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.EnumerateArray().ToDictionary(
            table => table.GetProperty("table").GetString()!,
            table => table.GetProperty("rows").EnumerateArray().ToDictionary(
                row => row.GetProperty("ID").GetInt64(),
                row => row.EnumerateObject().ToDictionary(p => p.Name, p => new Cell(p.Value.ValueKind, TextOf(p.Value)))));
    }

    private static string? TextOf(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => null,
        JsonValueKind.True => "Y",
        JsonValueKind.False => "N",
        _ => value.ToString(),
    };

    private static string? LabelOf(Dictionary<string, Cell> row) =>
        row.Values.FirstOrDefault(cell => cell.Kind == JsonValueKind.String)?.Text;

    private sealed record Cell(JsonValueKind Kind, string? Text);
}
