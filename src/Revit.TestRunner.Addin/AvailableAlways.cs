using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace Revit.TestRunner
{
    /// <summary>
    /// External Command Visibility: always, also without an open document.
    /// </summary>
    public class AvailableAlways : IExternalCommandAvailability
    {
        public bool IsCommandAvailable( UIApplication applicationData, CategorySet selectedCategories )
        {
            return true;
        }
    }
}
