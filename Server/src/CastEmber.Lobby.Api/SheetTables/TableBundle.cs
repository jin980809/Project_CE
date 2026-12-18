using System.IO.Compression;
using System.Text.RegularExpressions;
using CastEmber.Lobby.Api.Infrastructure.Errors;

namespace CastEmber.Lobby.Api.SheetTables;

/// <summary>
/// 올린 엑셀 파일 묶음(파일 이름 → 내용). xlsx를 하나씩 올리거나, 구글 드라이브에서 폴더째 받은 zip을 그대로 올릴 수 있다.
/// </summary>
public sealed partial class TableBundle(long maxBytes)
{
    private readonly SortedDictionary<string, byte[]> _files = new(StringComparer.OrdinalIgnoreCase);
    private long _totalBytes;

    public IReadOnlyDictionary<string, byte[]> Files => _files;

    public async Task AddAsync(string fileName, Stream content, CancellationToken ct)
    {
        var name = Path.GetFileName(fileName.Replace('\\', '/'));
        // 엑셀이 열려 있을 때 생기는 잠금 파일
        if (name.StartsWith("~$", StringComparison.Ordinal))
        {
            return;
        }

        if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            await AddZipAsync(new MemoryStream(await ReadAsync(content, ct)), ct);
            return;
        }

        if (!name.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
        {
            throw Invalid($"'{name}'은 올릴 수 없습니다. .xlsx 파일이나 드라이브에서 받은 .zip만 올려 주세요.");
        }

        // 같은 파일을 두 번 내려받으면 브라우저가 "Item (1).xlsx"로 이름을 바꾼다. 원래 이름으로 봐야 예전 파일을 대신한다.
        name = DownloadSuffix().Replace(name, "");
        if (!_files.TryAdd(name, await ReadAsync(content, ct)))
        {
            throw Invalid($"'{name}'이 두 개 있습니다. 하나만 올려 주세요.");
        }
    }

    public async Task AddZipAsync(Stream zip, CancellationToken ct)
    {
        try
        {
            using var archive = new ZipArchive(zip, ZipArchiveMode.Read);
            foreach (var entry in archive.Entries.Where(e => e.Name.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)))
            {
                await using var stream = entry.Open();
                await AddAsync(entry.Name, stream, ct);
            }
        }
        catch (InvalidDataException)
        {
            throw Invalid("zip 파일을 읽지 못했습니다. 다시 받아서 올려 주세요.");
        }
    }

    /// <summary>올리지 않은 파일을 지금 쓰는 버전에서 채운다.</summary>
    public async Task FillFromAsync(byte[] sourceZip, CancellationToken ct)
    {
        var current = new TableBundle(maxBytes);
        await current.AddZipAsync(new MemoryStream(sourceZip), ct);
        foreach (var (name, content) in current._files)
        {
            if (_files.TryAdd(name, content))
            {
                Count(content.Length);
            }
        }
    }

    public byte[] ToZip()
    {
        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in _files)
            {
                using var stream = archive.CreateEntry(name).Open();
                stream.Write(content);
            }
        }

        return output.ToArray();
    }

    // zip에 적힌 크기를 믿지 않고 실제로 읽은 만큼 센다.
    private async Task<byte[]> ReadAsync(Stream content, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await content.ReadAsync(chunk, ct)) > 0)
        {
            Count(read);
            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    private void Count(long bytes)
    {
        _totalBytes += bytes;
        // zip 안의 파일은 zip 자체와 푼 내용이 함께 세어지므로 두 배까지 허용한다.
        if (_totalBytes > maxBytes * 2 || _files.Values.Sum(f => (long)f.Length) > maxBytes)
        {
            throw new ApiException(413, ErrorCodes.TablesTooLarge, $"엑셀 파일이 너무 큽니다. 모두 합쳐 {maxBytes / 1024 / 1024}MB까지 올릴 수 있습니다.");
        }
    }

    private static ApiException Invalid(string message) => new(400, ErrorCodes.TablesInvalid, message);

    [GeneratedRegex(@"\s*\(\d+\)(?=\.xlsx$)", RegexOptions.IgnoreCase)]
    private static partial Regex DownloadSuffix();
}
