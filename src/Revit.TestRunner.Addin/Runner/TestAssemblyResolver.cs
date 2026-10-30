using System.Collections.Concurrent;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Revit.TestRunner.Shared;

namespace Revit.TestRunner.Runner
{
    /// <summary>
    /// Resolves dependencies of test assemblies (e.g. nunit.framework) from the directories of the test assemblies.
    /// Needed if a test run is started without a previous explore request.
    /// </summary>
    internal static class TestAssemblyResolver
    {
        private static readonly ConcurrentDictionary<string, byte> sDirectories = new( StringComparer.OrdinalIgnoreCase );
        private static int sRegistered;

        /// <summary>
        /// Add the directory of <paramref name="assemblyPath"/> to the probing directories.
        /// </summary>
        public static void AddAssembly( string assemblyPath )
        {
            var directory = Path.GetDirectoryName( Path.GetFullPath( assemblyPath ) );
            if( string.IsNullOrEmpty( directory ) ) return;

            sDirectories.TryAdd( directory, 0 );

            if( Interlocked.Exchange( ref sRegistered, 1 ) == 0 ) {
                AppDomain.CurrentDomain.AssemblyResolve += OnAssemblyResolve;
            }
        }

        /// <summary>
        /// Description of the <see cref="AssemblyLoadContext"/> of <paramref name="assembly"/> for logging.
        /// </summary>
        public static string DescribeLoadContext( Assembly assembly )
        {
            try {
                var context = AssemblyLoadContext.GetLoadContext( assembly );
                if( context == null ) return "<none>";

                var name = context.Name ?? "<unnamed>";
                var isDefault = ReferenceEquals( context, AssemblyLoadContext.Default ) ? ", default" : string.Empty;
                return $"'{name}' ({context.GetType().FullName}{isDefault}, #{RuntimeHelpers.GetHashCode( context )})";
            }
            catch( Exception e ) {
                return $"<unknown: {e.Message}>";
            }
        }

        private static Assembly OnAssemblyResolve( object sender, ResolveEventArgs args )
        {
            var name = new AssemblyName( args.Name ).Name;
            if( string.IsNullOrEmpty( name ) ) return null;

            // Only assemblies of the default context, never hand out assemblies of isolated add-in contexts.
            var loaded = AssemblyLoadContext.Default.Assemblies
                .FirstOrDefault( a => string.Equals( a.GetName().Name, name, StringComparison.OrdinalIgnoreCase ) );
            if( loaded != null ) return loaded;

            foreach( var directory in sDirectories.Keys ) {
                var path = Path.Combine( directory, name + ".dll" );
                if( !File.Exists( path ) ) continue;

                try {
                    return Assembly.LoadFrom( path );
                }
                catch( Exception e ) {
                    Log.Warn( $"Assembly '{path}' could not be loaded: {e.Message}" );
                }
            }

            return null;
        }
    }
}
