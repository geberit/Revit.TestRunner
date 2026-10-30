using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using Revit.TestRunner.App.View.TestTreeView;
using Revit.TestRunner.Shared;
using Revit.TestRunner.Shared.Communication;
using Revit.TestRunner.Shared.Dto;
using Revit.TestRunner.Shared.Model;
using Revit.TestRunner.Shared.NUnit;

namespace Revit.TestRunner.App.View
{
    /// <summary>
    /// ViewModel for the <see cref="OverviewView"/>.
    /// </summary>
    public class OverviewViewModel : AbstractNotifyPropertyChanged
    {
        #region Members, Constructor

        private const string ProgramName = "AppRunner";

        private readonly TestRunnerClient mClient;
        private HomeDto mHomeDto;
        private string mAssemblyPath;
        private string mProgramState;
        private bool mIsLoading;
        private bool mIsRunning;
        private bool mIsCanceling;
        private CancellationTokenSource mRunCancellation;
        private List<NodeViewModel> mRunCases;
        private bool mLastRunCanceled;
        private string mLastRunInfo;
        private bool mSummaryUpdatePending;
        private int mTotalCount;
        private int mSelectedCount;
        private int mPassedCount;
        private int mFailedCount;
        private int mSkippedCount;

        /// <summary>
        /// Constructor
        /// </summary>
        public OverviewViewModel()
        {
            mClient = new TestRunnerClient( ProgramName, ProgramVersion ) {
                Output = message => ProgramState = message
            };

            Tree = new TreeViewModel();
            Tree.PropertyChanged += OnTreePropertyChanged;
            Tree.ResultsChanged += ( s, e ) => ScheduleSummaryUpdate();

            InstalledRevitVersions = RevitHelper.GetInstalledRevitApplications();

            mClient.StartRunnerStatusWatcher( CheckHome, CancellationToken.None );

            Recent = Properties.Settings.Default.AssemblyPath?.Trim( ';' ).Split( ';' ) ?? Enumerable.Empty<string>();
            AssemblyPath = Recent.FirstOrDefault();
        }

        #endregion

        #region Properties

        /// <summary>
        /// Get all installed Revit applications on this host.
        /// </summary>
        public IEnumerable<string> InstalledRevitVersions { get; }

        /// <summary>
        /// Get the program version of Revit.TestRunner.
        /// </summary>
        public string ProgramVersion => Assembly.GetExecutingAssembly().GetName().Version?.ToString( 3 );

        /// <summary>
        /// Get the test assembly path.
        /// </summary>
        public string AssemblyPath
        {
            get => mAssemblyPath;
            set
            {
                if( mAssemblyPath != value ) {
                    mAssemblyPath = value;
                    OnPropertyChanged();

                    if( !string.IsNullOrEmpty( value ) ) {
                        _ = LoadAssembly( value );
                    }
                }
            }
        }

        /// <summary>
        /// Recent loaded assemblies. max count = 10.
        /// </summary>
        public IEnumerable<string> Recent
        {
            get => Properties.Settings.Default.AssemblyPath.Split( ';' );
            private set
            {
                var list = value != null ? value.Take( 10 ) : Enumerable.Empty<string>();
                Properties.Settings.Default.AssemblyPath = string.Join( ";", list );
                Properties.Settings.Default.Save();
                OnPropertyChanged();
            }
        }

        /// <summary>
        /// Get the Model Tree of the the assembly.
        /// </summary>
        public TreeViewModel Tree { get; }

        /// <summary>
        /// Get true if a node is selected
        /// </summary>
        public bool IsNodeSelected => Tree.SelectedNode != null;

        /// <summary>
        /// Get the program state of the application.
        /// </summary>
        public string ProgramState
        {
            get => mProgramState;
            set
            {
                if( mProgramState != value ) {
                    mProgramState = value;
                    OnPropertyChanged();
                }
            }
        }

