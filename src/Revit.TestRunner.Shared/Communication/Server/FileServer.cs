using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Revit.TestRunner.Shared.Dto;

namespace Revit.TestRunner.Shared.Communication.Server
{
    /// <summary>
    /// Server for File based communication
    /// </summary>
    public class FileServer
    {
        private const string RequestExtension = ".request";
        private const string ResponseExtension = ".response";

        private readonly List<Route> mRoutes;
        private readonly object mLock = new object();
        private CancellationTokenSource mCancellation;
        private Task mConcurrentTask;

        /// <summary>
        /// Constructor.
        /// </summary>
        public FileServer( string basePath )
        {
            BasePath = basePath;
            mRoutes = new List<Route>();
        }

        /// <summary>
        /// Get the base path.
        /// </summary>
        private string BasePath { get; }

        /// <summary>
        /// Callback for errors occurred while processing requests. Server keeps running.
        /// </summary>
        public Action<string, Exception> ErrorLogger { get; set; }

        /// <summary>
        /// Requests older than this age are removed on route registration, because no client is waiting anymore.
        /// </summary>
        public TimeSpan StaleRequestAge { get; set; } = TimeSpan.FromMinutes( 2 );

        /// <summary>
        /// Polling interval of the concurrent routes.
        /// </summary>
        public TimeSpan ConcurrentPollInterval { get; set; } = TimeSpan.FromMilliseconds( 200 );

        /// <summary>
        /// True if the concurrent routes loop is running.
        /// </summary>
        public bool IsRunning => mConcurrentTask != null && !mConcurrentTask.IsCompleted;

        /// <summary>
        /// Register a route. Route is relative to <see cref="BasePath"/>.
        /// </summary>
        public void RegisterRoute<TRequest, TResponse>( string route, Func<TRequest, TResponse> func, bool concurrent = false )
            where TRequest : BaseRequestDto
            where TResponse : BaseResponseDto, new()
        {
            if( mRoutes.Select( r => r.RoutePath ).Contains( route ) ) {
                throw new Exception( $"Route already registered! {route}" );
            }

            var routeObject = new Route<TRequest, TResponse>( route, func, concurrent );

            mRoutes.Add( routeObject );

            var routeDirectory = new DirectoryInfo( Path.Combine( BasePath, route ) );
            if( !routeDirectory.Exists ) routeDirectory.Create();

            CleanupRouteDirectory( routeDirectory );
        }

        /// <summary>
        /// Start loop processing all concurrent routes. Stop it with <see cref="Stop"/>.
        /// </summary>
        public void StartConcurrentRoutes()
        {
            lock( mLock ) {
                if( IsRunning ) return;

                mCancellation = new CancellationTokenSource();
                var token = mCancellation.Token;

                mConcurrentTask = Task.Run( async () => {
                    while( !token.IsCancellationRequested ) {
                        ProceedNext( true );

                        try {
                            await Task.Delay( ConcurrentPollInterval, token );
                        }
                        catch( OperationCanceledException ) {
                            break;
                        }
                    }
                }, token );
            }
        }

        /// <summary>
        /// Stop the loop of the concurrent routes.
        /// </summary>
        public void Stop()
        {
            lock( mLock ) {
                if( mCancellation == null ) return;

                mCancellation.Cancel();

                try {
                    mConcurrentTask?.Wait( TimeSpan.FromSeconds( 2 ) );
                }
                catch( AggregateException ) {
                    // canceled
                }

                mCancellation.Dispose();
                mCancellation = null;
                mConcurrentTask = null;
            }
        }

        /// <summary>
        /// Process next Request. Order from Route registration.
        /// Never throws, errors are reported to <see cref="ErrorLogger"/>.
        /// Returns true if a request has been processed.
        /// </summary>
        public bool ProceedNextNotConcurrent()
        {
            return ProceedNext( false );
        }

        /// <summary>
        /// Process next request of concurrent or not concurrent routes.
        /// </summary>
        private bool ProceedNext( bool concurrent )
        {
            foreach( var route in mRoutes.Where( r => r.Concurrent == concurrent ) ) {
                try {
                    var request = GetRouteRequest( route );

                    if( request != null ) {
                        var exception = request.Execute( BasePath );
                        if( exception != null ) LogError( $"Error processing request on route '{route.RoutePath}'", exception );

                        return true;
                    }
                }
                catch( Exception e ) {
                    LogError( $"Error on route '{route.RoutePath}'", e );
                }
            }

            return false;
        }

        /// <summary>
        /// Get request from <paramref name="route"/>. The request File will be deleted.
        /// Returns null if no pending request in <paramref name="route"/>.
        /// An invalid request file is answered with an error response.
        /// </summary>
        private Request GetRouteRequest( Route route )
        {
            Request result = null;

            var files = Directory.GetFiles( Path.Combine( BasePath, route.RoutePath ), "*" + RequestExtension )
                .Where( f => f.EndsWith( RequestExtension, StringComparison.OrdinalIgnoreCase ) )
                .OrderBy( f => f );
            var file = files.FirstOrDefault();

            if( file != null ) {
                var id = Path.GetFileNameWithoutExtension( file );

                try {
                    var request = JsonHelper.FromFile( file, route.RequestType );
                    if( request == null ) throw new InvalidDataException( "Request file is empty or could not be read." );

                    result = route.CreateRequest( id, request, route );
                }
                catch( Exception e ) {
                    LogError( $"Invalid request '{file}'", e );
                    Request.WriteResponse( BasePath, route, id, null, route.CreateErrorResponse( $"Invalid request: {e.Message}" ) );
                }
                finally {
                    FileHelper.DeleteWithLock( file );
                }
            }

            return result;
        }

        /// <summary>
        /// Remove leftovers of a previous session: responses nobody picked up, temporary files and outdated requests.
        /// </summary>
        private void CleanupRouteDirectory( DirectoryInfo routeDirectory )
        {
            foreach( var file in routeDirectory.GetFiles() ) {
                try {
                    bool delete = file.Name.EndsWith( ResponseExtension, StringComparison.OrdinalIgnoreCase )
                                  || file.Name.EndsWith( FileHelper.TempFileExtension, StringComparison.OrdinalIgnoreCase )
                                  || ( file.Name.EndsWith( RequestExtension, StringComparison.OrdinalIgnoreCase )
                                       && DateTime.Now - file.LastWriteTime > StaleRequestAge );

                    if( delete ) FileHelper.DeleteWithLock( file.FullName );
                }
                catch( Exception e ) {
                    LogError( $"Cleanup of '{file.FullName}' failed", e );
                }
            }
        }

        private void LogError( string message, Exception exception )
        {
            try {
                ErrorLogger?.Invoke( message, exception );
            }
            catch {
                // logging must never break the server
            }
        }
    }
}
