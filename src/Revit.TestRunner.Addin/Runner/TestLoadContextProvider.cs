using System.IO;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.Loader;

namespace Revit.TestRunner.Runner
{
    /// <summary>
    /// Loads test assemblies into the <see cref="AssemblyLoadContext"/> of the plug-in under test.
    /// If an assembly referenced by the test assembly is already loaded in an add-in context (e.g. an isolated
    /// add-in with UseRevitContext=False), the test assembly is loaded into that context, so the tests see the
    /// same types and the running state of the plug-in. Otherwise it is loaded into the default (Revit) context.
    /// </summary>
    internal static class TestLoadContextProvider
    {
        private static readonly object sLock = new();
        private static readonly Dictionary<string, Assembly> sLoaded = new( StringComparer.OrdinalIgnoreCase );
        private static readonly HashSet<string> sResolvers = new( StringComparer.OrdinalIgnoreCase );

        /// <summary>
        /// Get the test assembly <paramref name="assemblyPath"/>, load it into the matching context if not loaded yet.
        /// </summary>
        public static Assembly Load( string assemblyPath )
        {
            string path = Path.GetFullPath( assemblyPath );
            if( !File.Exists( path ) ) throw new FileNotFoundException( $"Assembly not found! {path}" );

            lock( sLock ) {
                if( sLoaded.TryGetValue( path, out var loaded ) ) return loaded;

                var assembly = LoadCore( path );
                sLoaded[path] = assembly;
                return assembly;
            }
        }

        private static Assembly LoadCore( string path )
        {
            var context = FindPluginContext( path, out string reason );
            Assembly assembly;

            if( context == null ) {
                // LoadFrom resolves the dependencies (e.g. nunit.framework) from the directory of the test assembly.
                TestAssemblyResolver.AddAssembly( path );
                assembly = Assembly.LoadFrom( path );
            }
            else {
                AddResolver( context, path );

                string name = AssemblyName.GetAssemblyName( path ).Name;
                assembly = GetAssemblies( context ).FirstOrDefault( a => IsName( a, name ) );

                if( assembly != null ) {
                    if( !string.Equals( SafeLocation( assembly ), path, StringComparison.OrdinalIgnoreCase ) ) {
                        Log.Warn( $"Test assembly '{name}' is already loaded in ALC '{context.Name}' from '{SafeLocation( assembly )}', it is used instead of '{path}'" );
                    }
                }
                else {
                    assembly = context.LoadFromAssemblyPath( path );
                }
            }

            Log.Info( $"Test assembly '{assembly.FullName}' loaded in ALC {TestAssemblyResolver.DescribeLoadContext( assembly )} - {reason}" );
            return assembly;
        }

        /// <summary>
        /// Find the add-in context which already contains assemblies referenced by the test assembly.
        /// Returns null for the default context.
        /// </summary>
        private static AssemblyLoadContext FindPluginContext( string path, out string reason )
        {
            var references = ReadReferences( path );
            var runnerContext = AssemblyLoadContext.GetLoadContext( typeof( TestLoadContextProvider ).Assembly );

            var candidates = AssemblyLoadContext.All
                .Where( c => !ReferenceEquals( c, AssemblyLoadContext.Default ) && !ReferenceEquals( c, runnerContext ) )
                .Select( c => (Context: c, Matches: GetAssemblies( c ).Select( a => a.GetName().Name ).Where( references.Contains ).Distinct( StringComparer.OrdinalIgnoreCase ).ToList()) )
                .Where( c => c.Matches.Count > 0 )
                .OrderByDescending( c => c.Matches.Count )
                .ToList();

            if( candidates.Count == 0 ) {
                reason = "no referenced assembly found in an add-in context, default context used";
                return null;
            }

            if( candidates.Count > 1 && candidates[0].Matches.Count == candidates[1].Matches.Count ) {
                var list = string.Join( "; ", candidates.Select( c => $"'{c.Context.Name}': {string.Join( ", ", c.Matches )}" ) );
                throw new InvalidOperationException( $"Test assembly '{Path.GetFileName( path )}' references assemblies loaded in several add-in contexts, the context of the plug-in under test is ambiguous: {list}" );
            }

            var best = candidates[0];
            reason = $"referenced assemblies loaded in this context: {string.Join( ", ", best.Matches )}";
            return best.Context;
        }

        /// <summary>
        /// Read the names of the assemblies referenced by <paramref name="path"/>, without loading it.
        /// Framework, Revit and NUnit assemblies are ignored, they do not identify a plug-in.
        /// </summary>
        private static HashSet<string> ReadReferences( string path )
        {
            var result = new HashSet<string>( StringComparer.OrdinalIgnoreCase );

            using var stream = File.OpenRead( path );
            using var peReader = new PEReader( stream );
            var reader = peReader.GetMetadataReader();

            foreach( var handle in reader.AssemblyReferences ) {
                string name = reader.GetString( reader.GetAssemblyReference( handle ).Name );
                if( !IsInfrastructure( name ) ) result.Add( name );
            }

            return result;
        }

        private static bool IsInfrastructure( string name )
        {
            string[] prefixes = { "System.", "Microsoft.", "Windows.", "RevitAPI", "Autodesk.", "AdWindows", "nunit." };
            string[] names = { "System", "mscorlib", "netstandard", "WindowsBase", "PresentationCore", "PresentationFramework", "UIFramework" };

            return names.Contains( name, StringComparer.OrdinalIgnoreCase ) ||
                   prefixes.Any( p => name.StartsWith( p, StringComparison.OrdinalIgnoreCase ) );
        }

        /// <summary>
        /// Resolve dependencies of the test assembly (e.g. nunit.framework) from its directory, if the plug-in
        /// context cannot resolve them itself. Assemblies already loaded in the context are never replaced.
        /// </summary>
        private static void AddResolver( AssemblyLoadContext context, string path )
        {
            string directory = Path.GetDirectoryName( path ) ?? string.Empty;
            string key = $"{System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode( context )}|{directory}";
            if( !sResolvers.Add( key ) ) return;

            AssemblyDependencyResolver resolver = null;
            try {
                resolver = new AssemblyDependencyResolver( path );
            }
            catch( Exception e ) {
                Log.Debug( $"No dependency resolver for '{path}': {e.Message}" );
            }

            context.Resolving += ( alc, name ) => {
                try {
                    var existing = GetAssemblies( alc ).FirstOrDefault( a => IsName( a, name.Name ) );
                    if( existing != null ) return existing;

                    string file = resolver?.ResolveAssemblyToPath( name );
                    if( file == null ) {
                        string candidate = Path.Combine( directory, name.Name + ".dll" );
                        if( File.Exists( candidate ) ) file = candidate;
                    }

                    if( file == null ) return null;

                    Log.Debug( $"Resolve '{name.Name}' in ALC '{alc.Name}' from '{file}'" );
                    return alc.LoadFromAssemblyPath( file );
                }
                catch( Exception e ) {
                    Log.Warn( $"Assembly '{name.Name}' could not be resolved in ALC '{alc.Name}': {e.Message}" );
                    return null;
                }
            };
        }

        private static IEnumerable<Assembly> GetAssemblies( AssemblyLoadContext context )
        {
            try {
                return context.Assemblies.ToList();
            }
            catch {
                return Enumerable.Empty<Assembly>();
            }
        }

        private static bool IsName( Assembly assembly, string name )
        {
            return string.Equals( assembly.GetName().Name, name, StringComparison.OrdinalIgnoreCase );
        }

        private static string SafeLocation( Assembly assembly )
        {
            try {
                return assembly.Location;
            }
            catch {
                return string.Empty;
            }
        }
    }
}
