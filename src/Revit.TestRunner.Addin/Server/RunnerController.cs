using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using Autodesk.Revit.UI;
using Revit.TestRunner.Addin.Server;
using Revit.TestRunner.Runner;
using Revit.TestRunner.Shared;
using Revit.TestRunner.Shared.Communication;
using Revit.TestRunner.Shared.Communication.Server;
using Revit.TestRunner.Shared.Dto;
using Revit.TestRunner.Shared.NUnit;

namespace Revit.TestRunner.Server
{
    /// <summary>
    /// Start/stop the server. Register and implement routes.
    /// </summary>
    public class RunnerController : Addin.UI.ITestRunnerService
    {
        #region Constants, Members

        private const string ExplorePath = "explore";
        private const string TestPath = "test";

        private static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds( 1 );
        private static readonly TimeSpan IdlePollInterval = TimeSpan.FromMilliseconds( 100 );

        private readonly object mRunLock = new object();
        private readonly Stopwatch mIdlePollWatch = new Stopwatch();

        private FileServer mServer;
        private UIApplication mUiApplication;
        private UIControlledApplication mApplication;
        private Timer mHeartbeatTimer;
        private int mHeartbeatWriting;
        private bool mHeartbeatErrorLogged;

        private string mRevitVersion;
        private string mAddinVersion;
        private DateTime mStartedAt;
        private volatile bool mIsReady;
        private volatile bool mStopped;
        private volatile string mCurrentRunId;
        private volatile string mCurrentSummaryFile;

        private readonly ConcurrentQueue<(TestRequestDto Request, Action<TestResponseDto> Callback)> mLocalRequests = new();

        #endregion

        #region Properties

        /// <summary>
        /// Directory containing one sub directory per test run.
        /// </summary>
        internal static string TestDirectory => Path.Combine( FileNames.WatchDirectory, TestPath );

        #endregion

        #region Manage

        /// <summary>
        /// Start the service.
        /// </summary>
        internal void Start( UIControlledApplication application )
        {
            mApplication = application;
            mStartedAt = DateTime.Now;
            mAddinVersion = Assembly.GetExecutingAssembly().GetName().Version?.ToString();

            // Revit API must only be accessed from the main thread, cache what the background threads need.
            try {
                mRevitVersion = application.ControlledApplication.VersionName;
            }
            catch( Exception e ) {
                Log.Warn( $"Revit version not available: {e.Message}" );
            }

            Initialize();

            mApplication.Idling += OnIdle;
            mApplication.DialogBoxShowing += OnDialogBoxShowing;
            mIdlePollWatch.Start();

            mHeartbeatTimer = new Timer( _ => WriteHeartbeat(), null, TimeSpan.Zero, HeartbeatInterval );

            Log.Info( $"Service started '{DateTime.Now}' - waiting for Revit to become idle" );
        }

        /// <summary>
        /// Stop the service.
        /// </summary>
        internal void Stop()
        {
            if( mApplication != null ) {
                mApplication.Idling -= OnIdle;
                mApplication.DialogBoxShowing -= OnDialogBoxShowing;
                mApplication = null;
            }

            mHeartbeatTimer?.Dispose();
            mHeartbeatTimer = null;
            mStopped = true;
            SpinWait.SpinUntil( () => Volatile.Read( ref mHeartbeatWriting ) == 0, TimeSpan.FromSeconds( 2 ) );

            mServer?.Stop();
            mIsReady = false;

            FileHelper.DeleteWithLock( FileNames.ServerStatusFilePath );

            Log.Info( $"Service stopped '{DateTime.Now}'" );
        }

        /// <summary>
        /// Initialize the file server. Routes are ready for requests.
        /// Processing <see cref="OnIdle"/>.
        /// </summary>
        private void Initialize()
        {
            mServer = new FileServer( FileNames.WatchDirectory ) {
                ErrorLogger = ( message, exception ) => Log.Error( message, exception )
            };

            mServer.RegisterRoute<NoParameterDto, HomeDto>( "", ProcessHome, true );
            mServer.RegisterRoute<ExploreRequestDto, ExploreResponseDto>( ExplorePath, ProcessExplore );
            mServer.RegisterRoute<TestRequestDto, TestResponseDto>( TestPath, ProcessTests );

            mServer.StartConcurrentRoutes();
        }

