using System.Collections.ObjectModel;
using Revit.TestRunner.Shared;
using Revit.TestRunner.Shared.Communication;

namespace Revit.TestRunner.Addin.UI
{
    /// <summary>
    /// Tests of a run with the same test class.
    /// </summary>
    public sealed class TestGroupViewModel : AbstractNotifyPropertyChanged
    {
        internal TestGroupViewModel( string testClass )
        {
            TestClass = testClass;
        }

        public string TestClass { get; }

        public string Name
        {
            get {
                var index = TestClass.LastIndexOf( '.' );
                return index >= 0 ? TestClass.Substring( index + 1 ) : TestClass;
            }
        }

        public string Namespace
        {
            get {
                var index = TestClass.LastIndexOf( '.' );
                return index >= 0 ? TestClass.Substring( 0, index ) : string.Empty;
            }
        }

        public ObservableCollection<TestCaseViewModel> Tests { get; } = new();

        public int Passed => Tests.Count( t => t.State == TestState.Passed );
        public int Failed => Tests.Count( t => t.State == TestState.Failed );
        public bool HasFailed => Failed > 0;

        public string CountText => HasFailed
            ? $"{Failed} of {Tests.Count} failed"
            : $"{Passed}/{Tests.Count} passed";

        internal void SetTests( IReadOnlyList<TestCaseViewModel> tests )
        {
            if( !tests.SequenceEqual( Tests ) ) {
                Tests.Clear();
                foreach( var test in tests ) Tests.Add( test );
            }

            OnPropertyChanged( nameof( Passed ) );
            OnPropertyChanged( nameof( Failed ) );
            OnPropertyChanged( nameof( HasFailed ) );
            OnPropertyChanged( nameof( CountText ) );
        }
    }
}
