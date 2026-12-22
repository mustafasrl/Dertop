using System.Threading;
using System.Windows;
using System.Windows.Media;

namespace Dertop
{
    public partial class App : Application
    {
        private Mutex _single;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            _single = new Mutex(true, @"Local\Dertop", out var first);
            if (!first) { Shutdown(); return; }

#if DEBUG
            if (System.Environment.GetEnvironmentVariable("DERTOP_TEST_LANG") is string lang) Core.Categories.Turkish = lang == "tr";
#endif
            Lang.Load();
            if (SystemParameters.HighContrast)
            {
                void Use(Color color, params string[] keys)
                {
                    foreach (var key in keys) Resources[key] = new SolidColorBrush(color);
                }
                Use(SystemColors.WindowColor, "Ground", "Surface");
                Use(SystemColors.WindowTextColor, "Ink", "InkHover", "InkPress", "Muted", "Edge", "Line");
                Use(SystemColors.HighlightColor, "Accent");
            }
            new MainWindow().Show();
        }
    }
}
