using System.IO;
using System.Reflection;
using System.Xml;
using Revit.TestRunner.Shared.Communication;

namespace Revit.TestRunner.Runner
{
    /// <summary>
    /// Explores a test assembly using reflection, without NUnit engine.
    /// NUnit attributes are recognized by name, so the test assembly can use any NUnit version.
    /// The result is written in the NUnit explore xml format.
    /// </summary>
    public class ReflectionExplorer
    {
        #region Constants, Members, Constructor

        private const string TestAttribute = "NUnit.Framework.TestAttribute";
        private const string TestCaseAttribute = "NUnit.Framework.TestCaseAttribute";
        private const string TestCaseSourceAttribute = "NUnit.Framework.TestCaseSourceAttribute";
        private const string TheoryAttribute = "NUnit.Framework.TheoryAttribute";
        private const string ExplicitAttribute = "NUnit.Framework.ExplicitAttribute";
        private const string IgnoreAttribute = "NUnit.Framework.IgnoreAttribute";
        private const string CategoryAttribute = "NUnit.Framework.CategoryAttribute";

        private static readonly string[] sTestAttributes = { TestAttribute, TestCaseAttribute, TestCaseSourceAttribute, TheoryAttribute };

        private int mNextId = 1000;

        /// <summary>
        /// Constructor.
        /// </summary>
        /// <param name="testAssembly">Assembly to be explored</param>
        /// <param name="outputDirectory">Directory for the explore result</param>
        public ReflectionExplorer( string testAssembly, string outputDirectory )
        {
            TestAssembly = testAssembly ?? throw new ArgumentNullException( nameof( testAssembly ) );

            if( !Directory.Exists( outputDirectory ) ) throw new DirectoryNotFoundException( outputDirectory );
            OutputDirectory = outputDirectory;
        }

        #endregion

        #region Properties

        /// <summary>
        /// Get test assembly to be explored.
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

        #region Methods

        /// <summary>
        /// Explore the assembly and write the result to <see cref="ExploreResultFile"/>.
        /// </summary>
        /// <returns>Exception message, empty if successful</returns>
        internal string ExploreAssembly()
        {
            try {
                XmlDocument document = Explore();
                document.Save( ExploreResultFile );
                return string.Empty;
            }
            catch( Exception e ) {
                Log.Error( $"Explore of '{TestAssembly}' failed", e );
                return e.ToString();
            }
        }

        /// <summary>
        /// Create the NUnit explore xml document of <see cref="TestAssembly"/>.
        /// </summary>
        internal XmlDocument Explore()
        {
            string assemblyPath = Path.GetFullPath( TestAssembly );

            // Same loading as for the test execution (see TestInstance), dependencies are resolved from the directory of the test assembly.
            TestAssemblyResolver.AddAssembly( assemblyPath );
            Assembly assembly = Assembly.LoadFrom( assemblyPath );
            Log.Info( $"Test assembly '{assembly.FullName}' loaded in ALC {TestAssemblyResolver.DescribeLoadContext( assembly )}" );

            var fixtures = GetLoadableTypes( assembly )
                .Where( IsFixtureCandidate )
                .Select( t => (Type: t, Methods: GetTestMethods( t )) )
                .Where( f => f.Methods.Length > 0 )
                .OrderBy( f => f.Type.FullName, StringComparer.Ordinal )
                .ToList();

            int testCaseCount = fixtures.Sum( f => f.Methods.Length );
            string assemblyName = Path.GetFileName( assemblyPath );

            var document = new XmlDocument();
            XmlElement run = CreateElement( document, "test-run", "0", assemblyName, assemblyPath, RunState.Runnable, testCaseCount );
            document.AppendChild( run );

            XmlElement assemblyNode = CreateElement( document, "test-suite", NextId(), assemblyName, assemblyPath, RunState.Runnable, testCaseCount );
            assemblyNode.SetAttribute( "type", "Assembly" );
            run.AppendChild( assemblyNode );

            var namespaceNodes = new Dictionary<string, XmlElement>( StringComparer.Ordinal );

            foreach( var fixture in fixtures ) {
                XmlElement parent = GetNamespaceNode( document, assemblyNode, namespaceNodes, fixture.Type.Namespace, fixture.Methods.Length );
                parent.AppendChild( CreateFixture( document, fixture.Type, fixture.Methods ) );
            }

            return document;
        }

        /// <summary>
        /// Get or create the nested namespace suites (one per namespace segment, like NUnit) and update their test case count.
        /// </summary>
        private XmlElement GetNamespaceNode( XmlDocument document, XmlElement assemblyNode, Dictionary<string, XmlElement> namespaceNodes, string ns, int testCaseCount )
        {
            XmlElement parent = assemblyNode;
            if( string.IsNullOrEmpty( ns ) ) return parent;

            string fullName = string.Empty;

            foreach( string segment in ns.Split( '.' ) ) {
                fullName = fullName.Length == 0 ? segment : $"{fullName}.{segment}";

                if( !namespaceNodes.TryGetValue( fullName, out XmlElement node ) ) {
                    node = CreateElement( document, "test-suite", NextId(), segment, fullName, RunState.Runnable, 0 );
                    node.SetAttribute( "type", "TestSuite" );
                    parent.AppendChild( node );
                    namespaceNodes.Add( fullName, node );
                }

                int count = int.Parse( node.GetAttribute( "testcasecount" ) ) + testCaseCount;
                node.SetAttribute( "testcasecount", count.ToString() );

                parent = node;
            }

            return parent;
        }