        /// <summary>
        /// Get the revit version of the current Revit version, which runs Revit.TestRunner.
        /// </summary>
        public string RevitVersion => IsServerRunning ? $"Revit {mHomeDto.RevitVersion}" : "No Revit runner available";

        /// <summary>
        /// Get the state of the Revit.TestRunner service.
        /// </summary>
        public ServiceState ServiceState
        {
            get
            {
                if( !IsServerRunning ) return ServiceState.Offline;
                if( !mHomeDto.IsReady ) return ServiceState.Starting;
                if( mHomeDto.IsBusy ) return ServiceState.Busy;

                return ServiceState.Ready;
            }
        }

        /// <summary>
        /// Get the display text of the service state.
        /// </summary>
        public string ServiceStateText
        {
            get
            {
                switch( ServiceState ) {
                    case ServiceState.Starting: return "Starting";
                    case ServiceState.Ready: return "Ready";
                    case ServiceState.Busy: return "Running tests";
                    default: return "Offline";
                }
            }
        }

        /// <summary>
        /// Get true while a test run of this app is in progress.
        /// </summary>
        public bool IsRunning
        {
            get => mIsRunning;
            private set
            {
                if( mIsRunning == value ) return;
                mIsRunning = value;
                OnPropertyChanged();
                OnPropertyChanged( nameof( RunButtonText ) );
                CommandManager.InvalidateRequerySuggested();
                ScheduleSummaryUpdate();
            }
        }

        /// <summary>
        /// Get true if the cancellation of the running test run has been requested.
        /// </summary>
        public bool IsCanceling
        {
            get => mIsCanceling;
            private set
            {
                if( mIsCanceling == value ) return;
                mIsCanceling = value;
                OnPropertyChanged();
                CommandManager.InvalidateRequerySuggested();
                ScheduleSummaryUpdate();
            }
        }

        /// <summary>
        /// Get the number of test cases in the loaded assembly.
        /// </summary>
        public int TotalCount => mTotalCount;

        /// <summary>
        /// Get the number of checked test cases.
        /// </summary>
        public int SelectedCount => mSelectedCount;

        /// <summary>
        /// Get the number of passed test cases.
        /// </summary>
        public int PassedCount => mPassedCount;

        /// <summary>
        /// Get the number of failed test cases.
        /// </summary>
        public int FailedCount => mFailedCount;

        /// <summary>
        /// Get the number of ignored or explicit test cases.
        /// </summary>
        public int SkippedCount => mSkippedCount;

        /// <summary>
        /// Get true if any test has a result.
        /// </summary>
        public bool HasResults => mPassedCount + mFailedCount + mSkippedCount > 0;

        /// <summary>
        /// Get the overall result: None, Running, Passed, Failed or Canceled.
        /// </summary>
        public string ResultState { get; private set; } = "None";

        /// <summary>
        /// Get the headline of the overall result.
        /// </summary>
        public string ResultHeadline { get; private set; } = "No results yet";

        /// <summary>
        /// Get additional information to the overall result.
        /// </summary>
        public string ResultDetail { get; private set; }

        /// <summary>
        /// Get true if <see cref="ResultDetail"/> is available.
        /// </summary>
        public bool HasResultDetail => !string.IsNullOrEmpty( ResultDetail );

        /// <summary>
        /// Get the number of tests without result (of the current run while running).
        /// </summary>
        public int NotRunCount { get; private set; }

        /// <summary>
        /// Get the number of passed, failed and skipped tests of the current or last run.
        /// </summary>
        public int ResultPassedCount { get; private set; }
        public int ResultFailedCount { get; private set; }
        public int ResultSkippedCount { get; private set; }

        /// <summary>
        /// Get true if a current or last test run is available for the result banner.
        /// </summary>
        public bool HasRunResult { get; private set; }

