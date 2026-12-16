using System.Text.Json;
using CastEmber.Lobby.Api.Infrastructure.Database;
using Dapper;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;

namespace CastEmber.Lobby.Api.Tests;

/// <summary>
/// DB를 쓰는 테스트용 서버. 테스트 DB(ConnectionStrings:Test)를 비우고 마이그레이션한 뒤 띄운다.
/// 연결 문자열은 환경 변수 CE_TEST_DB 또는 저장소의 Config/server.secret.json에서 읽는다.
/// </summary>
public sealed class LobbyApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly string _connectionString = FindTestConnectionString();

    // 저장 파일은 테스트마다 새 임시 폴더에 둔다. 끝나면 지운다.
    public string SaveRoot { get; } = Path.Combine(Path.GetTempPath(), "ce-saves-test-" + Guid.NewGuid().ToString("N"));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Main"] = _connectionString,
            ["ConnectionStrings:Migrator"] = _connectionString,
            // 테스트는 한 IP에서 가입·로그인을 많이 하므로 요청 수 제한을 넉넉히 둔다.
            ["Account:AuthRequestsPerMinute"] = "100000",
            ["World:SaveRoot"] = SaveRoot,
            ["World:SaveRequestsPerMinute"] = "100000",
            ["Tables:RequestsPerMinute"] = "100000",
        }));
    }

    public async Task InitializeAsync()
    {
        // 개발 DB를 실수로 지우지 않도록, 이름이 _test로 끝나는 DB만 비운다.
        var database = new MySqlConnectionStringBuilder(_connectionString).Database;
        if (!database.EndsWith("_test", StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"테스트 DB 이름은 _test로 끝나야 합니다: {database}");
        }

        await using (var connection = new MySqlConnection(_connectionString))
        {
            await connection.OpenAsync();
            // 외래 키가 가리키는 테이블(account, world)보다 가리키는 쪽을 먼저 지운다.
            await connection.ExecuteAsync(
                "DROP TABLE IF EXISTS table_release, room, world_save, world_participant, world, auth_session, account, schema_migrations");
        }

        await Services.GetRequiredService<MigrationRunner>().RunAsync();
    }

    /// <summary>시간이 지난 상황(하트비트 끊김 등)을 만들 때 테스트 DB에 직접 SQL을 실행한다.</summary>
    public async Task ExecuteSqlAsync(string sql, object? param = null)
    {
        await using var connection = new MySqlConnection(_connectionString);
        await connection.OpenAsync();
        await connection.ExecuteAsync(sql, param);
    }

    /// <summary>테스트에서 DB 상태(행이 지워졌는지 등)를 직접 확인한다.</summary>
    public async Task<long> QueryScalarAsync(string sql, object? param = null)
    {
        await using var connection = new MySqlConnection(_connectionString);
        await connection.OpenAsync();
        return await connection.ExecuteScalarAsync<long>(sql, param);
    }

    Task IAsyncLifetime.DisposeAsync()
    {
        if (Directory.Exists(SaveRoot))
        {
            Directory.Delete(SaveRoot, recursive: true);
        }

        return Task.CompletedTask;
    }

    private static string FindTestConnectionString()
    {
        var fromEnv = Environment.GetEnvironmentVariable("CE_TEST_DB");
        if (!string.IsNullOrWhiteSpace(fromEnv))
        {
            return fromEnv;
        }

        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var file = Path.Combine(dir.FullName, "Config", "server.secret.json");
            if (!File.Exists(file))
            {
                continue;
            }

            using var json = JsonDocument.Parse(File.ReadAllText(file));
            if (json.RootElement.TryGetProperty("ConnectionStrings", out var strings)
                && strings.TryGetProperty("Test", out var test)
                && test.GetString() is { Length: > 0 } value)
            {
                return value;
            }
        }

        throw new InvalidOperationException("테스트 DB 연결 문자열이 없습니다. CE_TEST_DB 환경 변수나 Config/server.secret.json의 ConnectionStrings:Test를 설정하세요.");
    }
}

/// <summary>DB 테스트는 같은 서버 하나를 공유하고 차례대로 실행한다.</summary>
[CollectionDefinition(Name)]
public sealed class DatabaseCollection : ICollectionFixture<LobbyApiFactory>
{
    public const string Name = "database";
}
