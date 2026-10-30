using Revit.TestRunner.Shared;
using Revit.TestRunner.Shared.Communication;
using Revit.TestRunner.Shared.Dto;

namespace Revit.TestRunner.Addin.UI
{
    /// <summary>
    /// A test case of a run.
    /// </summary>
    public sealed class TestCaseViewModel : AbstractNotifyPropertyChanged
    {
        private const int MessageLines = 3;

        private TestCaseDto mCase;
        private bool mRunFinished;

        internal TestCaseViewModel( TestCaseDto testCase, bool runFinished )
        {
            mCase = testCase;
            mRunFinished = runFinished;
        }

        public string Id => mCase.Id;

        public string TestClass => mCase.TestClass ?? string.Empty;

        /// <summary>
        /// State, <see cref="TestState.Unknown"/> of a finished run means the test has not been executed.
        /// </summary>
        public TestState State => mCase.State;

        public bool IsNotRun => mRunFinished && ( mCase.State == TestState.Unknown || mCase.State == TestState.Running );

        public string StateText => mCase.State switch {
            TestState.Unknown or TestState.Running when mRunFinished => "Not run",
            TestState.Unknown => "Pending",
            TestState.Ignore => "Ignored",
            _ => mCase.State.ToString()
        };

        public string MethodName => mCase.MethodName;

        public string FullName => $"{mCase.TestClass}.{mCase.MethodName}";

        /// <summary>
        /// Failure message, only shown for failed tests. Messages of other tests (e.g. log output) are in the tooltip.
        /// </summary>
        public bool ShowMessage => mCase.State == TestState.Failed && !string.IsNullOrWhiteSpace( mCase.Message );

        public string MessageSummary
        {
            get {
                if( string.IsNullOrWhiteSpace( mCase.Message ) ) return string.Empty;

                var lines = mCase.Message.Trim().Split( '\n' ).Select( l => l.TrimEnd( '\r' ) ).Where( l => l.Trim().Length > 0 ).ToList();
                var summary = string.Join( "\n", lines.Take( MessageLines ) );
                return lines.Count > MessageLines ? summary + " …" : summary;
            }
        }

        public string DurationText => mCase.StartTime != default && mCase.EndTime != default
            ? RunViewModel.Format( mCase.EndTime - mCase.StartTime )
            : string.Empty;

        public string ToolTip
        {
            get {
                var text = $"{FullName}\n{StateText}\n{mCase.AssemblyPath}";
                if( !string.IsNullOrWhiteSpace( mCase.Message ) ) text += $"\n\n{Shorten( mCase.Message.Trim() )}";
                if( !string.IsNullOrWhiteSpace( mCase.StackTrace ) ) text += $"\n\n{Shorten( mCase.StackTrace.Trim() )}";
                return text;
            }
        }

        internal void Update( TestCaseDto testCase, bool runFinished )
        {
            if( ReferenceEquals( mCase, testCase ) && mRunFinished == runFinished ) return;

            mCase = testCase;
            mRunFinished = runFinished;
            OnPropertyChangedAll();
        }

        private static string Shorten( string text ) => text.Length > 2000 ? text.Substring( 0, 2000 ) + " …" : text;
    }
}
