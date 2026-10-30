using System.Linq;
using NUnit.Framework;
using Revit.TestRunner.Shared.Communication;
using Revit.TestRunner.Shared.Dto;
using Revit.TestRunner.Shared.Model;

namespace Revit.TestRunner.Test.Model
{
    [TestFixture]
    public class TestRunEvaluationTest
    {
        private static TestCaseDto[] Requested( int count ) => Enumerable.Range( 1, count )
            .Select( i => new TestCaseDto { Id = i.ToString(), TestClass = "C", MethodName = "M" + i } )
            .ToArray();

        private static TestRunState Final( TestState runState, params TestState[] caseStates )
        {
            var dto = new TestRunStateDto {
                State = runState,
                Cases = caseStates.Select( ( s, i ) => new TestCaseDto { Id = ( i + 1 ).ToString(), State = s } ).ToArray()
            };

            return new TestRunState( dto, true );
        }

        [Test]
        public void AllPassed_IsPassed()
        {
            var result = TestRunEvaluation.Evaluate( Requested( 3 ), Final( TestState.Passed, TestState.Passed, TestState.Explicit, TestState.Ignore ) );

            Assert.That( result.Outcome, Is.EqualTo( TestRunOutcome.Passed ) );
            Assert.That( result.PassedCount, Is.EqualTo( 1 ) );
            Assert.That( result.SkippedCount, Is.EqualTo( 2 ) );
        }

        [Test]
        public void OneFailed_IsTestsFailed()
        {
            var result = TestRunEvaluation.Evaluate( Requested( 2 ), Final( TestState.Failed, TestState.Passed, TestState.Failed ) );

            Assert.That( result.Outcome, Is.EqualTo( TestRunOutcome.TestsFailed ) );
            Assert.That( result.FailedCount, Is.EqualTo( 1 ) );
        }

        [Test]
        public void NotAllExecuted_IsIncomplete()
        {
            var result = TestRunEvaluation.Evaluate( Requested( 3 ), Final( TestState.Passed, TestState.Passed, TestState.Unknown ) );

            Assert.That( result.Outcome, Is.EqualTo( TestRunOutcome.Incomplete ) );
            Assert.That( result.NotExecutedCount, Is.EqualTo( 2 ) );
        }

        [Test]
        public void ConnectionLost_IsIncomplete()
        {
            var running = Final( TestState.Running, TestState.Passed, TestState.Passed );
            var lost = new TestRunState( running.StateDto, true ) { Message = "Connection lost!" };

            var result = TestRunEvaluation.Evaluate( Requested( 2 ), lost );

            Assert.That( result.Outcome, Is.EqualTo( TestRunOutcome.Incomplete ) );
            Assert.That( result.Reason, Is.EqualTo( "Connection lost!" ) );
        }

        [Test]
        public void NoFinalState_IsIncomplete()
        {
            Assert.That( TestRunEvaluation.Evaluate( Requested( 1 ), null ).Outcome, Is.EqualTo( TestRunOutcome.Incomplete ) );
            Assert.That( TestRunEvaluation.Evaluate( Requested( 1 ), new TestRunState( null, true ) { Message = "Timeout" } ).Reason, Is.EqualTo( "Timeout" ) );
        }

        [Test]
        public void Canceled_IsIncomplete()
        {
            var final = Final( TestState.Passed, TestState.Passed, TestState.Ignore );
            final.StateDto.IsCanceled = true;
            final.StateDto.Cases[1].Message = "Canceled";

            var result = TestRunEvaluation.Evaluate( Requested( 2 ), final );

            Assert.That( result.Outcome, Is.EqualTo( TestRunOutcome.Incomplete ) );
            Assert.That( result.NotExecutedCount, Is.EqualTo( 1 ) );
        }

        [Test]
        public void RunErrorWithoutFailedTest_IsIncomplete()
        {
            var final = Final( TestState.Failed, TestState.Passed );
            final.StateDto.Output = "Case Id must be unique!";

            var result = TestRunEvaluation.Evaluate( Requested( 1 ), final );

            Assert.That( result.Outcome, Is.EqualTo( TestRunOutcome.Incomplete ) );
            Assert.That( result.Reason, Is.EqualTo( "Case Id must be unique!" ) );
        }

        [Test]
        public void NoRequestedTests_IsIncomplete()
        {
            Assert.That( TestRunEvaluation.Evaluate( Requested( 0 ), Final( TestState.Passed ) ).Outcome, Is.EqualTo( TestRunOutcome.Incomplete ) );
        }
    }
}
