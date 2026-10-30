using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Xml;
using NUnit;
using NUnit.Engine;
using Revit.TestRunner.Shared.Communication;

namespace Revit.TestRunner.Runner
{
    /// <summary>
    /// This Runner runs the corresponding Test using NUnit.
    /// </summary>
    public class NUnitRunner : IDisposable
    {
        #region Members, Constructor

        private ITestEngine mEngine;

        /// <summary>
        /// Constructor.
        /// </summary>
        /// <param name="testAssembly">Assembly to be tested</param>
        /// <param name="outputDirectory">Directory for Runner output</param>
        public NUnitRunner( string testAssembly, string outputDirectory )
        {
            TestAssembly = testAssembly ?? throw new ArgumentNullException( nameof(testAssembly) );

            if( !Directory.Exists( outputDirectory ) ) throw new DirectoryNotFoundException( nameof(testAssembly) );
            OutputDirectory = outputDirectory;
        }

        #endregion

        #region Properties

        /// <summary>
        /// Get test assembly to be used.
        /// </summary>
        private string TestAssembly { get; }

        /// <summary>
        /// Get the directory for the output.
        /// </summary>
        private string OutputDirectory { get; }

        /// <summary>
        /// Get the path of the explore result file.
        /// </summary>
        internal string ExploreResultFile => Path.Combine( OutputDirectory, FileNames.ExploreResultFileName );

        #endregion

        #region Methds

        /// <summary>
        /// Explore the assembly using nUnit.
        /// </summary>
        /// <returns>Exception message</returns>
        internal string ExploreAssembly()
        {
            string message = string.Empty;
            ITestRunner testRunner = null;

            try {
                testRunner = CreateTestRunner();
                XmlNode exploreResult = testRunner.Explore( TestFilter.Empty );

                XmlDocument ownerDocument = exploreResult.OwnerDocument ?? exploreResult as XmlDocument;
                if( ownerDocument == null ) {
                    throw new InvalidOperationException( "NUnit explore result did not provide an owning XML document." );
                }

                ownerDocument.Save( ExploreResultFile );
            }
            catch( Exception e ) {
                message = e.ToString();
            }
            finally {
                try {
                    testRunner?.Unload();
                    testRunner?.Dispose();
                }
                catch( Exception e ) {
                    Log.Warn( $"NUnit test runner could not be released: {e.Message}" );
                }
            }

            return message;
        }

        /// <summary>
        /// Create the nUnit test runner.
        /// </summary>
        private ITestRunner CreateTestRunner()
        {
            ITestRunner result = null;
            ITestEngine engine = CreateTestEngine();
            mEngine = engine;

            TestPackage testPackage = new TestPackage( TestAssembly );

            // Run in-process without a separate AppDomain. NUnit.Engine 3.17 still honors these
            // settings; on .NET (Core) the engine only supports InProcess/None anyway.
            // https://github.com/nunit/nunit-console/blob/master/src/NUnitEngine/nunit.engine.api/EnginePackageSettings.cs
            testPackage.AddSetting( EnginePackageSettings.ProcessModel, "InProcess" );
            testPackage.AddSetting( EnginePackageSettings.DomainUsage, "None" );

            result = engine.GetRunner( testPackage );

            return result;
        }

        /// <summary>
        /// Create the nUnit test engine.
        /// </summary>
        private ITestEngine CreateTestEngine()
        {
            // Normal way to create a NUnit TestEngine.
            // Not possible because of use AppDomain.CurrentDomain.BaseDirectory which points to bin of Revit.
            //return TestEngineActivator.CreateInstance();

            // Private way to create NUnit TestEngine, using bin directory of TestRunner.
            const string defaultAssemblyName = "nunit.engine.dll";
            const string defaultTypeName = "NUnit.Engine.TestEngine";
            string executionAssemblyPath = Assembly.GetExecutingAssembly().Location;
            var executionAssembly = new FileInfo( executionAssemblyPath );
            if( executionAssembly.Directory == null ) {
                throw new ArgumentNullException( $"executionAssembly.Directory is null." );
            }

            string defaultAssemblyPath = Path.Combine( executionAssembly.Directory.FullName, defaultAssemblyName );
            string[] runtimeAssemblies = Directory.GetFiles( RuntimeEnvironment.GetRuntimeDirectory(), "*.dll" );
            var paths = new List<string>( runtimeAssemblies ) {
                defaultAssemblyPath,
                TestAssembly
            };

            var resolver = new PathAssemblyResolver( paths );
            string engineAssemblyLocation;

            // The metadata context is only needed to locate the engine assembly, release its file handles immediately.
            using( var mlc = new MetadataLoadContext( resolver ) ) {
                engineAssemblyLocation = mlc.LoadFromAssemblyPath( defaultAssemblyPath ).Location;
            }

            var engine = (ITestEngine)AppDomain.CurrentDomain.CreateInstanceFromAndUnwrap( engineAssemblyLocation, defaultTypeName );
            // WorkDirectory defaults to the current directory (Revit install folder, not writable),
            // where the engine would create its InternalTrace log.
            engine.WorkDirectory = OutputDirectory;
            engine.InternalTraceLevel = InternalTraceLevel.Off;
            // Load test assembly to make shure it is part of the AppDomain and can be found bei Assembly.Load-command in NUnitNetStandardDriver later.
            Assembly.LoadFrom( TestAssembly );

            return engine;
        }

        public void Dispose()
        {
            try {
                mEngine?.Dispose();
            }
            catch( Exception e ) {
                Log.Warn( $"NUnit engine could not be disposed: {e.Message}" );
            }

            mEngine = null;
        }

        #endregion
    }
}