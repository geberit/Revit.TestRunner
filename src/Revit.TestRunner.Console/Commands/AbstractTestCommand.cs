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
        /// Execute Command.
        /// </summary>
        public virtual void Execute()
        {
            System.Console.WriteLine( $"App dir '{FileNames.WatchDirectory}'" );
        }

        /// <summary>
        /// Create a client configured by the command line options.
        /// </summary>
        protected TestRunnerClient CreateClient()
        {
            return new TestRunnerClient( ConsoleConstants.ProgramName, ConsoleConstants.ProgramVersion ) {
                StartupTimeout = TimeSpan.FromSeconds( Math.Max( 1, StartupTimeoutSeconds ) )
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
        /// Run specified Tests. Returns true if all tests passed.
        /// </summary>
        protected async Task<bool> RunTests( IEnumerable<TestCaseDto> cases, TestRunnerClient client = null )
        {
            System.Console.WriteLine( $"Start test run {DateTime.Now}; preferred on Revit {RevitVersion}" );
            System.Console.WriteLine();
            TimeSpan duration = TimeSpan.Zero;

            var complete = new List<TestCaseDto>();
            if( client == null )
                client = CreateClient();

            await client.StartTestRunAsync( cases, RevitVersion.ToString(), RevitLanguage, result => {
                try {
                    if( result.StateDto != null ) {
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

            int passedCount = complete.Count( t => t.State == TestState.Passed );
            int completeCount = complete.Count( t => t.State == TestState.Passed || t.State == TestState.Failed );
            double percent = completeCount > 0 ? Math.Round( 100 * (double)passedCount / completeCount ) : 0;

            System.Console.WriteLine();
            System.Console.WriteLine( $"Run finished - duration {duration:g} - {passedCount} of {completeCount} Tests passed ({percent}%)" );
            return completeCount > 0 && passedCount == completeCount;
        }
    }
}