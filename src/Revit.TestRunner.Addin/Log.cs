using System;
using System.IO;
using System.Reflection;
using log4net;
using log4net.Appender;
using log4net.Layout;
using log4net.Repository.Hierarchy;

namespace Revit.TestRunner
{
    public static class Log
    {
        #region Constants, Members
        private const string RepositoryName = "Revit.TestRunner";
        private const string LogFileName = "Test.Runner.log";

        private static ILog sLogger = null;
        #endregion

        #region Properties
        private static ILog Logger => sLogger ?? ( sLogger = SafeSetupLog() );

        public static string LogDirectory
        {
            get
            {
                var appenders = Logger.Logger.Repository.GetAppenders();

                foreach( IAppender appender in appenders ) {
                    if( appender is RollingFileAppender fileAppender ) {
                        return Path.GetDirectoryName( fileAppender.File );
                    }
                }
                return "-";
            }
        }

        public static string LogFilePath => Path.Combine( LogDirectory, LogFileName );
        #endregion

        #region Methods

        public static void Debug( object message )
        {
            Logger.Debug( message );
        }

        public static void Info( object message )
        {
            Logger.Info( message );
        }

        public static void Warn( object message )
        {
            Logger.Warn( message );
        }

        public static void Error( object message )
        {
            Logger.Error( message );
        }

        public static void Error( object message, Exception exception )
        {
            Logger.Error( message, exception );
        }


        /// <summary>
        /// Setup the logger. If the setup fails, an unconfigured (silent) logger is returned,
        /// logging must never prevent the add-in from working.
        /// </summary>
        private static ILog SafeSetupLog()
        {
            try {
                return SetupLog();
            }
            catch( Exception e ) {
                System.Diagnostics.Debug.WriteLine( $"Revit.TestRunner log setup failed: {e}" );
                return LogManager.GetLogger( typeof( Log ) );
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

        private static ILog SetupLog()
        {
            string logFile = Path.Combine( GetLogDirectory(), LogFileName );

            var repository = LogManager.GetAllRepositories().FirstOrDefault( r => r.Name == RepositoryName )
                             ?? LogManager.CreateRepository( RepositoryName );
            Hierarchy hierarchy = (Hierarchy)repository;

            PatternLayout patternLayout = new PatternLayout();
            patternLayout.ConversionPattern = "%date [%thread] %-5level %logger - %message%newline";
            patternLayout.ActivateOptions();

            RollingFileAppender roller = new RollingFileAppender();
            roller.AppendToFile = true;
            roller.File = logFile;
            roller.Layout = patternLayout;
            roller.MaxSizeRollBackups = 5;
            roller.MaximumFileSize = "6MB";
            roller.RollingStyle = RollingFileAppender.RollingMode.Size;
            roller.StaticLogFileName = true;
            roller.ActivateOptions();
            hierarchy.Root.AddAppender( roller );

            ConsoleAppender console = new ConsoleAppender();
            console.Layout = patternLayout;
            console.ActivateOptions();
            hierarchy.Root.AddAppender( console );

            hierarchy.Root.Level = log4net.Core.Level.Debug;
            hierarchy.Configured = true;

            ILog log = LogManager.GetLogger( RepositoryName, typeof( Log ) );

            if( log == null ) throw new NullReferenceException( "Log not initialized!" );

            return log;
        }
        #endregion
    }
}
