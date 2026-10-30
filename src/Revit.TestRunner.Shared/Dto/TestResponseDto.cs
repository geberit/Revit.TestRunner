using System.Text.Json.Serialization;

namespace Revit.TestRunner.Shared.Dto
{
    /// <summary>
    /// Response dto for a test run request.
    /// Conains information about the run.
    /// </summary>
    public class TestResponseDto : BaseResponseDto
    {
        public TestResponseDto() : base( DtoType.TestResponseDto )
        {
        }

        [JsonPropertyOrder( 11 )]
        public string ResponseDirectory { get; set; }

        [JsonPropertyOrder( 12 )]
        public string ResultFile { get; set; }

        [JsonPropertyOrder( 13 )]
        public string ResultXmlFile { get; set; }

        [JsonPropertyOrder( 14 )]
        public string SummaryFile { get; set; }
    }
}