        /// <summary>
        /// Main Service method. Observe the watch directory for new requests.
        /// Only one request will be processed per call. Never throws into Revit.
        /// </summary>
        private void OnIdle( object sender, Autodesk.Revit.UI.Events.IdlingEventArgs e )
        {
            try {
                if( sender is UIApplication uiApplication ) mUiApplication = uiApplication;

                if( !mIsReady ) {
                    mIsReady = true;
                    Log.Info( $"Revit is idle, service ready '{DateTime.Now}'" );
                    WriteHeartbeat();
                }

                // Idling is raised continuously, limit the file system polling.
                if( mIdlePollWatch.Elapsed >= IdlePollInterval ) {
                    mIdlePollWatch.Restart();

                    if( !ProcessLocalRequest() ) mServer.ProceedNextNotConcurrent();
                }
            }
            catch( Exception exception ) {
                Log.Error( "Error in Idling", exception );
            }
            finally {
                e.SetRaiseWithoutDelay();
            }
        }

        /// <summary>
        /// Log dialogs shown during a test run. A modal dialog blocks the run until it is closed,
        /// the log entry shows the reason of a test run timeout. Never throws into Revit.
        /// </summary>
        private void OnDialogBoxShowing( object sender, Autodesk.Revit.UI.Events.DialogBoxShowingEventArgs e )
        {
            try {
                var summaryFile = mCurrentSummaryFile;
                if( mCurrentRunId == null || summaryFile == null ) return;

                string message = e switch {
                    Autodesk.Revit.UI.Events.TaskDialogShowingEventArgs taskDialog => taskDialog.Message,
                    Autodesk.Revit.UI.Events.MessageBoxShowingEventArgs messageBox => messageBox.Message,
                    _ => string.Empty
                };

                Log.Warn( $"Dialog '{e.DialogId}' shown during test run: {message}" );
                LogSummary( summaryFile, $"\tDialog '{e.DialogId}' shown during test run: {message}" );
            }
            catch( Exception exception ) {
                Log.Error( "Error in DialogBoxShowing", exception );
            }
        }

        /// <summary>
        /// Write the status file. Clients use it to detect if the service is alive, ready and busy.
        /// </summary>
        private void WriteHeartbeat()
        {
            // skip if the previous write is still in progress
            if( mStopped || Interlocked.Exchange( ref mHeartbeatWriting, 1 ) == 1 ) return;

            try {
                if( mStopped ) return;
                JsonHelper.ToFile( FileNames.ServerStatusFilePath, CreateHome() );
                mHeartbeatErrorLogged = false;
            }
            catch( Exception e ) {
                if( !mHeartbeatErrorLogged ) {
                    Log.Error( "Status file could not be written", e );
                    mHeartbeatErrorLogged = true;
                }
            }
            finally {
                Interlocked.Exchange( ref mHeartbeatWriting, 0 );
            }
        }

        /// <summary>
        /// Snapshot of the current service state, null if the service is not running. Thread safe.
        /// </summary>
        public HomeDto GetStatus()
        {
            if( mServer == null || mStopped ) return null;

            return CreateHome();
        }

        /// <summary>
        /// Queue a test request from inside Revit (e.g. re-run from the status dialog).
        /// It is processed on the next idle, like a file request. The callback is called on the Revit main thread.
        /// </summary>
        public void EnqueueTestRequest( TestRequestDto request, Action<TestResponseDto> callback )
        {
            if( request == null ) throw new ArgumentNullException( nameof( request ) );
            if( mServer == null || mStopped ) throw new InvalidOperationException( "Revit.TestRunner service is not running." );

            mLocalRequests.Enqueue( (request, callback) );
        }

