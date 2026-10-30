using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Revit.TestRunner.Shared;
using Revit.TestRunner.Shared.Communication;
using Revit.TestRunner.Shared.Dto;

namespace Revit.TestRunner.Addin.Server
{
    /// <summary>
    /// Summary of a test run, read from its run directory.
    /// </summary>
    internal sealed class RunInfo
    {
        public string Id { get; init; }
        public string Directory { get; init; }
        public string ClientName { get; init; }
        public string ClientVersion { get; init; }
        public DateTime? StartTime { get; init; }
        public DateTime? EndTime { get; init; }
        public TestState State { get; init; }
        public int Total { get; init; }
        public int Passed { get; init; }
        public int Failed { get; init; }
        public int Skipped { get; init; }

        /// <summary>
        /// Tests without result, e.g. the run has been aborted by an error.
        /// </summary>
        public int NotRun { get; init; }

        /// <summary>
        /// True if the run has been canceled.
        /// </summary>
        public bool IsCanceled { get; init; }

        /// <summary>
        /// Error of the run itself (not of a single test), null if none.
        /// </summary>
        public string Error { get; init; }

        /// <summary>
        /// Test cases with their current state.
        /// </summary>
        public TestCaseDto[] Cases { get; init; } = Array.Empty<TestCaseDto>();

        /// <summary>
        /// Test cases as requested, used to run them again. Empty if the request is not available.
        /// </summary>
        public TestCaseDto[] RequestCases { get; init; } = Array.Empty<TestCaseDto>();
    }

    /// <summary>
    /// Reads the latest test runs from the run directories (see <see cref="RunnerController.TestDirectory"/>).
    /// Results of unchanged runs are cached. Not thread safe, call it serialized.
    /// </summary>
    internal sealed class RunHistoryReader
    {
        private const string RequestFile = "request.json";

        private readonly string mTestDirectory;
        private readonly Dictionary<string, (DateTime ResultWriteTime, RunInfo Info)> mCache = new( StringComparer.OrdinalIgnoreCase );
        private readonly Dictionary<string, TestRequestDto> mRequestCache = new( StringComparer.OrdinalIgnoreCase );

        public RunHistoryReader( string testDirectory )
        {
            mTestDirectory = testDirectory;
        }

        /// <summary>
        /// Read the latest runs, newest first.
        /// </summary>
        public IReadOnlyList<RunInfo> Read( int maxCount )
        {
            var directory = new DirectoryInfo( mTestDirectory );
            if( !directory.Exists ) return Array.Empty<RunInfo>();

            // the request file is written once when the run starts, its time is the best start time hint
            var runDirectories = directory.EnumerateDirectories()
                .Select( d => (Directory: d, Started: GetStartHint( d )) )
                .OrderByDescending( d => d.Started )
                .Take( maxCount )
                .Select( d => d.Directory )
                .ToList();

            var result = new List<RunInfo>( runDirectories.Count );

            foreach( var runDirectory in runDirectories ) {
                var info = ReadRun( runDirectory );
                if( info != null ) result.Add( info );
            }

            // drop cache entries of runs no longer in the list
            var ids = new HashSet<string>( runDirectories.Select( d => d.Name ), StringComparer.OrdinalIgnoreCase );
            foreach( var key in mCache.Keys.Where( k => !ids.Contains( k ) ).ToList() ) mCache.Remove( key );
            foreach( var key in mRequestCache.Keys.Where( k => !ids.Contains( k ) ).ToList() ) mRequestCache.Remove( key );

            return result
                .OrderByDescending( r => r.StartTime?.ToUniversalTime() ?? DateTime.MinValue )
                .ThenByDescending( r => r.Id, StringComparer.OrdinalIgnoreCase )
                .ToList();
        }

        /// <summary>
        /// Delete the run directory. Only directories inside the test directory are deleted.
        /// </summary>
        public void Delete( string runDirectory )
        {
            var directory = new DirectoryInfo( runDirectory );
            var parent = directory.Parent?.FullName.TrimEnd( Path.DirectorySeparatorChar );
            var testDirectory = Path.GetFullPath( mTestDirectory ).TrimEnd( Path.DirectorySeparatorChar );

            if( !string.Equals( parent, testDirectory, StringComparison.OrdinalIgnoreCase ) ) {
                throw new InvalidOperationException( $"'{runDirectory}' is not a test run directory." );
            }

            if( directory.Exists ) directory.Delete( true );
        }

        private static DateTime GetStartHint( DirectoryInfo runDirectory )
        {
            try {
                var requestFile = new FileInfo( Path.Combine( runDirectory.FullName, RequestFile ) );
                return requestFile.Exists ? requestFile.LastWriteTimeUtc : runDirectory.CreationTimeUtc;
            }
            catch {
                return runDirectory.CreationTimeUtc;
            }
        }

        private RunInfo ReadRun( DirectoryInfo runDirectory )
        {
            try {
                var resultFile = new FileInfo( Path.Combine( runDirectory.FullName, FileNames.RunResult ) );
                var resultWriteTime = resultFile.Exists ? resultFile.LastWriteTimeUtc : DateTime.MinValue;

                if( mCache.TryGetValue( runDirectory.Name, out var cached ) && cached.ResultWriteTime == resultWriteTime ) {
                    return cached.Info;
                }

                var request = ReadRequest( runDirectory );
                var state = resultFile.Exists ? JsonHelper.FromFile<TestRunStateDto>( resultFile.FullName ) : null;
                var cases = state?.Cases ?? request?.Cases ?? Array.Empty<TestCaseDto>();

                var info = new RunInfo {
                    Id = runDirectory.Name,
                    Directory = runDirectory.FullName,
                    ClientName = request?.ClientName,
                    ClientVersion = request?.ClientVersion,
                    StartTime = state != null && state.StartTime != default ? state.StartTime : GetStartHint( runDirectory ),
                    EndTime = state != null && state.EndTime != default ? state.EndTime : null,
                    State = state?.State ?? TestState.Unknown,
                    Total = cases.Length,
                    Passed = cases.Count( c => c.State == TestState.Passed ),
                    Failed = cases.Count( c => c.State == TestState.Failed ),
                    Skipped = cases.Count( c => c.State == TestState.Explicit || c.State == TestState.Ignore ),
                    NotRun = cases.Count( c => c.State == TestState.Unknown || c.State == TestState.Running ),
                    IsCanceled = state?.IsCanceled == true,
                    Error = string.IsNullOrWhiteSpace( state?.Output ) || state.IsCanceled ? null : state.Output.Trim(),
                    Cases = cases,
                    RequestCases = request?.Cases ?? Array.Empty<TestCaseDto>()
                };

                mCache[runDirectory.Name] = (resultWriteTime, info);

                return info;
            }
            catch( Exception e ) {
                // a running test run may be writing the file right now, try again next time
                Log.Debug( $"Run '{runDirectory.Name}' could not be read: {e.Message}" );
                return mCache.TryGetValue( runDirectory.Name, out var previous ) ? previous.Info : null;
            }
        }

        private TestRequestDto ReadRequest( DirectoryInfo runDirectory )
        {
            if( mRequestCache.TryGetValue( runDirectory.Name, out var request ) ) return request;

            request = JsonHelper.FromFile<TestRequestDto>( Path.Combine( runDirectory.FullName, RequestFile ) );
            if( request != null ) mRequestCache[runDirectory.Name] = request;

            return request;
        }
    }
}