        /// <summary>
        /// Get the relative widths of the result bar segments.
        /// </summary>
        public GridLength BarPassed { get; private set; } = new GridLength( 0, GridUnitType.Star );
        public GridLength BarFailed { get; private set; } = new GridLength( 0, GridUnitType.Star );
        public GridLength BarSkipped { get; private set; } = new GridLength( 0, GridUnitType.Star );
        public GridLength BarNotRun { get; private set; } = new GridLength( 1, GridUnitType.Star );

        /// <summary>
        /// Get the text of the run button.
        /// </summary>
        public string RunButtonText
        {
            get
            {
                if( IsRunning ) return "Running…";
                if( mSelectedCount == 0 ) return "Run";

                return mSelectedCount == 1 ? "Run 1 test" : $"Run {mSelectedCount} tests";
            }
        }

        /// <summary>
        /// Revit version used if Revit has to be started. Latest installed version.
        /// </summary>
        private string PreferredRevitVersion
        {
            get
            {
                var latest = InstalledRevitVersions?.LastOrDefault();
                return !string.IsNullOrEmpty( latest ) && latest.Length >= 4 ? latest.Substring( latest.Length - 4 ) : string.Empty;
            }
        }

        /// <summary>
        /// Get the log file path of the current running Revit.TestRunner service.
        /// </summary>
        public string LogFilePath => mHomeDto?.LogFilePath;

        /// <summary>
        /// Get true, if a Revit.TestRunner service is running.
        /// </summary>
        public bool IsServerRunning => mHomeDto != null;

        #endregion

        #region Commands

        private ICommand mCreateRequestCommand;
        private ICommand mLoadResultCommand;
        private ICommand mRefreshCommand;
        private ICommand mRunCommand;
        private ICommand mCancelCommand;
        private ICommand mOpenAssemblyCommand;
        private ICommand mOpenLogCommand;
        private ICommand mOpenWorkDirCommand;

        /// <summary>
        /// Create a request file from the selected cases.
        /// </summary>
        public ICommand CreateRequestCommand => mCreateRequestCommand ??= new DelegateWpfCommand( () => {
            var caseViewModels = GetSelectedCases().ToList();
            var testCases = caseViewModels.Select( vm => ModelHelper.ToTestCase( vm.Model ) );

            var request = new TestRequestDto {
                Timestamp = DateTime.Now,
                Cases = testCases.ToArray()
            };

            var dialog = new SaveFileDialog {
                Filter = "json files (*.json)|*.json"
            };

            if( dialog.ShowDialog() == true ) {
                JsonHelper.ToFile( dialog.FileName, request );
            }
        }, () => Tree.HasObjects );

        /// <summary>
        /// Load an existing test result
        /// </summary>
        public ICommand LoadResultCommand => mLoadResultCommand ??= new DelegateWpfCommand( () => {
            var dialog = new OpenFileDialog {
                Filter = "result files (*.json)|*.json"
            };

            if( dialog.ShowDialog() != true ) return;

            var loadedResult = JsonHelper.FromFile<TestRunStateDto>( dialog.FileName );
            ApplyLoadedResult( loadedResult );
            ScheduleSummaryUpdate();
        } );

        /// <summary>
        /// Reload the current assembly.
        /// </summary>
        public ICommand RefreshCommand => mRefreshCommand ??= new DelegateWpfCommand( () => {
            if( !string.IsNullOrEmpty( AssemblyPath ) ) {
                var path = AssemblyPath;
                AssemblyPath = string.Empty;
                AssemblyPath = path;
            }
        } );

