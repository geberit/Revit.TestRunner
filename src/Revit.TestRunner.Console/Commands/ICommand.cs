using CommandLine;

namespace Revit.TestRunner.Console.Commands
{
    public interface ICommand
    {
        /// <summary>
        /// Execute the command. Returns the exit code, see <see cref="ExitCodes"/>.
        /// </summary>
        int Execute();
    }

    [Verb( "hello", HelpText = "Say Hello" )]
    public class HelloCommand : ICommand
    {
        public int Execute()
        {
            System.Console.WriteLine( "Hello, thank you for using Revit.TestRunner" );
            return ExitCodes.Success;
        }
    }
}
