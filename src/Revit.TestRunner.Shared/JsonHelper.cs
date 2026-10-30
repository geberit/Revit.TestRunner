using System;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Revit.TestRunner.Shared
{
    /// <summary>
    /// JSON serialization based on System.Text.Json (part of the .NET runtime, no 3rd party dependency).
    /// </summary>
    public static class JsonHelper
    {
        public static JsonSerializerOptions JsonSerializerOptions { get; } = CreateOptions();

        private static JsonSerializerOptions CreateOptions()
        {
            var options = new JsonSerializerOptions {
                WriteIndented = true,
                PropertyNameCaseInsensitive = true,
                ReadCommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            };

            options.Converters.Add( new JsonStringEnumConverter( namingPolicy: null, allowIntegerValues: false ) );
            options.Converters.Add( new UtcDateTimeConverter() );
            options.MakeReadOnly( populateMissingResolver: true );

            return options;
        }

        public static TContent FromFile<TContent>( string aPath )
        {
            TContent result = default;

            if( File.Exists( aPath ) ) {
                string jsonString = FileHelper.ReadStringWithLock( aPath );

                if( !string.IsNullOrWhiteSpace( jsonString ) ) result = FromString<TContent>( jsonString );
            }
            return result;
        }

        public static object FromFile( string aPath, Type type )
        {
            object result = null;

            if( File.Exists( aPath ) ) {
                string jsonString = FileHelper.ReadStringWithLock( aPath );

                if( !string.IsNullOrWhiteSpace( jsonString ) ) result = FromString( jsonString, type );
            }
            return result;
        }

        public static TContent FromString<TContent>( string aJsonString )
        {
            if( aJsonString == null ) throw new ArgumentNullException();

            TContent result = JsonSerializer.Deserialize<TContent>( aJsonString, JsonSerializerOptions );

            return result;
        }

        public static object FromString( string aJsonString, Type type )
        {
            if( aJsonString == null ) throw new ArgumentNullException();

            object result = JsonSerializer.Deserialize( aJsonString, type, JsonSerializerOptions );

            return result;
        }

        public static void ToFile<TContent>( string aFilePath, TContent aContent )
        {
            if( string.IsNullOrEmpty( aFilePath ) ) throw new ArgumentNullException();

            string json = ToString( aContent );

            if( !FileHelper.WriteStringAtomic( aFilePath, json ) ) {
                throw new IOException( $"Could not write file '{aFilePath}'" );
            }
        }

        public static string ToString<TContent>( TContent aContent )
        {
            if( aContent == null ) return "null";

            // Serialize the runtime type, so properties of derived dtos are written if declared as base type.
            return JsonSerializer.Serialize( aContent, aContent.GetType(), JsonSerializerOptions );
        }

        /// <summary>
        /// Writes and reads <see cref="DateTime"/> as UTC (ISO 8601 with 'Z'), unspecified values are treated as UTC.
        /// </summary>
        private sealed class UtcDateTimeConverter : JsonConverter<DateTime>
        {
            public override DateTime Read( ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options )
            {
                return ToUtc( reader.GetDateTime() );
            }

            public override void Write( Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options )
            {
                writer.WriteStringValue( ToUtc( value ).ToString( "O", CultureInfo.InvariantCulture ) );
            }

            private static DateTime ToUtc( DateTime value )
            {
                return value.Kind switch {
                    DateTimeKind.Local => value.ToUniversalTime(),
                    DateTimeKind.Unspecified => DateTime.SpecifyKind( value, DateTimeKind.Utc ),
                    _ => value
                };
            }
        }
    }
}
