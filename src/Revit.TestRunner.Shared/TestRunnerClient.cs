using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Revit.TestRunner.Shared.Communication;
using Revit.TestRunner.Shared.Communication.Client;
using Revit.TestRunner.Shared.Dto;
using Revit.TestRunner.Shared.Model;

namespace Revit.TestRunner.Shared
{
    public class TestRunnerClient
    {
        #region Members, Constructor

        private const int ConnectionLostPollCount = 3;

        private readonly FileClient mFileClient;
        private HomeDto mHome;
        private int mStartedRevitProcessId;
        private volatile string mCurrentRunDirectory;

        /// <summary>
        /// Constructor
        /// </summary>
        public TestRunnerClient( string aClientName = "", string aClientVersion = "" )
        {
            mFileClient = new FileClient( FileNames.WatchDirectory, aClientName, aClientVersion );
        }

        #endregion

        #region Properties

        /// <summary>
        /// Max time to wait until Revit is started and the Revit.TestRunner service is ready.
        /// </summary>
        public TimeSpan StartupTimeout { get; set; } = TimeSpan.FromMinutes( 5 );

        /// <summary>
        /// The service is considered dead, if its status file has not been updated within this time.
        /// </summary>
        public TimeSpan HeartbeatTimeout { get; set; } = TimeSpan.FromSeconds( 30 );

        /// <summary>
        /// Max time to wait for the response of an explore request.
        /// </summary>
        public TimeSpan ExploreTimeout { get; set; } = TimeSpan.FromMinutes( 2 );

        /// <summary>
        /// Max time to wait until a test request is accepted by the service.
        /// </summary>
        public TimeSpan TestRequestTimeout { get; set; } = TimeSpan.FromMinutes( 1 );

        /// <summary>
        /// Max time without progress of a running test run (no test started or finished), e.g. a hanging test
        /// or Revit blocked by a modal dialog. The run is canceled and reported as completed with an error.
        /// Null disables the check.
        /// </summary>
        public TimeSpan? TestInactivityTimeout { get; set; }

        /// <summary>
        /// Max duration of a test run after it has been accepted by the service. Null disables the check.
        /// </summary>
        public TimeSpan? RunTimeout { get; set; }

        /// <summary>
        /// Output for progress and error messages. Default is the console.
        /// </summary>
        public Action<string> Output { get; set; } = Console.WriteLine;

        /// <summary>
        /// Last error message of a failed operation.
        /// </summary>
        public string LastError { get; private set; }

        /// <summary>
        /// Home information of the connected service. Null if not connected.
        /// </summary>
        public HomeDto Home => mHome;

        #endregion

        #region Methods

        /// <summary>
        /// Start a explore request.
        /// Returns null if the assembly could not be explored. See <see cref="LastError"/>.
        /// </summary>
        public async Task<ExploreResponseDto> ExploreAssemblyAsync( string assemblyPath, string revitVersion, string revitLanguage, CancellationToken cancellationToken )
        {
            var request = new ExploreRequestDto {
                AssemblyPath = assemblyPath
            };

            if( !await ConnectAsync( revitVersion, revitLanguage, cancellationToken ) ) {
                WriteOutput( LastError );
                return null;
            }

            var response = await mFileClient.GetJson<ExploreRequestDto, ExploreResponseDto>( mHome.ExplorePath, request, cancellationToken, ToMilliseconds( ExploreTimeout ) );

            if( response == null ) {
                SetError( $"Explore request not answered by Revit.TestRunner service within {ExploreTimeout}." );
                WriteOutput( LastError );
            }
            else if( response.HasError ) {
                SetError( $"Explore failed: {response.Error}" );
                WriteOutput( LastError );
                response = null;
            }

            return response;
        }