        /// <summary>
        /// Request the cancellation of the current test run. Returns false if no run is in progress.
        /// </summary>
        public bool CancelCurrentRun()
        {
            var currentRunId = mCurrentRunId;
            if( currentRunId == null ) return false;

            Log.Info( $"Cancel of test run '{currentRunId}' requested" );
            return TestRunnerClient.RequestCancel( Path.Combine( TestDirectory, currentRunId ) );
        }

        /// <summary>
        /// Process one queued local request. Returns true if a request has been processed.
        /// </summary>
        private bool ProcessLocalRequest()
        {
            if( !mLocalRequests.TryDequeue( out var item ) ) return false;

            TestResponseDto response;

            try {
                Log.Info( $"Process local Test request '{item.Request.RequestId}'" );
                response = ProcessTests( item.Request );
            }
            catch( Exception e ) {
                Log.Error( $"Local Test request '{item.Request.RequestId}' failed", e );
                response = new TestResponseDto { Error = e.Message };
            }

            try {
                item.Callback?.Invoke( response );
            }
            catch( Exception e ) {
                Log.Error( "Local Test request callback failed", e );
            }

            return true;
        }

        /// <summary>
        /// Create the current service information.
        /// </summary>
        private HomeDto CreateHome()
        {
            var currentRunId = mCurrentRunId;

            return new HomeDto {
                Timestamp = DateTime.Now,
                LogFilePath = Log.LogFilePath,
                RevitVersion = mRevitVersion,
                ExplorePath = Path.Combine( FileNames.WatchDirectory, ExplorePath ),
                TestPath = Path.Combine( FileNames.WatchDirectory, TestPath ),
                ProtocolVersion = Protocol.Version,
                AddinVersion = mAddinVersion,
                ProcessId = Environment.ProcessId,
                StartedAt = mStartedAt,
                IsReady = mIsReady,
                IsBusy = currentRunId != null,
                CurrentRunId = currentRunId
            };
        }

        #endregion

        #region Process

        /// <summary>
        /// Process home request.
        /// </summary>
        private HomeDto ProcessHome( object request )
        {
            Log.Debug( "Process Home request" );

            return CreateHome();
        }

        /// <summary>
        /// Process explore assembly request.
        /// </summary>
        private ExploreResponseDto ProcessExplore( ExploreRequestDto request )
        {
            Log.Info( $"Process Explore request '{request.AssemblyPath}'" );

            if( string.IsNullOrEmpty( request.AssemblyPath ) || !File.Exists( request.AssemblyPath ) ) {
                return new ExploreResponseDto {
                    AssemblyPath = request.AssemblyPath,
                    Error = $"Assembly not found '{request.AssemblyPath}'"
                };
            }

            var requestDirectory = CreateRequestDirectory( request, ExplorePath );

            using NUnitRunner runner = new NUnitRunner( request.AssemblyPath, requestDirectory.FullName );
            string message = runner.ExploreAssembly();

            var result = new ExploreResponseDto {
                AssemblyPath = request.AssemblyPath,
                ExploreFile = runner.ExploreResultFile,
                Message = message
            };

            return result;
        }

        /// <summary>
        /// Process Test execution. Only one test run at a time, further requests are rejected.
        /// </summary>
        private TestResponseDto ProcessTests( TestRequestDto request )
        {
            if( request.Cases == null || request.Cases.Length == 0 ) {
                return new TestResponseDto { Error = "No test cases in request." };
            }

            if( !IsValidRequestId( request.RequestId ) ) {
                return new TestResponseDto { Error = $"Invalid request id '{request.RequestId}'." };
            }

            lock( mRunLock ) {
                if( mCurrentRunId != null ) {
                    Log.Warn( $"Test Request '{request.RequestId}' rejected, test run '{mCurrentRunId}' in progress" );
                    return new TestResponseDto { Error = $"Revit.TestRunner is busy! Test run '{mCurrentRunId}' is still in progress." };
                }

                mCurrentRunId = request.RequestId;
            }

            WriteHeartbeat();

            try {
                return StartTestRun( request );
            }
            catch {
                EndTestRun();
                throw;
            }
        }

