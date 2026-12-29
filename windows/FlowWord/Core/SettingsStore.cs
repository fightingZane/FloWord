using System.Text.Json;
using System.Text.Json.Nodes;

namespace FlowWord.Core;

// SettingsStore 保存与 Electron 版同格式的 settings.json，学习引擎与原生界面共用；写入先写临时文件再替换，避免半截损坏
internal sealed class SettingsStore
{
    public static readonly HashSet<string> ContentReadKeys = ["flowword.enabled.v1", "flowword.scope.v1", "flowword.selection.v1", "flowword.selectionLayout.v1", "flowword.position.v1", "flowword.offset.v1", "flowword.appearance.v1", "flowword.onlineTranslation.v1", "flowword.image.settings.v1", LearningLanguages.Key];
    public static readonly HashSet<string> ContentWriteKeys = ["flowword.enabled.v1", "flowword.position.v1", "flowword.offset.v1", "flowword.appearance.v1", "flowword.selection.v1", "flowword.selectionLayout.v1", "flowword.onlineTranslation.v1"];
    private readonly SemaphoreSlim gate = new(1, 1);
    private JsonObject data = new();
    public event Action<JsonObject>? Changed;

    private bool readPending;

    // 短暂占用不等于文件损坏。无法读取时延后合并，防止用空设置覆盖原有资料。
    public void Load()
    {
        try { data = ReadSettings(); readPending = false; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { readPending = true; }
        data["flowword.enabled.v1"] ??= true;
    }

    private static JsonObject ReadSettings()
    {
        try
        {
            return JsonNode.Parse(File.ReadAllText(AppPaths.SettingsFile)) as JsonObject
                ?? throw new JsonException("配置文件不是对象");
        }
        catch (FileNotFoundException) { return new JsonObject(); }
        catch (DirectoryNotFoundException) { return new JsonObject(); }
        catch (JsonException)
        {
            File.Copy(AppPaths.SettingsFile, AppPaths.SettingsFile + ".broken-" + DateTime.Now.ToString("yyyyMMddHHmmssfff"));
            return new JsonObject();
        }
    }

    public JsonObject Snapshot() => (JsonObject)data.DeepClone();
    public JsonNode? Get(string key) => data[key]?.DeepClone();
    public bool Flag(string key, bool fallback = false) => data[key] is JsonValue value && value.TryGetValue<bool>(out var flag) ? flag : fallback;
    public string? Text(string key) => data[key] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    // Pick 按白名单挑出外部学习网页可读的配置
    public JsonObject Pick(HashSet<string> keys)
    {
        var output = new JsonObject();
        foreach (var (key, value) in data) if (keys.Contains(key)) output[key] = value?.DeepClone();
        return output;
    }

    // Merge 合并 patch 并写盘，值为 null 表示删除该键；写完广播变化
    public async Task Merge(JsonObject patch)
    {
        await gate.WaitAsync();
        try
        {
            if (readPending)
            {
                data = ReadSettings();
                readPending = false;
                data["flowword.enabled.v1"] ??= true;
                if (patch["desktopShortcuts"] is JsonObject edits && data["desktopShortcuts"] is JsonObject saved)
                    foreach (var (key, value) in saved)
                        if (!edits.ContainsKey(key)) edits[key] = value?.DeepClone();
            }
            // 写盘失败时保持内存中的旧值，快捷键注册和持久化配置才能一致。
            var next = (JsonObject)data.DeepClone();
            foreach (var (key, value) in patch) { if (value is null) next.Remove(key); else next[key] = value.DeepClone(); }
            Directory.CreateDirectory(AppPaths.DataDir);
            var temp = AppPaths.SettingsFile + ".tmp";
            await File.WriteAllTextAsync(temp, next.ToJsonString(new JsonSerializerOptions { WriteIndented = false }));
            File.Move(temp, AppPaths.SettingsFile, true);
            data = next;
        }
        finally { gate.Release(); }
        Changed?.Invoke((JsonObject)patch.DeepClone());
    }

    public Task Set(string key, JsonNode? value) => Merge(new JsonObject { [key] = value?.DeepClone() });
}