        private XmlElement CreateFixture( XmlDocument document, Type type, MethodInfo[] methods )
        {
            string className = type.FullName;
            string name = className.Substring( className.LastIndexOf( '.' ) + 1 );

            XmlElement fixture = CreateElement( document, "test-suite", NextId(), name, className, GetRunState( type ), methods.Length );
            fixture.SetAttribute( "type", "TestFixture" );
            fixture.SetAttribute( "classname", className );
            AddProperties( document, fixture, type );

            foreach( MethodInfo method in methods ) {
                XmlElement testCase = CreateElement( document, "test-case", NextId(), method.Name, $"{className}.{method.Name}", GetRunState( method ), null );
                testCase.SetAttribute( "methodname", method.Name );
                testCase.SetAttribute( "classname", className );
                AddProperties( document, testCase, method );
                fixture.AppendChild( testCase );
            }

            return fixture;
        }

        private static XmlElement CreateElement( XmlDocument document, string elementName, string id, string name, string fullName, RunState runState, int? testCaseCount )
        {
            XmlElement element = document.CreateElement( elementName );
            element.SetAttribute( "id", id );
            element.SetAttribute( "name", name );
            element.SetAttribute( "fullname", fullName );
            element.SetAttribute( "runstate", runState.ToString() );
            if( testCaseCount != null ) element.SetAttribute( "testcasecount", testCaseCount.Value.ToString() );

            return element;
        }

        /// <summary>
        /// Add NUnit properties (categories and ignore reason) of <paramref name="member"/>.
        /// </summary>
        private static void AddProperties( XmlDocument document, XmlElement element, MemberInfo member )
        {
            var properties = new List<(string Name, string Value)>();

            foreach( CustomAttributeData attribute in GetAttributes( member, CategoryAttribute ) ) {
                if( FirstStringArgument( attribute ) is string category ) properties.Add( ("Category", category) );
            }

            foreach( CustomAttributeData attribute in GetAttributes( member, IgnoreAttribute ) ) {
                if( FirstStringArgument( attribute ) is string reason ) properties.Add( ("_SKIPREASON", reason) );
            }

            if( properties.Count == 0 ) return;

            XmlElement propertiesNode = document.CreateElement( "properties" );

            foreach( var (name, value) in properties ) {
                XmlElement property = document.CreateElement( "property" );
                property.SetAttribute( "name", name );
                property.SetAttribute( "value", value );
                propertiesNode.AppendChild( property );
            }

            element.AppendChild( propertiesNode );
        }

        private static string FirstStringArgument( CustomAttributeData attribute )
        {
            return attribute.ConstructorArguments.Count > 0 ? attribute.ConstructorArguments[0].Value as string : null;
        }

        private static RunState GetRunState( MemberInfo member )
        {
            if( GetAttributes( member, IgnoreAttribute ).Any() ) return RunState.Ignored;
            if( GetAttributes( member, ExplicitAttribute ).Any() ) return RunState.Explicit;

            return RunState.Runnable;
        }

        /// <summary>
        /// Possible test fixture: a public, non abstract, non generic class.
        /// </summary>
        private static bool IsFixtureCandidate( Type type )
        {
            // Like NUnit, non-public (e.g. internal) fixtures are allowed.
            return type.IsClass && !type.IsAbstract && !type.ContainsGenericParameters
                   && !type.IsDefined( typeof( System.Runtime.CompilerServices.CompilerGeneratedAttribute ), false );
        }

        /// <summary>
        /// Get the public test methods of <paramref name="type"/>, including inherited ones.
        /// </summary>
        private static MethodInfo[] GetTestMethods( Type type )
        {
            try {
                return type.GetMethods( BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static )
                    .Where( m => !m.ContainsGenericParameters && sTestAttributes.Any( a => GetAttributes( m, a ).Any() ) )
                    .OrderBy( m => m.Name, StringComparer.Ordinal )
                    .ToArray();
            }
            catch( Exception e ) {
                Log.Warn( $"Test methods of '{type.FullName}' could not be read: {e.Message}" );
                return Array.Empty<MethodInfo>();
            }
        }

        /// <summary>
        /// Get the attributes of <paramref name="member"/> of type <paramref name="attributeTypeName"/> or derived from it.
        /// The attributes are not instantiated, so no type identity with a specific NUnit version is needed.
        /// </summary>
        private static IEnumerable<CustomAttributeData> GetAttributes( MemberInfo member, string attributeTypeName )
        {
            return member.GetCustomAttributesData().Where( a => IsOrDerivesFrom( a.AttributeType, attributeTypeName ) );
        }

        private static bool IsOrDerivesFrom( Type type, string typeName )
        {
            for( Type current = type; current != null; current = current.BaseType ) {
                if( current.FullName == typeName ) return true;
            }

            return false;
        }

        private static IEnumerable<Type> GetLoadableTypes( Assembly assembly )
        {
            try {
                return assembly.GetTypes();
            }
            catch( ReflectionTypeLoadException e ) {
                foreach( Exception loaderException in e.LoaderExceptions.Where( l => l != null ).Take( 10 ) ) {
                    Log.Warn( $"Type of '{assembly.GetName().Name}' could not be loaded: {loaderException.Message}" );
                }

                return e.Types.Where( t => t != null );
            }
        }

        private string NextId() => $"0-{mNextId++}";

        #endregion

        private enum RunState
        {
            Runnable,
            Explicit,
            Ignored
        }
    }
}
