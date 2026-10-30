using System.Text.Json.Serialization;

namespace Revit.TestRunner.Shared.Dto
{
    /// <summary>
    /// Dto for a test run request.
    /// </summary>
    public class TestRequestDto : BaseRequestDto
    {
        public TestRequestDto() : base( DtoType.TestRequestDto )
        {
        }

        /// <summary>
        /// All tests to execute.
        /// </summary>
        [JsonPropertyOrder( 11 )]
        public TestCaseDto[] Cases { get; set; }
    }
}
