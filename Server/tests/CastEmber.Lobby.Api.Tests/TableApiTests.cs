using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security;
using System.Text.Json;
using CastEmber.Lobby.Api.Accounts;
using CastEmber.Lobby.Api.Infrastructure.Errors;
using CastEmber.Lobby.Api.SheetTables;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CastEmber.Lobby.Api.Tests;

/// <summary>기획 수치표 업로드·검사·배포·되돌리기와, 게임이 자기 빌드에 맞는 표를 받는 규칙.</summary>
[Collection(DatabaseCollection.Name)]
public class TableApiTests(LobbyApiFactory factory) : IAsyncLifetime
{
    private const string Password = "password-1234";
    private const string ItemRules = "[추출 지정 규칙]\n@column Name=Key;Type=Text\n@column Name=Weight;Type=Integer;Minimum=0;Unit=x100";
    private const string FoodRules = "[추출 지정 규칙]\n@column Name=ItemID;Type=Integer;ReferenceTable=Item";
    private readonly HttpClient _client = factory.CreateClient();

    public Task InitializeAsync() => factory.ExecuteSqlAsync("DELETE FROM table_release");

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task 허락된_계정만_표를_다룰_수_있다()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync("/api/v1/tables/admin/versions")).StatusCode);

        var (token, id) = await NewPlayer();
        var refused = await Send(HttpMethod.Get, "/admin/versions", token);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        var error = (await refused.Content.ReadFromJsonAsync<ApiError>())!;
        Assert.Equal(ErrorCodes.TablesNotEditor, error.Code);
        Assert.Contains($"{id}번", error.Message); // 서버 설정에 적을 번호를 화면에서 바로 볼 수 있게
        await AssertError(await Upload(token, false, ("Item.xlsx", Items("100"))), HttpStatusCode.Forbidden, ErrorCodes.TablesNotEditor);
    }

    [Fact]
    public async Task 올려도_배포하기_전에는_게임이_받지_않는다()
    {
        var token = await NewEditor();
        var first = await UploadOk(token, false, ("Item.xlsx", Items("100")), ("Food.xlsx", Foods("1")));
        Assert.Null(first.Diff);
        Assert.DoesNotContain(first.Issues, i => i.IsError);
        Assert.Equal(HttpStatusCode.NoContent, (await Find("Item")).StatusCode);

        await Publish(token, first.Version!.Value, null);
        var (version, weight) = await FindWeight("Item", "Item.Weight:Integer x100");
        Assert.Equal(first.Version, version);
        Assert.Equal(100, weight);
    }

    [Fact]
    public async Task 게임_코드로_서버_응답을_읽으면_표가_그대로_나온다()
    {
        var token = await NewEditor();
        var uploaded = await UploadOk(token, false, ("Item.xlsx", Items("100")), ("Food.xlsx", Foods("1")));
        await Publish(token, uploaded.Version!.Value, null);

        foreach (var response in new[] { await Find("Item"), await _client.GetAsync($"/api/v1/tables/versions/{uploaded.Version}") })
        {
            var package = ProjectCE.Core.Api.TablePackage.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal(uploaded.Version, package.Version);
            var set = new ProjectCE.Core.GameTableSet(package.Version.ToString(), package.Tables);
            Assert.Equal(["Food", "Item"], set.TableNames.Order());
            Assert.Equal(100, set.Rows("Item")[0].Int("Weight"));
        }
    }

    [Fact]
    public async Task 바꾼_파일만_올리면_나머지는_지금_버전에서_채우고_차이를_알려_준다()
    {
        var token = await NewEditor();
        await UploadAndPublish(token, null, ("Item.xlsx", Items("100")), ("Food.xlsx", Foods("1")));

        // 같은 파일을 다시 받으면 붙는 "(1)"은 떼고 본다.
        var second = await UploadOk(token, false, ("Item (1).xlsx", Items("250")));
        Assert.Equal(["Food.xlsx", "Item.xlsx"], second.Files);
        var change = Assert.Single(second.Diff!.Changes);
        Assert.Equal(("Item", 1L, "Wood", "changed", "Weight", "100", "250"),
            (change.Table, change.Id, change.Label, change.Kind, change.Column, change.Before, change.After));
        Assert.Empty(second.Diff.AddedStructure);
        Assert.Empty(second.Diff.RemovedStructure);

        var same = await UploadOk(token, false, ("Item.xlsx", Items("100")));
        Assert.True(same.Unchanged);
        Assert.Null(same.Version);
    }

    [Fact]
    public async Task 드라이브에서_받은_zip도_올릴_수_있다()
    {
        var token = await NewEditor();
        var zip = Zip(("DATATABLE/Item.xlsx", Items("100")), ("DATATABLE/Food.xlsx", Foods("1")));
        Assert.Equal(["Food.xlsx", "Item.xlsx"], (await UploadOk(token, false, ("DATATABLE.zip", zip))).Files);

        await AssertError(await Upload(token, false, ("a.zip", [1, 2, 3])), HttpStatusCode.BadRequest, ErrorCodes.TablesInvalid);
        await AssertError(await Upload(token, false, ("a.txt", [1, 2, 3])), HttpStatusCode.BadRequest, ErrorCodes.TablesInvalid);
        await AssertError(await Upload(token, false, ("big.xlsx", new byte[9 * 1024 * 1024])), HttpStatusCode.RequestEntityTooLarge, ErrorCodes.TablesTooLarge);
    }

    [Fact]
    public async Task 오류가_있으면_시트와_행을_알려_주고_버전을_만들지_않는다()
    {
        var token = await NewEditor();
        var result = await UploadOk(token, false, ("Item.xlsx", Items("무거움")), ("Food.xlsx", Foods("99")));
        Assert.Null(result.Version);
        Assert.Contains(result.Issues, i => i is { IsError: true, Table: "Item", Row: 7, Column: "Weight" });

        var broken = await UploadOk(token, false, ("Item.xlsx", "엑셀이 아님"u8.ToArray()));
        Assert.Null(broken.Version);
        Assert.Contains(broken.Issues, i => i is { IsError: true, Table: "Item.xlsx" });
        Assert.Equal(0L, await factory.QueryScalarAsync("SELECT COUNT(*) FROM table_release"));
    }

    [Fact]
    public async Task 열이_늘면_예전_빌드도_받고_열이_없어지면_예전_표를_계속_받는다()
    {
        var token = await NewEditor();
        string[] oldBuild = ["Item", "Item.ID:Integer", "Item.Key:Text", "Item.Weight:Integer x100"];
        var v1 = await UploadAndPublish(token, null, ("Item.xlsx", Items("100")));

        var wider = Book("Item", ItemRules + "\n@column Name=Size;Type=Integer", ["ID", "Key", "Weight", "Size"], ["1", "Wood", "200", "3"]);
        var upload = await UploadOk(token, false, ("Item.xlsx", wider));
        Assert.Equal(["Item.Size:Integer"], upload.Diff!.AddedStructure);
        Assert.Empty(upload.Diff.RemovedStructure);
        await Publish(token, upload.Version!.Value, v1);
        Assert.Equal((upload.Version.Value, 200L), await FindWeight(oldBuild));

        var narrower = Book("Item", "[추출 지정 규칙]\n@column Name=Key;Type=Text", ["ID", "Key"], ["1", "Wood"]);
        var removed = await UploadOk(token, false, ("Item.xlsx", narrower));
        Assert.Contains("Item.Weight:Integer x100", removed.Diff!.RemovedStructure);
        await Publish(token, removed.Version!.Value, upload.Version);
        Assert.Equal((upload.Version.Value, 200L), await FindWeight(oldBuild));
    }

    [Fact]
    public async Task 되돌리면_예전_버전이_나가고_내린_버전도_번호로는_받는다()
    {
        var token = await NewEditor();
        var v1 = await UploadAndPublish(token, null, ("Item.xlsx", Items("100")));
        var v2 = await UploadAndPublish(token, v1, ("Item.xlsx", Items("999")));
        Assert.Equal((v2, 999L), await FindWeight("Item"));

        var diff = await (await Send(HttpMethod.Get, $"/admin/versions/{v1}/diff", token)).Content.ReadFromJsonAsync<TableDiff>();
        Assert.Equal("999", Assert.Single(diff!.Changes).Before);
        await Publish(token, v1, v2);
        Assert.Equal((v1, 100L), await FindWeight("Item"));

        var list = (await (await Send(HttpMethod.Get, "/admin/versions", token)).Content.ReadFromJsonAsync<List<TableRelease>>())!;
        Assert.Equal([(v2, "withdrawn"), (v1, "current")], list.Select(r => (r.Version, r.State)));

        // 섬을 하던 방장의 버전이 내려가도 참가자는 같은 표를 받아야 한다.
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, $"/versions/{v2}", null)).StatusCode);
    }

    [Fact]
    public async Task 비교하는_사이_다른_사람이_배포하면_막는다()
    {
        var token = await NewEditor();
        var v1 = await UploadAndPublish(token, null, ("Item.xlsx", Items("100")));
        var mine = (await UploadOk(token, false, ("Item.xlsx", Items("200")))).Version!.Value;
        var other = await UploadAndPublish(token, v1, ("Item.xlsx", Items("300")));

        await AssertError(await Send(HttpMethod.Post, $"/admin/versions/{mine}/publish", token, new PublishTablesRequest(v1)),
            HttpStatusCode.Conflict, ErrorCodes.TablesChanged);
        Assert.Equal((other, 300L), await FindWeight("Item"));
        await AssertError(await Send(HttpMethod.Post, "/admin/versions/999999/publish", token, new PublishTablesRequest(other)),
            HttpStatusCode.NotFound, ErrorCodes.TablesNotFound);
    }

    [Fact]
    public async Task 배포하지_않은_버전은_게임에_주지_않고_원본은_기획자만_받는다()
    {
        var token = await NewEditor();
        var draft = (await UploadOk(token, false, ("Item.xlsx", Items("100")))).Version!.Value;
        await AssertError(await Send(HttpMethod.Get, $"/versions/{draft}", null), HttpStatusCode.NotFound, ErrorCodes.TablesNotFound);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, $"/admin/versions/{draft}/source", null)).StatusCode);

        var source = await Send(HttpMethod.Get, $"/admin/versions/{draft}/source", token);
        using var zip = new ZipArchive(await source.Content.ReadAsStreamAsync());
        Assert.Equal("Item.xlsx", Assert.Single(zip.Entries).Name);
    }

    [Fact]
    public async Task 업로드_페이지가_열린다()
    {
        foreach (var path in new[] { "/tables", "/tables/app.js", "/tables/app.css" })
        {
            var page = await _client.GetAsync(path);
            Assert.Equal(HttpStatusCode.OK, page.StatusCode);
            Assert.Contains("default-src 'self'", page.Headers.GetValues("Content-Security-Policy").Single());
        }
    }

    // ---- 도우미 ----

    private static byte[] Items(string weight) => Book("Item", ItemRules, ["ID", "Key", "Weight"], ["1", "Wood", weight]);

    private static byte[] Foods(string itemId) => Book("Food", FoodRules, ["ID", "ItemID"], ["501", itemId]);

    // 시트 한 장짜리 xlsx. 1~5행 설명, 6행 머리글, 7행부터 데이터.
    private static byte[] Book(string sheet, string rules, string[] header, params string[][] rows)
    {
        string[][] cells = [["규칙", rules], ["기능", "JSON,설명"], ["역할", ""], ["의도", ""], ["비고", ""], header, .. rows];
        var xml = string.Concat(cells.Select((row, r) => $"<row r=\"{r + 1}\">" + string.Concat(row.Select((text, c) =>
            $"<c r=\"{(char)('A' + c)}{r + 1}\" t=\"inlineStr\"><is><t>{SecurityElement.Escape(text)}</t></is></c>")) + "</row>"));
        const string main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        const string rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        return Zip(
            ("xl/workbook.xml", Utf8($"<workbook xmlns=\"{main}\" xmlns:r=\"{rel}\"><sheets><sheet name=\"{sheet}\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>")),
            ("xl/_rels/workbook.xml.rels", Utf8("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Target=\"worksheets/sheet1.xml\"/></Relationships>")),
            ("xl/worksheets/sheet1.xml", Utf8($"<worksheet xmlns=\"{main}\"><sheetData>{xml}</sheetData></worksheet>")));
    }

    private static byte[] Utf8(string text) => System.Text.Encoding.UTF8.GetBytes(text);

    private static byte[] Zip(params (string Name, byte[] Content)[] files)
    {
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in files)
            {
                using var stream = zip.CreateEntry(name).Open();
                stream.Write(content);
            }
        }

        return output.ToArray();
    }

    private async Task<string> NewEditor()
    {
        var (token, id) = await NewPlayer();
        factory.Services.GetRequiredService<IOptions<TableOptions>>().Value.EditorAccountIds = [id];
        return token;
    }

    private async Task<(string Token, long Id)> NewPlayer()
    {
        var loginId = "t" + Guid.NewGuid().ToString("N")[..12];
        await _client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(loginId, Password));
        var login = await _client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(loginId, Password));
        var body = (await login.Content.ReadFromJsonAsync<LoginResponse>())!;
        return (body.Token, body.Account.AccountId);
    }

    private async Task<HttpResponseMessage> Upload(string token, bool replaceAll, params (string Name, byte[] Content)[] files)
    {
        var form = new MultipartFormDataContent { { new StringContent("메모"), "note" }, { new StringContent(replaceAll ? "true" : "false"), "replaceAll" } };
        foreach (var (name, content) in files)
        {
            form.Add(new ByteArrayContent(content), "files", name);
        }

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/tables/admin/versions") { Content = form };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await _client.SendAsync(request);
    }

    private async Task<UploadTablesResponse> UploadOk(string token, bool replaceAll, params (string Name, byte[] Content)[] files)
    {
        var response = await Upload(token, replaceAll, files);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<UploadTablesResponse>())!;
    }

    private async Task Publish(string token, long version, long? expected) => Assert.Equal(HttpStatusCode.NoContent,
        (await Send(HttpMethod.Post, $"/admin/versions/{version}/publish", token, new PublishTablesRequest(expected))).StatusCode);

    private async Task<long> UploadAndPublish(string token, long? expected, params (string Name, byte[] Content)[] files)
    {
        var upload = await UploadOk(token, false, files);
        Assert.True(upload.Version.HasValue, string.Join("\n", upload.Issues));
        await Publish(token, upload.Version.Value, expected);
        return upload.Version.Value;
    }

    private Task<HttpResponseMessage> Find(params string[] structure) => Send(HttpMethod.Post, "/current", null, new FindTablesRequest(structure));

    private async Task<(long Version, long Weight)> FindWeight(params string[] structure)
    {
        var response = await Find(structure);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var item = json.RootElement.GetProperty("tables").EnumerateArray().Single(t => t.GetProperty("table").GetString() == "Item");
        return (json.RootElement.GetProperty("version").GetInt64(), item.GetProperty("rows")[0].GetProperty("Weight").GetInt64());
    }

    private async Task<HttpResponseMessage> Send(HttpMethod method, string path, string? token, object? body = null)
    {
        var request = new HttpRequestMessage(method, "/api/v1/tables" + path);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await _client.SendAsync(request);
    }

    private static async Task AssertError(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, (await response.Content.ReadFromJsonAsync<ApiError>())!.Code);
    }
}
