using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Revit.TestRunner.Addin.UI;

namespace Revit.TestRunner.Commands
{
    /// <summary>
    /// Ribbon command, opens the Test Runner dialog.
    /// </summary>
    [Transaction( TransactionMode.ReadOnly )]
    public class OpenCommand : IExternalCommand
    {
        public Result Execute( ExternalCommandData commandData, ref string message, ElementSet elements )
        {
            try {
                StatusWindow.Show( commandData.Application.MainWindowHandle );
                return Result.Succeeded;
            }
            catch( Exception e ) {
                Log.Error( $"Test Runner dialog could not be opened (command ALC {Runner.TestAssemblyResolver.DescribeLoadContext( typeof( OpenCommand ).Assembly )})", e );
                message = e.Message;
                return Result.Failed;
            }
        }
    }
}
