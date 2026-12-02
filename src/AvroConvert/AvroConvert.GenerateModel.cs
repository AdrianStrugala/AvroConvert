#region license
/**Copyright (c) 2019-2026 Adrian Strugała (SolTechnology)
*
* Licensed under the PolyForm Noncommercial License 1.0.0, the PolyForm Small Business License 1.0.0,
* or the SolTechnology Commercial Licence – pick the one that applies to you. See LICENSE.md:
*
* https://github.com/AdrianStrugala/AvroConvert/blob/master/LICENSE.md
*
* Unless required by applicable law or agreed to in writing, software
* distributed under the License is distributed on an "AS IS" BASIS,
* WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
*
* Required Notice: Copyright Adrian Strugała (https://soltechnology.dev)
*/
#endregion
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using SolTechnology.Avro.Features.GenerateModel;
using System.Diagnostics.CodeAnalysis;
using SolTechnology.Avro.Infrastructure;

namespace SolTechnology.Avro
{
    public static partial class AvroConvert
    {
        /// <summary>
        /// Generates C# .NET classes from given AVRO object containing schema
        /// </summary>
        [RequiresUnreferencedCode(AotMessages.Reflection), RequiresDynamicCode(AotMessages.DynamicCode)]
        public static string GenerateModel(byte[] avroBytes)
        {
            var generateClassHandler = new GenerateModel();
            var result = generateClassHandler.FromAvroObject(avroBytes);

            return result;
        }

        /// <summary>
        /// Generates C# .NET classes from given AVRO schema
        /// </summary>
        [RequiresUnreferencedCode(AotMessages.Reflection), RequiresDynamicCode(AotMessages.DynamicCode)]
        public static string GenerateModel(AvroSchema schema)
        {
            return GenerateModel(schema.Json);
        }

        /// <summary>
        /// Generates C# .NET classes from several AVRO schemas (JSON), e.g. .avsc files that use records, enums or fixed types
        /// defined in each other, in any order and also both ways. A type defined in more than one schema is generated once.
        /// </summary>
        /// <remarks>
        /// Takes JSON, not <see cref="AvroSchema"/>: a schema that uses a type from another file is not complete on its own.
        /// </remarks>
        [RequiresUnreferencedCode(AotMessages.Reflection), RequiresDynamicCode(AotMessages.DynamicCode)]
        public static string GenerateModel(IEnumerable<string> schemas)
        {
            ArgumentNullException.ThrowIfNull(schemas);
            return new GenerateModel().FromAvroSchemas(schemas.ToList());
        }

        /// <summary>
        /// Generates C# .NET classes from given AVRO schema
        /// </summary>
        /// <remarks>Kept for 3.x code and hidden from IntelliSense. Use the overload taking <see cref="AvroSchema"/>.</remarks>
        [EditorBrowsable(EditorBrowsableState.Never)]
        [RequiresUnreferencedCode(AotMessages.Reflection), RequiresDynamicCode(AotMessages.DynamicCode)]
        public static string GenerateModel(string schema)
        {
            var generateClassHandler = new GenerateModel();
            var result = generateClassHandler.FromAvroSchema(schema);

            return result;
        }
    }
}
