using System;
using System.Text.Json.Serialization;

namespace Revit.TestRunner.Shared.Dto
{
    /// <summary>
    /// Base dto for all responses.
    /// </summary>
    public abstract class BaseResponseDto
    {
        protected BaseResponseDto()
        {
            DtoType = DtoType.Unknown;
        }

        protected BaseResponseDto( DtoType dtoType )
        {
            DtoType = dtoType;
        }

        [JsonPropertyOrder( 1 )]
        public DtoType DtoType { get; }

        [JsonPropertyOrder( 2 )]
        public string RequestId { get; set; }

        [JsonPropertyOrder( 3 )]
        public DateTime Timestamp { get; set; }

        /// <summary>
        /// Error message, if the request could not be processed. Null if successful.
        /// </summary>
        [JsonPropertyOrder( 4 ), JsonIgnore( Condition = JsonIgnoreCondition.WhenWritingNull )]
        public string Error { get; set; }

        /// <summary>
        /// True if <see cref="Error"/> is set.
        /// </summary>
        [JsonIgnore]
        public bool HasError => !string.IsNullOrEmpty( Error );

        [JsonPropertyOrder( 100 )]
        public string ThisPath { get; set; }
    }
}
