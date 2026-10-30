using System.Text.Json.Serialization;

namespace Revit.TestRunner.Shared.Dto
{
    /// <summary>
    /// Dto for an assembly explore request.
    /// </summary>
    public class ExploreRequestDto : BaseRequestDto
    {
        public ExploreRequestDto() : base( DtoType.ExploreRequestDto )
        {
        }

        /// <summary>
        /// File path of the assembly to request.
        /// </summary>
        [JsonPropertyOrder( 11 )]
        public string AssemblyPath { get; set; }
    }
}