        /// <summary>
        /// Run the selected tests.
        /// </summary>
        public ICommand RunCommand => mRunCommand ??= new AsyncCommand( async () => {
            ProgramState = "Test run started";
            IsCanceling = false;

            var caseViewModels = GetSelectedCases().ToList();
            mRunCases = caseViewModels;
            mLastRunCanceled = false;
            mLastRunInfo = null;
            IsRunning = true;
            var caseViewModelsById = caseViewModels.Where( vm => vm.Id != null ).GroupBy( vm => vm.Id ).ToDictionary( g => g.Key, g => g.First() );
            var testCases = caseViewModels.Select( vm => ModelHelper.ToTestCase( vm.Model ) );

            int callbackCount = 0;
            var duration = TimeSpan.Zero;
            bool isCanceled = false;
            using var cancellation = new CancellationTokenSource();
            mRunCancellation = cancellation;

            try {
                await mClient.StartTestRunAsync( testCases, PreferredRevitVersion, "", result => {
                    callbackCount++;
                    duration = result.Duration;
                    ProgramState = IsCanceling
                        ? "Canceling test run after the current test…"
                        : "Test run in progress" + string.Concat( Enumerable.Repeat( ".", callbackCount % 5 ) );

                    if( result.StateDto != null ) {
                        isCanceled |= result.StateDto.IsCanceled;
                        var completed = result.StateDto.Cases.Where( c => c.State != TestState.Unknown );

                        foreach( var resultCase in completed ) {
                            if( resultCase.Id != null && caseViewModelsById.TryGetValue( resultCase.Id, out var caseViewModel ) ) {
                                UpdateViewModelFromDto( caseViewModel, resultCase );
                            }
                        }
                    }

                    if( !string.IsNullOrEmpty( result.Message ) ) ProgramState = result.Message;
                }, cancellation.Token );

                isCanceled |= cancellation.IsCancellationRequested;
            }
            finally {
                mRunCancellation = null;
                mLastRunCanceled = isCanceled;
                mLastRunInfo = $"Last run {DateTime.Now:HH:mm:ss} · {caseViewModels.Count} tests · Duration {duration:hh\\:mm\\:ss\\.fff}";
                IsCanceling = false;
                IsRunning = false;
            }

            int passed = caseViewModels.Count( c => c.State == TestState.Passed );
            int failed = caseViewModels.Count( c => c.State == TestState.Failed );

            if( isCanceled ) {
                int notRun = caseViewModels.Count( c => c.State != TestState.Passed && c.State != TestState.Failed );
                ProgramState = $"Run canceled - {passed} passed, {failed} failed, {notRun} not run - Duration {duration:hh\\:mm\\:ss\\.fff}";
            }
            else {
                string successText = failed == 0 ? "Run finished successfully" : "Run ended with errors";
                ProgramState = $"{successText} - {passed} passed, {failed} failed - Duration {duration:hh\\:mm\\:ss\\.fff}";
            }

            Tree.AllCases.ToList().ForEach( n => n.IsChecked = false );
        }, () => Tree.HasObjects && SelectedCount > 0 && !IsRunning );

        /// <summary>
        /// Cancel the running test run. The add-in finishes the current test and skips the remaining.
        /// </summary>
        public ICommand CancelCommand => mCancelCommand ??= new DelegateWpfCommand( () => {
            IsCanceling = true;
            ProgramState = "Canceling test run after the current test…";

            // not yet accepted by the service (e.g. Revit is starting): stop waiting
            if( !mClient.CancelTestRun() ) mRunCancellation?.Cancel();
        }, () => IsRunning && !IsCanceling );

        /// <summary>
        /// Open a test assembly.
        /// </summary>
        public ICommand OpenAssemblyCommand => mOpenAssemblyCommand ??= new DelegateWpfCommand( () => {
            var dialog = new OpenFileDialog {
                Filter = "dll files (*.dll)|*.dll|explore files (*.xml)|*.xml"
            };

            if( dialog.ShowDialog() == true ) {
                if( dialog.FileName.EndsWith( ".xml" ) ) {
                    LoadExploreFile( dialog.FileName );
                }
                else if( dialog.FileName.EndsWith( ".dll" ) ) {
                    AssemblyPath = dialog.FileName;
                }
            }
        } );

        /// <summary>
        /// Open the logfile.
        /// </summary>
        public ICommand OpenLogCommand => mOpenLogCommand ??= new DelegateWpfCommand( () => {
            var startInfo = new ProcessStartInfo( LogFilePath ) {
                UseShellExecute = true
            };

            Process.Start( startInfo );
        } );

