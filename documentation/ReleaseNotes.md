# Release Notes

### v2.1 [November 2026]
    * Remove Support of Revit 2025
    * .NET 10
    * Robust add-in startup (ribbon, logging and service failures no longer break Revit startup)
    * Add-in heartbeat (server.json) with ready/busy state and protocol version
    * Atomic request/response files, error responses, stale request cleanup
    * Parallel test run requests are rejected (busy)
    * Clients detect Revit crash / lost connection, configurable startup timeout (Console -t)
    * Console default Revit version 2026, App uses latest installed Revit
    * Test Runner dialog in Revit (WPF/MVVM): service status, recent test runs (newest first) with their tests (grouped by class, failed first, run errors shown), re-run (all / failed) and delete runs, open app / log / working directory
    * Fix: test runs failed with 'Could not load nunit.framework' if no explore request has been processed before (test assembly dependencies are resolved from the test assembly directory)
    * Ribbon panel 'TestRunner' with button 'Open Panel', ribbon icon fixed
    * New add-in and app icon
    * Fix: App became slow after several test runs (memory leak and full tree rebuild on every test result)
    * App UI refreshed in the style of the Revit dialog: service state badge, test state icons, filter box, summary (passed / failed / skipped), 'Run N tests' button, detail panel with message and stack trace; no message box after a test run
    * App detail panel: message and stack trace fill the available height, copy to clipboard buttons, only shown for a selected test (close with ✕ or Esc)
    * Cancel test run in the App and in the Revit dialog: the running test is finished, the remaining tests are skipped ('Canceled'), the run is shown as canceled
    * App result banner: colored overall state (running / passed / failed / canceled), progress bar and passed / failed / skipped / not run counts of the current / last test run
    * Console exit codes: 0 passed, 1 tests failed, 2 run incomplete (not all tests executed, connection lost, timeout, canceled), 3 invalid input
    * Console options --test-timeout (no progress, default 30 min) and --run-timeout: a hanging test or a blocking dialog no longer blocks a CI run forever
    * Dialogs shown during a test run are written to the log and the run summary
    * Robustness: a test class which cannot be created only fails its own tests, console output capture is restored after each test, result/summary write errors no longer abort a run, readers no longer block the atomic result file replacement
    * Request id is taken from the request file name and validated (no path in the id)
    * Install package updated: add-in per Revit version (Addin\2026, Addin\2027), InstallAddin v2025.cmd removed
    * Add-in without third-party dependencies: log4net, Newtonsoft.Json, NUnit.Engine and MetadataLoadContext removed (built-in logger, System.Text.Json, reflection based explore) to avoid version conflicts with other add-ins
    * Add-in runs in its own AssemblyLoadContext (manifest UseRevitContext=False, ContextName=Revit.TestRunner); load contexts of the runner and the test assemblies are logged
    * Test assemblies are loaded into the load context of the plug-in under test (detected by its referenced assemblies), so tests of isolated plug-ins see the running plug-in; otherwise the default context is used
    * Revit is started without inheriting the console handles of the client
    * Fix: ignored / explicit tests were written twice to the summary
    * Documentation and screenshots updated

### v2.0 [August 2026]
    * Support of Revit 2025, Revit 2026, Revit 2027
    * .NET 8

### v1.5 [July 2024]
    * Support of Revit 2025
    * Remove Support of Revit 2020 and Revit 2021

### v1.4 [April 2023]
    * Support of Revit 2024
    * Filter function in UI
    * Load last test result on load assembly in UI

### v1.3.8 [December 2022]
    * Library update
    * Small UI improvements


###  v1.3.7 [April 2022]
    * Support of Revit 2023
    * Console runner Revit language support
    * Console runner exit code -1 on some failed tests
    * Fix bug where longer running tests are not accounted
    * Update notification on start of test group


###  v1.3.6 [March 2022]
    * Support of NUnit attribute 'Explicit' on class level
    * Fix 'service may not be running' issue
    * Bin clean up

###  v1.3.5 [November 2021]
    * SetRaiseWithoutDelay on OnIdle event

###  v1.3.4 [November 2021]
    * NUnit attribute 'OneTimeSetUp' and 'OneTimeTearDown' are supported.
    * NUnit attribute 'TestCase' is not supported anymore!
    * Console output in message
    * Test duration
    * Small UI improvements

###  v1.3.3 [September 2021]
    * NUnit result files
    * Clients using .net core 3.1
    * Shared using .net standard 2.0

###  v1.3 [21Q02]
    * 'Run all tests from an assembly' command in console application
    * Change of parameters in console application
    * Rough implementation of nUnit Explicit- and Ignore- Attributes
    * Change of communication between client and service (Please recreate request files!)
    * Recent files in desktop app

###  v1.2 [20Q03]
    * Service based execution
    * Standalone desktop application
    * Console application
    * Multi test execution
    * Async execution

###  v0.10 [20Q02]
    * Revit 2021 Support
    * .NET 4.8
    * Support of NUnit Attributes 'TestCase'

###  v0.9 [19Q04]
    * Using NUnit3
    * No reference to Revit.TestRunner needed in test assembly
    * Support of NUnit attributes SetUp and TearDown
    * Injection of API objects in test method   
    * Works as an addin with GUI
    * Installation script for libraries
    * Post build event in VS project to create addin files

