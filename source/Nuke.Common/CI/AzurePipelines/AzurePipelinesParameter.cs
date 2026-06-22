// Copyright 2023 Maintainers of NUKE.
// Distributed under the MIT License.
// https://github.com/nuke-build/nuke/blob/master/LICENSE

using System;
using System.Collections.Generic;
using JetBrains.Annotations;
using Nuke.Common.Utilities;

namespace Nuke.Common.CI.AzurePipelines;

[PublicAPI]
public class AzurePipelinesParameter : ConfigurationEntity
{
    public string Name { get; set; }
    public string Description { get; set; }
    public Dictionary<string, object> Options { get; set; }
    public string Type { get; set; }
    public string DefaultValue { get; set; }

    public override void Write(CustomFileWriter writer)
    {
        writer.WriteLine($"- name: {Name}");
        writer.WriteLine($"  type: {Type}");

        if (!string.IsNullOrEmpty(DefaultValue))
            writer.WriteLine($"  default: {DefaultValue}");
    }
}
