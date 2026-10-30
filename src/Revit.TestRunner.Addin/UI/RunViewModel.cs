using System.Collections.ObjectModel;
using System.Windows.Input;
using Revit.TestRunner.Addin.Server;
using Revit.TestRunner.Shared;
using Revit.TestRunner.Shared.Communication;
using Revit.TestRunner.Shared.Dto;

namespace Revit.TestRunner.Addin.UI
{
    /// <summary>
    /// A test run in the recent runs list.
    /// </summary>
    public sealed class RunViewModel : AbstractNotifyPropertyChanged
    {
        private readonly StatusViewModel mOwner;
        private RunInfo mInfo;
        private bool mIsExpanded;
        private bool mShowFailedOnly;

        internal RunViewModel( RunInfo info, StatusViewModel owner )
        {
            mInfo = info;
            mOwner = owner;

            OpenFolderCommand = new RelayCommand( () => mOwner.OpenFolder( this ) );
            RerunCommand = new RelayCommand( () => mOwner.Rerun( this, false ), () => mOwner.CanRerun( this, false ) );
            RerunFailedCommand = new RelayCommand( () => mOwner.Rerun( this, true ), () => mOwner.CanRerun( this, true ) );
            DeleteCommand = new RelayCommand( () => mOwner.Delete( this ), () => mOwner.CanDelete( this ) );
        }

        internal RunInfo Info => mInfo;

        public string Id => mInfo.Id;

        public TestState State => mInfo.State;

        public string StateText => mInfo.State switch {
            TestState.Unknown => "Pending",
            TestState.Running => "Running",
            _ when mInfo.IsCanceled => "Canceled",
            TestState.Failed when mInfo.Failed == 0 && HasError => "Error",
            _ => mInfo.State.ToString()
        };

        public bool IsCanceled => mInfo.IsCanceled;

        public bool IsFinished => mInfo.State != TestState.Running && mInfo.State != TestState.Unknown;

        public string StartedText => mInfo.StartTime?.ToLocalTime().ToString( "g" ) ?? "-";

        public string DurationText
        {
            get {
                if( mInfo.StartTime == null ) return "-";

                var end = mInfo.EndTime ?? ( mInfo.State == TestState.Running ? DateTime.UtcNow : (DateTime?)null );
                return end == null ? "-" : Format( end.Value.ToUniversalTime() - mInfo.StartTime.Value.ToUniversalTime() );
            }
        }

        public int Total => mInfo.Total;
        public int Passed => mInfo.Passed;
        public int Failed => mInfo.Failed;
        public int Skipped => mInfo.Skipped;
        public int NotRun => IsFinished ? mInfo.NotRun : 0;
        public bool HasPassed => mInfo.Passed > 0;
        public bool HasFailed => mInfo.Failed > 0;
        public bool HasSkipped => mInfo.Skipped > 0;
        public bool HasNotRun => NotRun > 0;

        /// <summary>
        /// Error of the run itself, e.g. a test assembly could not be loaded.
        /// </summary>
        public bool HasError => !string.IsNullOrEmpty( mInfo.Error );

        public string ErrorSummary
        {
            get {
                if( !HasError ) return string.Empty;
                var firstLine = mInfo.Error.Split( '\n' )[0].Trim();
                return firstLine.Length > 300 ? firstLine.Substring( 0, 300 ) + " …" : firstLine;
            }
        }

        public string Error => mInfo.Error;

        public string Client => string.IsNullOrEmpty( mInfo.ClientName )
            ? "-"
            : $"{mInfo.ClientName} {mInfo.ClientVersion}".Trim();

        public string ToolTip => $"{mInfo.Id}\n{mInfo.Directory}";

        /// <summary>
        /// True if the test cases are shown. They are created on first expand.
        /// </summary>
        public bool IsExpanded
        {
            get => mIsExpanded;
            set {
                if( mIsExpanded == value ) return;
                mIsExpanded = value;
                if( value ) UpdateTests();
                OnPropertyChanged();
            }
        }

        /// <summary>
        /// True to show only the failed tests.
        /// </summary>
        public bool ShowFailedOnly
        {
            get => mShowFailedOnly;
            set {
                if( mShowFailedOnly == value ) return;
                mShowFailedOnly = value;
                OnPropertyChanged();
                if( mIsExpanded ) UpdateTests();
            }
        }

        /// <summary>
        /// Tests grouped by test class. Groups and tests with failures first.
        /// </summary>
        public ObservableCollection<TestGroupViewModel> Groups { get; } = new();

        public bool HasTests => mInfo.Cases?.Length > 0;

