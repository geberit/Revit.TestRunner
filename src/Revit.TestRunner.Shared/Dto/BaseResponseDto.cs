using System;
using Newtonsoft.Json;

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

        [JsonProperty( Order = 1 )]
        public DtoType DtoType { get; }

        [JsonProperty( Order = 2 )]
        public string RequestId { get; set; }

        [JsonProperty( Order = 3 )]
        public DateTime Timestamp { get; set; }

        /// <summary>
        /// Error message, if the request could not be processed. Null if successful.
        /// </summary>
        [JsonProperty( Order = 4, NullValueHandling = NullValueHandling.Ignore )]
        public string Error { get; set; }

        /// <summary>
        /// True if <see cref="Error"/> is set.
        /// </summary>
        [JsonIgnore]
        public bool HasError => !string.IsNullOrEmpty( Error );

        [JsonProperty( Order = 100 )]
        public string ThisPath { get; set; }
    }
}
