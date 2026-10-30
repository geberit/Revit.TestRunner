using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;

namespace Revit.TestRunner.App.View
{
    /// <summary>
    /// Interaction logic for OverviewView.xaml
    /// </summary>
    public partial class OverviewView : UserControl
    {
        private const double DetailMinHeight = 180;

        private OverviewViewModel mViewModel;
        private GridLength mTreeHeight = new GridLength( 3, GridUnitType.Star );
        private GridLength mDetailHeight = new GridLength( 2, GridUnitType.Star );

        public OverviewView()
        {
            InitializeComponent();
            DataContextChanged += OnDataContextChanged;
        }

        private void OnDataContextChanged( object sender, DependencyPropertyChangedEventArgs e )
        {
            if( mViewModel != null ) mViewModel.PropertyChanged -= OnViewModelPropertyChanged;

            mViewModel = DataContext as OverviewViewModel;

            if( mViewModel != null ) mViewModel.PropertyChanged += OnViewModelPropertyChanged;

            UpdateDetailLayout();
        }

        private void OnViewModelPropertyChanged( object sender, PropertyChangedEventArgs e )
        {
            if( string.IsNullOrEmpty( e.PropertyName ) || e.PropertyName == nameof( OverviewViewModel.IsNodeSelected ) ) {
                UpdateDetailLayout();
            }
        }

        /// <summary>
        /// The detail panel takes space only if a test is selected. The split chosen by the user is kept.
        /// </summary>
        private void UpdateDetailLayout()
        {
            bool showDetail = mViewModel?.IsNodeSelected == true;
            bool isShown = DetailRow.MinHeight > 0;

            if( showDetail == isShown ) return;

            if( showDetail ) {
                TreeRow.Height = mTreeHeight;
                SplitterRow.Height = new GridLength( 9 );
                DetailRow.Height = mDetailHeight;
                DetailRow.MinHeight = DetailMinHeight;
            }
            else {
                mTreeHeight = TreeRow.Height;
                mDetailHeight = DetailRow.Height;
                TreeRow.Height = new GridLength( 1, GridUnitType.Star );
                SplitterRow.Height = new GridLength( 0 );
                DetailRow.Height = new GridLength( 0 );
                DetailRow.MinHeight = 0;
            }
        }
    }
}
