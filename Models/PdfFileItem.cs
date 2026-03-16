using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;

namespace PDFtools.Models;

public class PdfFileItem : INotifyPropertyChanged
{
    private string _filePath = string.Empty;

    public string FilePath
    {
        get => _filePath;
        set
        {
            _filePath = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(FileName));
        }
    }

    public string FileName   => Path.GetFileName(FilePath);
    public int    PageCount  { get; set; }
    public long   FileSize   { get; set; }

    public string PageCountText => PageCount == 1 ? "1 página" : $"{PageCount} páginas";

    public string FileSizeText => FileSize >= 1_048_576
        ? $"{FileSize / 1_048_576.0:F1} MB"
        : $"{FileSize / 1024.0:F0} KB";

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
