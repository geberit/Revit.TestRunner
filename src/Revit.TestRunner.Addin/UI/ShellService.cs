using System.Diagnostics;
using System.IO;
using System.Reflection;

namespace Revit.TestRunner.Addin.UI
{
    /// <summary>
    /// Opens files, folders and the standalone client app.
    /// </summary>
    internal static class ShellService
    {
        /// <summary>
        /// Path of the standalone client app, null if not available.
        /// Install layout: Addin\&lt;framework&gt;\..\..\Client, build layout: bin\Addin\&lt;version&gt;\..\..\Client.
        /// </summary>
        public static string StandaloneAppPath
        {
            get {
                var addinDirectory = Path.GetDirectoryName( Assembly.GetExecutingAssembly().Location );
                if( string.IsNullOrEmpty( addinDirectory ) ) return null;

                string[] candidates = {
                    Path.Combine( addinDirectory, @"..\Client\Revit.TestRunner.App.exe" ),
                    Path.Combine( addinDirectory, @"..\..\Client\Revit.TestRunner.App.exe" )
                };

                return candidates.Select( Path.GetFullPath ).FirstOrDefault( File.Exists );
            }
        }

        /// <summary>
        /// Open a file, folder or executable with the shell. Returns an error message or null.
        /// </summary>
        public static string Open( string path )
        {
            if( string.IsNullOrEmpty( path ) || !( File.Exists( path ) || Directory.Exists( path ) ) ) {
                return $"Not found: '{path}'";
            }

            try {
                Process.Start( new ProcessStartInfo( path ) { UseShellExecute = true } );
                return null;
            }
            catch( Exception e ) {
                Log.Error( $"Could not open '{path}'", e );
                return $"Could not open '{path}': {e.Message}";
            }
        }
    }
}
