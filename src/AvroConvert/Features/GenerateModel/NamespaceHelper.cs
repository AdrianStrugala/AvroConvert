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
using System.Linq;
using Newtonsoft.Json.Linq;
using SolTechnology.Avro.Features.GenerateModel.NetModel;

namespace SolTechnology.Avro.Features.GenerateModel
{
    internal class NamespaceHelper
    {
        internal void EnsureUniqueNames(NetModel.NetModel model)
        {
            foreach (IGrouping<string, INetType> netTypes in model.NetTypes.GroupBy(c => c.Name))
            {
                if (netTypes.Count() == 1)
                {
                    continue;
                }


                foreach (var netClass in netTypes.OfType<NetClass>().ToList())
                {
                    foreach (var avroField in model.NetTypes.OfType<NetClass>().ToList()
                                 .SelectMany(c => c.Fields.Concat(c.Fields.SelectMany(f => f.UnionMembers)))
                                 .Where(f => ElementType(f.FieldType) == netClass.Name &&
                                             f.Namespace == netClass.ClassNamespace))
                    {
                        if (!string.IsNullOrWhiteSpace(avroField.Namespace))
                        {
                            avroField.FieldType = avroField.Namespace + avroField.FieldType;
                        }
                    }

                    //deduplicate classes
                    if (!string.IsNullOrWhiteSpace(netClass.ClassNamespace))
                    {
                        var nameWithNamespace = netClass.ClassNamespace + netClass.Name;
                        if (model.NetTypes.Any(x => x.Name == nameWithNamespace))
                        {
                            model.NetTypes.Remove(netClass);
                        }
                        else
                        {
                            netClass.Name = nameWithNamespace;
                        }
                    }
                }

                //deduplicate enums
                var netEnums = netTypes.OfType<NetEnum>().ToList();
                if (netEnums.Select(e => Namespace(e.AvroNamespace)).Distinct().Count() > 1)
                {
                    // Enums of one name in several namespaces (e.g. from two schemas) are different types: named like classes.
                    foreach (var sameNamespace in netEnums.GroupBy(e => Namespace(e.AvroNamespace)))
                    {
                        var ns = sameNamespace.Key;
                        var kept = sameNamespace.First();
                        foreach (var netEnum in sameNamespace.Skip(1))
                        {
                            model.NetTypes.Remove(netEnum);
                        }
                        if (string.IsNullOrWhiteSpace(ns))
                        {
                            continue;
                        }

                        foreach (var avroField in model.NetTypes.OfType<NetClass>().ToList()
                                     .SelectMany(c => c.Fields.Concat(c.Fields.SelectMany(f => f.UnionMembers)))
                                     .Where(f => ElementType(f.FieldType) == kept.Name && f.Namespace == ns))
                        {
                            avroField.FieldType = ns + avroField.FieldType;
                        }
                        kept.Name = ns + kept.Name;
                    }
                }
                else if (netEnums.Any())
                {
                    foreach (var netEnum in netEnums)
                    {
                        model.NetTypes.Remove(netEnum);
                    }
                    model.NetTypes.Add(netEnums.First());
                }
            }
        }

        private static string Namespace(string avroNamespace) => (avroNamespace ?? "").Replace(".", "");

        /// <summary>The type an array or a nullable is of: <c>Id</c> for <c>Id</c>, <c>Id?</c>, <c>Id[]</c>, <c>Id[]?</c>, <c>Id?[][]</c>.</summary>
        private static string ElementType(string fieldType)
        {
            var type = fieldType;
            while (type.EndsWith("?") || type.EndsWith("[]"))
            {
                type = type.EndsWith("?") ? type[..^1] : type[..^2];
            }
            return type;
        }
    }
}