        /// <summary>
        /// Open work directory in explorer.
        /// </summary>
        public ICommand OpenWorkDirCommand => mOpenWorkDirCommand ??= new DelegateWpfCommand( () => {
            var startInfo = new ProcessStartInfo {
                Arguments = FileNames.WatchDirectory,
                FileName = "explorer.exe"
            };

            Process.Start( startInfo );
        } );

        #endregion

        #region Methods

        /// <summary>
        /// Callback method for the client. Get service status.
        /// </summary>
        private void CheckHome( HomeDto home )
        {
            mHomeDto = home;
            OnPropertyChanged( nameof( RevitVersion ) );
            OnPropertyChanged( nameof( ServiceState ) );
            OnPropertyChanged( nameof( ServiceStateText ) );
            OnPropertyChanged( nameof( LogFilePath ) );
            OnPropertyChanged( nameof( IsServerRunning ) );
        }

        /// <summary>
        /// Coalesce the many result notifications of a run into one summary update on the UI thread.
        /// </summary>
        private void ScheduleSummaryUpdate()
        {
            if( mSummaryUpdatePending ) return;

            var dispatcher = Application.Current?.Dispatcher;
            if( dispatcher == null ) {
                UpdateSummary();
                return;
            }

            mSummaryUpdatePending = true;
            dispatcher.BeginInvoke( new Action( () => {
                mSummaryUpdatePending = false;
                UpdateSummary();
            } ), System.Windows.Threading.DispatcherPriority.Background );
        }

        private void UpdateSummary()
        {
            int total = 0, selected = 0, passed = 0, failed = 0, skipped = 0;

            foreach( var node in Tree.AllCases ) {
                total++;
                if( node.IsChecked == true ) selected++;

                switch( node.State ) {
                    case TestState.Passed: passed++; break;
                    case TestState.Failed: failed++; break;
                    case TestState.Explicit:
                    case TestState.Ignore: skipped++; break;
                }
            }

            bool selectedChanged = selected != mSelectedCount;

            mTotalCount = total;
            mSelectedCount = selected;
            mPassedCount = passed;
            mFailedCount = failed;
            mSkippedCount = skipped;

            OnPropertyChanged( nameof( TotalCount ) );
            OnPropertyChanged( nameof( SelectedCount ) );
            OnPropertyChanged( nameof( PassedCount ) );
            OnPropertyChanged( nameof( FailedCount ) );
            OnPropertyChanged( nameof( SkippedCount ) );
            OnPropertyChanged( nameof( HasResults ) );
            OnPropertyChanged( nameof( RunButtonText ) );

            UpdateResultState();

            if( selectedChanged ) CommandManager.InvalidateRequerySuggested();
        }

