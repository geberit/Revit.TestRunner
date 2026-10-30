using System;
using System.IO;
using Revit.TestRunner.Shared.Dto;

namespace Revit.TestRunner.Shared.Communication.Server
{
    /// <summary>
    /// Represets a specific request.
    /// </summary>
    public abstract class Request
    {
        /// <summary>
        /// Constructor
        /// </summary>
        protected Request( string id, object request, Route route )
        {
            Id = id;
            Route = route;
            RequestObject = request;
        }

        /// <summary>
        /// Associated <see cref="Server.Route"/>
        /// </summary>
        protected Route Route { get; }

        /// <summary>
        /// Request object.
        /// </summary>
        protected object RequestObject { get; }

        /// <summary>
        /// Request Id. 
        /// </summary>
        protected string Id { get; }

        /// <summary>
        /// Execute the Route function and write the response file.
        /// Exceptions of the route function are returned in the response <see cref="BaseResponseDto.Error"/>
        /// and returned to the caller. Returns null if the route function succeeded.
        /// </summary>
        public abstract Exception Execute( string basePath );

        /// <summary>
        /// Write <paramref name="response"/> as answer to request <paramref name="id"/> of <paramref name="route"/>.
        /// </summary>
        internal static void WriteResponse( string basePath, Route route, string id, object requestObject, BaseResponseDto response )
        {
            var responseFilePath = Path.Combine( basePath, route.RoutePath, $"{id}.response" );

            response.Timestamp = DateTime.Now;
            response.RequestId = id;
            response.ThisPath = responseFilePath;

            try {
                var logPath = Path.Combine( basePath, route.LogPath );
                Directory.CreateDirectory( logPath );
                JsonHelper.ToFile( Path.Combine( logPath, $"{id}.response" ), response );
                if( requestObject != null ) JsonHelper.ToFile( Path.Combine( logPath, $"{id}.request" ), requestObject );
            }
            catch {
                // request logging must not prevent the response
            }

            JsonHelper.ToFile( responseFilePath, response );
        }
    }

    /// <summary>
    /// Represets a specific request.
    /// </summary>
    public class Request<TRequest, TResponse> : Request where TResponse : BaseResponseDto, new()
    {
        /// <summary>
        /// Constructor
        /// </summary>
        public Request( string id, TRequest request, Route route ) : base( id, request, route )
        {
        }

        /// <summary>
        /// Request object.
        /// </summary>
        protected new TRequest RequestObject => (TRequest)base.RequestObject;

        /// <summary>
        /// Execute the Route function and write the response file.
        /// </summary>
        public override Exception Execute( string basePath )
        {
            var route = (Route<TRequest, TResponse>)Route;
            Exception exception = null;
            TResponse response;

            try {
                // The file name is the authoritative request id, the id in the content must not differ (e.g. missing or a path).
                if( RequestObject is BaseRequestDto requestDto ) requestDto.RequestId = Id;

                response = route.Func( RequestObject ) ?? new TResponse { Error = "No response from route." };
            }
            catch( Exception e ) {
                exception = e;
                response = new TResponse { Error = e.Message };
            }

            WriteResponse( basePath, Route, Id, RequestObject, response );

            return exception;
        }
    }
}
