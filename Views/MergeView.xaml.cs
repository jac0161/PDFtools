using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using PDFtools.Models;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace PDFtools.Views;

public partial class MergeView : UserControl
{
    private readonly ObservableCollection<PdfFileItem> _files = new();
    private string _outputPath = string.Empty;

    // Brush used to reset the drop-zone border
    private static readonly SolidColorBrush _dropZoneNormal =
        new(Color.FromRgb(0xC8, 0xD8, 0xE8));
    private static readonly SolidColorBrush _dropZoneActive =
        new(Color.FromRgb(0x00, 0x78, 0xD7));

    public MergeView()
    {
        InitializeComponent();
        FileListBox.ItemsSource = _files;
        _files.CollectionChanged += (_, _) => RefreshUI();
    }

    // ─────────────────────────── UI state ───────────────────────────

    private void RefreshUI()
    {
        bool hasFiles = _files.Count > 0;

        DropZone.Visibility     = hasFiles ? Visibility.Collapsed : Visibility.Visible;
        FileListBox.Visibility  = hasFiles ? Visibility.Visible   : Visibility.Collapsed;
        BtnClearAll.IsEnabled   = hasFiles;

        int totalPages = _files.Sum(f => f.PageCount);
        SummaryText.Text = hasFiles
            ? $"{_files.Count} archivo(s)  ·  {totalPages} página(s) en total"
            : string.Empty;

        RefreshMergeButton();
    }

    private void RefreshMergeButton()
    {
        bool canMerge = _files.Count >= 2 && !string.IsNullOrEmpty(_outputPath);
        BtnMerge.IsEnabled = canMerge;

        MergeBtnText.Text = _files.Count switch
        {
            0 or 1 => "Unir PDFs  (añade al menos 2 archivos)",
            _      => $"Unir {_files.Count} PDFs  ({_files.Sum(f => f.PageCount)} páginas)"
        };
    }

    private void RefreshReorderButtons()
    {
        int idx = FileListBox.SelectedIndex;
        BtnMoveUp.IsEnabled   = idx > 0;
        BtnMoveDown.IsEnabled = idx >= 0 && idx < _files.Count - 1;
    }

    // ─────────────────────────── Events ───────────────────────────

    private void FileListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        => RefreshReorderButtons();

    private void AddFiles_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title     = "Seleccionar archivos PDF",
            Filter    = "Archivos PDF (*.pdf)|*.pdf",
            Multiselect = true
        };

        if (dlg.ShowDialog() == true)
            foreach (var file in dlg.FileNames)
                TryAddFile(file);
    }

    private void ClearAll_Click(object sender, RoutedEventArgs e)
    {
        var result = MessageBox.Show(
            "¿Eliminar todos los archivos de la lista?",
            "Confirmar",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (result == MessageBoxResult.Yes)
            _files.Clear();
    }

    private void RemoveItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: PdfFileItem item })
            _files.Remove(item);
    }

    private void MoveUp_Click(object sender, RoutedEventArgs e)
    {
        int idx = FileListBox.SelectedIndex;
        if (idx <= 0) return;
        _files.Move(idx, idx - 1);
        FileListBox.SelectedIndex = idx - 1;
    }

    private void MoveDown_Click(object sender, RoutedEventArgs e)
    {
        int idx = FileListBox.SelectedIndex;
        if (idx < 0 || idx >= _files.Count - 1) return;
        _files.Move(idx, idx + 1);
        FileListBox.SelectedIndex = idx + 1;
    }

    private void BrowseOutput_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Title       = "Guardar PDF unido como...",
            Filter      = "Archivos PDF (*.pdf)|*.pdf",
            DefaultExt  = ".pdf",
            FileName    = "documento_unido.pdf"
        };

        if (dlg.ShowDialog() == true)
        {
            _outputPath             = dlg.FileName;
            OutputPathBox.Text      = _outputPath;
            OutputPathBox.Foreground = Brushes.Black;
            RefreshMergeButton();
        }
    }

    private async void Merge_Click(object sender, RoutedEventArgs e)
    {
        if (_files.Count < 2 || string.IsNullOrEmpty(_outputPath)) return;

        // Safety: output must not be one of the inputs
        if (_files.Any(f => string.Equals(f.FilePath, _outputPath,
                                          StringComparison.OrdinalIgnoreCase)))
        {
            MessageBox.Show(
                "El archivo de salida no puede ser uno de los archivos de entrada.\n" +
                "Por favor elige una ruta diferente.",
                "Ruta no válida",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        BtnMerge.IsEnabled         = false;
        MergeProgress.Visibility   = Visibility.Visible;
        MergeBtnText.Text          = "Uniendo archivos…";

        var inputFiles  = _files.Select(f => f.FilePath).ToList();
        var outputPath  = _outputPath;

        try
        {
            await Task.Run(() =>
            {
                using var output = new PdfDocument();

                foreach (var path in inputFiles)
                {
                    using var input = PdfReader.Open(path, PdfDocumentOpenMode.Import);
                    foreach (PdfPage page in input.Pages)
                        output.AddPage(page);
                }

                output.Save(outputPath);
            });

            var open = MessageBox.Show(
                $"Los PDFs se unieron correctamente.\n\nArchivo guardado en:\n{outputPath}\n\n¿Deseas abrirlo ahora?",
                "¡Operación completada!",
                MessageBoxButton.YesNo,
                MessageBoxImage.Information);

            if (open == MessageBoxResult.Yes)
                Process.Start(new ProcessStartInfo(outputPath) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Se produjo un error al unir los PDFs:\n\n{ex.Message}",
                "Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            MergeProgress.Visibility = Visibility.Collapsed;
            RefreshMergeButton();
        }
    }

    // ─────────────────────── Drag & Drop ───────────────────────────

    private void Container_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects              = DragDropEffects.Copy;
            DropZone.BorderBrush   = _dropZoneActive;
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
        e.Handled = true;
    }

    private void Container_DragLeave(object sender, DragEventArgs e)
    {
        DropZone.BorderBrush = _dropZoneNormal;
    }

    private void Container_Drop(object sender, DragEventArgs e)
    {
        DropZone.BorderBrush = _dropZoneNormal;

        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;

        var dropped = (string[])e.Data.GetData(DataFormats.FileDrop);
        foreach (var file in dropped)
            if (file.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                TryAddFile(file);
    }

    // ─────────────────────── Helpers ───────────────────────────────

    private void TryAddFile(string filePath)
    {
        // Avoid duplicates
        if (_files.Any(f => string.Equals(f.FilePath, filePath,
                                          StringComparison.OrdinalIgnoreCase)))
            return;

        try
        {
            int pageCount;
            using (var doc = PdfReader.Open(filePath, PdfDocumentOpenMode.Import))
                pageCount = doc.PageCount;

            _files.Add(new PdfFileItem
            {
                FilePath  = filePath,
                PageCount = pageCount,
                FileSize  = new FileInfo(filePath).Length
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"No se pudo cargar el archivo:\n{Path.GetFileName(filePath)}\n\n{ex.Message}",
                "Error al leer PDF",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }
}
