using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Revit.TestRunner.Shared;
using Revit.TestRunner.Shared.Communication;
using Revit.TestRunner.Shared.Model;
using Revit.TestRunner.Shared.NUnit;

namespace Revit.TestRunner.App.View.TestTreeView
{
    /// <summary>
    /// Hierarchic ViewModel
    /// </summary>
    public class NodeViewModel : AbstractNotifyPropertyChanged
    {
        #region Members, Constructor

        private bool mIsExpanded;
        private bool? mIsChecked;
        private DateTime mStartTime;
        private DateTime mEndTime;

        // Aggregated values of parent nodes are expensive (whole subtree) and bound many times per row.
        private TestState? mCachedState;
        private string mCachedMessage;
        private TimeSpan? mCachedDuration;
        private bool? mCachedIsChecked;
        private bool mIsCheckedCached;
        private string mTextAddition;

        /// <summary>
        /// Constructor
        /// </summary>
        internal NodeViewModel( NodeModel model )
        {
            // Tree Stuff
            Children = new List<NodeViewModel>();
            IsExpanded = true;
            IsShow = true;
            mIsChecked = false;

            // Test Stuff
            Model = model ?? throw new ArgumentNullException( nameof( model ) );
            Model.PropertyChanged += OnModelPropertyChanged;
        }

        #endregion

        #region Test Properties

        /// <summary>
        /// Get the model.
        /// </summary>
        public NodeModel Model { get; }

        /// <summary>
        /// Get the text.
        /// </summary>
        public string Text => Model.Text;

        /// <summary>
        /// Get the highlight text.
        /// </summary>
        public string Highlight { get; set; }

        public string TextAddition
        {
            get {
                if( mTextAddition != null ) return mTextAddition;

                var result = string.Empty;
                var testCount = Descendents.Count( n => n.Type == TestType.Case );

                if( testCount == 1 ) {
                    result = $"({testCount} test)";
                }
                else if( testCount > 1 ) {
                    result = $"({testCount} tests)";
                }

                return mTextAddition = result;
            }
        }

        /// <summary>
        /// Get the tooltip.
        /// </summary>
        public string ToolTip => Model.Path;

        /// <summary>
        /// Get the full name of the node.
        /// </summary>
        public string FullName => Model.FullName;

        /// <summary>
        /// Get the test type.
        /// </summary>
        public TestType Type => Model.Type;

        /// <summary>
        /// Get the test state.
        /// </summary>
        public TestState State
        {
            get => Children.Count == 0 ? Model.State : mCachedState ??= Model.State;
            set => Model.State = value;
        }

        /// <summary>
        /// Get the end time of the test.
        /// </summary>
        public DateTime StartTime
        {
            get => mStartTime;
            set
            {
                if( value == mStartTime ) return;
                mStartTime = value;
                OnPropertyChanged();
                NotifyResultChanged();
            }
        }

        /// <summary>
        /// Get the start time of the test.
        /// </summary>
        public DateTime EndTime
        {
            get => mEndTime;
            set
            {
                if( value == mEndTime ) return;
                mEndTime = value;
                OnPropertyChanged();
                NotifyResultChanged();
            }
        }

        /// <summary>
        /// Get the test identifier.
        /// </summary>
        public string Id => Model.Id;

        /// <summary>
        /// Get the class name.
        /// </summary>
        public string ClassName => Model.ClassName;

        /// <summary>
        /// Get the message.
        /// </summary>
        public string Message
        {
            get => Children.Count == 0 ? Model.Message : mCachedMessage ??= Model.Message ?? string.Empty;
            set => Model.Message = value;
        }

        /// <summary>
        /// Get the first line of the message for the tree. Null for passed tests.
        /// </summary>
        public string MessageForTree
        {
            get {
                if( State == TestState.Passed || string.IsNullOrEmpty( Message ) ) return null;

                var index = Message.IndexOfAny( new[] { '\r', '\n' } );
                return index >= 0 ? Message.Substring( 0, index ) : Message;
            }
        }

        /// <summary>
        /// Get the StackTrace.
        /// </summary>
        public string StackTrace
        {
            get => Model.StackTrace;
            set => Model.StackTrace = value;
        }

        /// <summary>
        /// Get true if StackTrace is available
        /// </summary>
        public bool HasStackTrace => !string.IsNullOrEmpty( StackTrace );

        /// <summary>
        /// Get the total time of this node and all sub nodes.
        /// </summary>
        public TimeSpan Duration
        {
            get
            {
                if( mCachedDuration.HasValue ) return mCachedDuration.Value;

                var result = TimeSpan.Zero;

                if( Children.Count == 0 ) {
                    var time = EndTime - StartTime;
                    if( Type == TestType.Case && time > TimeSpan.Zero ) result = time;
                }
                else {
                    Children.ForEach( c => result += c.Duration );
                }

                mCachedDuration = result;
                return result;
            }
        }

        #endregion

        #region Commands

        private System.Windows.Input.ICommand mCopyMessageCommand;
        private System.Windows.Input.ICommand mCopyStackTraceCommand;

        /// <summary>
        /// Copy the message to the clipboard.
        /// </summary>
        public System.Windows.Input.ICommand CopyMessageCommand => mCopyMessageCommand ??= new DelegateWpfCommand( () => CopyToClipboard( Message ) );

