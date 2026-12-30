using System.Text.Json.Nodes;
using FlowWord.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.Web.WebView2.Core;
using Windows.Storage.Pickers;

namespace FlowWord.UI.Pages;

// 只在本机可信阅读页开放按段翻译和另存。文件本身由 PDF.js 读取，桥接翻译只接收文本。
internal sealed class PdfPage : AppPage
{
    private const string ReaderUrl = Engine.TrustedOrigin + "/index.html?mode=pdf&native=1";
    private readonly WebView2 web = new();
    private readonly Dictionary<string, CancellationTokenSource> flights = new();
    private static PdfPage? instance;
    private Task? ready;
    private bool exporting;

    public PdfPage()
    {
        NavigationCacheMode = NavigationCacheMode.Required;
        Content = web;
        Loaded += (_, _) =>
        {
            instance = this;
            Theme.Changed += SyncTheme;
            ready ??= Init();
            SyncTheme();
        };
        Unloaded += (_, _) => Theme.Changed -= SyncTheme;
    }

    private async Task Init()
    {
        await web.EnsureCoreWebView2Async(await App.Engine.EnsureEnvironment());
        var page = web.CoreWebView2;
        await App.Engine.ConfigureTrusted(page);
        page.NavigationStarting += (_, e) => { if (e.Uri != ReaderUrl) e.Cancel = true; };
        page.NewWindowRequested += (_, e) => e.Handled = true;
        page.Navigate(ReaderUrl);
    }

    private static JsonObject Colors()
    {
        var look = Theme.Active;
        var dark = Theme.EffectiveDark;
        return new JsonObject
        {
            ["dark"] = dark, ["accent"] = look?.Accent ?? (dark ? "#82B5FF" : "#1453AC"),
            ["base"] = look?.Base ?? (dark ? "#202124" : "#F6F7F9"),
            ["top"] = look?.Top, ["far"] = look?.Far, ["low"] = look?.Low, ["edge"] = look?.Edge,
            ["target"] = LearningLanguages.Target,
        };
    }

