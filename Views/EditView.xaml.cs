using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Microsoft.Win32;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using PdfSharp.Drawing;

namespace PDFtools.Views;

// ── Model ─────────────────────────────────────────────────────────────────────
internal sealed class PlacedImage
{
    public string  FilePath  { get; set; } = string.Empty;
    public double  X         { get; set; }   // PDF points, origin bottom-left
    public double  Y         { get; set; }
    public double  Width     { get; set; }
    public double  Height    { get; set; }
    public double  Opacity   { get; set; } = 1.0;
    public int     PageIndex { get; set; }
    public Canvas? Container { get; set; }   // wrapper on OverlayCanvas
}

public partial class EditView : UserControl
{
    // ── Drag mode ─────────────────────────────────────────────────────────────
    private enum DragHandle { None, Move, NW, N, NE, E, SE, S, SW, W }

    private const double ThumbSz   = 9.0;
    private const double Half      = ThumbSz / 2;
    private const double MinSizePt = 12.0;

    // ── State ─────────────────────────────────────────────────────────────────
    private string _inputPath  = string.Empty;
    private string _outputPath = string.Empty;
    private int    _pageIndex  = 0;
    private int    _pageCount  = 0;
    private double _zoom       = 1.0;
    private const double ZoomStep = 0.25, ZoomMin = 0.25, ZoomMax = 4.0;
    private double _pageWidthPt = 0, _pageHeightPt = 0;
    private BitmapSource? _basePageBitmap;

    private readonly Dictionary<int, List<PlacedImage>> _placedImages = new();
    private bool _updatingProps;

    // ── Drag state ────────────────────────────────────────────────────────────
    private PlacedImage? _selectedImage;
    private DragHandle   _activeHandle = DragHandle.None;
    private Point        _dragStart;
    private double       _dragX0, _dragY0, _dragW0, _dragH0;

    // ─────────────────────────────────────────────────────────────────────────
    public EditView()
    {
        InitializeComponent();
        PropertiesPanel.Visibility = Visibility.Collapsed;
    }