        /// <summary>
        /// Start the test run. The run continues asynchronous, <see cref="EndTestRun"/> is called at the end.
        /// </summary>
        private TestResponseDto StartTestRun( TestRequestDto request )
        {
            var requestDirectory = CreateRequestDirectory( request, TestPath );
            var resultFile = Path.Combine( requestDirectory.FullName, FileNames.RunResult );
            var resultXmlFile = Path.Combine( requestDirectory.FullName, FileNames.RunResultXml );
            var summaryFile = Path.Combine( requestDirectory.FullName, FileNames.RunSummary );

            var result = new TestResponseDto {
                ResponseDirectory = requestDirectory.FullName,
                ResultFile = resultFile,
                ResultXmlFile = resultXmlFile,
                SummaryFile = summaryFile
            };

            Log.Info( $"Test Request '{request.RequestId}' - {request.ClientName} ({request.ClientVersion})" );
            mCurrentSummaryFile = summaryFile;
            LogSummary( summaryFile, $"Test Request '{request.RequestId}' - {request.ClientName} ({request.ClientVersion})" );

            TestRunStateDto testRunStateDto = new TestRunStateDto {
                Id = request.RequestId,
                StartTime = DateTime.Now,
                State = TestState.Running,
                Cases = request.Cases.ToArray(),
                SummaryFile = summaryFile
            };

            // write initial state, the client waits for the result file
            WriteTestResultFile( resultFile, testRunStateDto, false );

            RevitTask runnerTask = new RevitTask();
            ReflectionRunner runner = new ReflectionRunner( mUiApplication );

            runnerTask.Run( async uiApplication => {
                try {
                    var casesToRun = request.Cases
                        .OrderBy( c => c.AssemblyPath )
                        .ThenBy( c => c.TestClass )
                        .ThenBy( c => c.MethodName )
                        .ToArray();
                    var isSingleTest = casesToRun.Length == 1;

                    testRunStateDto.Cases = casesToRun;
                    IEnumerable<string> duplicatesIds = casesToRun.GroupBy( x => x.Id )
                        .Where( g => g.Count() > 1 )
                        .Select( x => x.Key );

                    if( duplicatesIds.Any() ) throw new ArgumentException( $"Case Id must be unique! {string.Join( ",", duplicatesIds )}" );

                    var cancelFile = Path.Combine( requestDirectory.FullName, FileNames.CancelMarker );
                    Func<bool> isCanceled = () => File.Exists( cancelFile );

                    foreach( var classGroup in casesToRun.GroupBy( c => c.TestClass ) ) {
                        if( isCanceled() ) {
                            foreach( var test in classGroup ) ReflectionRunner.MarkCanceled( test );
                            continue;
                        }

                        await runner.RunTestClassGroup( classGroup, isSingleTest, ( test, isFinished ) => {
                            // A failing result write must never fail the test or abort the run.
                            TryWrite( "Result file", () => WriteTestResultFile( resultFile, testRunStateDto, false ) );

                            if( isFinished ) {
                                TryWrite( "Result xml file", () => WriteTestResultXmlFile( resultXmlFile, testRunStateDto ) );

                                LogSummary( summaryFile, $"{test.Id,-8} Test {test.State,-7} - {test.TestClass}.{test.MethodName}" );

                                if( !string.IsNullOrEmpty( test.Message ) ) LogSummary( summaryFile, $"\t{test.Message}" );
                                if( !string.IsNullOrEmpty( test.StackTrace ) ) LogSummary( summaryFile, $"\t{test.StackTrace}" );
                            }
                        }, isCanceled );
                    }

                    if( isCanceled() ) {
                        testRunStateDto.IsCanceled = true;
                        testRunStateDto.Output = "Test run canceled";

                        Log.Info( $"Test run '{request.RequestId}' canceled" );
                        LogSummary( summaryFile, "Test run canceled" );
                    }
                }
                catch( Exception e ) {
                    testRunStateDto.Output = e.ToString();
                    testRunStateDto.State = TestState.Failed;

                    LogSummary( summaryFile, e );
                }
                finally {
                    try {
                        testRunStateDto.EndTime = DateTime.Now;

                        // The final result is essential for the client, retry longer than for intermediate updates.
                        TryWrite( "Final result file", () => WriteTestResultFile( resultFile, testRunStateDto, true ), 3 );
                        TryWrite( "Result xml file", () => WriteTestResultXmlFile( resultXmlFile, testRunStateDto ) );

                        Log.Info( $"Test run end - duration {testRunStateDto.Timestamp - testRunStateDto.StartTime}" );
                        LogSummary( summaryFile, $"Test run end - duration {testRunStateDto.Timestamp - testRunStateDto.StartTime}" );
                    }
                    catch( Exception e ) {
                        Log.Error( "Test run result could not be written", e );
                    }
                    finally {
                        EndTestRun();
                    }
                }
            } );

            return result;
        }

