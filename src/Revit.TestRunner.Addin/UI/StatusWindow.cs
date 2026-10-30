using System.Runtime.Loader;
using System.Windows;
using System.Windows.Interop;

namespace Revit.TestRunner.Addin.UI
{
    /// <summary>
    /// Modeless Test Runner dialog owned by the Revit main window. Only one instance is shown.
    /// </summary>
    internal static class StatusWindow
    {
        private const string Title = "Test Runner";

        private static Window sWindow;

        internal static StatusViewModel ViewModel { get; set; }

        /// <summary>
        /// Show the dialog, or bring it to the front if already open.
        /// </summary>
        internal static void Show( IntPtr owner )
        {
            if( sWindow != null ) {
                if( sWindow.WindowState == WindowState.Minimized ) sWindow.WindowState = WindowState.Normal;
                sWindow.Activate();
                return;
            }

            if( ViewModel == null ) throw new InvalidOperationException( "The Test Runner dialog is not available, see the log file for details." );

            // XAML/BAML resources are resolved in the TestRunner ALC (isolated add-in context).
            using var scope = AssemblyLoadContext.EnterContextualReflection( typeof( StatusWindow ).Assembly );
            sWindow = new Window {
                Title = Title,
                Content = new StatusView { DataContext = ViewModel },
                Width = 520,
                Height = 760,
                MinWidth = 380,
                MinHeight = 300,
                ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };
            new WindowInteropHelper( sWindow ) { Owner = owner };
            sWindow.Closed += ( _, _ ) => sWindow = null;
            sWindow.Show();
        }

        /// <summary>
        /// Close the dialog, e.g. on shutdown.
        /// </summary>
        internal static void Close()
        {
            sWindow?.Close();
        }
    }
}