        public ICommand OpenFolderCommand { get; }
        public ICommand RerunCommand { get; }
        public ICommand RerunFailedCommand { get; }
        public ICommand DeleteCommand { get; }

        internal void Update( RunInfo info )
        {
            if( ReferenceEquals( mInfo, info ) && info.State != TestState.Running ) return;

            bool changed = !ReferenceEquals( mInfo, info );
            mInfo = info;

            // keep IsExpanded and the group collection instance, the view binds to them
            OnPropertyChanged( nameof( State ) );
            OnPropertyChanged( nameof( StateText ) );
            OnPropertyChanged( nameof( IsCanceled ) );
            OnPropertyChanged( nameof( IsFinished ) );
            OnPropertyChanged( nameof( StartedText ) );
            OnPropertyChanged( nameof( DurationText ) );
            OnPropertyChanged( nameof( Total ) );
            OnPropertyChanged( nameof( Passed ) );
            OnPropertyChanged( nameof( Failed ) );
            OnPropertyChanged( nameof( Skipped ) );
            OnPropertyChanged( nameof( NotRun ) );
            OnPropertyChanged( nameof( HasPassed ) );
            OnPropertyChanged( nameof( HasFailed ) );
            OnPropertyChanged( nameof( HasSkipped ) );
            OnPropertyChanged( nameof( HasNotRun ) );
            OnPropertyChanged( nameof( HasError ) );
            OnPropertyChanged( nameof( ErrorSummary ) );
            OnPropertyChanged( nameof( Error ) );
            OnPropertyChanged( nameof( HasTests ) );
            OnPropertyChanged( nameof( Client ) );
            OnPropertyChanged( nameof( ToolTip ) );

            if( changed && mIsExpanded ) UpdateTests();
        }

        /// <summary>
        /// Synchronize the test groups, existing items are updated in place.
        /// </summary>
        private void UpdateTests()
        {
            if( !HasFailed && mShowFailedOnly ) {
                mShowFailedOnly = false;
                OnPropertyChanged( nameof( ShowFailedOnly ) );
            }

            var cases = mInfo.Cases ?? Array.Empty<TestCaseDto>();
            var finished = IsFinished;
            var existingTests = Groups.SelectMany( g => g.Tests ).Where( t => t.Id != null )
                .GroupBy( t => t.Id ).ToDictionary( g => g.Key, g => g.First() );
            var existingGroups = Groups.ToDictionary( g => g.TestClass, StringComparer.Ordinal );

            var tests = new List<TestCaseViewModel>( cases.Length );
            foreach( var testCase in cases ) {
                if( testCase.Id != null && existingTests.TryGetValue( testCase.Id, out var viewModel ) ) {
                    viewModel.Update( testCase, finished );
                }
                else {
                    viewModel = new TestCaseViewModel( testCase, finished );
                }

                tests.Add( viewModel );
            }

            var groups = tests
                .Where( t => !mShowFailedOnly || t.State == TestState.Failed )
                .GroupBy( t => t.TestClass, StringComparer.Ordinal )
                .Select( g => (TestClass: g.Key, Tests: g.OrderBy( Rank ).ThenBy( t => t.MethodName, StringComparer.OrdinalIgnoreCase ).ToList()) )
                .OrderBy( g => g.Tests.Min( Rank ) )
                .ThenBy( g => g.TestClass, StringComparer.OrdinalIgnoreCase )
                .Select( g => {
                    if( !existingGroups.TryGetValue( g.TestClass, out var group ) ) group = new TestGroupViewModel( g.TestClass );
                    group.SetTests( g.Tests );
                    return group;
                } )
                .ToList();

            if( !groups.SequenceEqual( Groups ) ) {
                Groups.Clear();
                foreach( var group in groups ) Groups.Add( group );
            }
        }

        /// <summary>
        /// Sort rank of a test, the interesting ones first.
        /// </summary>
        private static int Rank( TestCaseViewModel test ) => test.State switch {
            TestState.Failed => 0,
            TestState.Running => 1,
            _ when test.IsNotRun => 2,
            TestState.Unknown => 3,
            TestState.Passed => 4,
            _ => 5
        };

        internal static string Format( TimeSpan span )
        {
            if( span < TimeSpan.Zero ) span = TimeSpan.Zero;
            if( span.TotalHours >= 1 ) return $"{(int)span.TotalHours}h {span.Minutes:00}m";
            if( span.TotalMinutes >= 1 ) return $"{(int)span.TotalMinutes}m {span.Seconds:00}s";
            return $"{span.TotalSeconds:0.0}s";
        }
    }
}
