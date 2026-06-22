// Copyright 2023 Maintainers of NUKE.
// Distributed under the MIT License.
// https://github.com/nuke-build/nuke/blob/master/LICENSE

using JetBrains.Annotations;
using Nuke.Common.Utilities;

namespace Nuke.Common.CI.AzurePipelines.Configuration;

[PublicAPI]
public class AzurePipelineResource : ConfigurationEntity
{
    public string Repository { get; set; }
    public string Name { get; set; }

    public override void Write(CustomFileWriter writer)
    {
        using (writer.WriteBlock($"- repository: {Repository}"))
        {
            writer.WriteLine("type: git");
            writer.WriteLine($"name: {Name}");
        }
    }
}
