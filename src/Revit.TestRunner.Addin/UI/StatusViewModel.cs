using System.Collections.ObjectModel;
using System.Windows.Input;
using System.Windows.Threading;
using Revit.TestRunner.Addin.Server;
using Revit.TestRunner.Shared;
using Revit.TestRunner.Shared.Communication;
using Revit.TestRunner.Shared.Communication.Client;
using Revit.TestRunner.Shared.Dto;

namespace Revit.TestRunner.Addin.UI
{
    /// <summary>
    /// State of the add-in service shown in the status dialog.
    /// </summary>
    public enum ServiceState
    {
        Offline,
        Starting,
        Ready,
        Busy
    }

    /// <summary>
    /// ViewModel of the status dialog. Polls the service status and the recent runs while active.
    /// </summary>
    public sealed class StatusViewModel : AbstractNotifyPropertyChanged
    {
        private const int MaxRuns = 20;
        private const int RunsRefreshTicks = 5;
        private const string ClientName = "Revit.TestRunner Dialog";
        private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds( 1 );

        private readonly ITestRunnerService mService;
        private readonly RunHistoryReader mRunHistoryReader;
        private readonly IDialogService mDialogs;
        private readonly Dispatcher mDispatcher;
        private DispatcherTimer mTimer;
        private int mTick;
        private bool mRunsLoading;
        private bool mRunsReloadRequested;
        private bool mIsActive;
        private bool mRerunPending;
        private string mExpandRunId;
        private string mCancelRequestedRunId;
        private HomeDto mStatus;
        private string mMessage;

        internal StatusViewModel( ITestRunnerService service, RunHistoryReader runHistoryReader, IDialogService dialogs )
        {
            mService = service;
            mRunHistoryReader = runHistoryReader;
            mDialogs = dialogs;
            mDispatcher = Dispatcher.CurrentDispatcher;

            StartAppCommand = new RelayCommand( () => ReportError( ShellService.Open( ShellService.StandaloneAppPath ) ), () => ShellService.StandaloneAppPath != null );
            OpenLogCommand = new RelayCommand( () => ReportError( ShellService.Open( mStatus?.LogFilePath ?? Log.LogFilePath ) ) );
            OpenWatchDirectoryCommand = new RelayCommand( () => ReportError( ShellService.Open( FileNames.WatchDirectory ) ) );
            RefreshCommand = new RelayCommand( () => Refresh( true ) );
            DeleteAllCommand = new RelayCommand( DeleteAll, () => Runs.Any( CanDelete ) );
            DismissMessageCommand = new RelayCommand( () => Message = null );
            CancelRunCommand = new RelayCommand( CancelRun, () => State == ServiceState.Busy && !IsCancelRequested );
        }

        #region Properties

        /// <summary>
        /// True while the pane is visible. Polling only runs while active.
        /// </summary>
        public bool IsActive
        {
            get => mIsActive;
            set {
                if( mIsActive == value ) return;
                mIsActive = value;

                if( value ) {
                    mTimer ??= CreateTimer();
                    mTimer.Start();
                    Refresh( true );
                }
                else {
                    mTimer?.Stop();
                }
            }
        }

        public ServiceState State
        {
            get {
                if( mStatus == null ) return ServiceState.Offline;
                if( !mStatus.IsReady ) return ServiceState.Starting;
                return mStatus.IsBusy ? ServiceState.Busy : ServiceState.Ready;
            }
        }

        public string StateText => State switch {
            ServiceState.Offline => "Offline",
            ServiceState.Starting => "Starting",
            ServiceState.Busy => "Running tests",
            _ => "Ready"
        };

        public string StateDescription => State switch {
            ServiceState.Offline => "The service is not running. See the log file for details.",
            ServiceState.Starting => "Waiting for Revit to become idle.",
            ServiceState.Busy => IsCancelRequested
                ? $"Canceling test run '{mStatus?.CurrentRunId}' after the current test…"
                : $"Test run '{mStatus?.CurrentRunId}' in progress.",
            _ => "Waiting for test requests."
        };

        /// <summary>
        /// True if the cancellation of the current run has been requested.
        /// </summary>
        public bool IsCancelRequested => mCancelRequestedRunId != null && IsCurrentRun( mCancelRequestedRunId );

        public bool IsBusy => State == ServiceState.Busy;

        public string AddinVersion => mStatus?.AddinVersion ?? "-";
        public string ProtocolVersion => mStatus?.ProtocolVersion.ToString() ?? "-";
        public string RevitVersion => mStatus?.RevitVersion ?? "-";
        public string ProcessId => mStatus?.ProcessId.ToString() ?? "-";
        public string StartedAt => mStatus == null ? "-" : mStatus.StartedAt.ToString( "g" );
        public string Uptime => mStatus == null ? "-" : RunViewModel.Format( DateTime.Now - mStatus.StartedAt );
        public string WatchDirectory => FileNames.WatchDirectory;

