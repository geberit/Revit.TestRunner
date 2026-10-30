using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommandLine;
using Revit.TestRunner.Shared;
using Revit.TestRunner.Shared.Communication;
using Revit.TestRunner.Shared.Dto;
using Revit.TestRunner.Shared.Model;

namespace Revit.TestRunner.Console.Commands
{
    /// <summary>
    /// Acbstract Command for run tests.
    /// </summary>
    public abstract class AbstractTestCommand : ICommand
    {
        /// <summary>
        /// Preferred Revit Version.
        /// </summary>
        [Option( 'r', "revit", Default = 2026, HelpText = "Start Revit in Version" )]
        public int RevitVersion { get; set; }

        /// <summary>
        /// Preferred Revit Language.
        /// </summary>
        [Option( 'l', "language", Default = "", HelpText = "Start Revit with language" )]
        public string RevitLanguage { get; set; }

        /// <summary>
        /// Max time in seconds to wait for Revit startup.
        /// </summary>
        [Option( 't', "timeout", Default = 300, HelpText = "Max seconds to wait until Revit is started and the Revit.TestRunner service is ready" )]
        public int StartupTimeoutSeconds { get; set; }

        /// <summary>
        /// Max time in seconds without progress of the test run (a single test hangs or Revit is blocked).
        /// </summary>
        [Option( "test-timeout", Default = 1800, HelpText = "Max seconds without progress of the test run (e.g. a hanging test or a blocking dialog). The run is aborted as incomplete. 0 disables" )]
        public int TestTimeoutSeconds { get; set; }

        /// <summary>
        /// Max time in seconds for the whole test run.
        /// </summary>
        [Option( "run-timeout", Default = 0, HelpText = "Max seconds for the whole test run. The run is aborted as incomplete. 0 disables" )]
        public int RunTimeoutSeconds { get; set; }

        /// <summary>
        /// Execute Command. Returns the exit code, see <see cref="ExitCodes"/>.
        /// </summary>
        public virtual int Execute()
        {
            System.Console.WriteLine( $"App dir '{FileNames.WatchDirectory}'" );
            return ExitCodes.Success;
        }

        /// <summary>
        /// Create a client configured by the command line options.
        /// </summary>
        protected TestRunnerClient CreateClient()
        {
            return new TestRunnerClient( ConsoleConstants.ProgramName, ConsoleConstants.ProgramVersion ) {
                StartupTimeout = TimeSpan.FromSeconds( Math.Max( 1, StartupTimeoutSeconds ) ),
                TestInactivityTimeout = TestTimeoutSeconds > 0 ? TimeSpan.FromSeconds( TestTimeoutSeconds ) : null,
                RunTimeout = RunTimeoutSeconds > 0 ? TimeSpan.FromSeconds( RunTimeoutSeconds ) : null
            };
        }

        /// <summary>
        /// Validate File existance. Write to console if not.
        /// </summary>
        protected bool FileExist( string filePath )
        {
            bool result = false;
            if( !string.IsNullOrEmpty( filePath ) && File.Exists( filePath ) ) {
                result = true;
            }
            else {
                System.Console.WriteLine( "Input file not found!" );
            }

            return result;
        }

        /// <summary>
        /// Run specified Tests. Returns the exit code, see <see cref="ExitCodes"/>.
        /// </summary>
        protected async Task<int> RunTests( IEnumerable<TestCaseDto> cases, TestRunnerClient client = null )
        {
            System.Console.WriteLine( $"Start test run {DateTime.Now}; preferred on Revit {RevitVersion}" );
            System.Console.WriteLine();
            TimeSpan duration = TimeSpan.Zero;

            var requestedCases = cases?.ToArray() ?? new TestCaseDto[0];
            var complete = new List<TestCaseDto>();
            TestRunState finalState = null;

            if( client == null )
                client = CreateClient();

            await client.StartTestRunAsync( requestedCases, RevitVersion.ToString(), RevitLanguage, result => {
                try {
                    if( result.IsCompleted ) finalState = result;

                    if( result.StateDto?.Cases != null ) {
                        foreach( var test in result.StateDto.Cases.Where( c => c.State != TestState.Unknown && c.State != TestState.Running ) ) {
                            if( complete.All( t => t.Id != test.Id ) ) {
                                complete.Add( test );

                                string testString = $"{test.Id,-8} Test {test.State,-7} - {test.TestClass}.{test.MethodName}";

                                System.Console.WriteLine( testString );
                                if( !string.IsNullOrEmpty( test.Message ) ) System.Console.WriteLine( $"\t{test.Message}" );
                                if( !string.IsNullOrEmpty( test.StackTrace ) ) System.Console.WriteLine( $"\t{test.StackTrace}" );

                                duration = result.Duration;
                            }
                        }
                    }

                    if( result.IsCompleted && !string.IsNullOrEmpty( result.Message ) ) {
                        System.Console.WriteLine( result.Message );
                    }
                }
                catch( Exception e ) {
                    System.Console.WriteLine( $"Callback Exception: {e}" );
                }
            }, CancellationToken.None );

            var evaluation = TestRunEvaluation.Evaluate( requestedCases, finalState );
            int completeCount = evaluation.PassedCount + evaluation.FailedCount;
            double percent = completeCount > 0 ? Math.Round( 100 * (double)evaluation.PassedCount / completeCount ) : 0;

            System.Console.WriteLine();
            System.Console.WriteLine( $"Run finished - duration {duration:g} - {evaluation.PassedCount} of {completeCount} Tests passed ({percent}%)"
                                      + $", {evaluation.SkippedCount} skipped, {evaluation.NotExecutedCount} not executed" );

            switch( evaluation.Outcome ) {
                case TestRunOutcome.Passed:
                    return ExitCodes.Success;
                case TestRunOutcome.TestsFailed:
                    return ExitCodes.TestsFailed;
                default:
                    System.Console.WriteLine( $"Test run incomplete: {evaluation.Reason}" );
                    return ExitCodes.RunIncomplete;
            }
        }
    }
}