        /// <summary>
        /// Try to get latest test result of <paramref name="aAssemblyName"/>.
        /// </summary>
        public TestRunStateDto GetNewestTestResult( string aAssemblyName )
        {
            if( string.IsNullOrEmpty( aAssemblyName ) ) return null;
            if( string.IsNullOrEmpty( mHome?.TestPath ) ) return null;
            if( !Directory.Exists( mHome.TestPath ) ) return null;

            var resultFiles = Directory.GetFiles( mHome.TestPath, "result.json", SearchOption.AllDirectories )
                .OrderByDescending( path => path );

            foreach( var resultFile in resultFiles ) {
                var loadedResult = TryReadFile<TestRunStateDto>( resultFile );
                if( loadedResult?.Cases == null ) continue;

                if( loadedResult.Cases.Any( c => c.AssemblyPath.Contains( aAssemblyName ) ) ) {
                    return loadedResult;
                }
            }

            return null;
        }

        /// <summary>
        /// Start watching the service status. <paramref name="aCallback"/> is called on start and on every
        /// status change (available, ready, busy). The argument is null if no service is available.
        /// </summary>
        public void StartRunnerStatusWatcher( Action<HomeDto> aCallback, CancellationToken cancellationToken )
        {
            Task.Run( async () => {
                string lastKey = null;

                while( !cancellationToken.IsCancellationRequested ) {
                    var status = ReadServerStatus();
                    var current = IsServerAlive( status, HeartbeatTimeout ) ? status : null;

                    if( current != null ) mHome = current;

                    var key = current == null
                        ? string.Empty
                        : $"{current.ProcessId}|{current.IsReady}|{current.IsBusy}|{current.RevitVersion}";

                    if( key != lastKey ) {
                        lastKey = key;

                        try {
                            aCallback( current );
                        }
                        catch( Exception e ) {
                            Debug.WriteLine( e );
                        }
                    }

                    if( !await DelayAsync( TimeSpan.FromSeconds( 1 ), cancellationToken ) ) break;
                }
            }, cancellationToken );
        }

        /// <summary>
        /// Start a test run request.
        /// </summary>
        public async Task StartTestRunAsync( IEnumerable<TestCaseDto> testCases, string revitVersion, string revitLanguage, Action<TestRunState> callback, CancellationToken cancellationToken )
        {
            var request = new TestRequestDto {
                Cases = testCases.ToArray()
            };

            try {
                if( !await ConnectAsync( revitVersion, revitLanguage, cancellationToken ) ) {
                    callback( new TestRunState( null, true ) { Message = LastError } );
                    return;
                }

                var response = await mFileClient.GetJson<TestRequestDto, TestResponseDto>( mHome.TestPath, request, cancellationToken, ToMilliseconds( TestRequestTimeout ) );

                if( response == null ) {
                    SetError( $"Test request not answered by Revit.TestRunner service within {TestRequestTimeout}. Revit may be blocked by a dialog." );
                    callback( new TestRunState( null, true ) { Message = LastError } );
                    return;
                }

                if( response.HasError ) {
                    SetError( response.Error );
                    callback( new TestRunState( null, true ) { Message = LastError } );
                    return;
                }

                mCurrentRunDirectory = response.ResponseDirectory ?? Path.GetDirectoryName( response.ResultFile );

                await WatchTestRun( response.ResultFile, callback, cancellationToken );
            }
            finally {
                mCurrentRunDirectory = null;
                StopStartedRevit();
            }
        }

        /// <summary>
        /// Request the cancellation of the test run started by <see cref="StartTestRunAsync"/>.
        /// The add-in finishes the currently executing test and marks the remaining as canceled.
        /// Returns false if no run has been accepted by the service yet.
        /// </summary>
        public bool CancelTestRun()
        {
            var directory = mCurrentRunDirectory;
            return directory != null && RequestCancel( directory );
        }

        /// <summary>
        /// Request the cancellation of the test run in <paramref name="runDirectory"/> by writing the cancel marker.
        /// </summary>
        public static bool RequestCancel( string runDirectory )
        {
            try {
                if( string.IsNullOrEmpty( runDirectory ) || !Directory.Exists( runDirectory ) ) return false;

                File.WriteAllText( Path.Combine( runDirectory, FileNames.CancelMarker ), DateTime.Now.ToString( "O" ) );
                return true;
            }
            catch( IOException ) {
                return false;
            }
            catch( UnauthorizedAccessException ) {
                return false;
            }
        }

