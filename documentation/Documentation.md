# Documentation
Revit.TestRunner runs NUnit tests inside Autodesk Revit. Revit cannot be started as a 'service' or from a test framework, so the add-in runs in Revit and executes the tests there. The Revit context is available in the tests.

Supported: Revit 2026 and Revit 2027, .NET 10.

* [Installation](#installation)
* [Writing tests](#writing-tests)
* [Running tests](#running-tests)
* [Development](#development)

## Installation
The compiled add-in and clients are available in the [install](../install) directory:

* `Addin\2026`, `Addin\2027` - the add-in per Revit version
* `Client` - desktop and console application
* `InstallAddin v2026.cmd`, `InstallAddin v2027.cmd` - install the add-in

Download the whole directory and place it somewhere. Run the corresponding .cmd to install the add-in. `InstallAddin.ps1` copies `Revit.TestRunner.addin` to the add-in folder of Revit (Revit 2026: `%ProgramData%\Autodesk\Revit\Addins\2026`, Revit 2027 and later: `%AppData%\Autodesk\Revit\Addins\2027`), points it to the add-in of the current folder and verifies the installation. It warns about other manifests with the same AddInId. Restart Revit to load the add-in.

The install scripts need PowerShell. If script execution is disabled on your machine, run in a command prompt as administrator: ```c:\windows\syswow64\WindowsPowerShell\v1.0\powershell.exe -command set-executionpolicy unrestricted```

To build the add-in from source, see [Build the solution](#build-the-solution).

## Writing tests
First add the NuGet package of [NUnit](https://www.nuget.org/packages/NUnit/) to the test project. The test assembly needs no reference to Revit.TestRunner. Be aware that Revit.TestRunner is only a NUnit like runner. Not all features of NUnit are supported.

A test must be marked with the ```Test``` attribute of NUnit. All marked methods are recognized when the test assembly is explored. A ```Test``` is executable, also ```async Task``` methods.
A method marked with the ```OneTimeSetUp``` attribute will be executed before the first test of the class runs.
A method marked with the ```SetUp``` attribute will be executed before each test.
A method marked with the ```TearDown``` attribute will be executed after each test.
A method marked with the ```OneTimeTearDown``` attribute will be executed after the last test of the class runs.

```C#
[OneTimeSetUp]
public void MyOneTimeSetUp(){
    // Do some stuff before all test runs. Run once.
}

[SetUp]
public void MySetUp(){
    // Do some stuff before the test runs.
}

[TearDown]
public void MyTearDown(){
    // Do some stuff after the test is finished
}

[OneTimeTearDown]
public void MyOneTimeTearDown(){
    // Do some stuff after all test are finished. Run once.
}

[Test]
public void MyTest(){
    // Do some test stuff
}
```

NUnit ```Explicit``` (on method and class level) and ```Ignore``` attributes are also supported. Explicit tests are only executed if they are run as single test.

The ```TestCase``` attribute, to pass some parameters, is NOT supported! Such tests are listed, but fail with 'TestCaseAttribute is not supported!'.

Console output of a test (e.g. ```Console.WriteLine```) is added to the test message.

To get Revit API objects like ```Application``` or ```UIApplication```, extend the method signature with one or both classes (order is not relevant). This works for test, ```SetUp```, ```TearDown```, ```OneTimeSetUp``` and ```OneTimeTearDown``` methods. The injected objects can be used to do some stuff, for example open a file.

```C#
[Test]
public void MyTest( UIApplication uiApplication, Application application ){
    // Do some test stuff. ex.:
    application.OpenDocumentFile( @"C:\myTestFile.rvt" );
}
```

A sample test project is included in the Visual Studio solution.

## Running tests
Tests are executed by the desktop or the console application. They run in the context of Revit. On test start, Revit is started if it is not running already (only one Revit instance may run), and closed again after the test run.

### Desktop application
Start `Client\Revit.TestRunner.App.exe`, or open it from the Test Runner dialog in Revit.

**Explore** a test assembly by selecting a dll with 'Browse…' (recently used assemblies are available in the drop down, 'Reload' explores the assembly again). All test methods are shown hierarchically by namespace and class. The result of the last run of the assembly is loaded. 'Filter tests' filters the tree by name.

Select one or more tests and press 'Run N tests' to **execute** them. 'Cancel' cancels the run: the running test is finished, the remaining tests are skipped ('Canceled'). The banner shows the overall state (running / passed / failed / canceled), a progress bar and the passed / failed / skipped / not run counts of the current or last run.

Select a test to show its class, duration, message and stack trace in the detail panel (copy to clipboard, close with ✕ or Esc).

Alternatively save a **request** file of the selected tests by pressing 'Create request', it can be executed by the console application. 'Load result' loads an existing result file.

If Revit must be started, the app uses the latest installed Revit version.

![Test Runner app](../images/testrunner_ui_executed.png)

### Console application
The console runner consumes a request json file containing the tests to execute. See Desktop application, how to create a request.
The console runner can also consume a test assembly. All tests in this assembly will be executed.

``` Revit.TestRunner.Console.exe request c:\temp\myRequest.json -r 2026 ```

``` Revit.TestRunner.Console.exe assembly c:\temp\myTestAssembly.dll -r 2026 -t 600 ```

| Option | Default | Description |
|---|---|---|
| `-r`, `--revit` | 2026 | Revit version to start, if no Revit is running |
| `-l`, `--language` | | Revit language, e.g. `ENU` or `DEU` |
| `-t`, `--timeout` | 300 | Max seconds to wait until Revit is started and the service is ready |
| `--test-timeout` | 1800 | Max seconds without progress of the test run (no test started or finished), e.g. a hanging test or a blocking dialog. The run is canceled and reported as incomplete. `0` disables |
| `--run-timeout` | 0 | Max seconds for the whole test run. The run is canceled and reported as incomplete. `0` disables |

Exit codes:

| Code | Meaning |
|---|---|
| `0` | All requested tests passed (explicit / ignored tests are skipped) |
| `1` | Tests failed, the run is complete |
| `2` | Run incomplete: Revit/service not available, connection lost, timeout, canceled, run error or not all requested tests executed |
| `3` | Invalid input: wrong arguments, input file not found, invalid request file, no tests found |

### Continuous integration
Use the console application with the exit code as build result and `result.xml` (NUnit 3 xml format, see [Test results](#test-results)) for the test report.

Dialogs shown in Revit during a test run (e.g. an unhandled transaction failure) are written to the log and the run summary. A modal dialog blocks the run until it is closed, the `--test-timeout` aborts such a run. On CI machines make sure Revit can start without dialogs (e.g. 'Always load' for unsigned add-ins), otherwise the startup timeout (`-t`) is reached.

### Test results
Each test run has its own directory in `%AppData%\Revit.TestRunner\test\<run id>`:

* **request.json** - the requested tests
* **result.json** - state of all tests, updated during the run
* **result.xml** - result in NUnit 3 xml format, e.g. for CI test reports
* **summary.txt** - readable summary of the run, including dialogs shown during the run

### Test Runner dialog in Revit
The ribbon panel 'TestRunner' in the 'Add-Ins' tab contains the button 'Open Panel'. It opens the Test Runner dialog.

* **Status** - service state (Ready / Busy), add-in version, protocol version, Revit version, process id, start time and working directory. 'Cancel run' cancels the running test run.
* **Actions** - 'Open Test Runner App' starts the desktop application, 'Log File' and 'Working Directory' open the log file and the directory used for requests and results.
* **Recent runs** - all test runs, newest first, with state, duration, counts (failed / passed / skipped / not run) and the client that started the run. Expand a run to see its tests, grouped by test class with the failed tests first ('Show failed tests only'). Failure messages and errors that aborted a run are shown inline. 'Re-run' and 'Re-run failed' start the run again, 'Open folder' opens the run directory, 'Delete' and 'Clear all' delete runs and their result files.

![Test Runner dialog in Revit](../images/testrunner_start.png)

## Development
### Visual Studio solution
* **Revit.TestRunner.Addin** - the add-in service. The ```Main``` class implements the ```IExternalApplication``` interface.
* **Revit.TestRunner.App** - WPF desktop application.
* **Revit.TestRunner.Console** - console application.
* **Revit.TestRunner.Shared** - communication (file client / server, DTOs), result model and NUnit result writer, used by the add-in and the clients.
* **Revit.TestRunner.SampleTestProject3** - sample tests, showing how they could be implemented.
* **Revit.TestRunner.Test** - unit tests of the shared library, they run without Revit.

### Build the solution
The solution contains the build configurations 'Debug2026', 'Release2026', 'Debug2027' and 'Release2027'. The Revit version is taken from the configuration name.

``` dotnet build src\Revit.TestRunner.sln -c Debug2026 ```

Output: `src\bin\Addin\<Revit version>` (add-in), `src\bin\Client` (app and console), `src\bin\Shared`.

A post-build step calls the PowerShell script `InstallAddinForDebugging.ps1`, which creates the add-in manifest `Revit.TestRunner.Addin.addin` in the add-in folder of the Revit version (Revit 2026: `%ProgramData%\Autodesk\Revit\Addins\2026`, Revit 2027 and later: `%AppData%\Autodesk\Revit\Addins\2027`), pointing to the freshly compiled add-in. Skip it with `-p:SkipAddinInstall=true` (e.g. for packaging). Do not install the precompiled package and a developer build for the same Revit version, both manifests have the same AddInId.

### Add-in isolation
The add-in has no third-party dependencies (no NUnit, log4net or Newtonsoft.Json), so it cannot conflict with other add-ins that use different versions of these libraries. Logging uses a small built-in file logger, tests are explored and executed by reflection, JSON uses System.Text.Json.

The add-in runs in its own AssemblyLoadContext (`UseRevitContext=False`, `ContextName=Revit.TestRunner` in the .addin manifest), isolated from Revit and other add-ins. Test assemblies are loaded into the load context of the plug-in under test: if an assembly referenced by the test assembly is already loaded in an add-in context (e.g. a plug-in with `UseRevitContext=False`), the test assembly is loaded into that context, so the tests use the running plug-in (same types and static state). Otherwise the test assembly is loaded into the default (Revit) context. Missing test dependencies (e.g. nunit.framework) are resolved from the directory of the test assembly. The log shows the load context of the TestRunner and of the test assemblies.

### Communication between client and add-in
Clients and add-in communicate over files in `%AppData%\Revit.TestRunner`. Clients and add-in must have the same protocol version.

* **server.json** - written by the add-in every second (heartbeat). Contains Revit version, add-in version, protocol version, process id and state (`IsReady`, `IsBusy`). A client treats the service as available, if the heartbeat is not older than 30 seconds and the Revit process is alive.
* **Requests/Responses** - written atomically (temp file + move). If the add-in cannot process a request, the response contains an `Error`. Stale requests are removed on add-in startup, a client removes its request on timeout.
* **Busy** - only one test run at a time. A test request during a running test run is rejected with an error.
* **Cancel** - a `cancel` marker file in the run directory cancels the run before the next test.
* If Revit was started by the client, the client waits until the service is ready (startup timeout) and closes Revit after the test run. If the Revit process exits or the heartbeat stops during a run, the client aborts with an error.
* Add-in logs are written to `__logs` next to the add-in dll, or to `%AppData%\Revit.TestRunner\__logs` if that folder is not writable.