        /// <summary>
        /// Compute the result banner. It shows only the current or last test run, not the whole tree.
        /// </summary>
        private void UpdateResultState()
        {
            var runCases = mRunCases;
            int total = 0, passed = 0, failed = 0, skipped = 0;

            if( runCases != null ) {
                total = runCases.Count;

                foreach( var node in runCases ) {
                    switch( node.State ) {
                        case TestState.Passed: passed++; break;
                        case TestState.Failed: failed++; break;
                        case TestState.Explicit:
                        case TestState.Ignore: skipped++; break;
                    }
                }
            }

            if( IsRunning && runCases != null ) {
                int done = passed + failed + skipped;

                ResultState = "Running";
                ResultHeadline = IsCanceling
                    ? $"Canceling… {done} of {total} tests done"
                    : $"Running {done} of {total} tests";
                ResultDetail = failed > 0 ? $"{failed} failed so far" : null;
            }
            else if( runCases == null || passed + failed + skipped == 0 ) {
                ResultState = "None";
                ResultHeadline = "No results yet";
                ResultDetail = mTotalCount > 0 ? "Select tests and press Run" : "Open a test assembly to start";
            }
            else {
                if( mLastRunCanceled ) {
                    ResultState = "Canceled";
                    ResultHeadline = "Test run canceled";
                }
                else if( failed > 0 ) {
                    ResultState = "Failed";
                    ResultHeadline = failed == 1 ? "1 test failed" : $"{failed} tests failed";
                }
                else {
                    ResultState = "Passed";
                    ResultHeadline = passed == total ? $"All {total} tests passed" : $"{passed} {( passed == 1 ? "test" : "tests" )} passed";
                }

                ResultDetail = mLastRunInfo;
            }

            HasRunResult = runCases != null && total > 0;

            NotRunCount = Math.Max( 0, total - passed - failed - skipped );
            ResultPassedCount = passed;
            ResultFailedCount = failed;
            ResultSkippedCount = skipped;
            BarPassed = new GridLength( passed, GridUnitType.Star );
            BarFailed = new GridLength( failed, GridUnitType.Star );
            BarSkipped = new GridLength( skipped, GridUnitType.Star );
            BarNotRun = new GridLength( NotRunCount, GridUnitType.Star );

            OnPropertyChanged( nameof( ResultState ) );
            OnPropertyChanged( nameof( HasRunResult ) );
            OnPropertyChanged( nameof( ResultHeadline ) );
            OnPropertyChanged( nameof( ResultDetail ) );
            OnPropertyChanged( nameof( HasResultDetail ) );
            OnPropertyChanged( nameof( NotRunCount ) );
            OnPropertyChanged( nameof( ResultPassedCount ) );
            OnPropertyChanged( nameof( ResultFailedCount ) );
            OnPropertyChanged( nameof( ResultSkippedCount ) );
            OnPropertyChanged( nameof( BarPassed ) );
            OnPropertyChanged( nameof( BarFailed ) );
            OnPropertyChanged( nameof( BarSkipped ) );
            OnPropertyChanged( nameof( BarNotRun ) );
        }

        /// <summary>
        /// Forward only the tree changes this view model depends on.
        /// </summary>
        private void OnTreePropertyChanged( object sender, System.ComponentModel.PropertyChangedEventArgs e )
        {
            if( string.IsNullOrEmpty( e.PropertyName ) || e.PropertyName == nameof( TreeViewModel.SelectedNode ) ) {
                OnPropertyChanged( nameof( IsNodeSelected ) );
            }

            if( string.IsNullOrEmpty( e.PropertyName ) ) {
                CommandManager.InvalidateRequerySuggested();
            }
        }

        /// <summary>
        /// Get selected test cases in a list.
        /// </summary>
        private IEnumerable<NodeViewModel> GetSelectedCases()
        {
            var checkedNodes = Tree.ObjectTree.Where( node => node.IsChecked == true ).ToList();
            checkedNodes.ForEach( n => n.Reset() );

            var viewModels = checkedNodes.SelectMany( node => node.Descendents ).ToList();
            checkedNodes.ForEach( n => viewModels.Add( n ) );

            var caseViewModels = viewModels.Where( vm => vm.Type == TestType.Case ).ToList().Distinct();

            return caseViewModels;
        }

        /// <summary>
        /// Start a explore request for the desired test assembly. 
        /// </summary>
        private async Task LoadAssembly( string path )
        {
            if( !mIsLoading ) {
                var recentList = Recent.ToList();
                if( recentList.Contains( path ) ) recentList.Remove( path );

                if( !string.IsNullOrEmpty( path ) && File.Exists( path ) ) {
                    ProgramState = "Explore file requested...";

                    mIsLoading = true;
                    mRunCases = null;
                    Tree.Clear();

                    var response = await mClient.ExploreAssemblyAsync( path, PreferredRevitVersion, "", CancellationToken.None );

                    if( response != null ) {
                        LoadExploreFile( response.ExploreFile );
                        recentList.Insert( 0, path );

                        if( !string.IsNullOrEmpty( response.Message ) ) {
                            MessageBox.Show( response.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error );
                        }
                    }
                    else {
                        ProgramState = !string.IsNullOrEmpty( mClient.LastError )
                            ? $"Could not load '{path}' - {mClient.LastError}"
                            : $"Could not load '{path}'";
                    }

                    mIsLoading = false;
                }

                Recent = recentList;
            }
        }