        /// <summary>
        /// Poll the result file of a test run until it is completed or the service is lost.
        /// </summary>
        private async Task WatchTestRun( string resultFile, Action<TestRunState> callback, CancellationToken cancellationToken )
        {
            var stopwatch = Stopwatch.StartNew();

            while( !File.Exists( resultFile ) && stopwatch.Elapsed < TimeSpan.FromSeconds( 10 ) ) {
                if( !await DelayAsync( TimeSpan.FromMilliseconds( 200 ), cancellationToken ) ) break;
            }

            if( !File.Exists( resultFile ) ) {
                SetError( "Tests not executed! Service may not be running." );
                callback( new TestRunState( null, true ) { Message = LastError } );
                return;
            }

            TestRunStateDto lastResult = null;
            int notAliveCount = 0;
            DateTime? lastProgress = null;
            var progressWatch = Stopwatch.StartNew();

            while( !cancellationToken.IsCancellationRequested ) {
                var runResult = TryReadFile<TestRunStateDto>( resultFile );

                if( runResult != null ) {
                    lastResult = runResult;
                    bool isCompleted = runResult.State == TestState.Passed || runResult.State == TestState.Failed;

                    callback( new TestRunState( runResult, isCompleted ) { Message = runResult.Output } );

                    if( isCompleted ) return;

                    // The service updates the result file whenever a test starts or ends.
                    if( runResult.Timestamp != lastProgress ) {
                        lastProgress = runResult.Timestamp;
                        progressWatch.Restart();
                    }
                }

                notAliveCount = IsConnectedServerAlive() ? 0 : notAliveCount + 1;

                if( notAliveCount >= ConnectionLostPollCount ) {
                    SetError( "Connection lost! Revit.TestRunner service is not responding anymore (Revit closed or crashed?)." );
                    callback( new TestRunState( lastResult, true ) { Message = LastError } );
                    return;
                }

                string timeoutError = null;

                if( TestInactivityTimeout.HasValue && progressWatch.Elapsed > TestInactivityTimeout.Value ) {
                    var runningTest = lastResult?.Cases?.FirstOrDefault( c => c.State == TestState.Running );
                    var testName = runningTest != null ? $" Running test: {runningTest.TestClass}.{runningTest.MethodName}." : string.Empty;
                    timeoutError = $"Test run timeout! No progress within {TestInactivityTimeout.Value}.{testName} A test may hang or Revit is blocked by a dialog.";
                }
                else if( RunTimeout.HasValue && stopwatch.Elapsed > RunTimeout.Value ) {
                    timeoutError = $"Test run timeout! Run not completed within {RunTimeout.Value}.";
                }

                if( timeoutError != null ) {
                    SetError( timeoutError );
                    // stop the run as soon as Revit continues
                    RequestCancel( Path.GetDirectoryName( resultFile ) );
                    callback( new TestRunState( lastResult, true ) { Message = LastError } );
                    return;
                }

                if( !await DelayAsync( TimeSpan.FromMilliseconds( 500 ), cancellationToken ) ) break;
            }
        }

