#nullable enable
namespace System.Windows.Forms
{
    public class Screen { public System.Drawing.Rectangle WorkingArea => default; public static Screen FromHandle(System.IntPtr handle) => new(); }
    public enum DialogResult { None, OK, Cancel, Abort, Retry, Ignore, Yes, No }
    public abstract class CommonDialog : System.IDisposable { public DialogResult ShowDialog() => default; public void Dispose() { } }
    public class FolderBrowserDialog : CommonDialog { public string Description { get; set; } = ""; public bool UseDescriptionForTitle { get; set; } public string SelectedPath { get; set; } = ""; public bool ShowNewFolderButton { get; set; } public string InitialDirectory { get; set; } = ""; }
    public class SaveFileDialog : CommonDialog { public string Filter { get; set; } = ""; public int FilterIndex { get; set; } public string FileName { get; set; } = ""; public string? DefaultExt { get; set; } public bool AddExtension { get; set; } public string Title { get; set; } = ""; }
}
namespace WorldExplorer.DataExporters
{
    public class VifGltfExporter : IVifExporter
    {
        public void SaveToFile(string savePath, JetBlackEngineLib.Data.Models.Model model, System.Windows.Media.Imaging.WriteableBitmap? texture, JetBlackEngineLib.Data.Animation.AnimData? pose, int frame, double scale = 1.0) { }
        public void SavePartsToFile(string savePath, System.Collections.Generic.IList<(JetBlackEngineLib.Data.Models.Model vif, System.Windows.Media.Imaging.BitmapSource? texture)> parts, JetBlackEngineLib.Data.Animation.AnimData? pose, int frame, double scale = 1.0) { }
    }
}