        /// <summary>
        /// Copy the stack trace to the clipboard.
        /// </summary>
        public System.Windows.Input.ICommand CopyStackTraceCommand => mCopyStackTraceCommand ??= new DelegateWpfCommand( () => CopyToClipboard( StackTrace ) );

        private static void CopyToClipboard( string text )
        {
            if( string.IsNullOrEmpty( text ) ) return;

            try {
                Clipboard.SetText( text );
            }
            catch( System.Runtime.InteropServices.COMException ) {
                // Clipboard is locked by another process.
            }
        }

        #endregion

        #region Tree Stuff - do not change
        #region Tree Properties

        /// <summary>
        /// Get true if this node is checked in the tree.
        /// </summary>
        public bool? IsChecked
        {
            get {
                if( Type == TestType.Case ) {
                    return mIsChecked;
                }
                else {
                    if( mIsCheckedCached ) return mCachedIsChecked;

                    var cases = DescendantsAndMe.Where( n => n.Type == TestType.Case ).ToList();
                    bool? result = null;
                    if( cases.All( c => c.IsChecked == true ) ) result = true;
                    else if( cases.All( c => c.IsChecked == false ) ) result = false;

                    mCachedIsChecked = result;
                    mIsCheckedCached = true;
                    return result;
                }
            }
            set {
                if( Type == TestType.Case ) {
                    if( mIsChecked == (value == true) ) return;
                    mIsChecked = value == true;
                    OnPropertyChanged();
                    Parent?.NotifyCheckedChanged();
                }
                else {
                    var cases = DescendantsAndMe.Where( n => n.Type == TestType.Case ).ToList();
                    cases.ForEach( n => n.IsChecked = value );
                    OnPropertyChanged();
                }
            }
        }

        public NodeViewModel Parent { get; set; }

        private List<NodeViewModel> Children { get; }

        internal IReadOnlyList<NodeViewModel> ChildNodes => Children;

        internal IEnumerable<NodeViewModel> DescendantsAndMe => Descendents.ToList().Append( this );

        internal IEnumerable<NodeViewModel> Descendents
        {
            get {
                var result = new List<NodeViewModel>();

                foreach( NodeViewModel child in Children ) {
                    result.Add( child );
                    result.AddRange( child.Descendents );
                }

                return result;
            }
        }

        public bool IsExpanded
        {
            get => mIsExpanded;
            set {
                if( value != mIsExpanded ) {
                    mIsExpanded = value;

                    foreach( NodeViewModel node in Descendents ) {
                        node.IsShow = value;
                    }

                    OnPropertyChanged();
                }
            }
        }

        public bool IsShow { get; private set; }

        public bool ShowExpandButton => Children.Any();

        public Thickness Margin => new Thickness( GetDeep( this ) * 15, 0, 0, 0 );

        #endregion

        #region Tree Methods

        internal void Add( NodeViewModel child )
        {
            Children.Add( child );
            child.PropertyChanged += OnChildPropertyChanged;
            mTextAddition = null;
            mIsCheckedCached = false;
            mCachedState = null;
            mCachedMessage = null;
            mCachedDuration = null;
        }

        private static int GetDeep( NodeViewModel viewModel, int deep = 0 )
        {
            int result = deep;  // root level -> 0

            if( viewModel.Parent != null ) {
                result = GetDeep( viewModel.Parent, deep + 1 );
            }

            return result;
        }

        private void OnModelPropertyChanged( object sender, System.ComponentModel.PropertyChangedEventArgs e )
        {
            OnPropertyChanged( e );

            switch( e.PropertyName ) {
                case nameof( State ):
                case nameof( Message ):
                    OnPropertyChanged( nameof( MessageForTree ) );
                    Parent?.NotifyResultChanged();
                    break;
                case nameof( StackTrace ):
                    OnPropertyChanged( nameof( HasStackTrace ) );
                    break;
            }
        }

        /// <summary>
        /// Only structural changes (expand/collapse) are forwarded to the root, so the tree can rebuild its flat list.
        /// </summary>
        private void OnChildPropertyChanged( object sender, System.ComponentModel.PropertyChangedEventArgs e )
        {
            if( e.PropertyName == nameof( IsExpanded ) ) {
                OnPropertyChanged( e );
            }
        }

        /// <summary>
        /// Refresh the aggregated result properties of this node and its ancestors.
        /// </summary>
        private void NotifyResultChanged()
        {
            mCachedState = null;
            mCachedMessage = null;
            mCachedDuration = null;

            if( Children.Count > 0 ) {
                OnPropertyChanged( nameof( State ) );
                OnPropertyChanged( nameof( Message ) );
                OnPropertyChanged( nameof( MessageForTree ) );
            }

            OnPropertyChanged( nameof( Duration ) );
            Parent?.NotifyResultChanged();
        }

        /// <summary>
        /// Refresh the aggregated checked state of this node and its ancestors.
        /// </summary>
        private void NotifyCheckedChanged()
        {
            mIsCheckedCached = false;
            OnPropertyChanged( nameof( IsChecked ) );
            Parent?.NotifyCheckedChanged();
        }

        internal void Reset()
        {
            State = TestState.Unknown;
            Message = string.Empty;
            StackTrace = string.Empty;
        }

        public override string ToString()
        {
            const string offset = "  ";
            string result = string.Empty;

            for( int i = 0; i < GetDeep( this ); i++ ) {
                result += offset;
            }

            result += $"{Text} [{Text}]";

            return result;
        }

        #endregion 
        #endregion
    }
}