    // ── Open / Load PDF ───────────────────────────────────────────────────────
    private void BtnOpenPdf_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title  = "Abrir PDF para editar",
            Filter = "Archivos PDF (*.pdf)|*.pdf"
        };
        if (dlg.ShowDialog() == true) LoadPdf(dlg.FileName);
    }

    private void DropZone_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop)
            ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void DropZone_DragLeave(object sender, DragEventArgs e) { }

    private void DropZone_Drop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        var files = (string[])e.Data.GetData(DataFormats.FileDrop);
        var pdf   = files.FirstOrDefault(f =>
            f.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase));
        if (pdf != null) LoadPdf(pdf);
    }

    private void LoadPdf(string path)
    {
        try
        {
            using var doc = PdfReader.Open(path, PdfDocumentOpenMode.Import);
            _pageCount    = doc.PageCount;
            if (_pageCount == 0) return;
            _pageWidthPt  = doc.Pages[0].Width.Point;
            _pageHeightPt = doc.Pages[0].Height.Point;
        }
        catch (Exception ex)
        {
            MessageBox.Show("No se pudo abrir el PDF:\n\n" + ex.Message,
                "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        _inputPath     = path;
        _outputPath    = string.Empty;
        _pageIndex     = 0;
        _zoom          = 1.0;
        _placedImages.Clear();
        _selectedImage = null;
        _activeHandle  = DragHandle.None;

        TxtOutputPath.Text       = "Selecciona un archivo de salida...";
        TxtOutputPath.Foreground = new SolidColorBrush(Color.FromRgb(0x88, 0x99, 0xAA));

        EmptyState.Visibility      = Visibility.Collapsed;
        PageScroll.Visibility      = Visibility.Visible;
        BtnAddImage.IsEnabled      = true;
        PageNavPanel.IsEnabled     = true;
        ZoomPanel.IsEnabled        = true;
        OutputBar.IsEnabled        = true;
        PropertiesPanel.Visibility = Visibility.Collapsed;
        UpdatePropColumnWidth(0);

        RefreshPageView();
        RefreshSaveButton();
    }

    // ── Page rendering ────────────────────────────────────────────────────────
    private void RefreshPageView()
    {
        if (_pageCount == 0) return;
        try
        {
            using var doc = PdfReader.Open(_inputPath, PdfDocumentOpenMode.Import);
            _pageWidthPt  = doc.Pages[_pageIndex].Width.Point;
            _pageHeightPt = doc.Pages[_pageIndex].Height.Point;
        }
        catch { return; }

        int iW = Math.Max(1, (int)(_pageWidthPt  / 72.0 * 96.0));
        int iH = Math.Max(1, (int)(_pageHeightPt / 72.0 * 96.0));
        var pixels = new byte[iW * iH * 4];
        for (int i = 0; i < pixels.Length; i++) pixels[i] = 0xFF;
        _basePageBitmap = BitmapSource.Create(iW, iH, 96, 96,
            PixelFormats.Bgra32, null, pixels, iW * 4);
        _basePageBitmap.Freeze();

        ApplyZoom();
        RebuildOverlay();

        TxtPageInfo.Text      = "Pag. " + (_pageIndex + 1) + " / " + _pageCount;
        BtnPrevPage.IsEnabled = _pageIndex > 0;
        BtnNextPage.IsEnabled = _pageIndex < _pageCount - 1;
        TxtZoom.Text          = ((int)(_zoom * 100)) + " %";
    }

    private void ApplyZoom()
    {
        if (_basePageBitmap == null) return;
        double w = _basePageBitmap.PixelWidth  * _zoom;
        double h = _basePageBitmap.PixelHeight * _zoom;

        var scaled = new TransformedBitmap(_basePageBitmap,
            new ScaleTransform(_zoom, _zoom));
        scaled.Freeze();

        PageImage.Source      = scaled;
        PageImage.Width       = w;
        PageImage.Height      = h;
        OverlayCanvas.Width   = w;
        OverlayCanvas.Height  = h;
        PageShadow.Width      = w;
        PageShadow.Height     = h;
    }

    // ── Overlay ───────────────────────────────────────────────────────────────
    private void RebuildOverlay()
    {
        OverlayCanvas.Children.Clear();
        if (!_placedImages.TryGetValue(_pageIndex, out var list)) return;

        double s = Sc();
        foreach (var pi in list)
            OverlayCanvas.Children.Add(BuildContainer(pi, s));

        if (_selectedImage?.PageIndex == _pageIndex)
            SetSelected(_selectedImage, true);
    }

    // ── Container builder (image + outline + 8 handles) ───────────────────────
    private Canvas BuildContainer(PlacedImage pi, double s)
    {
        double cw = pi.Width  * s;
        double ch = pi.Height * s;

        var container = new Canvas
        {
            Width        = cw + ThumbSz,
            Height       = ch + ThumbSz,
            ClipToBounds = false,
            Background   = Brushes.Transparent,
            Tag          = pi,
            Cursor       = Cursors.SizeAll
        };
        Canvas.SetLeft(container, pi.X * s - Half);
        Canvas.SetTop (container, (_pageHeightPt - pi.Y - pi.Height) * s - Half);

        // Image
        var img = new System.Windows.Controls.Image
        {
            Source  = LoadBitmap(pi.FilePath),
            Width   = cw,
            Height  = ch,
            Stretch = Stretch.Fill,
            Opacity = pi.Opacity
        };
        Canvas.SetLeft(img, Half);
        Canvas.SetTop (img, Half);
        container.Children.Add(img);           // index 0

        // Selection outline
        var outline = new Border
        {
            Width            = cw,
            Height           = ch,
            BorderBrush      = new SolidColorBrush(Color.FromRgb(0x00, 0x78, 0xD7)),
            BorderThickness  = new Thickness(2),
            Background       = Brushes.Transparent,
            IsHitTestVisible = false,
            Visibility       = Visibility.Collapsed
        };
        Canvas.SetLeft(outline, Half);
        Canvas.SetTop (outline, Half);
        container.Children.Add(outline);       // index 1

        // 8 resize thumbs
        foreach (DragHandle h in Enum.GetValues<DragHandle>())
        {
            if (h is DragHandle.None or DragHandle.Move) continue;
            var (tx, ty) = ThumbPos(h, cw, ch);
            var thumb = new Rectangle
            {
                Width           = ThumbSz,
                Height          = ThumbSz,
                Fill            = Brushes.White,
                Stroke          = new SolidColorBrush(Color.FromRgb(0x00, 0x78, 0xD7)),
                StrokeThickness = 1.5,
                Visibility      = Visibility.Collapsed,
                Tag             = h,
                Cursor          = ThumbCursor(h)
            };
            Canvas.SetLeft(thumb, tx);
            Canvas.SetTop (thumb, ty);
            container.Children.Add(thumb);
        }

        container.MouseDown += Container_MouseDown;
        pi.Container = container;
        return container;
    }

    private static (double x, double y) ThumbPos(DragHandle h, double cw, double ch) => h switch
    {
        DragHandle.NW => (0,    0),
        DragHandle.N  => (cw/2, 0),
        DragHandle.NE => (cw,   0),
        DragHandle.E  => (cw,   ch/2),
        DragHandle.SE => (cw,   ch),
        DragHandle.S  => (cw/2, ch),
        DragHandle.SW => (0,    ch),
        DragHandle.W  => (0,    ch/2),
        _              => (cw/2, ch/2)
    };

    private static Cursor ThumbCursor(DragHandle h) => h switch
    {
        DragHandle.NW or DragHandle.SE => Cursors.SizeNWSE,
        DragHandle.NE or DragHandle.SW => Cursors.SizeNESW,
        DragHandle.N  or DragHandle.S  => Cursors.SizeNS,
        DragHandle.E  or DragHandle.W  => Cursors.SizeWE,
        _                               => Cursors.Arrow
    };

    private void UpdateContainerGeometry(PlacedImage pi)
    {
        if (pi.Container == null) return;
        double s  = Sc();
        double cw = pi.Width  * s;
        double ch = pi.Height * s;

        Canvas.SetLeft(pi.Container, pi.X * s - Half);
        Canvas.SetTop (pi.Container, (_pageHeightPt - pi.Y - pi.Height) * s - Half);
        pi.Container.Width  = cw + ThumbSz;
        pi.Container.Height = ch + ThumbSz;

        foreach (UIElement child in pi.Container.Children)
        {
            switch (child)
            {
                case System.Windows.Controls.Image img:
                    img.Width  = cw;
                    img.Height = ch;
                    break;
                case Border b:
                    b.Width  = cw;
                    b.Height = ch;
                    break;
                case Rectangle r when r.Tag is DragHandle h:
                    var (tx, ty) = ThumbPos(h, cw, ch);
                    Canvas.SetLeft(r, tx);
                    Canvas.SetTop (r, ty);
                    break;
            }
        }
    }

    // ── Selection ─────────────────────────────────────────────────────────────
    private void SelectImage(PlacedImage? pi)
    {
        if (_selectedImage != null) SetSelected(_selectedImage, false);
        _selectedImage = pi;

        if (pi == null)
        {
            _activeHandle = DragHandle.None;
            PropertiesPanel.Visibility = Visibility.Collapsed;
            UpdatePropColumnWidth(0);
            return;
        }

        SetSelected(pi, true);
        PropertiesPanel.Visibility = Visibility.Visible;
        UpdatePropColumnWidth(220);
        RefreshPropertiesPanel(pi);
    }

    private static void SetSelected(PlacedImage pi, bool on)
    {
        if (pi.Container == null) return;
        foreach (UIElement child in pi.Container.Children)
        {
            if (child is Border b)
                b.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            else if (child is Rectangle r && r.Tag is DragHandle)
                r.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void UpdatePropColumnWidth(double w)
        => PropColumnDef.Width = new GridLength(w);

    // ── Mouse: start drag / resize ────────────────────────────────────────────
    private void Container_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        if (sender is not Canvas c || c.Tag is not PlacedImage pi) return;

        SelectImage(pi);

        _activeHandle = e.OriginalSource is Rectangle r && r.Tag is DragHandle h
            ? h : DragHandle.Move;

        _dragStart = e.GetPosition(OverlayCanvas);
        _dragX0    = pi.X;
        _dragY0    = pi.Y;
        _dragW0    = pi.Width;
        _dragH0    = pi.Height;

        OverlayCanvas.CaptureMouse();
        e.Handled = true;
    }

    // ── Mouse: apply drag / resize ────────────────────────────────────────────
    private void OverlayCanvas_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource == OverlayCanvas) SelectImage(null);
    }

    private void OverlayCanvas_MouseMove(object sender, MouseEventArgs e)
    {
        if (_selectedImage == null || _activeHandle == DragHandle.None) return;
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            _activeHandle = DragHandle.None;
            OverlayCanvas.ReleaseMouseCapture();
            return;
        }

        var    p    = e.GetPosition(OverlayCanvas);
        double s    = Sc();
        double dxPt = (p.X - _dragStart.X) / s;
        double dyPt = (p.Y - _dragStart.Y) / s;  // +Y = canvas down = PDF Y decreases

        double nx = _dragX0, ny = _dragY0, nw = _dragW0, nh = _dragH0;

        switch (_activeHandle)
        {
            case DragHandle.Move:
                nx = _dragX0 + dxPt;
                ny = _dragY0 - dyPt;
                break;
            case DragHandle.N:
                nh = _dragH0 - dyPt;
                break;
            case DragHandle.NW:
                nx = _dragX0 + dxPt; nw = _dragW0 - dxPt;
                nh = _dragH0 - dyPt;
                break;
            case DragHandle.NE:
                nw = _dragW0 + dxPt;
                nh = _dragH0 - dyPt;
                break;
            case DragHandle.E:
                nw = _dragW0 + dxPt;
                break;
            case DragHandle.W:
                nx = _dragX0 + dxPt; nw = _dragW0 - dxPt;
                break;
            case DragHandle.S:
                ny = _dragY0 - dyPt; nh = _dragH0 + dyPt;
                break;
            case DragHandle.SE:
                nw = _dragW0 + dxPt;
                ny = _dragY0 - dyPt; nh = _dragH0 + dyPt;
                break;
            case DragHandle.SW:
                nx = _dragX0 + dxPt; nw = _dragW0 - dxPt;
                ny = _dragY0 - dyPt; nh = _dragH0 + dyPt;
                break;
        }

        // Enforce minimum size, keeping the opposite (fixed) edge
        if (nw < MinSizePt)
        {
            nw = MinSizePt;
            if (_activeHandle is DragHandle.W or DragHandle.NW or DragHandle.SW)
                nx = _dragX0 + _dragW0 - MinSizePt;
        }
        if (nh < MinSizePt)
        {
            nh = MinSizePt;
            if (_activeHandle is DragHandle.S or DragHandle.SE or DragHandle.SW)
                ny = _dragY0 + _dragH0 - MinSizePt;
        }

        // Clamp within page bounds
        nx = Math.Clamp(nx, 0, _pageWidthPt  - nw);
        ny = Math.Clamp(ny, 0, _pageHeightPt - nh);

        _selectedImage.X      = nx;
        _selectedImage.Y      = ny;
        _selectedImage.Width  = nw;
        _selectedImage.Height = nh;

        UpdateContainerGeometry(_selectedImage);
        RefreshPropertiesPanel(_selectedImage);
    }

    private void OverlayCanvas_MouseUp(object sender, MouseButtonEventArgs e)
    {
        _activeHandle = DragHandle.None;
        OverlayCanvas.ReleaseMouseCapture();
    }

    // ── Add image ─────────────────────────────────────────────────────────────
    private void BtnAddImage_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title  = "Seleccionar imagen",
            Filter = "Imagenes (*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tiff)|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tiff"
        };
        if (dlg.ShowDialog() != true) return;
        try
        {
            var    bmp    = LoadBitmap(dlg.FileName);
            double aspect = (double)bmp.PixelWidth / bmp.PixelHeight;
            double dw     = Math.Min(_pageWidthPt * 0.5, bmp.PixelWidth * 72.0 / 96.0);
            double dh     = dw / aspect;

            var pi = new PlacedImage
            {
                FilePath  = dlg.FileName,
                X         = (_pageWidthPt  - dw) / 2,
                Y         = (_pageHeightPt - dh) / 2,
                Width     = dw,
                Height    = dh,
                PageIndex = _pageIndex
            };

            if (!_placedImages.ContainsKey(_pageIndex))
                _placedImages[_pageIndex] = new List<PlacedImage>();
            _placedImages[_pageIndex].Add(pi);

            var c = BuildContainer(pi, Sc());
            OverlayCanvas.Children.Add(c);

            SelectImage(pi);
            RefreshSaveButton();
        }
        catch (Exception ex)
        {
            MessageBox.Show("No se pudo cargar la imagen:\n\n" + ex.Message,
                "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    // ── Properties panel ──────────────────────────────────────────────────────
    private void RefreshPropertiesPanel(PlacedImage pi)
    {
        _updatingProps    = true;
        TxtImgWidth.Text  = ((int)Math.Round(pi.Width)).ToString();
        TxtImgHeight.Text = ((int)Math.Round(pi.Height)).ToString();
        TxtImgX.Text      = ((int)Math.Round(pi.X)).ToString();
        TxtImgY.Text      = ((int)Math.Round(pi.Y)).ToString();
        SliderOpacity.Value = pi.Opacity * 100;
        TxtOpacityVal.Text  = ((int)(pi.Opacity * 100)) + " %";
        _updatingProps    = false;
    }

    private void ImgSize_Changed(object sender, TextChangedEventArgs e)
    {
        if (_updatingProps || _selectedImage == null) return;
        if (int.TryParse(TxtImgWidth.Text,  out int w) && w >= 1) _selectedImage.Width  = w;
        if (int.TryParse(TxtImgHeight.Text, out int h) && h >= 1) _selectedImage.Height = h;
        UpdateContainerGeometry(_selectedImage);
    }

    private void ImgPos_Changed(object sender, TextChangedEventArgs e)
    {
        if (_updatingProps || _selectedImage == null) return;
        if (int.TryParse(TxtImgX.Text, out int x)) _selectedImage.X = x;
        if (int.TryParse(TxtImgY.Text, out int y)) _selectedImage.Y = y;
        UpdateContainerGeometry(_selectedImage);
    }

    private void SliderOpacity_Changed(object sender,
        System.Windows.RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updatingProps || _selectedImage == null) return;
        _selectedImage.Opacity = SliderOpacity.Value / 100.0;
        TxtOpacityVal.Text     = ((int)SliderOpacity.Value) + " %";
        if (_selectedImage.Container?.Children[0] is System.Windows.Controls.Image img)
            img.Opacity = _selectedImage.Opacity;
    }

    private void BtnDeleteImage_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedImage == null) return;
        if (_placedImages.TryGetValue(_pageIndex, out var list))
            list.Remove(_selectedImage);
        if (_selectedImage.Container != null)
            OverlayCanvas.Children.Remove(_selectedImage.Container);
        SelectImage(null);
        RefreshSaveButton();
    }

    // ── Page navigation ───────────────────────────────────────────────────────
    private void BtnPrevPage_Click(object sender, RoutedEventArgs e)
    {
        if (_pageIndex <= 0) return;
        _pageIndex--;
        SelectImage(null);
        RefreshPageView();
    }

    private void BtnNextPage_Click(object sender, RoutedEventArgs e)
    {
        if (_pageIndex >= _pageCount - 1) return;
        _pageIndex++;
        SelectImage(null);
        RefreshPageView();
    }

    // ── Zoom ──────────────────────────────────────────────────────────────────
    private void BtnZoomIn_Click(object sender, RoutedEventArgs e)
    {
        _zoom = Math.Min(ZoomMax, Math.Round(_zoom + ZoomStep, 2));
        ApplyZoom(); RebuildOverlay();
        TxtZoom.Text = ((int)(_zoom * 100)) + " %";
    }

    private void BtnZoomOut_Click(object sender, RoutedEventArgs e)
    {
        _zoom = Math.Max(ZoomMin, Math.Round(_zoom - ZoomStep, 2));
        ApplyZoom(); RebuildOverlay();
        TxtZoom.Text = ((int)(_zoom * 100)) + " %";
    }

    // ── Output / Save ─────────────────────────────────────────────────────────
    private void BtnPickOutput_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Title            = "Guardar PDF editado",
            Filter           = "Archivos PDF (*.pdf)|*.pdf",
            FileName         = System.IO.Path.GetFileNameWithoutExtension(_inputPath) + "_editado.pdf",
            InitialDirectory = System.IO.Path.GetDirectoryName(_inputPath) ?? string.Empty
        };
        if (dlg.ShowDialog() != true) return;
        _outputPath              = dlg.FileName;
        TxtOutputPath.Text       = _outputPath;
        TxtOutputPath.Foreground = new SolidColorBrush(Color.FromRgb(0x1B, 0x2A, 0x3B));
        RefreshSaveButton();
    }

    private void RefreshSaveButton()
    {
        BtnSave.IsEnabled = !string.IsNullOrEmpty(_inputPath)  &&
                            !string.IsNullOrEmpty(_outputPath) &&
                            _placedImages.Values.Any(l => l.Count > 0);
    }

    private async void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_inputPath) || string.IsNullOrEmpty(_outputPath)) return;
        BtnSave.IsEnabled = false;
        var saveTxt = (BtnSave.Content as StackPanel)
            ?.Children.OfType<TextBlock>().LastOrDefault();
        if (saveTxt != null) saveTxt.Text = "  Guardando...";

        var snap = SnapshotImages();
        try
        {
            await Task.Run(() => WritePdf(_inputPath, _outputPath, snap));
            MessageBox.Show("PDF guardado:\n" + _outputPath,
                "Guardado", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show("Error al guardar el PDF:\n\n" + ex.Message,
                "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            if (saveTxt != null) saveTxt.Text = "  Guardar PDF";
            RefreshSaveButton();
        }
    }

    private Dictionary<int, List<PlacedImage>> SnapshotImages()
    {
        var snap = new Dictionary<int, List<PlacedImage>>();
        foreach (var kv in _placedImages)
            snap[kv.Key] = kv.Value.Select(p => new PlacedImage
            {
                FilePath  = p.FilePath, X = p.X,      Y = p.Y,
                Width     = p.Width,    Height = p.Height,
                Opacity   = p.Opacity,  PageIndex = p.PageIndex
            }).ToList();
        return snap;
    }

    private static void WritePdf(string src, string dst,
        Dictionary<int, List<PlacedImage>> allImages)
    {
        using var source = PdfReader.Open(src, PdfDocumentOpenMode.Import);
        using var output = new PdfDocument();
        for (int pi = 0; pi < source.PageCount; pi++)
        {
            var page = output.AddPage(source.Pages[pi]);
            if (!allImages.TryGetValue(pi, out var list) || list.Count == 0) continue;
            using var gfx = XGraphics.FromPdfPage(page);
            foreach (var img in list)
            {
                if (!File.Exists(img.FilePath)) continue;
                try
                {
                    using var xImg = XImage.FromFile(img.FilePath);
                    gfx.DrawImage(xImg,
                        img.X,
                        page.Height.Point - img.Y - img.Height,
                        img.Width, img.Height);
                }
                catch { }
            }
        }
        output.Save(dst);
    }

    // ── Helpers ───────────────────────────────────────────────────────────────
    private double Sc() => _zoom * 96.0 / 72.0;

    private static BitmapSource LoadBitmap(string path)
    {
        var frame = BitmapFrame.Create(
            new Uri(path, UriKind.Absolute),
            BitmapCreateOptions.IgnoreColorProfile,
            BitmapCacheOption.OnLoad);
        frame.Freeze();
        double angle = 0;
        try
        {
            if (frame.Metadata is BitmapMetadata m &&
                m.GetQuery("/app1/ifd/{ushort=274}") is ushort o)
                angle = o switch { 3 => 180, 6 => 90, 8 => 270, _ => 0 };
        }
        catch { }
        if (angle == 0) return frame;
        var tb = new TransformedBitmap(frame, new RotateTransform(angle));
        tb.Freeze();
        return tb;
    }
}