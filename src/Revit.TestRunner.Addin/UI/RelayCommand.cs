using System.Windows.Input;

namespace Revit.TestRunner.Addin.UI
{
    /// <summary>
    /// Command forwarding execution and availability to delegates.
    /// </summary>
    internal sealed class RelayCommand : ICommand
    {
        private readonly Action mExecute;
        private readonly Func<bool> mCanExecute;

        public RelayCommand( Action execute, Func<bool> canExecute = null )
        {
            mExecute = execute ?? throw new ArgumentNullException( nameof( execute ) );
            mCanExecute = canExecute;
        }

        public event EventHandler CanExecuteChanged
        {
            add { if( mCanExecute != null ) CommandManager.RequerySuggested += value; }
            remove { if( mCanExecute != null ) CommandManager.RequerySuggested -= value; }
        }

        public bool CanExecute( object parameter ) => mCanExecute == null || mCanExecute();

        public void Execute( object parameter ) => mExecute();
    }
}