        /// <summary>
        /// Recent runs, newest first.
        /// </summary>
        public ObservableCollection<RunViewModel> Runs { get; } = new();

        public bool HasRuns => Runs.Count > 0;

        /// <summary>
        /// Error message of the last action, null if none.
        /// </summary>
        public string Message
        {
            get => mMessage;
            private set {
                if( mMessage == value ) return;
                mMessage = value;
                OnPropertyChanged();
                OnPropertyChanged( nameof( HasMessage ) );
            }
        }

        public bool HasMessage => !string.IsNullOrEmpty( mMessage );

        public ICommand StartAppCommand { get; }
        public ICommand OpenLogCommand { get; }
        public ICommand OpenWatchDirectoryCommand { get; }
        public ICommand RefreshCommand { get; }
        public ICommand DeleteAllCommand { get; }
        public ICommand DismissMessageCommand { get; }
        public ICommand CancelRunCommand { get; }

        #endregion

        #region Run actions

        private void CancelRun()
        {
            var runId = mStatus?.CurrentRunId;
            if( runId == null ) return;

            if( mService.CancelCurrentRun() ) {
                mCancelRequestedRunId = runId;
                Message = null;
            }
            else {
                ReportError( "The test run could not be canceled." );
            }

            Refresh( true );
            CommandManager.InvalidateRequerySuggested();
        }

        internal void OpenFolder( RunViewModel run )
        {
            ReportError( ShellService.Open( run.Info.Directory ) );
        }

        internal bool CanRerun( RunViewModel run, bool failedOnly )
        {
            return !mRerunPending
                   && State == ServiceState.Ready
                   && run.Info.RequestCases.Length > 0
                   && ( !failedOnly || run.HasFailed );
        }

        /// <summary>
        /// Run the tests of a run again, as a new run.
        /// </summary>
        internal void Rerun( RunViewModel run, bool failedOnly )
        {
            if( !CanRerun( run, failedOnly ) ) return;

            var failedIds = new HashSet<string>( run.Info.Cases.Where( c => c.State == TestState.Failed ).Select( c => c.Id ) );
            var cases = run.Info.RequestCases
                .Where( c => !failedOnly || failedIds.Contains( c.Id ) )
                .Select( c => new TestCaseDto {
                    Id = c.Id,
                    AssemblyPath = c.AssemblyPath,
                    TestClass = c.TestClass,
                    MethodName = c.MethodName,
                    State = TestState.Unknown
                } )
                .ToArray();

            if( cases.Length == 0 ) {
                ReportError( "No test cases to run." );
                return;
            }

            var request = new TestRequestDto {
                RequestId = FileClient.GenerateId(),
                Timestamp = DateTime.Now,
                ClientName = ClientName,
                ClientVersion = mStatus?.AddinVersion,
                Cases = cases
            };

            try {
                mRerunPending = true;
                mExpandRunId = request.RequestId;
                Message = null;
                Log.Info( $"Re-run of '{run.Id}' as '{request.RequestId}', {cases.Length} test(s)" );

                mService.EnqueueTestRequest( request, response => mDispatcher.InvokeAsync( () => OnRerunResponse( response ) ) );
            }
            catch( Exception e ) {
                mRerunPending = false;
                mExpandRunId = null;
                ReportError( $"Re-run failed: {e.Message}" );
            }

            CommandManager.InvalidateRequerySuggested();
        }

        private void OnRerunResponse( TestResponseDto response )
        {
            mRerunPending = false;

            if( !string.IsNullOrEmpty( response?.Error ) ) {
                mExpandRunId = null;
                ReportError( $"Re-run failed: {response.Error}" );
            }

            Refresh( true );
            CommandManager.InvalidateRequerySuggested();
        }

        internal bool CanDelete( RunViewModel run )
        {
            return !IsCurrentRun( run.Id );
        }

        internal void Delete( RunViewModel run )
        {
            if( !CanDelete( run ) ) return;
            if( !mDialogs.Confirm( "Delete test run", $"Delete the test run from {run.StartedText} and all its result files?" ) ) return;

            DeleteRuns( new[] { run } );
        }

        private void DeleteAll()
        {
            var runs = Runs.Where( CanDelete ).ToList();
            if( runs.Count == 0 ) return;
            if( !mDialogs.Confirm( "Delete test runs", $"Delete {runs.Count} test run(s) and all their result files?" ) ) return;

            DeleteRuns( runs );
        }