        /// <summary>
        /// Make sure Revit is running and the Revit.TestRunner service is ready.
        /// Starts Revit if no service is available. Returns false on failure, see <see cref="LastError"/>.
        /// </summary>
        private async Task<bool> ConnectAsync( string revitVersion, string revitLanguage, CancellationToken cancellationToken )
        {
            LastError = null;

            int revitProcessId;
            var status = ReadServerStatus();

            if( IsServerAlive( status, HeartbeatTimeout ) ) {
                revitProcessId = status.ProcessId;
            }
            else {
                try {
                    var (processId, isNew) = RevitHelper.StartRevit( revitVersion, revitLanguage );
                    revitProcessId = processId;
                    if( isNew ) mStartedRevitProcessId = processId;
                }
                catch( Exception e ) {
                    return SetError( e.Message );
                }
            }

            var stopwatch = Stopwatch.StartNew();
            bool waitingReported = false;

            while( stopwatch.Elapsed < StartupTimeout && !cancellationToken.IsCancellationRequested ) {
                if( !RevitHelper.IsProcessRunning( revitProcessId ) ) {
                    return SetError( "Revit has exited before the Revit.TestRunner service was ready." );
                }

                status = ReadServerStatus();

                if( IsServerAlive( status, HeartbeatTimeout ) && status.ProcessId == revitProcessId && status.IsReady ) {
                    var home = await mFileClient.GetJson<HomeDto>( "", cancellationToken, 3, 5000 );

                    if( home != null ) return ValidateHome( home, revitVersion );
                }

                if( !waitingReported ) {
                    WriteOutput( "Waiting for Revit.TestRunner service..." );
                    waitingReported = true;
                }

                if( !await DelayAsync( TimeSpan.FromSeconds( 1 ), cancellationToken ) ) break;
            }

            return SetError( cancellationToken.IsCancellationRequested
                ? "Canceled."
                : $"Timeout. Revit.TestRunner service not available within {StartupTimeout}. Is the add-in installed and Revit not blocked by a dialog?" );
        }

        /// <summary>
        /// Check protocol and Revit version of the connected service.
        /// </summary>
        private bool ValidateHome( HomeDto home, string revitVersion )
        {
            if( home.ProtocolVersion != Protocol.Version ) {
                return SetError( $"Version mismatch! Revit.TestRunner add-in {home.AddinVersion} uses protocol v{home.ProtocolVersion}, client expects v{Protocol.Version}. Install matching versions." );
            }

            if( !string.IsNullOrEmpty( revitVersion ) && home.RevitVersion?.Contains( revitVersion ) == false ) {
                WriteOutput( $"Warning: Revit {revitVersion} requested, but tests run on already running '{home.RevitVersion}'." );
            }

            mHome = home;
            return true;
        }

        /// <summary>
        /// Kill Revit, if it has been started by this client.
        /// </summary>
        private void StopStartedRevit()
        {
            if( mStartedRevitProcessId == 0 ) return;

            RevitHelper.KillRevit( mStartedRevitProcessId );
            mStartedRevitProcessId = 0;
        }

        /// <summary>
        /// True if the service, this client is connected to, is still alive.
        /// </summary>
        private bool IsConnectedServerAlive()
        {
            var status = ReadServerStatus();
            return IsServerAlive( status, HeartbeatTimeout ) && status.ProcessId == mHome?.ProcessId;
        }

        /// <summary>
        /// Read the status file of the service. Returns null if not available.
        /// </summary>
        public static HomeDto ReadServerStatus()
        {
            return TryReadFile<HomeDto>( FileNames.ServerStatusFilePath );
        }

        /// <summary>
        /// True if <paramref name="status"/> belongs to a running Revit and has been updated recently.
        /// </summary>
        public static bool IsServerAlive( HomeDto status, TimeSpan heartbeatTimeout )
        {
            return status != null
                   && RevitHelper.IsProcessRunning( status.ProcessId )
                   && DateTime.UtcNow - status.Timestamp.ToUniversalTime() < heartbeatTimeout;
        }

        private static TContent TryReadFile<TContent>( string path ) where TContent : class
        {
            try {
                return JsonHelper.FromFile<TContent>( path );
            }
            catch( Exception ) {
                return null;
            }
        }

        private bool SetError( string message )
        {
            LastError = message;
            return false;
        }

        private void WriteOutput( string message )
        {
            try {
                Output?.Invoke( message );
            }
            catch {
                // ignore
            }
        }

        /// <summary>
        /// Delay. Returns false if canceled.
        /// </summary>
        private static async Task<bool> DelayAsync( TimeSpan delay, CancellationToken cancellationToken )
        {
            try {
                await Task.Delay( delay, cancellationToken );
                return true;
            }
            catch( OperationCanceledException ) {
                return false;
            }
        }

        private static int ToMilliseconds( TimeSpan timeSpan ) => (int)Math.Min( int.MaxValue, timeSpan.TotalMilliseconds );

        #endregion
    }
}
