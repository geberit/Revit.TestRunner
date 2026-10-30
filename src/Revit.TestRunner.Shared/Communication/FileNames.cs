using System;
using System.IO;

namespace Revit.TestRunner.Shared.Communication
{
    public static class FileNames
    {
        public static string WatchDirectory => Path.Combine( Environment.GetFolderPath( Environment.SpecialFolder.ApplicationData ), "Revit.TestRunner" );

        public const string RunResult = "result.json";
        public const string RunResultXml = "result.xml";
        public const string RunSummary = "summary.txt";

        /// <summary>
        /// Marker file in the directory of a test run. If present, the add-in cancels the run before the next test case.
        /// </summary>
        public const string CancelMarker = "cancel";

        public const string ExploreResultFileName = "explore.xml";

        /// <summary>
        /// Status (heartbeat) file of the add-in service, located in <see cref="WatchDirectory"/>.
        /// </summary>
        public const string ServerStatusFile = "server.json";

        public static string ServerStatusFilePath => Path.Combine( WatchDirectory, ServerStatusFile );
    }
}
