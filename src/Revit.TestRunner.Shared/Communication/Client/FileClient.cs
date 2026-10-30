using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Revit.TestRunner.Shared.Dto;

namespace Revit.TestRunner.Shared.Communication.Client
{
    /// <summary>
    /// Generic client for HTTP like file based communication.
    /// </summary>
    public class FileClient
    {
        private const string RequestExtension = ".request";
        private const string ResponseExtension = ".response";

        private readonly string mClientName;
        private readonly string mClientVersion;

        /// <summary>
        /// Constructor. Create Folder if not exist.
        /// </summary>
        public FileClient( string basePath, string clientName = "", string clientVersion = "" )
        {
            BasePath = basePath;
            mClientName = clientName;
            mClientVersion = clientVersion;

            if( !Directory.Exists( BasePath ) ) {
                Directory.CreateDirectory( BasePath );
            }
        }

        /// <summary>
        /// Get the base path.
        /// </summary>
        public string BasePath { get; }

        /// <summary>
        /// Interval to check for the response file.
        /// </summary>
        public TimeSpan PollInterval { get; set; } = TimeSpan.FromMilliseconds( 100 );

        /// <summary>
        /// Responses older than this age are considered orphaned (client gave up) and are removed.
        /// </summary>
        public TimeSpan OrphanedResponseAge { get; set; } = TimeSpan.FromMinutes( 10 );

        /// <summary>
        /// Post a request json object and get back a response json object.
        /// Path can be absolute or relative. Must be under <see cref="BasePath"/>.
        /// </summary>
        public async Task<TResponse> GetJson<TResponse>( string path, CancellationToken cancellationToken, int maxTry = 10, int timeout = 10000 ) where TResponse : BaseResponseDto
        {
            TResponse result = null;

            for( int i = 0; i < maxTry && !cancellationToken.IsCancellationRequested; i++ ) {
                result = await GetJson<NoParameterDto, TResponse>( path, new NoParameterDto(), cancellationToken, timeout );
                if( result != null ) break;
            }

            return result;
        }

        /// <summary>
        /// Post a request json object and get back a response json object.
        /// Path can be absolute or relative. Must be under <see cref="BasePath"/>.
        /// Returns null on timeout or cancellation. The request is withdrawn in that case.
        /// </summary>
        public async Task<TResponse> GetJson<TRequest, TResponse>( string path, TRequest request, CancellationToken cancellationToken, int timeout = 10000 )
            where TResponse : BaseResponseDto
            where TRequest : BaseRequestDto
        {
            string id = GenerateId();

            request.RequestId = id;
            request.ClientName = mClientName;
            request.ClientVersion = mClientVersion;
            request.Timestamp = DateTime.Now;

            string requestString = JsonHelper.ToString( request );

            string absolutePath = GetAbsolutePath( path );
            string requestFilePath = Path.Combine( absolutePath, id + RequestExtension );
            string responseFilePath = Path.Combine( absolutePath, id + ResponseExtension );

            RemoveOrphanedResponses( absolutePath );

            if( !FileHelper.WriteStringAtomic( requestFilePath, requestString ) ) {
                return default;
            }

            var stopwatch = Stopwatch.StartNew();

            while( stopwatch.ElapsedMilliseconds < timeout && !cancellationToken.IsCancellationRequested ) {
                var response = TryReadResponse<TResponse>( responseFilePath );
                if( response != null ) return response;

                try {
                    await Task.Delay( PollInterval, cancellationToken );
                }
                catch( OperationCanceledException ) {
                    break;
                }
            }

            // Withdraw the request. If the server consumed it in the meantime, pick up a late response.
            FileHelper.DeleteWithLock( requestFilePath );

            return TryReadResponse<TResponse>( responseFilePath );
        }

        /// <summary>
        /// Read and delete the response file. Returns null if not (yet) available.
        /// </summary>
        private static TResponse TryReadResponse<TResponse>( string responseFilePath ) where TResponse : BaseResponseDto
        {
            if( !File.Exists( responseFilePath ) ) return null;

            var responseString = FileHelper.ReadStringWithLock( responseFilePath, 50, 2000 );
            if( string.IsNullOrEmpty( responseString ) ) return null;

            FileHelper.DeleteWithLock( responseFilePath );

            return JsonHelper.FromString<TResponse>( responseString );
        }

        /// <summary>
        /// Remove responses, no client is waiting for anymore.
        /// </summary>
        private void RemoveOrphanedResponses( string directory )
        {
            try {
                foreach( var file in new DirectoryInfo( directory ).GetFiles( "*" + ResponseExtension ) ) {
                    if( DateTime.Now - file.LastWriteTime > OrphanedResponseAge ) FileHelper.DeleteWithLock( file.FullName );
                }
            }
            catch {
                // cleanup is best effort
            }
        }

        /// <summary>
        /// Check if the given path is valid. Can be absolut ore relative.
        /// Directory must exist and must be under <see cref="BasePath"/>.
        /// </summary>
        private string GetAbsolutePath( string path )
        {
            string absolutPath = null;

            if( Directory.Exists( path ) ) {
                absolutPath = path;
            }
            else if( Directory.Exists( Path.Combine( BasePath, path ) ) ) {
                absolutPath = Path.Combine( BasePath, path );
            }

            if( string.IsNullOrEmpty( absolutPath ) || !absolutPath.StartsWith( BasePath ) ) {
                throw new NotFoundException( absolutPath );
            }

            return absolutPath;
        }

        /// <summary>
        /// Generate a unique id. Starts with a timestamp, so ids are sortable by creation time.
        /// </summary>
        public static string GenerateId()
        {
            return $"{DateTime.Now:yyyyMMdd-HHmmss}_{Guid.NewGuid().ToString( "N" ).Substring( 0, 12 )}";
        }
    }

    public class NotFoundException : Exception
    {
        public NotFoundException( string path ) : base( $"Path not found '{path}'" )
        {
            Path = path;
        }

        public string Path { get; }
    }
}
