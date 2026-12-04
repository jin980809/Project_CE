using MySqlConnector;

namespace CastEmber.Lobby.Api.Infrastructure.Database;

/// <summary>
/// MariaDB 연결을 연다. 연결 문자열은 비밀 파일(server.secret.json)의 ConnectionStrings에서 읽는다.
/// </summary>
public sealed class DbConnectionFactory(IConfiguration configuration)
{
    /// <summary>API가 평소에 쓰는 연결 (데이터 읽기·쓰기 권한만 있는 계정).</summary>
    public Task<MySqlConnection> OpenAsync(CancellationToken cancellationToken = default) =>
        OpenAsync(GetRequired("Main"), cancellationToken);

    /// <summary>
    /// 마이그레이션용 연결. 테이블을 만들고 바꾸는 권한은 API 계정에 주지 않으려고 따로 둔다.
    /// ConnectionStrings:Migrator가 없으면(로컬 개발) Main을 쓴다.
    /// </summary>
    public Task<MySqlConnection> OpenMigratorAsync(CancellationToken cancellationToken = default) =>
        OpenAsync(configuration.GetConnectionString("Migrator") ?? GetRequired("Main"), cancellationToken);

    // /health처럼 DB가 필요 없는 요청은 연결 문자열이 없어도 동작해야 하므로, 실제로 열 때 확인한다.
    private string GetRequired(string name) =>
        configuration.GetConnectionString(name)
        ?? throw new InvalidOperationException($"ConnectionStrings:{name}이 설정되지 않았습니다. server.secret.json을 확인하세요.");

    private static async Task<MySqlConnection> OpenAsync(string connectionString, CancellationToken cancellationToken)
    {
        var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        return connection;
    }
}
