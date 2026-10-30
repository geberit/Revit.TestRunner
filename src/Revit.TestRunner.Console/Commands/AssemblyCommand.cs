using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommandLine;
using Revit.TestRunner.Shared;
using Revit.TestRunner.Shared.Model;
using Revit.TestRunner.Shared.NUnit;

namespace Revit.TestRunner.Console.Commands
{
    /// <summary>
    /// Execute Test Command
    /// </summary>
    [Verb( "assembly", HelpText = "Execute all UnitTests from a specified assembly" )]
    public class AssemblyCommand : AbstractTestCommand
    {
        /// <summary>
        /// Request File Path
        /// </summary>
        [Value( 0, HelpText = "Assembly path containing Tests to execute" )]
        public string AssemblyPath { get; set; }

        /// <summary>
        /// Execute Command.
        /// </summary>
        public override int Execute()
        {
            base.Execute();

            if( !FileExist( AssemblyPath ) ) return ExitCodes.InvalidInput;

            return RunAll( AssemblyPath ).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Run all tests in assembly. Returns the exit code.
        /// </summary>
        private async Task<int> RunAll( string assemblyPath )
        {
            System.Console.WriteLine( "Run all tests in assembly" );
            System.Console.WriteLine( $"Explore assembly '{AssemblyPath}'" );

            TestRunnerClient client = CreateClient();
            var explore = await client.ExploreAssemblyAsync( assemblyPath, RevitVersion.ToString(), RevitLanguage, CancellationToken.None );

            if( explore != null ) {
                System.Console.WriteLine( "Get tests from assembly" );
                var root = ModelHelper.ToNodeTree( explore.ExploreFile );
                var cases = root.DescendantsAndMe.Where( n => n.Type == TestType.Case ).ToArray();

                if( cases.Length == 0 ) {
                    System.Console.WriteLine( "No tests found in assembly" );
                    return ExitCodes.InvalidInput;
                }

                return await RunTests( cases.Select( ModelHelper.ToTestCase ), client );
            }

            System.Console.WriteLine( $"Explore failed: {client.LastError ?? "unknown error"}" );
            return ExitCodes.RunIncomplete;
        }
    }
}