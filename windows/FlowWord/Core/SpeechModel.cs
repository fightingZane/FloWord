using System.Net.Http;
using System.Security.Cryptography;

namespace FlowWord.Core;

// 语音模型不随桌面更新覆盖。只在用户明确点击安装时访问固定模型地址。
internal static class SpeechModel
{
    public const string FileName = "ggml-base-q5_1.bin";
    public const int Size = 59_707_625;
    public const string Sha256 = "422F1AE452ADE6F30A004D7E5C6A43195E4433BC370BF23FAC9CC591F01A8898";
    private const string Url = "https://huggingface.co/ggerganov/whisper.cpp/resolve/5359861c739e955e79d9a303bcbc70fb988958b1/" + FileName;
    private static string Folder => Path.Combine(TestHooks.Enabled ? AppPaths.DataDir :
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlowWord"), "Models");
    public static string Location => Path.Combine(Folder, FileName);
    private static bool damaged;
    public static bool Present
    {
        get
        {
            try { return !damaged && new FileInfo(Location) is { Exists: true, Length: Size }; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
        }
    }

    public static async Task<byte[]> Load(CancellationToken token)
    {
        await using var file = new FileStream(Location, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true);
        if (file.Length != Size) throw new InvalidDataException("本地语音模型大小不正确");
        var data = GC.AllocateUninitializedArray<byte>(Size);
        await file.ReadExactlyAsync(data, token);
        damaged = Convert.ToHexString(SHA256.HashData(data)) != Sha256;
        if (damaged) throw new InvalidDataException("本地语音模型校验失败，请重新安装");
        return data;
    }

    public static async Task Import(string path)
    {
        Directory.CreateDirectory(Folder);
        var temp = Path.Combine(Folder, $"{FileName}.{Guid.NewGuid():N}.part");
        try
        {
            await using (var source = File.OpenRead(path))
            {
                if (source.Length != Size) throw new InvalidDataException();
                await using var copy = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
                await source.CopyToAsync(copy);
            }
            await using (var candidate = File.OpenRead(temp))
            {
                if (candidate.Length != Size || Convert.ToHexString(await SHA256.HashDataAsync(candidate)) != Sha256)
                    throw new InvalidDataException();
            }
            File.Move(temp, Location, true);
            damaged = false;
        }
        finally { try { File.Delete(temp); } catch (Exception) { } }
    }

    public static async Task Install(IProgress<int> progress, CancellationToken token, bool mirror = false)
    {
        if (TestHooks.Enabled) throw new InvalidOperationException("隔离检查不下载模型");
        Directory.CreateDirectory(Folder);
        var temp = Path.Combine(Folder, $"{FileName}.{Guid.NewGuid():N}.part");
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
            limit.CancelAfter(TimeSpan.FromMinutes(10));
            using var client = new HttpClient();
            var url = mirror ? Url.Replace("https://huggingface.co/", "https://hf-mirror.com/") : Url;
            using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            response.EnsureSuccessStatusCode();
            if (response.RequestMessage?.RequestUri?.Scheme != Uri.UriSchemeHttps ||
                response.Content.Headers.ContentLength is long length && length != Size)
                throw new InvalidDataException("下载内容与指定的语音模型不符");
            await using var source = await response.Content.ReadAsStreamAsync(limit.Token);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[81920];
            int total = 0, lastPercent = -1;
            await using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, buffer.Length, true))
            {
                int n;
                while ((n = await source.ReadAsync(buffer, limit.Token)) > 0)
                {
                    total += n;
                    if (total > Size) throw new InvalidDataException("下载内容超过预期大小");
                    hash.AppendData(buffer, 0, n);
                    await file.WriteAsync(buffer.AsMemory(0, n), limit.Token);
                    var percent = (int)(total * 100L / Size);
                    if (lastPercent != percent) progress.Report(lastPercent = percent);
                }
            }
            if (total != Size || Convert.ToHexString(hash.GetHashAndReset()) != Sha256)
                throw new InvalidDataException("语音模型下载不完整或校验失败");
            token.ThrowIfCancellationRequested();
            File.Move(temp, Location, true);
            damaged = false;
        }
        finally
        {
            try { File.Delete(temp); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}
