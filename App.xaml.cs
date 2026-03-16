using System.Text;
using System.Windows;

namespace PDFtools;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // Needed by PDFsharp for some PDF encodings
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        base.OnStartup(e);
    }
}
