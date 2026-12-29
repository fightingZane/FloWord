using FlowWord.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics.Imaging;
using Windows.Storage;
using FileAttributes = System.IO.FileAttributes;
using Windows.Storage.Pickers;
using WinImage = Microsoft.UI.Xaml.Controls.Image;

namespace FlowWord.UI;

// 自定义图片仅用于主窗口。设置只存随机文件名，不把源路径、原始图片或照片元数据传给学习引擎。
internal static class Wallpaper
{
    private const string ImageKey = "native.wallpaper";
    private const string StrengthKey = "native.wallpaperStrength";
    private static readonly string[] Formats = [".png", ".jpg", ".jpeg", ".bmp", ".webp"];
    private static readonly SemaphoreSlim writing = new(1, 1);
    private static string Folder => Path.Combine(AppPaths.DataDir, "Wallpapers");
    private static int revision;
    private static double? strength;
    private static double Strength => strength ??= App.Settings.Get(StrengthKey) is System.Text.Json.Nodes.JsonValue saved &&
        saved.TryGetValue<int>(out var value) ? Math.Clamp(value, 0, 100) : 48;
    private static string? CurrentFile
    {
        get
        {
            var name = App.Settings.Text(ImageKey);
            if (name is null || name.Length != 36 || !name.EndsWith(".png", StringComparison.Ordinal) ||
                !Guid.TryParseExact(name[..32], "N", out _)) return null;
            var path = Path.Combine(Folder, name);
            return File.Exists(path) ? path : null;
        }
    }

    // 主题底色始终可见，使亮图在深色模式和暗图在浅色模式下都能读清文字。
    internal static double Opacity => Strength / 100 * (Theme.EffectiveDark ? 0.46 : 0.51);
    internal static WinImage? MakeImage(bool preview = false)
    {
        if (CurrentFile is not { } path || new Windows.UI.ViewManagement.AccessibilitySettings().HighContrast) return null;
        try
        {
            return new WinImage
            {
                Source = new BitmapImage(new Uri(path)), Stretch = Stretch.UniformToFill, IsHitTestVisible = false,
                Opacity = preview ? 1 : Opacity, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
            };
        }
        catch { return null; }
    }

