using System.Globalization;
using System.Security.Cryptography;
using CastEmber.Lobby.Api.Infrastructure.Errors;
using Microsoft.Extensions.Options;

namespace CastEmber.Lobby.Api.Worlds;

/// <summary>
/// 저장 파일을 서버 디스크에 둔다: {SaveRoot}/{worldId}/latest.gz, morning.gz
/// 경로는 숫자 worldId와 정해진 칸 이름으로만 만들므로, 클라이언트가 보낸 값으로 다른 폴더를 가리킬 수 없다.
/// 쓰기는 "임시 파일에 다 쓴 뒤 이름 바꾸기"라서, 도중에 서버가 꺼져도 기존 저장본이 반쯤 덮이지 않는다.
/// </summary>
public sealed class FileSaveStorage : ISaveStorage
{
    // gzip 파일은 항상 이 두 바이트로 시작한다. 압축하지 않은 JSON을 실수로 올리는 것을 막는다.
    private const byte GzipMagic1 = 0x1f;
    private const byte GzipMagic2 = 0x8b;

    // 임시 파일 이름의 앞부분. 저장본(latest.gz, morning.gz)과 겹치지 않아야 정리할 때 저장본을 지우지 않는다.
    private const string TempPrefix = "upload-";

    private readonly string _root;

    public FileSaveStorage(IOptions<WorldOptions> options, IHostEnvironment environment)
    {
        var configured = options.Value.SaveRoot;
        if (string.IsNullOrWhiteSpace(configured))
        {
            // 운영 서버에서 설정을 빠뜨리면 배포 폴더 안에 저장되어 다음 배포 때 지워진다. 그래서 시작을 막는다.
            if (!environment.IsDevelopment())
            {
                throw new InvalidOperationException("World:SaveRoot가 설정되지 않았습니다. 배포 폴더 밖의 경로를 지정하세요.");
            }

            configured = "saves";
        }

        _root = Path.GetFullPath(configured, environment.ContentRootPath);
        Directory.CreateDirectory(_root);
    }

    public async Task<StagedSave> StageAsync(long worldId, Stream content, long maxBytes, CancellationToken ct)
    {
        var dir = WorldDir(worldId);
        Directory.CreateDirectory(dir);
        var tempPath = Path.Combine(dir, $"{TempPrefix}{Guid.NewGuid():N}.tmp");

        try
        {
            long size = 0;
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var file = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                var buffer = new byte[81920];
                int read;
                while ((read = await content.ReadAsync(buffer, ct)) > 0)
                {
                    size += read;
                    if (size > maxBytes)
                    {
                        throw new ApiException(413, ErrorCodes.SaveTooLarge, $"저장 파일은 {maxBytes / (1024 * 1024)}MB 이하여야 합니다.");
                    }

                    hash.AppendData(buffer, 0, read);
                    await file.WriteAsync(buffer.AsMemory(0, read), ct);
                }

                await file.FlushAsync(ct);
            }

            if (!await StartsWithGzipMagicAsync(tempPath, ct))
            {
                throw new ApiException(400, ErrorCodes.SaveInvalid, "저장 파일은 gzip으로 압축해서 보내야 합니다.");
            }

            return new StagedSave(worldId, tempPath, size, Convert.ToHexStringLower(hash.GetHashAndReset()));
        }
        catch
        {
            TryDelete(tempPath);
            throw;
        }
    }

    public Task CommitAsync(StagedSave staged, IReadOnlyCollection<SaveSlot> slots, CancellationToken ct)
    {
        // 칸이 여럿이면 앞의 칸들은 복사본을 만들고, 마지막 칸이 임시 파일 자체를 가져간다.
        var remaining = slots.Count;
        foreach (var slot in slots)
        {
            var target = SlotPath(staged.WorldId, slot);
            if (--remaining > 0)
            {
                var copy = staged.TempPath + "." + slot.ToName();
                File.Copy(staged.TempPath, copy, overwrite: true);
                File.Move(copy, target, overwrite: true);
            }
            else
            {
                File.Move(staged.TempPath, target, overwrite: true);
            }
        }

        return Task.CompletedTask;
    }

    public void Discard(StagedSave staged) => TryDelete(staged.TempPath);

    public Stream? OpenRead(long worldId, SaveSlot slot)
    {
        try
        {
            // FileShare.Delete: 내려받는 중에 새 저장본으로 바뀌어도(이름 바꾸기) 막히지 않게 한다.
            return new FileStream(SlotPath(worldId, slot), FileMode.Open, FileAccess.Read,
                FileShare.Read | FileShare.Delete, 81920, useAsync: true);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (DirectoryNotFoundException)
        {
            return null;
        }
    }

    public void DeleteWorld(long worldId)
    {
        var dir = WorldDir(worldId);
        if (Directory.Exists(dir))
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    public int DeleteAbandoned(DateTime beforeUtc)
    {
        var deleted = 0;
        foreach (var dir in Directory.EnumerateDirectories(_root))
        {
            try
            {
                foreach (var file in Directory.EnumerateFiles(dir, TempPrefix + "*"))
                {
                    if (File.GetLastWriteTimeUtc(file) < beforeUtc)
                    {
                        File.Delete(file);
                        deleted++;
                    }
                }
            }
            catch (DirectoryNotFoundException)
            {
                // 보는 사이에 월드가 지워졌다.
            }
        }

        return deleted;
    }

    private string WorldDir(long worldId) => Path.Combine(_root, worldId.ToString(CultureInfo.InvariantCulture));

    private string SlotPath(long worldId, SaveSlot slot) => Path.Combine(WorldDir(worldId), slot.ToName() + ".gz");

    // 네트워크로 받으면 첫 읽기에 1바이트만 올 수도 있어서, 다 쓴 파일의 앞부분을 다시 읽어 확인한다.
    private static async Task<bool> StartsWithGzipMagicAsync(string path, CancellationToken ct)
    {
        await using var file = File.OpenRead(path);
        var head = new byte[2];
        return await file.ReadAtLeastAsync(head, 2, throwOnEndOfStream: false, ct) == 2
            && head[0] == GzipMagic1 && head[1] == GzipMagic2;
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // 임시 파일 정리 실패는 저장 결과에 영향이 없다. 다음 업로드와 이름이 겹치지 않으므로 그냥 둔다.
        }
    }
}
