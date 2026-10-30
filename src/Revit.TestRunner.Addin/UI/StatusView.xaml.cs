using System.Windows;
using System.Windows.Controls;

namespace Revit.TestRunner.Addin.UI
{
    /// <summary>
    /// Status view. Forwards the visibility to the view model, polling only runs while visible.
    /// </summary>
    public partial class StatusView : UserControl
    {
        public StatusView()
        {
            InitializeComponent();
            IsVisibleChanged += OnIsVisibleChanged;
        }

        private void OnIsVisibleChanged( object sender, DependencyPropertyChangedEventArgs e )
        {
            if( DataContext is StatusViewModel viewModel ) viewModel.IsActive = (bool)e.NewValue;
        }
    }
}