    private static async Task<StorageFile?> Pick()
    {
        // 自动化只读取独立资料目录里的合成图片，不显示系统对话框，也不能指定任意文件。
        if (TestHooks.Enabled && Environment.GetEnvironmentVariable("FLOWWORD_NATIVE_TEST_WALLPAPER") == "1")
            return await StorageFile.GetFileFromPathAsync(Path.Combine(AppPaths.DataDir, "test-background.png"));
        var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.PicturesLibrary };
        foreach (var ext in Formats) picker.FileTypeFilter.Add(ext);
        WinRT.Interop.InitializeWithWindow.Initialize(picker, App.ShellHandle);
        return await picker.PickSingleFileAsync();
    }

    // 使用平台解码器读取第一帧，按 EXIF 方向旋转，以不超过 2560 像素的长边重新编码到独立副本。
    private static async Task<string> Store(StorageFile file)
    {
        if (!Formats.Contains(file.FileType, StringComparer.OrdinalIgnoreCase)) throw new InvalidDataException();
        // 使用独立的内存流解码。WinRT 直接映射源文件时可能在导入完成后仍锁住用户原图。
        using var stream = new Windows.Storage.Streams.InMemoryRandomAccessStream();
        using (var input = await file.OpenReadAsync())
            await Windows.Storage.Streams.RandomAccessStream.CopyAsync(input, stream);
        stream.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(stream);
        if (decoder.PixelWidth == 0 || decoder.PixelHeight == 0) throw new InvalidDataException();
        var scale = Math.Min(1.0, 2560.0 / Math.Max(decoder.PixelWidth, decoder.PixelHeight));
        var transform = new BitmapTransform
        {
            ScaledWidth = (uint)Math.Max(1, Math.Round(decoder.PixelWidth * scale)),
            ScaledHeight = (uint)Math.Max(1, Math.Round(decoder.PixelHeight * scale)),
            InterpolationMode = BitmapInterpolationMode.Fant,
        };
        using var bitmap = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
            transform, ExifOrientationMode.RespectExifOrientation, ColorManagementMode.ColorManageToSRgb);
        var name = Guid.NewGuid().ToString("N") + ".png";
        Directory.CreateDirectory(Folder);
        var path = Path.Combine(Folder, name);
        try
        {
            using var output = File.Open(path, FileMode.CreateNew, FileAccess.ReadWrite).AsRandomAccessStream();
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, output);
            encoder.SetSoftwareBitmap(bitmap);
            await encoder.FlushAsync();
            return name;
        }
        catch { DeleteCopy(path); throw; }
    }

    // 只清理本程序生成的缓存副本，用户选中的源文件不参与清理。
    private static void DeleteCopy(string? path)
    {
        if (path is null || !File.Exists(path) || !Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out _) ||
            !string.Equals(Path.GetDirectoryName(Path.GetFullPath(path)), Path.GetFullPath(Folder), StringComparison.OrdinalIgnoreCase) ||
            Path.GetExtension(path) != ".png") return;
        try
        {
            if ((File.GetAttributes(Folder) & FileAttributes.ReparsePoint) == 0 &&
                (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0) File.Delete(path);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static async Task Change(StorageFile? file)
    {
        await writing.WaitAsync();
        try
        {
            var previous = CurrentFile;
            var name = file is null ? null : await Store(file);
            try { await App.Settings.Set(ImageKey, name); }
            catch { if (name is not null) DeleteCopy(Path.Combine(Folder, name)); throw; }
            App.Shell?.PaintWindow();
            if (file is null || !string.Equals(file.Path, previous, StringComparison.OrdinalIgnoreCase)) DeleteCopy(previous);
        }
        finally { writing.Release(); }
    }

    public static FrameworkElement Editor()
    {
        var pick = Ui.Button("导入背景", "\uE91B", null, accent: true);
        var clear = Ui.Link("恢复主题背景", () => { });
        Ui.AutomationName(clear, "恢复主题背景");
        var info = Ui.Body2("");
        var amount = Ui.Caption("");
        var slider = new Slider { Minimum = 0, Maximum = 100, StepFrequency = 1, Value = Strength, HorizontalAlignment = HorizontalAlignment.Stretch };
        Ui.AutomationName(slider, "背景可见度");
        var controls = Ui.Stack(1, Ui.WithAction(Ui.Body2("背景可见度"), amount), slider);
        var preview = new Border
        {
            Width = 134, Height = 90, CornerRadius = new CornerRadius(10), Background = Ui.Subtle,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
        };
        var actions = Ui.Stack(7, Ui.Strong("我的背景", 16), info, Ui.Wrap(6, pick, clear));
        var content = Ui.WithAction(actions, preview, 12);
        var card = Ui.Card(Ui.Stack(9, content, controls), 16);
        card.AllowDrop = true;
        var busy = false;
        void Show()
        {
            var active = CurrentFile is not null;
            preview.Child = (UIElement?)MakeImage(true) ?? Ui.Icon("\uE91B", 28, Ui.Accent);
            info.Text = active ? "图片仅保留在本机。也可拖入新图替换。" : "选择或拖入 PNG、JPG、WebP、BMP 图片。";
            controls.Visibility = clear.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
            amount.Text = $"{Math.Round(Strength)}%";
        }
        async Task Apply(bool remove, StorageFile? dropped = null)
        {
            if (busy) return;
            busy = true; pick.IsEnabled = clear.IsEnabled = false;
            try
            {
                var file = remove ? null : dropped ?? await Pick();
                if (!remove && file is null) return;
                await Change(file);
                Show();
            }
            catch (Exception) { App.Shell?.Notice("没有导入背景。请选择能正常打开的本地图片，原背景已保留。", true); }
            finally { busy = false; pick.IsEnabled = clear.IsEnabled = true; }
        }
        pick.Click += async (_, _) => await Apply(false);
        clear.Click += async (_, _) => await Apply(true);
        card.DragOver += (_, e) =>
        {
            if (e.DataView.Contains(StandardDataFormats.StorageItems)) e.AcceptedOperation = DataPackageOperation.Copy;
        };
        card.Drop += async (_, e) =>
        {
            if (!e.DataView.Contains(StandardDataFormats.StorageItems)) return;
            var deferral = e.GetDeferral();
            try
            {
                var files = await e.DataView.GetStorageItemsAsync();
                if (files.Count == 1 && files[0] is StorageFile file) await Apply(false, file);
                else App.Shell?.Notice("请一次拖入一张图片。", true);
            }
            catch { App.Shell?.Notice("这张图无法读取，请改用“导入背景”。", true); }
            finally { deferral.Complete(); }
        };
        slider.ValueChanged += async (_, e) =>
        {
            var current = ++revision;
            var value = (int)Math.Round(e.NewValue);
            strength = value; amount.Text = $"{value}%";
            App.Shell?.AdjustWallpaper();
            await Task.Delay(180);
            if (revision != current) return;
            try { await App.Settings.Set(StrengthKey, value); }
            catch { App.Shell?.Notice("背景可见度未能保存。", true); }
        };
        content.SizeChanged += (_, e) => preview.Visibility = e.NewSize.Width < 465 ? Visibility.Collapsed : Visibility.Visible;
        Show();
        return card;
    }
}
