using System;
using System.Text.Json.Serialization;

namespace Revit.TestRunner.Shared.Dto
{
    /// <summary>
    /// Base dto for all requests.
    /// </summary>
    public abstract class BaseRequestDto
    {
        protected BaseRequestDto()
        {
            DtoType = DtoType.Unknown;
        }

        protected BaseRequestDto( DtoType dtoType )
        {
            DtoType = dtoType;
        }

        [JsonPropertyOrder( 1 )]
        public DtoType DtoType { get; }

        [JsonPropertyOrder( 2 )]
        public string RequestId { get; set; }

        [JsonPropertyOrder( 3 )]
        public DateTime Timestamp { get; set; }

        [JsonPropertyOrder( 8 )]
        public string ClientName { get; set; }

        [JsonPropertyOrder( 9 )]
        public string ClientVersion { get; set; }
    }
}
