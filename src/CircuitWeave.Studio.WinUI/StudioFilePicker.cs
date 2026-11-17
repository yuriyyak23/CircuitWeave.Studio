using Windows.Storage.Pickers;
using WinRT.Interop;
using Microsoft.UI.Reactor;
using Microsoft.UI.Xaml;
using Windows.Storage;

namespace CircuitWeave.Studio.WinUI;

internal static class StudioFilePicker
{
    internal enum BindingsDeclarationKind { SystemRdl, PeakRdlDump, FuseSocCore, Bender, Edalize }

    public static async Task<string?> PickSystemVerilogSourceAsync()
    {
        Window window = ReactorApp.PrimaryWindow?.NativeWindow
                     ?? throw new InvalidOperationException("Studio window is not initialized.");
        Microsoft.Windows.Storage.Pickers.FileOpenPicker picker =
            new Microsoft.Windows.Storage.Pickers.FileOpenPicker(window.AppWindow.Id);
        picker.FileTypeFilter.Add(".sv");
        string? path = (await picker.PickSingleFileAsync())?.Path;
        if (path is null) return null;
        if (!Path.GetExtension(path).Equals(".sv", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The selected file is not a SystemVerilog .sv file.");
        return path;
    }

    public static async Task<string?> PickBindingsDeclarationAsync(BindingsDeclarationKind kind)
    {
        Window window = ReactorApp.PrimaryWindow?.NativeWindow
                     ?? throw new InvalidOperationException("Studio window is not initialized.");
        string[] extensions = kind switch
        {
            BindingsDeclarationKind.SystemRdl => [".rdl"],
            BindingsDeclarationKind.PeakRdlDump => [".txt", ".dump"],
            BindingsDeclarationKind.FuseSocCore => [".core"],
            BindingsDeclarationKind.Bender => [".yml", ".yaml", ".lock"],
            BindingsDeclarationKind.Edalize => [".yml", ".yaml"],
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        Microsoft.Windows.Storage.Pickers.FileOpenPicker picker =
            new Microsoft.Windows.Storage.Pickers.FileOpenPicker(window.AppWindow.Id);
        foreach (string extension in extensions) picker.FileTypeFilter.Add(extension);
        string? path = (await picker.PickSingleFileAsync())?.Path;
        if (path is null) return null;

        string name = Path.GetFileName(path);
        bool accepted = kind switch
        {
            BindingsDeclarationKind.SystemRdl => Path.GetExtension(name).Equals(".rdl", StringComparison.OrdinalIgnoreCase),
            BindingsDeclarationKind.PeakRdlDump => Path.GetExtension(name) is var dumpExtension &&
                (dumpExtension.Equals(".txt", StringComparison.OrdinalIgnoreCase) ||
                 dumpExtension.Equals(".dump", StringComparison.OrdinalIgnoreCase)),
            BindingsDeclarationKind.FuseSocCore => Path.GetExtension(name).Equals(".core", StringComparison.OrdinalIgnoreCase),
            BindingsDeclarationKind.Bender => name.Equals("Bender.yml", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("Bender.yaml", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("Bender.lock", StringComparison.OrdinalIgnoreCase),
            BindingsDeclarationKind.Edalize => name.EndsWith(".eda.yml", StringComparison.OrdinalIgnoreCase) ||
                name.EndsWith(".eda.yaml", StringComparison.OrdinalIgnoreCase),
            _ => false
        };
        if (!accepted) throw new InvalidDataException("The selected file does not match the requested declaration type.");
        return path;
    }

    public static async Task<string?> PickProjectAsync()
    {
        Window window = ReactorApp.PrimaryWindow?.NativeWindow
                     ?? throw new InvalidOperationException("Studio window is not initialized.");
        FileOpenPicker picker = new FileOpenPicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            ViewMode = PickerViewMode.List
        };
        picker.FileTypeFilter.Add(".json");
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(window));
        StorageFile? selected = await picker.PickSingleFileAsync();
        if (selected is null) return null;
        if (!string.Equals(selected.Name, "studio.project.json",
                StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Select studio.project.json; arbitrary JSON is not a project.");
        return selected.Path;
    }

    public static async Task<string?> PickCircuitWeaveTemplateAsync()
    {
        Window window = ReactorApp.PrimaryWindow?.NativeWindow
                     ?? throw new InvalidOperationException("Studio window is not initialized.");
        FileOpenPicker picker = new FileOpenPicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            ViewMode = PickerViewMode.List
        };
        picker.FileTypeFilter.Add(".json");
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(window));
        StorageFile? selected = await picker.PickSingleFileAsync();
        if (selected is null) return null;
        if (!selected.Name.EndsWith(".cwtemplate.json", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Выберите файл с расширением .cwtemplate.json.");
        return selected.Path;
    }

    public static async Task<string?> PickYosysJsonAsync()
    {
        Window window = ReactorApp.PrimaryWindow?.NativeWindow
                     ?? throw new InvalidOperationException("Studio window is not initialized.");
        FileOpenPicker picker = new FileOpenPicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            ViewMode = PickerViewMode.List
        };
        picker.FileTypeFilter.Add(".json");
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(window));
        return (await picker.PickSingleFileAsync())?.Path;
    }

    public static async Task<string?> PickIpBindingJsonAsync()
    {
        Window window = ReactorApp.PrimaryWindow?.NativeWindow
                     ?? throw new InvalidOperationException("Studio window is not initialized.");
        Microsoft.Windows.Storage.Pickers.FileOpenPicker picker = new Microsoft.Windows.Storage.Pickers.FileOpenPicker(window.AppWindow.Id);
        picker.FileTypeFilter.Add(".json");
        return (await picker.PickSingleFileAsync())?.Path;
    }

    public static async Task<string?> PickWaveformAsync()
    {
        Window window = ReactorApp.PrimaryWindow?.NativeWindow
                     ?? throw new InvalidOperationException("Studio window is not initialized.");
        Microsoft.Windows.Storage.Pickers.FileOpenPicker picker = new Microsoft.Windows.Storage.Pickers.FileOpenPicker(window.AppWindow.Id);
        foreach (string? extension in new[] { ".vcd", ".fst", ".ghw" }) picker.FileTypeFilter.Add(extension);
        return (await picker.PickSingleFileAsync())?.Path;
    }

    public static async Task<string?> PickP00ChecksumManifestAsync()
    {
        Window window = ReactorApp.PrimaryWindow?.NativeWindow
                     ?? throw new InvalidOperationException("Studio window is not initialized.");
        Microsoft.Windows.Storage.Pickers.FileOpenPicker picker = new Microsoft.Windows.Storage.Pickers.FileOpenPicker(window.AppWindow.Id);
        picker.FileTypeFilter.Add(".txt");
        string? path = (await picker.PickSingleFileAsync())?.Path;
        if (path is not null && !string.Equals(Path.GetFileName(path), "SHA256SUMS.txt", StringComparison.Ordinal))
            throw new InvalidDataException("Select the exact SHA256SUMS.txt file from the P00 pack.");
        return path;
    }

    public static async Task<string?> PickWaveCruxCsvAsync()
    {
        Window window = ReactorApp.PrimaryWindow?.NativeWindow
                     ?? throw new InvalidOperationException("Studio window is not initialized.");
        Microsoft.Windows.Storage.Pickers.FileOpenPicker picker = new Microsoft.Windows.Storage.Pickers.FileOpenPicker(window.AppWindow.Id);
        picker.FileTypeFilter.Add(".csv");
        return (await picker.PickSingleFileAsync())?.Path;
    }

    public static async Task<IReadOnlyList<string>> PickHdlSourcesAsync(string sourceRoot)
    {
        Window window = ReactorApp.PrimaryWindow?.NativeWindow
                     ?? throw new InvalidOperationException("Studio window is not initialized.");
        Microsoft.Windows.Storage.Pickers.FileOpenPicker picker = new Microsoft.Windows.Storage.Pickers.FileOpenPicker(window.AppWindow.Id)
        {
            SuggestedFolder = sourceRoot
        };
        foreach (string? extension in new[] { ".sv", ".svh", ".v", ".vh" }) picker.FileTypeFilter.Add(extension);
        return (await picker.PickMultipleFilesAsync()).Select(file => file.Path).ToArray();
    }

    public static async Task<IReadOnlyList<string>> PickFormalFilesAsync(string reportRoot)
    {
        Window window = ReactorApp.PrimaryWindow?.NativeWindow
                     ?? throw new InvalidOperationException("Studio window is not initialized.");
        Microsoft.Windows.Storage.Pickers.FileOpenPicker picker = new Microsoft.Windows.Storage.Pickers.FileOpenPicker(window.AppWindow.Id)
        { SuggestedFolder = reportRoot };
        picker.FileTypeFilter.Add("*");
        return (await picker.PickMultipleFilesAsync()).Select(file => file.Path).ToArray();
    }

    public static async Task<string?> PickFormalReportRootAsync()
    {
        Window window = ReactorApp.PrimaryWindow?.NativeWindow
                     ?? throw new InvalidOperationException("Studio window is not initialized.");
        FolderPicker picker = new FolderPicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            ViewMode = PickerViewMode.List
        };
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(window));
        StorageFolder? selected = await picker.PickSingleFolderAsync();
        return selected?.Path;
    }
}
