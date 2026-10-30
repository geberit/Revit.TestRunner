using System;
using System.Text.Json.Serialization;
using Revit.TestRunner.Shared.Communication;

namespace Revit.TestRunner.Shared.Dto
{
    /// <summary>
    /// Represents the current state of a test run.
    /// </summary>
    public class TestRunStateDto
    {
        [JsonPropertyOrder( 1 )]
        public DateTime Timestamp { get; set; }

        [JsonPropertyOrder( 2 )]
        public string Id { get; set; }

        [JsonPropertyOrder( 5 )]
        public DateTime StartTime { get; set; }

        [JsonPropertyOrder( 6 )]
        public DateTime EndTime { get; set; }

        [JsonPropertyOrder( 7 )]
        public string Output { get; set; }

        [JsonPropertyOrder( 8 )]
        public string SummaryFile { get; set; }

        [JsonPropertyOrder( 9 )]
        public TestState State { get; set; }

        [JsonPropertyOrder( 10 )]
        public TestCaseDto[] Cases { get; set; }

        /// <summary>
        /// True if the run has been canceled. Not executed cases are <see cref="TestState.Ignore"/>.
        /// </summary>
        [JsonPropertyOrder( 11 )]
        public bool IsCanceled { get; set; }
    }
}
