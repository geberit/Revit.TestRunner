using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Autodesk.Revit.UI;
using Revit.TestRunner.Shared.Communication;
using Revit.TestRunner.Shared.Dto;

namespace Revit.TestRunner.Runner
{
    /// <summary>
    /// This Runner runs the corresponding Test using Reflection.
    /// </summary>
    public class ReflectionRunner
    {
        private readonly UIApplication mUiApplication;

        /// <summary>
        /// Constructor
        /// </summary>
        public ReflectionRunner( UIApplication uiApplication )
        {
            mUiApplication = uiApplication;
        }

        /// <summary>
        /// Execute a Group of tests, where the group key is the test class name.
        /// A single instance for the test class is created, and all tests are executed.
        /// After each test, <paramref name="updateAction"/> if called
        /// </summary>
        internal async Task RunTestClassGroup( IGrouping<string, TestCaseDto> testClassGroup, bool isSingleTest, Action<TestCaseDto, bool> updateAction, Func<bool> isCanceled = null )
        {
            if( !testClassGroup.Any() ) return;

            TestInstance instance = null;
            Exception setupError = null;

            // A failing test class (not loadable, failing constructor or OneTimeSetUp) must only fail its own tests.
            try {
                updateAction( testClassGroup.First(), false );
                instance = new TestInstance( testClassGroup.First().AssemblyPath, testClassGroup.Key );
                await instance.CreateTestInstance( mUiApplication );
            }
            catch( Exception e ) {
                setupError = e.InnerException ?? e;
                Log.Error( $"> {testClassGroup.Key} - {setupError.Message}", setupError );
            }

            // run tests
            foreach( TestCaseDto test in testClassGroup ) {
                if( isCanceled?.Invoke() == true ) {
                    MarkCanceled( test );
                    updateAction( test, true );
                    continue;
                }

                Log.Info( $"Test Case {test.TestClass}.{test.MethodName}" );

                // Capture the console output of the test. Synchronized, because tests may write from other threads.
                var originalOut = Console.Out;
                var originalError = Console.Error;
                var sw = new StringWriter();
                var consoleWriter = TextWriter.Synchronized( sw );
                Console.SetOut( consoleWriter );
                Console.SetError( consoleWriter );
                string consoleString = string.Empty;

                try {
                    test.StartTime = DateTime.Now;
                    test.State = TestState.Running;

                    if( setupError != null ) {
                        test.State = TestState.Failed;
                        test.Message = $"Exception in OneTimeSetup: {setupError.Message}";
                        test.StackTrace = setupError.StackTrace;
                        continue;
                    }

                    if( !ValidateProperties( test ) || !ValidateEnvironment( test, instance, isSingleTest ) ) {
                        Log.Error( $"> {test.State}: {test.Message}" );
                        continue;
                    }

                    updateAction( test, false );

                    await instance.ExecuteTestMethod( test.MethodName );

                    test.State = TestState.Passed;
                    consoleString = sw.ToString();

                    Log.Info( $"> {test.State}: {test.Message}" );
                }
                catch( Exception e ) {
                    test.State = TestState.Failed;
                    consoleString = sw.ToString();

                    Exception toLogEx = e.InnerException ?? e;

                    Log.Error( $"> {test.State}: {e.Message}", toLogEx );
                    test.Message = toLogEx.Message;
                    test.StackTrace = toLogEx.StackTrace;
                }
                finally {
                    Console.SetOut( originalOut );
                    Console.SetError( originalError );

                    test.EndTime = DateTime.Now;

                    test.Message += "\n" + consoleString;
                    test.Message = test.Message.Trim( '\n' );

                    updateAction( test, true );
                }
            }

            if( instance?.Instance == null ) return;

            try {
                await instance.DisposeTestInstance();
            }
            catch( Exception e ) {
                Log.Error( $"> {testClassGroup.Key} - {e.Message}", e );
            }
        }

        /// <summary>
        /// Message of test cases not executed because the run has been canceled.
        /// </summary>
        internal const string CanceledMessage = "Canceled";

        /// <summary>
        /// Mark a not executed <paramref name="test"/> as canceled.
        /// </summary>
        internal static void MarkCanceled( TestCaseDto test )
        {
            test.State = TestState.Ignore;
            test.Message = CanceledMessage;
            test.StackTrace = null;
        }

        /// <summary>
        /// Validate the input <paramref name="test"/> for correct environment against the instance and run.
        /// </summary>
        private bool ValidateEnvironment( TestCaseDto test, TestInstance instance, bool isSingleTest )
        {
            var state = instance.AnalyzeTestMethod( test.MethodName, isSingleTest );

            if( state == TestState.Ignore ) {
                test.State = TestState.Ignore;
                test.Message = "Test is marked as Ignore";
            }
            else if( state == TestState.Explicit ) {
                test.State = TestState.Explicit;
                test.Message = "Test is marked as Explicit";
            }

            return string.IsNullOrEmpty( test.Message );
        }

        /// <summary>
        /// Validate the input <paramref name="test"/> for correct properties.
        /// </summary>
        private bool ValidateProperties( TestCaseDto test )
        {
            if( string.IsNullOrEmpty( test.Id ) ) test.Message = "Missing ID";
            if( string.IsNullOrEmpty( test.AssemblyPath ) ) test.Message = "Missing AssemblyPath";
            if( string.IsNullOrEmpty( test.TestClass ) ) test.Message = "Missing ClassName";
            if( string.IsNullOrEmpty( test.MethodName ) ) test.Message = "Missing MethodName";
            if( test.State != TestState.Unknown && test.State != TestState.Running ) test.Message = $"Test not in State '{TestState.Unknown}'";

            if( !string.IsNullOrEmpty( test.Message ) ) {
                test.State = TestState.Failed;
            }

            return string.IsNullOrEmpty( test.Message );
        }
    }
}