        /// <summary>
        /// Mark the test run as finished. Service accepts new test requests.
        /// </summary>
        private void EndTestRun()
        {
            lock( mRunLock ) {
                mCurrentRunId = null;
                mCurrentSummaryFile = null;
            }

            WriteHeartbeat();
        }

        /// <summary>
        /// Creates the request directory according to the request route and id.
        /// </summary>
        private DirectoryInfo CreateRequestDirectory( BaseRequestDto request, string route )
        {
            if( !IsValidRequestId( request.RequestId ) ) throw new ArgumentException( $"Invalid request id '{request.RequestId}'." );

            var requestDirectoryPath = Path.Combine( FileNames.WatchDirectory, route, request.RequestId );
            var result = Directory.CreateDirectory( requestDirectoryPath );

            JsonHelper.ToFile( Path.Combine( result.FullName, "request.json" ), request );

            return result;
        }

        /// <summary>
        /// True if <paramref name="requestId"/> can safely be used as directory name below the route directory.
        /// </summary>
        internal static bool IsValidRequestId( string requestId )
        {
            return !string.IsNullOrWhiteSpace( requestId )
                   && requestId.Length <= 100
                   && requestId.Trim( '.' ).Length > 0
                   && requestId.All( c => char.IsLetterOrDigit( c ) || c == '-' || c == '_' || c == '.' );
        }

        /// <summary>
        /// Write test result file to response directory.
        /// </summary>
        private void WriteTestResultFile( string resultFile, TestRunStateDto stateDto, bool finished )
        {
            if( finished ) {
                if( stateDto.State == TestState.Running ) {
                    stateDto.State = stateDto.Cases.Any( t => t.State == TestState.Failed )
                        ? TestState.Failed
                        : TestState.Passed;
                }
            }
            else {
                stateDto.State = TestState.Running;
            }

            stateDto.Timestamp = DateTime.Now;

            JsonHelper.ToFile( resultFile, stateDto );
        }

        /// <summary>
        /// Write the NUnit test result xml file to response directory.
        /// </summary>
        private void WriteTestResultXmlFile( string resultXmlFile, TestRunStateDto stateDto )
        {
            ResultXmlWriter writer = new ResultXmlWriter( resultXmlFile );
            writer.Write( stateDto );
        }

        /// <summary>
        /// Append <paramref name="message"/> to the summary file. Never throws.
        /// </summary>
        private void LogSummary( string summaryPath, object message )
        {
            TryWrite( "Summary file", () => File.AppendAllText( summaryPath, message + "\n" ) );
        }

        /// <summary>
        /// Execute the write <paramref name="action"/>, retry <paramref name="attempts"/> times. Errors are logged, never thrown.
        /// </summary>
        private static bool TryWrite( string name, Action action, int attempts = 1 )
        {
            for( int attempt = 1; attempt <= attempts; attempt++ ) {
                try {
                    action();
                    return true;
                }
                catch( Exception e ) {
                    if( attempt == attempts ) Log.Error( $"{name} could not be written", e );
                }
            }

            return false;
        }

        #endregion
    }
}
