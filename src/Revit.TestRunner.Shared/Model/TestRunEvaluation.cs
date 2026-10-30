using System.Collections.Generic;
using System.Linq;
using Revit.TestRunner.Shared.Communication;
using Revit.TestRunner.Shared.Dto;

namespace Revit.TestRunner.Shared.Model
{
    /// <summary>
    /// Overall outcome of a test run.
    /// </summary>
    public enum TestRunOutcome
    {
        /// <summary>
        /// All requested tests have been executed, none failed.
        /// </summary>
        Passed,

        /// <summary>
        /// All requested tests have been executed, at least one failed.
        /// </summary>
        TestsFailed,

        /// <summary>
        /// The run did not complete normally (not started, canceled, connection lost, run error)
        /// or not all requested tests have been executed.
        /// </summary>
        Incomplete
    }

    /// <summary>
    /// Evaluation of a finished test run against the requested test cases.
    /// </summary>
    public class TestRunEvaluation
    {
        private TestRunEvaluation()
        {
        }

        public TestRunOutcome Outcome { get; private set; }

        public int RequestedCount { get; private set; }

        public int PassedCount { get; private set; }

        public int FailedCount { get; private set; }

        /// <summary>
        /// Tests not executed by intention (Explicit, Ignore).
        /// </summary>
        public int SkippedCount { get; private set; }

        /// <summary>
        /// Requested tests without a final state (not executed, canceled, missing in the result).
        /// </summary>
        public int NotExecutedCount { get; private set; }

        /// <summary>
        /// Reason, if the outcome is <see cref="TestRunOutcome.Incomplete"/>.
        /// </summary>
        public string Reason { get; private set; }

        /// <summary>
        /// Evaluate <paramref name="finalState"/> (last callback state of the run) against the <paramref name="requestedCases"/>.
        /// </summary>
        public static TestRunEvaluation Evaluate( IReadOnlyCollection<TestCaseDto> requestedCases, TestRunState finalState )
        {
            requestedCases ??= new TestCaseDto[0];

            var result = new TestRunEvaluation { RequestedCount = requestedCases.Count };
            var stateDto = finalState?.StateDto;
            var resultCases = stateDto?.Cases ?? new TestCaseDto[0];

            foreach( var requested in requestedCases ) {
                var test = resultCases.FirstOrDefault( c => c.Id == requested.Id );

                if( test == null || test.State == TestState.Unknown || test.State == TestState.Running || IsCanceledCase( stateDto, test ) ) {
                    result.NotExecutedCount++;
                }
                else if( test.State == TestState.Passed ) {
                    result.PassedCount++;
                }
                else if( test.State == TestState.Failed ) {
                    result.FailedCount++;
                }
                else {
                    result.SkippedCount++;
                }
            }

            if( finalState == null || !finalState.IsCompleted || stateDto == null ) {
                result.SetIncomplete( finalState?.Message ?? "Test run not completed." );
            }
            else if( stateDto.IsCanceled ) {
                result.SetIncomplete( "Test run canceled." );
            }
            else if( stateDto.State != TestState.Passed && stateDto.State != TestState.Failed ) {
                result.SetIncomplete( finalState.Message ?? $"Test run ended in state {stateDto.State}." );
            }
            else if( requestedCases.Count == 0 ) {
                result.SetIncomplete( "No tests requested." );
            }
            else if( result.NotExecutedCount > 0 ) {
                result.SetIncomplete( $"{result.NotExecutedCount} of {result.RequestedCount} tests not executed. {stateDto.Output}".Trim() );
            }
            else if( result.FailedCount > 0 ) {
                result.Outcome = TestRunOutcome.TestsFailed;
            }
            else if( stateDto.State == TestState.Failed ) {
                result.SetIncomplete( string.IsNullOrEmpty( stateDto.Output ) ? "Test run failed." : stateDto.Output );
            }
            else {
                result.Outcome = TestRunOutcome.Passed;
            }

            return result;
        }

        private static bool IsCanceledCase( TestRunStateDto stateDto, TestCaseDto test )
        {
            return stateDto?.IsCanceled == true && test.State == TestState.Ignore && test.Message == "Canceled";
        }

        private void SetIncomplete( string reason )
        {
            Outcome = TestRunOutcome.Incomplete;
            Reason = reason;
        }
    }
}
