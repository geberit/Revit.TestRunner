using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Revit.TestRunner.Shared;
using Revit.TestRunner.Shared.Communication.Client;
using Revit.TestRunner.Shared.Communication.Server;
using Revit.TestRunner.Shared.Dto;

namespace Revit.TestRunner.Test.Communication
{
    [TestFixture]
    public class CommunicationTest
    {
        private readonly string mTestPath = Path.Combine( Path.GetTempPath(), "TestRunnerCommunicationTest" );

        public CommunicationTest()
        {
            Directory.CreateDirectory( mTestPath );
        }

        [Test]
        public void ServiceTest()
        {
            var basePath = Path.Combine( mTestPath, "ServiceTest" );

            var server = new FileServer( basePath );
            server.RegisterRoute<HomeRequest, HomeResponse>( "", _ => new HomeResponse { AssertString = "HomeString" } );
            server.RegisterRoute<TestRequest, TestResponse>( "test", _ => new TestResponse { AssertString = "TestString" } );

            // Write request to homePath
            JsonHelper.ToFile( Path.Combine( basePath, "001.request" ), new HomeResponse() );
            JsonHelper.ToFile( Path.Combine( basePath, "test", "002.request" ), new TestResponse() );

            server.ProceedNextNotConcurrent();
            server.ProceedNextNotConcurrent();

            Assert.That( File.Exists( Path.Combine( basePath, "001.response" ) ) );
            Assert.That( File.Exists( Path.Combine( basePath, "test", "002.response" ) ) );

            var homeResponse = JsonHelper.FromFile<HomeResponse>( Path.Combine( basePath, "001.response" ) );
            var testResponse = JsonHelper.FromFile<HomeResponse>( Path.Combine( basePath, "test", "002.response" ) );
            Assert.That( homeResponse.AssertString == "HomeString" );
            Assert.That( testResponse.AssertString == "TestString" );
        }


        [Test]
        public void Communication()
        {
            var basePath = Path.Combine( mTestPath, "Communication" );
            bool gotResponse = false;

            Task serverTask = new Task( () => {
                Console.WriteLine( "Start Server Task" );

                var server = new FileServer( basePath );
                server.RegisterRoute<TestRequest, TestResponse>( "test", request => new TestResponse { AssertString = request.RequestString + request.RequestString } );

                for( int i = 0; i < 10; i++ ) {
                    server.ProceedNextNotConcurrent();
                    Thread.Sleep( 1000 );
                }

                Console.WriteLine( "End Server Task" );
            } );

            Task clientTask = new Task( () => {
                Thread.Sleep( 3000 );
                Console.WriteLine( "Start Client Task" );

                var client = new FileClient( basePath );
                var response = Task.Run( () => client.GetJson<TestRequest, TestResponse>( "test", new TestRequest { RequestString = "TEST" }, CancellationToken.None ) ).Result;
                gotResponse = true;

                Assert.That( response.AssertString == "TESTTEST" );

                Console.WriteLine( "End Client Task" );
            } );

            serverTask.Start();
            clientTask.Start();

            Task.WaitAny( serverTask, clientTask );

            Assert.That( gotResponse );
        }

        [Test]
        public void NotFoundTest()
        {
            var client = new FileClient( @"C:\someNonExistingDirectory" );
            Assert.Throws<AggregateException>( () => {
                var response = client.GetJson<TestRequest, TestResponse>( "test", new TestRequest { RequestString = "TEST" }, CancellationToken.None ).Result;
            } );
        }

        [Test]
        public void TimeoutTest()
        {
            var basePath = Path.Combine( mTestPath, "timeout" );
            FileHelper.DeleteWithLock( basePath );
            Directory.CreateDirectory( basePath );

            var client = new FileClient( basePath );
            var response = client.GetJson<TestRequest, TestResponse>( "", new TestRequest { RequestString = "TIMEOUT" }, CancellationToken.None ).Result;

            Assert.That( response == null );

        }

        [Test]
        public void ReadMissingFileReturnsFast()
        {
            var path = Path.Combine( mTestPath, "missing", Guid.NewGuid() + ".json" );
            var watch = System.Diagnostics.Stopwatch.StartNew();

            var content = FileHelper.ReadStringWithLock( path );

            Assert.That( content, Is.Null.Or.Empty );
            Assert.That( watch.ElapsedMilliseconds, Is.LessThan( 500 ) );
        }

