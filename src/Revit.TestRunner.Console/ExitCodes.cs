namespace Revit.TestRunner.Console
{
    /// <summary>
    /// Exit codes of the console application.
    /// </summary>
    public static class ExitCodes
    {
        /// <summary>
        /// All requested tests executed, none failed.
        /// </summary>
        public const int Success = 0;

        /// <summary>
        /// All requested tests executed, at least one failed.
        /// </summary>
        public const int TestsFailed = 1;

        /// <summary>
        /// Test run not completed: Revit/service not available, connection lost, canceled, run error or not all tests executed.
        /// </summary>
        public const int RunIncomplete = 2;

        /// <summary>
        /// Invalid command line or input file.
        /// </summary>
        public const int InvalidInput = 3;
    }
}
