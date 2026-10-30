using System.Windows;
using Revit.TestRunner.Shared.Dto;

namespace Revit.TestRunner.Addin.UI
{
    /// <summary>
    /// Access to the add-in service for the view models.
    /// </summary>
    internal interface ITestRunnerService
    {
        /// <summary>
        /// Current service state, null if the service is not running.
        /// </summary>
        HomeDto GetStatus();

        /// <summary>
        /// Queue a test request. The callback receives the response, also in case of an error.
        /// </summary>
        void EnqueueTestRequest( TestRequestDto request, Action<TestResponseDto> callback );

        /// <summary>
        /// Request the cancellation of the current test run. Returns false if no run is in progress.
        /// </summary>
        bool CancelCurrentRun();
    }

    /// <summary>
    /// User interaction for the view models.
    /// </summary>
    internal interface IDialogService
    {
        bool Confirm( string title, string message );
    }

    internal sealed class MessageBoxDialogService : IDialogService
    {
        public bool Confirm( string title, string message )
        {
            return MessageBox.Show( message, title, MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel ) == MessageBoxResult.OK;
        }
    }
}
