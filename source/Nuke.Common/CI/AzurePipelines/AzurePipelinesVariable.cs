// Copyright 2023 Maintainers of NUKE.
// Distributed under the MIT License.
// https://github.com/nuke-build/nuke/blob/master/LICENSE

using System;
using JetBrains.Annotations;
using Nuke.Common.Utilities;

namespace Nuke.Common.CI.AzurePipelines;

[PublicAPI]
public class AzurePipelinesVariable : ConfigurationEntity
{
    public string Name { get; set; }
    public string DefaultValue { get; set; }
    public bool IsParameterVariable { get; set; }

    public override void Write(CustomFileWriter writer)
    {
        writer.WriteLine($"- name: {Name}");
        writer.WriteLine(!IsParameterVariable ? $"  value: {DefaultValue}" : $"  value: ${{{{ parameters.{Name} }}}}");
    }
}
