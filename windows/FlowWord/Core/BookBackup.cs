using System.Text.Json.Nodes;

namespace FlowWord.Core;

// 仅由用户选择模式和目标目录后启用。备份范围与词本导出相同，不包含请求记录、密钥或音频。
internal static class BookBackup
{
    private const string Key = "native.bookBackup";
    private static bool working;
    private static readonly SemaphoreSlim gate = new(1, 1);
    internal static JsonObject Config => App.Settings.Get(Key) as JsonObject ?? new();
    internal static string Mode => Config["mode"]?.ToString() ?? "off";
    private static long Now => DateTimeOffset.Now.ToUnixTimeMilliseconds();

    internal static async Task Configure(string mode, string? folder = null)
    {
        await gate.WaitAsync();
        try
        {
            var config = Config;
            config["mode"] = mode;
            if (folder is not null && !string.Equals(folder, config["folder"]?.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                config["folder"] = folder;
                config["set"] = Guid.NewGuid().ToString("N");
                config["copies"] = new JsonArray();
                config["automaticAt"] = 0;
            }
            if (mode == "remind") config["promptAt"] = Now;
            await App.Settings.Set(Key, config);
        }
        finally { gate.Release(); }
    }

    internal static async Task ManualSaved()
    {
        await gate.WaitAsync();
        try
        {
            var config = Config;
            config["exportAt"] = Now;
            await App.Settings.Set(Key, config);
        }
        finally { gate.Release(); }
    }

    internal static void Start()
    {
        if (TestHooks.Enabled) return;
        _ = Check();
        App.Engine.Event += value =>
        {
            if (value["message"]?["type"]?.ToString() == "FLOWWORD_BOOK_CHANGED")
                App.Shell?.DispatcherQueue.TryEnqueue(() => _ = Check());
        };
    }

    internal static async Task Check(bool force = false)
    {
        if (working || TestHooks.Enabled || Mode == "off") return;
        working = true;
        await gate.WaitAsync();
        try
        {
            var config = Config;
            long Read(string key) => (long?)config[key] ?? 0;
            if (Mode == "remind")
            {
                if (Now - Math.Max(Read("exportAt"), Read("promptAt")) < 30L * 86400000) return;
                config["promptAt"] = Now;
                await App.Settings.Set(Key, config);
                App.Shell?.Notice("已有 30 天未导出词本备份。", false, "打开单词本", () => App.Shell?.Open("wordbook"));
                return;
            }
            if (Mode != "auto" || !force && Now - Read("automaticAt") < 86400000) return;
            var folder = config["folder"]?.ToString();
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder) ||
                !Guid.TryParseExact(config["set"]?.ToString(), "N", out var group))
                throw new IOException();
            var response = await App.Engine.Send(new JsonObject { ["type"] = "FLOWWORD_BOOK_EXPORT", ["query"] = new JsonObject() });
            if (response["ok"]?.GetValue<bool>() != true || response["backup"] is not JsonObject backup) throw new IOException();
            if (backup["entries"] is not JsonArray { Count: > 0 })
            {
                if (force) App.Shell?.Notice("单词本为空，已保留原有备份。", false);
                return;
            }
            var copies = config["copies"] as JsonArray ?? new();
            if (config["copies"] is null) config["copies"] = copies;
            var slot = BackupFile.Slot(copies.Count, (int?)config["next"] ?? 0);
            if (slot is < 0 or > 4) throw new InvalidDataException();
            var target = Path.Combine(folder, $"FloWord-{group:N}-{slot + 1}.json");
            var expected = slot < copies.Count ? copies[slot]?.ToString() : null;
            var checksum = await Task.Run(() => BackupFile.WriteCopy(target, expected, backup));
            if (slot == copies.Count) copies.Add(checksum); else copies[slot] = checksum;
            config["next"] = (slot + 1) % 5;
            config["automaticAt"] = Now;
            await App.Settings.Set(Key, config);
            if (force) App.Shell?.Notice("本机词本备份已保存。", false);
        }
        catch (Exception)
        {
            App.Shell?.Notice("备份未完成。请检查目录，或重新选择位置以保留手动改过的文件。", true);
        }
        finally { gate.Release(); working = false; }
    }
}