        [Test]
        public void AtomicWriteReplacesContent()
        {
            var basePath = Path.Combine( mTestPath, "atomic" );
            FileHelper.DeleteWithLock( basePath );
            Directory.CreateDirectory( basePath );
            var path = Path.Combine( basePath, "file.json" );

            Assert.That( FileHelper.WriteStringAtomic( path, "first" ) );
            Assert.That( FileHelper.WriteStringAtomic( path, "second" ) );

            Assert.That( File.ReadAllText( path ), Is.EqualTo( "second" ) );
            Assert.That( Directory.GetFiles( basePath ), Has.Length.EqualTo( 1 ) );
        }

        [Test]
        public void InvalidRequestGetsErrorResponse()
        {
            var basePath = Path.Combine( mTestPath, "invalid" );
            FileHelper.DeleteWithLock( basePath );

            var server = new FileServer( basePath );
            server.RegisterRoute<TestRequest, TestResponse>( "", _ => new TestResponse { AssertString = "OK" } );

            File.WriteAllText( Path.Combine( basePath, "001.request" ), "{ this is not json" );
            JsonHelper.ToFile( Path.Combine( basePath, "002.request" ), new TestRequest { RequestString = "x" } );

            server.ProceedNextNotConcurrent();
            server.ProceedNextNotConcurrent();

            Assert.That( File.Exists( Path.Combine( basePath, "001.request" ) ), Is.False );
            var invalid = JsonHelper.FromFile<TestResponse>( Path.Combine( basePath, "001.response" ) );
            Assert.That( invalid.HasError );

            var valid = JsonHelper.FromFile<TestResponse>( Path.Combine( basePath, "002.response" ) );
            Assert.That( valid.HasError, Is.False );
            Assert.That( valid.AssertString, Is.EqualTo( "OK" ) );
        }

        [Test]
        public void ThrowingRouteGetsErrorResponse()
        {
            var basePath = Path.Combine( mTestPath, "throwing" );
            FileHelper.DeleteWithLock( basePath );

            var server = new FileServer( basePath );
            server.RegisterRoute<TestRequest, TestResponse>( "", _ => throw new InvalidOperationException( "Busy" ) );

            JsonHelper.ToFile( Path.Combine( basePath, "001.request" ), new TestRequest() );
            server.ProceedNextNotConcurrent();

            var response = JsonHelper.FromFile<TestResponse>( Path.Combine( basePath, "001.response" ) );
            Assert.That( response.HasError );
            Assert.That( response.Error, Does.Contain( "Busy" ) );
        }

        [Test]
        public void ConcurrentRouteRoundTripAndStop()
        {
            var basePath = Path.Combine( mTestPath, "concurrent" );
            FileHelper.DeleteWithLock( basePath );

            var server = new FileServer( basePath ) { ConcurrentPollInterval = TimeSpan.FromMilliseconds( 20 ) };
            server.RegisterRoute<TestRequest, TestResponse>( "c", r => new TestResponse { AssertString = r.RequestString + "!" }, true );
            server.StartConcurrentRoutes();

            var client = new FileClient( basePath ) { PollInterval = TimeSpan.FromMilliseconds( 20 ) };
            var response = client.GetJson<TestRequest, TestResponse>( "c", new TestRequest { RequestString = "hi" }, CancellationToken.None, 5000 ).Result;
            Assert.That( response?.AssertString, Is.EqualTo( "hi!" ) );

            server.Stop();
            Assert.That( server.IsRunning, Is.False );
        }

        [Test]
        public void ClientTimeoutRemovesRequest()
        {
            var basePath = Path.Combine( mTestPath, "timeoutCleanup" );
            FileHelper.DeleteWithLock( basePath );
            Directory.CreateDirectory( basePath );

            var client = new FileClient( basePath ) { PollInterval = TimeSpan.FromMilliseconds( 20 ) };
            var response = client.GetJson<TestRequest, TestResponse>( "", new TestRequest(), CancellationToken.None, 300 ).Result;

            Assert.That( response, Is.Null );
            Assert.That( Directory.GetFiles( basePath, "*.request" ), Is.Empty );
        }
    }

    public class HomeResponse : BaseResponseDto
    {
        public string AssertString { get; set; }
    }

    public class HomeRequest : BaseRequestDto { }

    public class TestResponse : BaseResponseDto
    {
        public string AssertString { get; set; }
    }

    public class TestRequest : BaseRequestDto
    {
        public string RequestString { get; set; }
    }
}
