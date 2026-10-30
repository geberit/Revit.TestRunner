using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows.Input;
using Revit.TestRunner.Shared;

namespace Revit.TestRunner.App.View.TestTreeView
{
    /// <summary>
    /// ViewModel für die PropertyTree View
    /// </summary>
    public class TreeViewModel : AbstractNotifyPropertyChanged
    {
        #region Members, Constructor

        private NodeViewModel mSelectedNode;
        private string mFilter;

        /// <summary>
        /// Constructor
        /// </summary>
        internal TreeViewModel()
        {
            RootObjects = new List<NodeViewModel>();
            ObjectTree = new ObservableCollection<NodeViewModel>();
            mFilter = string.Empty;
        }

        #endregion

        #region Properties

        /// <summary>
        /// Gibt die Anzuzeigenden Objekte zurück. Es befinden sich nur die sichtbaren Objekte in der Collection.
        /// </summary>
        public ObservableCollection<NodeViewModel> ObjectTree { get; set; }

        /// <summary>
        /// Git die Liste der Root Objekte zurück.
        /// </summary>
        private List<NodeViewModel> RootObjects { get; }

        /// <summary>
        /// Gibt den selektierten Node zurück.
        /// </summary>
        public NodeViewModel SelectedNode
        {
            get => mSelectedNode;
            set
            {
                if( Equals( value, mSelectedNode ) ) return;
                mSelectedNode = value;
                OnPropertyChanged();
            }
        }

        internal bool HasObjects => ObjectTree.Count > 0;

        /// <summary>
        /// Get true if a filter is set.
        /// </summary>
        public bool HasFilter => !string.IsNullOrEmpty( Filter );

        /// <summary>
        /// Get all test cases of the tree, independent of filter and expand state.
        /// </summary>
        internal IEnumerable<NodeViewModel> AllCases => RootObjects
            .SelectMany( r => r.DescendantsAndMe )
            .Where( n => n.Type == Shared.NUnit.TestType.Case );

        /// <summary>
        /// Raised if the state, duration or checked state of any test changed.
        /// </summary>
        internal event EventHandler ResultsChanged;

        /// <summary>
        /// Filter String
        /// </summary>
        public string Filter
        {
            get => mFilter;
            set
            {
                if( value == mFilter ) return;
                mFilter = value;
                OnPropertyChanged( () => Filter );
                OnPropertyChanged( nameof( HasFilter ) );

                TreeAsFlatList();
            }
        }

        #endregion

        #region Methods

        /// <summary>
        /// Fügt dem TreeView ein neues Root-Objekt hinzu.
        /// </summary>
        internal void AddRootObject( NodeViewModel root, bool isExpanded )
        {
            root.IsExpanded = isExpanded;
            root.PropertyChanged += OnRootPropertyChanged;
            RootObjects.Add( root );

            TreeAsFlatList();

            OnPropertyChangedAll();
            ResultsChanged?.Invoke( this, EventArgs.Empty );
        }

        internal void Clear()
        {
            RootObjects.ForEach( r => r.PropertyChanged -= OnRootPropertyChanged );
            RootObjects.Clear();
            ResultsChanged?.Invoke( this, EventArgs.Empty );
        }

        #endregion

        #region Commands

        private ICommand mClearFilterCommand;

        public ICommand ClearFilterCommand => mClearFilterCommand ??= new DelegateWpfCommand( () => Filter = string.Empty );

        private ICommand mClearSelectionCommand;

        /// <summary>
        /// Deselect the selected node, which hides the detail panel.
        /// </summary>
        public ICommand ClearSelectionCommand => mClearSelectionCommand ??= new DelegateWpfCommand( () => SelectedNode = null );

        #endregion

        #region Methods

        /// <summary>
        /// Für alle Root Objekte werden deren Children in eine flache Liste 
        /// </summary>
        private void TreeAsFlatList()
        {
            var selected = SelectedNode;
            var filter = Filter?.ToLowerInvariant() ?? string.Empty;
            var list = new List<NodeViewModel>();

            foreach( NodeViewModel rootObject in RootObjects ) {
                list.Add( rootObject );
                AddVisibleDescendants( rootObject, filter, list );
            }

            ObjectTree.Clear();

            foreach( var node in list ) {
                node.Highlight = Filter;
                ObjectTree.Add( node );
            }

            SelectedNode = selected != null && list.Contains( selected ) ? selected : null;
        }

        /// <summary>
        /// Add all shown descendants of <paramref name="parent"/> which match the filter or contain a matching node.
        /// </summary>
        private static void AddVisibleDescendants( NodeViewModel parent, string filter, List<NodeViewModel> list )
        {
            foreach( var child in parent.ChildNodes ) {
                if( !child.IsShow || !ContainsMatch( child, filter ) ) continue;

                list.Add( child );
                AddVisibleDescendants( child, filter, list );
            }
        }

        private static bool ContainsMatch( NodeViewModel node, string filter )
        {
            if( string.IsNullOrEmpty( filter ) ) return true;
            if( node.FullName?.ToLowerInvariant().Contains( filter ) == true ) return true;

            return node.ChildNodes.Any( c => ContainsMatch( c, filter ) );
        }

        /// <summary>
        /// EventHandler für Property Changed der Root Objekte
        /// </summary>
        private void OnRootPropertyChanged( object sender, PropertyChangedEventArgs e )
        {
            switch( e.PropertyName ) {
                case nameof( NodeViewModel.IsExpanded ):
                    TreeAsFlatList();
                    break;
                case nameof( NodeViewModel.State ):
                case nameof( NodeViewModel.Duration ):
                case nameof( NodeViewModel.IsChecked ):
                    ResultsChanged?.Invoke( this, EventArgs.Empty );
                    break;
            }
        }

        #endregion
    }
}