        /// <summary>
        /// Load a explore response file to show it in the view. 
        /// </summary>
        private void LoadExploreFile( string exploreFile )
        {
            AssemblyPath = string.Empty;

            if( File.Exists( exploreFile ) ) {
                var rootModel = ModelHelper.ToNodeTree( exploreFile );

                var root = ToNodeTree( rootModel );
                Tree.AddRootObject( root, true );
                Tree.SelectedNode = null;

                AssemblyPath = root.FullName;
                LoadLastTestResult( root.FullName );
                ProgramState = $"Test Assembly definition loaded '{AssemblyPath}'";
            }
            else {
                ProgramState = $"Explore file not found '{exploreFile}'";
            }
        }

        private void LoadLastTestResult( string aAssembly )
        {
            mLastRunCanceled = false;
            mLastRunInfo = null;
            mRunCases = null;

            if( string.IsNullOrEmpty( aAssembly ) ) return;

            var fileInfo = new FileInfo( aAssembly );

            var loadedResult = mClient.GetNewestTestResult( fileInfo.Name );
            if( loadedResult == null ) return;

            ApplyLoadedResult( loadedResult );
        }

        /// <summary>
        /// Show the results of a stored test run in the tree.
        /// </summary>
        private void ApplyLoadedResult( TestRunStateDto loadedResult )
        {
            if( loadedResult?.Cases == null ) return;

            mLastRunCanceled = loadedResult.IsCanceled;
            mLastRunInfo = null;
            if( loadedResult.StartTime != default ) {
                mLastRunInfo = $"Last run {loadedResult.StartTime:g}";
                if( loadedResult.EndTime > loadedResult.StartTime ) mLastRunInfo += $" · Duration {loadedResult.EndTime - loadedResult.StartTime:hh\\:mm\\:ss\\.fff}";
            }

            mLastRunInfo = mLastRunInfo == null ? $"{loadedResult.Cases.Length} tests" : $"{mLastRunInfo} · {loadedResult.Cases.Length} tests";

            var caseViewModels = Tree.AllCases.GroupBy( n => n.FullName ).ToDictionary( g => g.Key, g => g.First() );
            var runCases = new List<NodeViewModel>();

            foreach( var resultCase in loadedResult.Cases ) {
                if( !caseViewModels.TryGetValue( $"{resultCase.TestClass}.{resultCase.MethodName}", out var caseViewModel ) ) continue;

                runCases.Add( caseViewModel );
                if( resultCase.State != TestState.Unknown ) UpdateViewModelFromDto( caseViewModel, resultCase );
            }

            mRunCases = runCases;
            ScheduleSummaryUpdate();
        }

        private NodeViewModel ToNodeTree( NodeModel run )
        {
            var root = new NodeViewModel( run );

            foreach( var testSuite in run.Children ) {
                ToNode( root, testSuite );
            }

            return root;
        }

        private void ToNode( NodeViewModel parent, NodeModel testSuite )
        {
            var node = new NodeViewModel( testSuite );
            parent.Add( node );
            node.Parent = parent;

            foreach( var child in testSuite.Children ) {
                ToNode( node, child );
            }
        }

        private void UpdateViewModelFromDto( NodeViewModel aNodeViewModel, TestCaseDto aDto )
        {
            if( aNodeViewModel == null ) return;

            aNodeViewModel.State = aDto.State;
            aNodeViewModel.Message = aDto.Message;
            aNodeViewModel.StackTrace = aDto.StackTrace;
            aNodeViewModel.StartTime = aDto.StartTime;
            aNodeViewModel.EndTime = aDto.EndTime;
        }

        #endregion
    }
}