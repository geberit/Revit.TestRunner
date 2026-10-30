using System;
using System.Text.Json.Serialization;

namespace Revit.TestRunner.Shared.Dto
{
    /// <summary>
    /// Response dto, for a call on the main path.
    /// Contains information and paths to all functions.
    /// </summary>
    public class HomeDto : BaseResponseDto
    {
        public HomeDto() : base( DtoType.HomeDto )
        {
        }

        /// <summary>
        /// The logfile path.
        /// </summary>
        [JsonPropertyOrder( 12 )]
        public string LogFilePath { get; set; }

        /// <summary>
        /// Current Revit version.
        /// </summary>
        [JsonPropertyOrder( 15 )]
        public string RevitVersion { get; set; }

        /// <summary>
        /// Path for a request to explore an assembly.
        /// </summary>
        [JsonPropertyOrder( 21 )]
        public string ExplorePath { get; set; }

        /// <summary>
        /// Path for a request to start a test run.
        /// </summary>
        [JsonPropertyOrder( 22 )]
        public string TestPath { get; set; }

        /// <summary>
        /// Communication protocol version of the add-in. See <see cref="Communication.Protocol.Version"/>.
        /// </summary>
        [JsonPropertyOrder( 30 )]
        public int ProtocolVersion { get; set; }

        /// <summary>
        /// Version of the Revit.TestRunner add-in.
        /// </summary>
        [JsonPropertyOrder( 31 )]
        public string AddinVersion { get; set; }

        /// <summary>
        /// Process id of the Revit process hosting the add-in.
        /// </summary>
        [JsonPropertyOrder( 32 )]
        public int ProcessId { get; set; }

        /// <summary>
        /// Time the service has been started.
        /// </summary>
        [JsonPropertyOrder( 33 )]
        public DateTime StartedAt { get; set; }

        /// <summary>
        /// True if Revit has finished its startup (first idling) and is able to process Revit requests.
        /// </summary>
        [JsonPropertyOrder( 34 )]
        public bool IsReady { get; set; }

        /// <summary>
        /// True if a test run is in progress.
        /// </summary>
        [JsonPropertyOrder( 35 )]
        public bool IsBusy { get; set; }

        /// <summary>
        /// Request id of the test run in progress.
        /// </summary>
        [JsonPropertyOrder( 36 )]
        public string CurrentRunId { get; set; }
    }
}
