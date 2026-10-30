using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;

namespace Revit.TestRunner
{
    /// <summary>
    /// Minimal file logger without 3rd party dependencies.
    /// Writes to a size based rolling log file and to the console. Logging never throws.
    /// </summary>
    public static class Log
    {
        #region Constants, Members

        private const string LoggerName = "Revit.TestRunner.Log";
        private const string LogFileName = "Test.Runner.log";
        private const long MaximumFileSize = 6 * 1024 * 1024;
        private const int MaxSizeRollBackups = 5;

        private static readonly object sLock = new();
        private static string sLogDirectory;

        #endregion

        #region Properties

        public static string LogDirectory => sLogDirectory ??= SafeGetLogDirectory();

        public static string LogFilePath => Path.Combine( LogDirectory, LogFileName );

        #endregion

        #region Methods

        public static void Debug( object message ) => Write( "DEBUG", message, null );

        public static void Info( object message ) => Write( "INFO", message, null );

        public static void Warn( object message ) => Write( "WARN", message, null );

        public static void Error( object message ) => Write( "ERROR", message, null );

        public static void Error( object message, Exception exception ) => Write( "ERROR", message, exception );

        private static void Write( string level, object message, Exception exception )
        {
            try {
                var line = new StringBuilder()
                    .Append( DateTime.Now.ToString( "yyyy-MM-dd HH:mm:ss,fff", CultureInfo.InvariantCulture ) )
                    .Append( " [" ).Append( GetThreadName() ).Append( "] " )
                    .Append( level.PadRight( 5 ) )
                    .Append( ' ' ).Append( LoggerName ).Append( " - " )
                    .Append( message )
                    .AppendLine();

                if( exception != null ) line.AppendLine( exception.ToString() );

                string text = line.ToString();

                lock( sLock ) {
                    WriteToFile( text );
                }

                Console.Out.Write( text );
            }
            catch( Exception e ) {
                System.Diagnostics.Debug.WriteLine( $"Revit.TestRunner logging failed: {e}" );
            }
        }

        private static string GetThreadName()
        {
            var thread = Thread.CurrentThread;
            return string.IsNullOrEmpty( thread.Name ) ? thread.ManagedThreadId.ToString( CultureInfo.InvariantCulture ) : thread.Name;
        }

        /// <summary>
        /// Append <paramref name="text"/> to the log file. The file is only opened while writing,
        /// so multiple Revit instances can share the same log file.
        /// </summary>
        private static void WriteToFile( string text )
        {
            string logFile = LogFilePath;

            RollIfNeeded( logFile );

            using var stream = new FileStream( logFile, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete );
            using var writer = new StreamWriter( stream, Encoding.UTF8 );
            writer.Write( text );
        }

        /// <summary>
        /// Roll the log file if it exceeds <see cref="MaximumFileSize"/>: log -> log.1 -> ... -> log.<see cref="MaxSizeRollBackups"/>.
        /// </summary>
        private static void RollIfNeeded( string logFile )
        {
            var info = new FileInfo( logFile );
            if( !info.Exists || info.Length < MaximumFileSize ) return;

            try {
                File.Delete( $"{logFile}.{MaxSizeRollBackups}" );

                for( int i = MaxSizeRollBackups - 1; i >= 1; i-- ) {
                    string source = $"{logFile}.{i}";
                    if( File.Exists( source ) ) File.Move( source, $"{logFile}.{i + 1}" );
                }

                File.Move( logFile, $"{logFile}.1" );
            }
            catch( Exception e ) {
                // another process may roll at the same time, continue writing to the current file
                System.Diagnostics.Debug.WriteLine( $"Revit.TestRunner log file could not be rolled: {e.Message}" );
            }
        }

        private static string SafeGetLogDirectory()
        {
            try {
                return GetLogDirectory();
            }
            catch( Exception e ) {
                System.Diagnostics.Debug.WriteLine( $"Revit.TestRunner log setup failed: {e}" );
                return Path.GetTempPath();
            }
        }

        /// <summary>
        /// Get the log directory. Next to the add-in assembly if writable, otherwise in the app data directory.
        /// </summary>
        private static string GetLogDirectory()
        {
            string bin = Path.GetDirectoryName( Assembly.GetExecutingAssembly().Location );

            if( !string.IsNullOrEmpty( bin ) && IsDirectoryWritable( bin ) ) return bin;

            string fallback = Path.Combine( Environment.GetFolderPath( Environment.SpecialFolder.ApplicationData ), "Revit.TestRunner", "__logs" );
            Directory.CreateDirectory( fallback );

            return fallback;
        }

        private static bool IsDirectoryWritable( string directory )
        {
            try {
                string probe = Path.Combine( directory, $"{Guid.NewGuid():N}.probe" );
                File.WriteAllText( probe, string.Empty );
                File.Delete( probe );
                return true;
            }
            catch {
                return false;
            }
        }

        #endregion
    }
}
