using System.Reflection;
using Dapper;

namespace CastEmber.Lobby.Api.Infrastructure.Database;

/// <summary>
/// Migrations/NNNN_이름.sql 파일을 번호 순서대로 한 번씩 적용한다.
/// 적용한 번호는 schema_migrations 테이블에 남겨서 다시 실행하지 않는다.
/// </summary>
public sealed class MigrationRunner(DbConnectionFactory db, ILogger<MigrationRunner> logger)
{
    private const string ResourcePrefix = "migrations/";

    public async Task<int> RunAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await db.OpenMigratorAsync(cancellationToken);

        await connection.ExecuteAsync("""
            CREATE TABLE IF NOT EXISTS schema_migrations (
              version    INT          NOT NULL,
              name       VARCHAR(200) NOT NULL,
              applied_at DATETIME(6)  NOT NULL,
              PRIMARY KEY (version)
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci
            """);

        var applied = (await connection.QueryAsync<int>("SELECT version FROM schema_migrations")).ToHashSet();
        var count = 0;

        foreach (var migration in LoadMigrations())
        {
            if (applied.Contains(migration.Version))
            {
                continue;
            }

            logger.LogInformation("마이그레이션 적용: {Version} {Name}", migration.Version, migration.Name);

            // MariaDB의 CREATE/ALTER는 트랜잭션으로 되돌릴 수 없다. 그래서 파일 하나에 한 가지 변경만 담아,
            // 중간에 실패해도 어느 파일에서 멈췄는지 바로 알 수 있게 한다.
            await connection.ExecuteAsync(migration.Sql);
            await connection.ExecuteAsync(
                "INSERT INTO schema_migrations (version, name, applied_at) VALUES (@Version, @Name, UTC_TIMESTAMP(6))",
                new { migration.Version, migration.Name });
            count++;
        }

        return count;
    }

    private static IEnumerable<Migration> LoadMigrations()
    {
        var assembly = Assembly.GetExecutingAssembly();
        return assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(ResourcePrefix, StringComparison.Ordinal) && name.EndsWith(".sql", StringComparison.Ordinal))
            .Select(name =>
            {
                var fileName = Path.GetFileNameWithoutExtension(name[ResourcePrefix.Length..]);
                var separator = fileName.IndexOf('_');
                if (separator <= 0 || !int.TryParse(fileName[..separator], out var version))
                {
                    throw new InvalidOperationException($"마이그레이션 파일 이름은 NNNN_이름.sql 형식이어야 합니다: {name}");
                }

                using var stream = assembly.GetManifestResourceStream(name)!;
                using var reader = new StreamReader(stream);
                return new Migration(version, fileName, reader.ReadToEnd());
            })
            .OrderBy(migration => migration.Version);
    }

    private sealed record Migration(int Version, string Name, string Sql);
}
