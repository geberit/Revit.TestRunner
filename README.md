# Revit.TestRunner
Status: under active development, breaking changes may occur.

Revit.TestRunner runs [NUnit](https://nunit.org) tests inside Autodesk Revit. Revit cannot be started from a test framework, so Revit.TestRunner runs as an add-in in Revit and executes your tests there, with full access to the Revit API.

## Features
* Write tests with NUnit attributes, no reference to Revit.TestRunner needed
* Revit API objects (`UIApplication`, `Application`) are injected into test methods
* Desktop app to explore, select and run tests
* Console application for CI pipelines, with exit codes and NUnit xml results
* Revit starts automatically if it is not running, and is closed after the run
* Test Runner dialog in Revit with the recent test runs

## Requirements
* Windows with Revit 2026.5 or Revit 2027 or later
* A test project (.NET 10) with the [NUnit](https://www.nuget.org/packages/NUnit/) NuGet package

## Quick start
### 1. Install
Download the [install](install) directory and run `InstallAddin v2026.cmd` or `InstallAddin v2027.cmd`. To build from source, see [Development](documentation/Documentation.md#development).

### 2. Write a test
Create a test project and add the NUnit NuGet package. Add the Revit API objects you need to the method signature, they are injected.

```c#
public class SampleTest
{
    [Test]
    public void PassTest()
    {
        Assert.That( 1 + 1, Is.EqualTo( 2 ) );
    }

    [Test]
    public void RevitTest( UIApplication uiApplication, Application application )
    {
        Assert.That( application.VersionNumber, Is.Not.Empty );
    }
}
```

Supported attributes and limitations: see [Writing tests](documentation/Documentation.md#writing-tests).

### 3. Run tests in the app
Start `Client\Revit.TestRunner.App.exe`, browse for your test assembly, select the tests and press 'Run N tests'. Select a test to see its message and stack trace.

![Test Runner app](images/testrunner_ui_executed.png)

### 4. Run tests in CI
```
Revit.TestRunner.Console.exe assembly C:\temp\MyTestAssembly.dll -r 2026
```
The exit code reports the result (0 passed, 1 tests failed, 2 run incomplete, 3 invalid input). Results are written as NUnit xml. See [Console application](documentation/Documentation.md#console-application).

## Documentation
* [Documentation](documentation/Documentation.md)
* [Release notes](documentation/ReleaseNotes.md)

## License
[MIT](http://opensource.org/licenses/MIT)

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND.
-	Author Copyright (C) 2017-2026 Tobias Flöscher
-	Company Copyright (C) 2017-2026 Geberit Verwaltungs AG
