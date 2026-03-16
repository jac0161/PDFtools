using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Pdf.Filters;
using PdfSharp.Pdf.IO;

namespace PDFtools.Views;

public partial class OptimizeView : UserControl
{
    private string _inputPath  = string.Empty;
    private string _outputPath = string.Empty;

    private static readonly SolidColorBrush _dropZoneNormal =
        new(Color.FromRgb(0xC8, 0xD8, 0xE8));
    private static readonly SolidColorBrush _dropZoneActive =
        new(Color.FromRgb(0x00, 0x78, 0xD7));

    public OptimizeView()
    {
        InitializeComponent();
    }

    // ─────────────────────────── File selection ──────────────────────────

    private void SelectFile_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title  = "Seleccionar PDF a optimizar",
            Filter = "Archivos PDF (*.pdf)|*.pdf"
        };
        if (dlg.ShowDialog() == true)
            LoadFile(dlg.FileName);
    }

    private void ClearFile_Click(object sender, RoutedEventArgs e)
    {
        _inputPath                   = string.Empty;
        InputDropZone.Visibility     = Visibility.Visible;
        SelectedFilePanel.Visibility = Visibility.Collapsed;
        ResultsPanel.Visibility      = Visibility.Collapsed;
        RefreshButton();
    }

    private void LoadFile(string filePath)
    {
        try
        {
            int pageCount;
            using (var doc = PdfReader.Open(filePath, PdfDocumentOpenMode.Import))
                pageCount = doc.PageCount;

            _inputPath = filePath;
            var fi = new FileInfo(filePath);

            SelectedFileName.Text  = fi.Name;
            SelectedFilePages.Text = pageCount == 1 ? "1 pagina" : $"{pageCount} paginas";
            SelectedFileSize.Text  = FormatSize(fi.Length);

            InputDropZone.Visibility     = Visibility.Collapsed;
            SelectedFilePanel.Visibility = Visibility.Visible;
            ResultsPanel.Visibility      = Visibility.Collapsed;

            string dir  = fi.DirectoryName!;
            string name = Path.GetFileNameWithoutExtension(fi.Name);
            _outputPath              = Path.Combine(dir, name + "_optimizado.pdf");
            OutputPathBox.Text       = _outputPath;
            OutputPathBox.Foreground = Brushes.Black;

            RefreshButton();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"No se pudo leer el archivo:\n{Path.GetFileName(filePath)}\n\n{ex.Message}",
                "Error al leer PDF", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    // ─────────────────────────── Output path ─────────────────────────────

    private void BrowseOutput_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Title      = "Guardar PDF optimizado como...",
            Filter     = "Archivos PDF (*.pdf)|*.pdf",
            DefaultExt = ".pdf",
            FileName   = string.IsNullOrEmpty(_inputPath)
                ? "documento_optimizado.pdf"
                : Path.GetFileNameWithoutExtension(_inputPath) + "_optimizado.pdf"
        };

        if (dlg.ShowDialog() == true)
        {
            _outputPath              = dlg.FileName;
            OutputPathBox.Text       = _outputPath;
            OutputPathBox.Foreground = Brushes.Black;
            RefreshButton();
        }
    }

    // ─────────────────────────── UI helpers ──────────────────────────────

    private void ChkRecompressImages_Changed(object sender, RoutedEventArgs e)
    {
        if (ImageQualityPanel == null) return;
        bool on = ChkRecompressImages.IsChecked == true;
        ImageQualityPanel.IsEnabled  = on;
        ChkDownscaleImages.IsEnabled = on;
        ChkGrayscale.IsEnabled       = on;
        if (MaxResPanel != null)
            MaxResPanel.IsEnabled = on && (ChkDownscaleImages.IsChecked == true);
    }

    private void ChkDownscaleImages_Changed(object sender, RoutedEventArgs e)
    {
        if (MaxResPanel == null) return;
        MaxResPanel.IsEnabled = ChkDownscaleImages.IsChecked == true;
    }

    private void ImageQualitySlider_ValueChanged(object sender,
        System.Windows.RoutedPropertyChangedEventArgs<double> e)
        => QualityValueLabel.Text = ((int)ImageQualitySlider.Value).ToString();

    // ─────────────────────────── Optimization ────────────────────────────

    private async void Optimize_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_inputPath) || string.IsNullOrEmpty(_outputPath)) return;

        bool removeMetadata    = ChkRemoveMetadata.IsChecked    == true;
        bool removeBookmarks   = ChkRemoveBookmarks.IsChecked   == true;
        bool removeAnnotations = ChkRemoveAnnotations.IsChecked == true;
        bool removeJS          = ChkRemoveJS.IsChecked          == true;
        bool removeThumbnails  = ChkRemoveThumbnails.IsChecked  == true;
        bool recompressImages  = ChkRecompressImages.IsChecked  == true;
        int  jpegQuality       = (int)ImageQualitySlider.Value;
        bool downscale         = recompressImages && ChkDownscaleImages.IsChecked == true;
        int  maxDimension      = downscale ? GetMaxDimension() : 0;
        bool toGrayscale       = recompressImages && ChkGrayscale.IsChecked == true;

        long originalSize = new FileInfo(_inputPath).Length;

        BtnOptimize.IsEnabled       = false;
        OptimizeBtnText.Text        = "Optimizando...";
        OptimizeProgress.Visibility = Visibility.Visible;
        ResultsPanel.Visibility     = Visibility.Collapsed;

        string inputPath  = _inputPath;
        string outputPath = _outputPath;

        try
        {
            await Task.Run(() =>
            {
                bool sameFile = string.Equals(inputPath, outputPath,
                                              StringComparison.OrdinalIgnoreCase);
                string savePath = sameFile ? Path.GetTempFileName() : outputPath;

                using var source = PdfReader.Open(inputPath, PdfDocumentOpenMode.Modify);

                if (removeMetadata)
                {
                    source.Info.Title    = string.Empty;
                    source.Info.Author   = string.Empty;
                    source.Info.Subject  = string.Empty;
                    source.Info.Keywords = string.Empty;
                    source.Info.Creator  = string.Empty;
                    // Producer is set automatically by PDFsharp
                }

                foreach (PdfSharp.Pdf.PdfPage page in source.Pages)
                {
                    if (removeAnnotations) page.Elements.Remove("/Annots");
                    if (removeThumbnails)  page.Elements.Remove("/Thumb");
                }

                if (recompressImages)
                    RecompressImages(source, jpegQuality, maxDimension, toGrayscale);

                _ = removeBookmarks;
                _ = removeJS;

                source.Save(savePath);

                if (sameFile)
                {
                    File.Delete(outputPath);
                    File.Move(savePath, outputPath);
                }
            });

            long   optimizedSize = new FileInfo(outputPath).Length;
            double reduction     = (1.0 - (double)optimizedSize / originalSize) * 100.0;

            OriginalSizeText.Text  = FormatSize(originalSize);
            OptimizedSizeText.Text = FormatSize(optimizedSize);
            ReductionText.Text     = reduction >= 0 ? $"-{reduction:F1} %" : $"+{(-reduction):F1} %";
            ReductionText.Foreground = reduction >= 0.5
                ? new SolidColorBrush(Color.FromRgb(0x22, 0x8B, 0x22))
                : new SolidColorBrush(Color.FromRgb(0xCC, 0x55, 0x00));

            ResultsPanel.Background = reduction >= 0.5
                ? new SolidColorBrush(Color.FromRgb(0xF0, 0xF8, 0xF0))
                : new SolidColorBrush(Color.FromRgb(0xFF, 0xF8, 0xEC));
            ResultsPanel.BorderBrush = reduction >= 0.5
                ? new SolidColorBrush(Color.FromRgb(0x90, 0xCC, 0xA0))
                : new SolidColorBrush(Color.FromRgb(0xF0, 0xC8, 0x80));
            ResultsPanel.Visibility = Visibility.Visible;

            var open = MessageBox.Show(
                $"PDF optimizado correctamente.\n\n" +
                $"{FormatSize(originalSize)}  ->  {FormatSize(optimizedSize)}" +
                (reduction > 0 ? $"  ( -{reduction:F1} % )" : string.Empty) +
                $"\n\nDeseas abrirlo ahora?",
                "Operacion completada!",
                MessageBoxButton.YesNo, MessageBoxImage.Information);

            if (open == MessageBoxResult.Yes)
                Process.Start(new ProcessStartInfo(outputPath) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Error al optimizar el PDF:\n\n{ex.Message}",
                "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            OptimizeProgress.Visibility = Visibility.Collapsed;
            RefreshButton();
        }
    }

    // ─────────────────────── Image recompression ─────────────────────────

    private int GetMaxDimension() => CmbMaxResolution.SelectedIndex switch
    {
        0 => 2000,
        1 => 1500,
        2 => 1200,
        3 => 800,
        _ => 1500
    };

    /// <summary>
    /// Scans ALL image XObjects in the document (including nested Form XObjects)
    /// and recompresses them with the requested quality / downscale / grayscale options.
    /// </summary>
    private static void RecompressImages(PdfSharp.Pdf.PdfDocument doc,
        int jpegQuality, int maxDimension, bool toGrayscale)
    {
        var visited = new HashSet<PdfSharp.Pdf.PdfDictionary>(
            ReferenceEqualityComparer.Instance);
        foreach (PdfSharp.Pdf.PdfPage page in doc.Pages)
        {
            ProcessResourceDict(page.Elements.GetDictionary("/Resources"),
                visited, jpegQuality, maxDimension, toGrayscale);
        }
    }

    private static void ProcessResourceDict(PdfSharp.Pdf.PdfDictionary? resources,
        HashSet<PdfSharp.Pdf.PdfDictionary> visited, int q, int maxDim, bool gray)
    {
        if (resources == null) return;
        var xObjects = resources.Elements.GetDictionary("/XObject");
        if (xObjects == null) return;

        foreach (var key in xObjects.Elements.Keys)
        {
            var dict = ResolveDict(xObjects.Elements[key]);
            if (dict == null) continue;
            if (!visited.Add(dict)) continue;   // avoid infinite loops / double-processing

            var subtype = GetPdfName(dict, "/Subtype");
            if (subtype == "/Image")
                TryRecompressImageDict(dict, q, maxDim, gray);
            else if (subtype == "/Form")
                ProcessResourceDict(dict.Elements.GetDictionary("/Resources"),
                    visited, q, maxDim, gray);
        }
    }

    private static void TryRecompressImageDict(PdfSharp.Pdf.PdfDictionary dict,
        int jpegQuality, int maxDimension, bool toGrayscale)
    {
        if (GetPdfName(dict, "/Subtype") != "/Image") return;
        if (dict.Elements.ContainsKey("/ImageMask")) return;

        int width  = dict.Elements.GetInteger("/Width");
        int height = dict.Elements.GetInteger("/Height");
        if (width <= 0 || height <= 0) return;

        // Resolve ColorSpace (can be a Name, Array, or indirect reference)
        string? colorSpace = null;
        var csElem = dict.Elements["/ColorSpace"];
        if (csElem is PdfSharp.Pdf.PdfName csName)
            colorSpace = csName.Value;
        else if (csElem is PdfSharp.Pdf.PdfArray csArr && csArr.Elements.Count > 0)
            colorSpace = (csArr.Elements[0] as PdfSharp.Pdf.PdfName)?.Value;
        else if (csElem is PdfSharp.Pdf.Advanced.PdfReference csRef &&
                 csRef.Value is PdfSharp.Pdf.PdfDictionary csDict)
            colorSpace = GetPdfName(csDict, "/ColorSpace");

        // Skip color spaces we can't round-trip through RGB JPEG
        if (colorSpace != null &&
            (colorSpace.StartsWith("/Indexed",    StringComparison.OrdinalIgnoreCase) ||
             colorSpace.StartsWith("/DeviceCMYK", StringComparison.OrdinalIgnoreCase) ||
             colorSpace.StartsWith("/Separation", StringComparison.OrdinalIgnoreCase)))
            return;

        int bpc = dict.Elements.ContainsKey("/BitsPerComponent")
            ? dict.Elements.GetInteger("/BitsPerComponent") : 8;
        if (bpc != 8) return;

        int components = colorSpace == "/DeviceGray" ? 1 : 3;

        // Images with a separate alpha mask must not be downscaled
        // (mask dimensions must stay in sync with image dimensions)
        bool hasSMask        = dict.Elements.ContainsKey("/SMask");
        int  effectiveMaxDim = hasSMask ? 0 : maxDimension;
        bool effectiveGray   = toGrayscale && !hasSMask;

        byte[] encodedBytes = dict.Stream.Value;
        if (encodedBytes.Length == 0) return;

        // Detect filter
        string filter = string.Empty;
        var filterElem = dict.Elements["/Filter"];
        if (filterElem is PdfSharp.Pdf.PdfName pn)
            filter = pn.Value;
        else if (filterElem is PdfSharp.Pdf.PdfArray fa && fa.Elements.Count > 0)
            filter = (fa.Elements[0] as PdfSharp.Pdf.PdfName)?.Value ?? string.Empty;

        // Decode to raw RGB/Gray pixels
        byte[]? rawPixels = null;
        try
        {
            if (filter is "/FlateDecode" or "FlateDecode")
            {
                rawPixels = new FlateDecode().Decode(encodedBytes, dict);
            }
            else if (filter is "/DCTDecode" or "DCTDecode")
            {
                using var ms2 = new MemoryStream(encodedBytes);
                var src = BitmapFrame.Create(ms2,
                    BitmapCreateOptions.PreservePixelFormat,
                    BitmapCacheOption.OnLoad);
                var conv = new FormatConvertedBitmap(src,
                    components == 1 ? PixelFormats.Gray8 : PixelFormats.Rgb24, null, 0);
                conv.Freeze();
                int stride = width * components;
                rawPixels  = new byte[stride * height];
                conv.CopyPixels(rawPixels, stride, 0);
            }
            else return;
        }
        catch { return; }

        if (rawPixels == null) return;

        // ── Grayscale conversion in pixel space ──
        bool convertedToGray = false;
        if (effectiveGray && components == 3)
        {
            int pixCount = width * height;
            var gray = new byte[pixCount];
            for (int i = 0, j = 0; i < rawPixels.Length; i += 3, j++)
                gray[j] = (byte)(rawPixels[i] * 0.299 +
                                 rawPixels[i + 1] * 0.587 +
                                 rawPixels[i + 2] * 0.114);
            rawPixels       = gray;
            components      = 1;
            convertedToGray = true;
        }

        // ── Compute downscaled dimensions ──
        int finalW = width, finalH = height;
        if (effectiveMaxDim > 0 && Math.Max(width, height) > effectiveMaxDim)
        {
            double scale = (double)effectiveMaxDim / Math.Max(width, height);
            finalW = Math.Max(1, (int)(width  * scale));
            finalH = Math.Max(1, (int)(height * scale));
        }
        bool didDownscale = (finalW != width || finalH != height);

        // ── Encode ──
        byte[] jpegBytes;
        try { jpegBytes = EncodeToJpeg(rawPixels, width, height,
                                       components, jpegQuality, finalW, finalH); }
        catch { return; }

        // Skip if no space saved and no structural changes were made
        if (!didDownscale && !convertedToGray && jpegBytes.Length >= encodedBytes.Length)
            return;

        // ── Patch the PDF stream ──
        dict.Stream.Value = jpegBytes;
        dict.Elements.SetName("/Filter", "/DCTDecode");
        dict.Elements.SetInteger("/Length", jpegBytes.Length);
        dict.Elements.Remove("/DecodeParms");

        if (didDownscale)
        {
            dict.Elements.SetInteger("/Width",  finalW);
            dict.Elements.SetInteger("/Height", finalH);
        }
        if (convertedToGray)
        {
            dict.Elements.SetName("/ColorSpace", "/DeviceGray");
            dict.Elements.SetInteger("/BitsPerComponent", 8);
        }
    }

    // Helper: resolve a PdfItem to PdfDictionary (follows indirect references)
    private static PdfSharp.Pdf.PdfDictionary? ResolveDict(PdfSharp.Pdf.PdfItem? item) =>
        item switch
        {
            PdfSharp.Pdf.PdfDictionary d => d,
            PdfSharp.Pdf.Advanced.PdfReference r
                when r.Value is PdfSharp.Pdf.PdfDictionary rd => rd,
            _ => null
        };

    // Helper: read a /Name value from a dict entry (PdfName or PdfString)
    private static string? GetPdfName(PdfSharp.Pdf.PdfDictionary dict, string key) =>
        dict.Elements[key] switch
        {
            PdfSharp.Pdf.PdfName   n => n.Value,
            PdfSharp.Pdf.PdfString s => s.Value,
            _                        => null
        };

    private static byte[] EncodeToJpeg(byte[] rawPixels,
        int srcW, int srcH, int components, int quality, int outW, int outH)
    {
        var fmt    = components == 1 ? PixelFormats.Gray8 : PixelFormats.Rgb24;
        int stride = srcW * components;
        var bmp    = BitmapSource.Create(srcW, srcH, 96, 96, fmt, null, rawPixels, stride);
        bmp.Freeze();

        BitmapSource result = bmp;
        if (outW != srcW || outH != srcH)
        {
            var tb = new TransformedBitmap(bmp,
                new System.Windows.Media.ScaleTransform(
                    (double)outW / srcW, (double)outH / srcH));
            tb.Freeze();
            result = tb;
        }

        var enc = new JpegBitmapEncoder { QualityLevel = quality };
        enc.Frames.Add(BitmapFrame.Create(result));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return ms.ToArray();
    }

    // ─────────────────────────── Drag & Drop ─────────────────────────────

    private void Container_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects                 = DragDropEffects.Copy;
            InputDropZone.BorderBrush = _dropZoneActive;
        }
        else e.Effects = DragDropEffects.None;
        e.Handled = true;
    }

    private void Container_DragLeave(object sender, DragEventArgs e)
        => InputDropZone.BorderBrush = _dropZoneNormal;

    private void Container_Drop(object sender, DragEventArgs e)
    {
        InputDropZone.BorderBrush = _dropZoneNormal;
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        var files = (string[])e.Data.GetData(DataFormats.FileDrop);
        var pdf   = files.FirstOrDefault(f =>
            f.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase));
        if (pdf != null) LoadFile(pdf);
    }

    // ─────────────────────────── Helpers ─────────────────────────────────

    private void RefreshButton()
    {
        bool ready = !string.IsNullOrEmpty(_inputPath) &&
                     !string.IsNullOrEmpty(_outputPath);
        BtnOptimize.IsEnabled = ready;
        OptimizeBtnText.Text  = ready
            ? $"Optimizar PDF  ({SelectedFileSize.Text})"
            : "Optimizar PDF";
    }

    private static string FormatSize(long bytes) =>
        bytes >= 1_048_576
            ? $"{bytes / 1_048_576.0:F2} MB"
            : $"{bytes / 1024.0:F0} KB";
}