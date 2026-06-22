// Copyright 2023 Maintainers of NUKE.
// Distributed under the MIT License.
// https://github.com/nuke-build/nuke/blob/master/LICENSE

using System;
using System.Collections.Generic;
using System.Linq;
using JetBrains.Annotations;
using Nuke.Common.Utilities;
using Nuke.Common.Utilities.Collections;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace Nuke.Common.CI.AzurePipelines.Configuration;

[PublicAPI]
public class AzurePipelinesTemplate : AzurePipelinesStep
{
    private readonly dynamic _parameters;

    public AzurePipelinesTemplate(string templateName, dynamic parameters = null)
    {
        _parameters = parameters;
        TemplateName = templateName;
        Imports = new Dictionary<string, string>();
    }

    public string[] InvokedTargets { get; set; }
    public string PartitionName { get; set; }
    public Dictionary<string, string> Imports { get; set; }

    public string TemplateName { get; set; }

    public override void Write(CustomFileWriter writer)
    {
        using (writer.WriteBlock($"- template: {TemplateName}"))
        {
            if (_parameters != null)
            {
                using (writer.WriteBlock("parameters:"))
                {
                    var serializer = new SerializerBuilder()
                        .WithNamingConvention(CamelCaseNamingConvention.Instance)
                        .Build();
                    var yaml = (string) serializer.Serialize(_parameters);
                    var lines = yaml.Split(new[] { Environment.NewLine }, StringSplitOptions.None);
                    foreach (var line in lines)
                    {
                        writer.WriteLine(line);
                    }
                }
            }

            if (Imports.Any())
            {
                using (writer.WriteBlock("env:"))
                {
                    Imports.ForEach(x => writer.WriteLine($"{x.Key}: {x.Value}"));
                }
            }
        }
    }
}