    private void SyncTheme()
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (web.CoreWebView2 is { } page && page.Source == ReaderUrl)
                App.Engine.Post(page, new JsonObject
                {
                    ["channel"] = "flowword-trusted", ["kind"] = "event", ["value"] = new JsonObject { ["pdfTheme"] = Colors() },
                });
        });
    }

    private int questionRevision;

    private async Task<JsonObject> AskRegion(JsonObject args)
    {
        var ticket = ++questionRevision;
        if (args["image"] is not null && App.Settings.Get("flowword.image.settings.v1")?["enabled"]?.GetValue<bool>() == false)
            throw new InvalidOperationException("识别图片需在设置中开启本机文字识别。");
        Win32.GetCursorPos(out var anchor);
        var input = args["text"]?.ToString()?.Trim() ?? "";
        if (input.Length == 0 && args["image"]?.ToString() is { Length: > 0 and <= 24000000 } png)
            input = (await HostCommands.OcrFromDataUrl("data:image/png;base64," + png)).Trim();
        if (ticket != questionRevision || !IsLoaded || web.CoreWebView2?.Source != ReaderUrl ||
            (!MainWindow.NoActivateTest && !Win32.IsOwn(Win32.GetForegroundWindow())))
            throw new InvalidOperationException("阅读位置已变化，请重新框选。");
        if (input.Length == 0) throw new InvalidOperationException("选区里没有读到文字，请放大后再框选。");
        if (input.Length > 150000) throw new InvalidOperationException("请缩小选区后再提问。");
        var number = Math.Clamp((int?)args["page"] ?? 1, 1, 1000);
        var label = $"PDF · 第 {number} 页";
        var source = new DesktopLearningSource("FloWord", label, "selection");
        var explain = (bool?)args["explain"] == true && args["image"] is null && input.Length <= 6000;
        if (!PassageQuestion.Open(input, anchor, label + (explain ? " · 讲解" : " · 提问"), source,
            args["source"]?.ToString(), explain)) throw new InvalidOperationException("请先关闭一张提问卡再试。");
        return new JsonObject { ["opened"] = true, ["explain"] = explain };
    }

    private static async Task<JsonObject> Study(string command, JsonObject args)
    {
        var input = args["text"]?.ToString()?.Trim() ?? "";
        if (input.Length is 0 or > 2000) throw new InvalidOperationException("请选择 2,000 字符以内的片段。");
        var pair = new TextDirection(TextDirection.Checked(args["source"]?.ToString()),
            TextDirection.Checked(args["target"]?.ToString())).Resolve(input);
        var gloss = WordLookup.Local(input, pair.Source)?.FirstSense ?? "";
        if (command == "pdf:define") return new JsonObject { ["meaning"] = gloss };
        var answer = args["answer"]?.ToString()?.Trim() ?? "";
        var term = pair.ChineseSource ? answer : input;
        var language = pair.ChineseSource ? pair.Target : pair.Source;
        if (!LearningLanguages.Known(language) || term.Length is 0 or > 2000)
            throw new InvalidOperationException("请先将中文选文译成外语再收藏。");
        var meaning = pair.ChineseSource ? input : answer.Length > 0 ? answer : gloss;
        var paragraph = args["paragraph"]?.ToString()?.Trim();
        var number = Math.Clamp((int?)args["page"] ?? 1, 1, 1000);
        var title = Path.GetFileName(args["name"]?.ToString() ?? "PDF");
        var reference = new DesktopLearningSource("FloWord", $"PDF · 第 {number} 页 · {title}", "selection");
        var sentence = !pair.ChineseSource && paragraph is { Length: > 0 and <= 2000 } &&
            paragraph.Contains(term, StringComparison.OrdinalIgnoreCase) ? paragraph : term;
        var kind = term.Length > 150 || System.Text.RegularExpressions.Regex.IsMatch(term, @"[.!?。！？]$") ?
            "sentence" : term.Contains(' ') ? "phrase" : "word";
        var context = reference.Context(sentence, sentence == term ? meaning : "");
        var entry = new JsonObject { ["kind"] = kind, ["text"] = term, ["translation"] = meaning, ["language"] = language,
            ["tags"] = new JsonArray("PDF"), ["contexts"] = new JsonArray(context) };
        var result = await App.Engine.Send(new JsonObject { ["type"] = "FLOWWORD_BOOK_SAVE", ["entry"] = entry, ["fillMissingMeaning"] = true });
        if (result["ok"]?.GetValue<bool>() != true) throw new InvalidOperationException(result["error"]?.ToString() ?? "收藏失败");
        return new JsonObject { ["saved"] = true };
    }

    internal static async Task<JsonNode?> Handle(CoreWebView2 page, string command, JsonObject args)
    {
        if (instance is not { } owner || page != owner.web.CoreWebView2 || page.Source != ReaderUrl)
            throw new InvalidOperationException("请在本地 PDF 阅读器操作");
        if (command == "pdf:theme") return Colors();
        if (command == "pdf:ask") return await owner.AskRegion(args);
        if (command is "pdf:define" or "pdf:bookmark") return await Study(command, args);
        if (command == "pdf:export") return await owner.Export(args["name"]?.ToString());
        var id = args["id"]?.ToString() ?? "";
        if (!Guid.TryParse(id, out _)) throw new InvalidOperationException("PDF 请求无效");
        if (command == "pdf:stop")
        {
            if (owner.flights.TryGetValue(id, out var pending)) pending.Cancel();
            return null;
        }
        if (command != "pdf:translate" || args["text"]?.ToString() is not { Length: > 0 and <= 6000 } text ||
            owner.flights.Count >= 4) throw new InvalidOperationException("译文请求无效或已满，请稍后再试");
        using var control = new CancellationTokenSource();
        if (!owner.flights.TryAdd(id, control)) throw new InvalidOperationException("请求编号重复");
        try
        {
            var pair = new TextDirection(TextDirection.Checked(args["source"]?.ToString()), TextDirection.Checked(args["target"]?.ToString()));
            var result = await pair.Translate(text, control.Token);
            return new JsonObject { ["translation"] = result };
        }
        finally { owner.flights.Remove(id); }
    }

    internal static async Task<JsonObject> TestAction(string action)
    {
        if (!TestHooks.Enabled || instance?.web.CoreWebView2 is not { } page || page.Source != ReaderUrl)
            return new JsonObject { ["ok"] = false };
        if (action == "load")
        {
            var bytes = Convert.ToBase64String(await File.ReadAllBytesAsync(Path.Combine(AppPaths.DataDir, "fixture.pdf")));
            await page.ExecuteScriptAsync("(() => {const data=new DataTransfer();data.items.add(new File([Uint8Array.from(atob('" + bytes +
                "'),x=>x.charCodeAt(0))],'fixture.pdf',{type:'application/pdf'}));const input=document.querySelector('.np-upload input');input.files=data.files;input.dispatchEvent(new Event('change',{bubbles:true}));})()");
        }
        if (action == "shot")
        {
            using var file = File.Create(Path.Combine(AppPaths.DataDir, "reader.png"));
            using var image = file.AsRandomAccessStream();
            await page.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, image);
            await image.FlushAsync();
            using var preview = File.Create(Path.Combine(AppPaths.DataDir, "reader.jpg"));
            using var jpg = preview.AsRandomAccessStream();
            await page.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Jpeg, jpg);
            await jpg.FlushAsync();
        }
        if (action is "target-fr" or "target-zh")
        {
            var target = action == "target-fr" ? "fr" : "zh-CN";
            await page.ExecuteScriptAsync("(() => {const el=document.querySelectorAll('.np-toolbar select')[1];el.value='" + target +
                "';el.dispatchEvent(new Event('change',{bubbles:true}));})()");
        }
        if (action.StartsWith("click-", StringComparison.Ordinal))
        {
            var label = action[6..];
            if (label == "第 3 段")
                await page.ExecuteScriptAsync("document.querySelector('.np-paper [data-block=\"2\"]')?.dispatchEvent(new MouseEvent('mouseup',{bubbles:true,button:0}))");
            else
            {
                var expected = System.Text.Json.JsonSerializer.Serialize(label);
                var invoked = await page.ExecuteScriptAsync("(() => {const label=" + expected +
                    ";const root=document.querySelector('dialog[open]') || document;const hit=[...root.querySelectorAll('button')].find(b=>(b.getAttribute('aria-label')===label||b.textContent.trim()===label)&&!b.disabled);hit?.click();return !!hit})()");
                if (invoked != "true") return new JsonObject { ["ok"] = false, ["error"] = "找不到可用按钮 " + label };
            }
        }
        var state = await page.ExecuteScriptAsync("""
            (() => {
              const one = s => document.querySelector(s);
              const main = one('.np-reader');
              if (!main) return {ok:false};
              const result = one('.np-result');
              const paper = one('.np-paper canvas');
              return { ok:true, name:one('h1')?.textContent, status:one('footer')?.textContent,
                page:one('.np-tools input')?.value, ready:one('.np-paper')?.dataset.rendered,
                blocks:document.querySelectorAll('.np-result .np-paragraph').length,
                done:document.querySelectorAll('.np-result [data-ready=true]').length,
                accent:getComputedStyle(main).getPropertyValue('--pdf-accent'), dark:main.dataset.dark,
                split:!!(result && paper && result.getBoundingClientRect().left >= paper.getBoundingClientRect().right-2),
                confirm:one('dialog[open]')?.innerText, first:one('.np-result .np-paragraph span')?.innerText,
                painted:!!paper && paper.width>0 && paper.getBoundingClientRect().height>0,
                bounds:paper ? [paper.width, paper.height, paper.clientWidth, paper.clientHeight, paper.getBoundingClientRect().top, ...paper.getContext('2d').getImageData(0,0,1,1).data] : null,
                selected:one('.np-picked p:last-of-type')?.textContent,
                overflow:document.documentElement.scrollWidth>innerWidth, columns:result?.clientWidth, content:result?.innerText?.slice(0,500)
              };
            })()
            """);
        return JsonNode.Parse(state) as JsonObject ?? new JsonObject { ["ok"] = false };
    }

    private async Task<JsonObject> Export(string? file)
    {
        if (exporting) throw new InvalidOperationException("正在导出，请稍候");
        exporting = true;
        string? temp = null;
        try
        {
            string directory;
            if (TestHooks.Enabled) directory = AppPaths.DataDir;
            else
            {
                var folder = new FolderPicker();
                folder.FileTypeFilter.Add("*");
                WinRT.Interop.InitializeWithWindow.Initialize(folder, App.ShellHandle);
                var chosen = await folder.PickSingleFolderAsync();
                if (chosen is null) return new JsonObject { ["cancelled"] = true };
                directory = chosen.Path;
            }
            var title = Path.GetFileNameWithoutExtension(file ?? "");
            title = new string(title.Where(ch => !Path.GetInvalidFileNameChars().Contains(ch)).Take(80).ToArray()).Trim(' ', '.');
            var stem = (title.Length > 0 ? title : "FloWord") + "-译文";
            // 同一目录内原子移动，永远不打开或覆盖已有 PDF，重名时自动另取序号。
            temp = Path.Combine(directory, $".floword-{Guid.NewGuid():N}.pdf");
            var page = web.CoreWebView2;
            var options = page.Environment.CreatePrintSettings();
            options.ShouldPrintHeaderAndFooter = false;
            options.ShouldPrintBackgrounds = false;
            if (!await page.PrintToPdfAsync(temp, options) || !File.Exists(temp) || new FileInfo(temp).Length < 100)
                throw new IOException("无法生成译文 PDF");
            for (var n = 0; n <= 999; n++)
            {
                var name = stem + (n == 0 ? "" : $" ({n})") + ".pdf";
                var output = Path.Combine(directory, name);
                try { File.Move(temp, output, false); }
                catch (IOException) when (File.Exists(output)) { continue; }
                temp = null;
                return new JsonObject { ["file"] = name };
            }
            throw new IOException("同名文件过多，请选择其他目录");
        }
        finally
        {
            exporting = false;
            if (temp is not null) try { File.Delete(temp); } catch (IOException) { }
        }
    }
}