        private void DeleteRuns( IReadOnlyList<RunViewModel> runs )
        {
            var errors = new List<string>();

            foreach( var run in runs ) {
                try {
                    mRunHistoryReader.Delete( run.Info.Directory );
                    Runs.Remove( run );
                    Log.Info( $"Test run '{run.Id}' deleted" );
                }
                catch( Exception e ) {
                    Log.Error( $"Test run '{run.Id}' could not be deleted", e );
                    errors.Add( $"{run.Id}: {e.Message}" );
                }
            }

            OnPropertyChanged( nameof( HasRuns ) );
            Message = errors.Count == 0 ? null : "Could not delete:\n" + string.Join( "\n", errors );
            Refresh( true );
        }

        private bool IsCurrentRun( string runId )
        {
            var current = mStatus?.CurrentRunId;
            return current != null && string.Equals( current, runId, StringComparison.OrdinalIgnoreCase );
        }

        #endregion

        #region Refresh

        private DispatcherTimer CreateTimer()
        {
            var timer = new DispatcherTimer( DispatcherPriority.Background, mDispatcher ) { Interval = RefreshInterval };
            timer.Tick += ( _, _ ) => Refresh( false );
            return timer;
        }

        private void Refresh( bool force )
        {
            try {
                var previousState = State;
                var previousRunId = mStatus?.CurrentRunId;
                mStatus = mService.GetStatus();

                // status properties are derived from mStatus
                OnPropertyChanged( nameof( State ) );
                OnPropertyChanged( nameof( StateText ) );
                OnPropertyChanged( nameof( StateDescription ) );
                OnPropertyChanged( nameof( IsBusy ) );
                OnPropertyChanged( nameof( IsCancelRequested ) );
                OnPropertyChanged( nameof( AddinVersion ) );
                OnPropertyChanged( nameof( ProtocolVersion ) );
                OnPropertyChanged( nameof( RevitVersion ) );
                OnPropertyChanged( nameof( ProcessId ) );
                OnPropertyChanged( nameof( StartedAt ) );
                OnPropertyChanged( nameof( Uptime ) );

                bool runChanged = previousRunId != mStatus?.CurrentRunId;
                bool busy = mStatus?.IsBusy == true;

                // command availability depends on the service state, the WPF requery is only triggered by user input
                if( runChanged || previousState != State ) CommandManager.InvalidateRequerySuggested();

                if( force || runChanged || busy || ++mTick % RunsRefreshTicks == 0 ) RefreshRuns();
            }
            catch( Exception e ) {
                Log.Error( "Status refresh failed", e );
            }
        }

        private void RefreshRuns()
        {
            if( mRunsLoading ) {
                mRunsReloadRequested = true;
                return;
            }

            mRunsLoading = true;
            mRunsReloadRequested = false;

            Task.Run( () => mRunHistoryReader.Read( MaxRuns ) ).ContinueWith( task => {
                // don't rely on the synchronization context, Revit does not guarantee a WPF context on the main thread
                mDispatcher.InvokeAsync( () => {
                    try {
                        if( task.IsFaulted ) Log.Error( "Recent runs could not be read", task.Exception?.GetBaseException() );
                        else UpdateRuns( task.Result );
                    }
                    catch( Exception e ) {
                        Log.Error( "Recent runs could not be shown", e );
                    }
                    finally {
                        mRunsLoading = false;
                        if( mRunsReloadRequested ) RefreshRuns();
                    }
                } );
            }, TaskScheduler.Default );
        }

        /// <summary>
        /// Synchronize the run list, existing items are updated to keep their expanded state.
        /// </summary>
        private void UpdateRuns( IReadOnlyList<RunInfo> runs )
        {
            var existing = Runs.ToDictionary( r => r.Id, StringComparer.OrdinalIgnoreCase );
            var updated = new List<RunViewModel>( runs.Count );

            foreach( var run in runs ) {
                if( existing.TryGetValue( run.Id, out var viewModel ) ) {
                    viewModel.Update( run );
                }
                else {
                    viewModel = new RunViewModel( run, this );
                }

                if( mExpandRunId != null && string.Equals( mExpandRunId, run.Id, StringComparison.OrdinalIgnoreCase ) ) {
                    viewModel.IsExpanded = true;
                    mExpandRunId = null;
                }

                updated.Add( viewModel );
            }

            if( !updated.SequenceEqual( Runs ) ) {
                Runs.Clear();
                foreach( var viewModel in updated ) Runs.Add( viewModel );
                OnPropertyChanged( nameof( HasRuns ) );
                CommandManager.InvalidateRequerySuggested();
            }
        }

        private void ReportError( string error )
        {
            Message = error;
        }

        #endregion
    }
}
