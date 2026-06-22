// Copyright 2023 Maintainers of NUKE.
// Distributed under the MIT License.
// https://github.com/nuke-build/nuke/blob/master/LICENSE

using JetBrains.Annotations;
using Nuke.Common.Utilities;
using Nuke.Common.Utilities.Collections;

namespace Nuke.Common.CI.AzurePipelines.Configuration;

[PublicAPI]
public class AzurePipelinesConfiguration : ConfigurationEntity
{
    public string[] VariableGroups { get; set; }

    [CanBeNull]
    public AzurePipelinesVcsPushTrigger VcsPushTrigger { get; set; }

    [CanBeNull]
    public AzurePipelinesVcsPushTrigger VcsPullRequestTrigger { get; set; }

    public AzurePipelinesStage[] Stages { get; set; }

    public AzurePipelinesParameter[] Parameters { get; set; } = new AzurePipelinesParameter[0];
    public AzurePipelinesVariable[] Variables { get; set; } = new AzurePipelinesVariable[0];
    public AzurePipelineResource[] Resources { get; set; } = new AzurePipelineResource[0];

    public override void Write(CustomFileWriter writer)
    {
        if (Parameters.Length > 0)
        {
            using (writer.WriteBlock("parameters:"))
            {
                Parameters.ForEach(x => x.Write(writer));
                writer.WriteLine();
            }
        }

        if (Resources.Length > 0)
        {
            using (writer.WriteBlock("resources:"))
            using (writer.WriteBlock("repositories:"))
            {
                Resources.ForEach(x => x.Write(writer));
                writer.WriteLine();
            }
        }

        if (VariableGroups.Length > 0 || Variables.Length > 0)
        {
            using (writer.WriteBlock("variables:"))
            {
                VariableGroups.ForEach(x => writer.WriteLine($"- group: {x}"));
                Variables.ForEach(x => x.Write(writer));
                writer.WriteLine();
            }
        }

        if (VcsPushTrigger != null)
        {
            using (writer.WriteBlock("trigger:"))
            {
                VcsPushTrigger.Write(writer);
                writer.WriteLine();
            }
        }

        if (VcsPullRequestTrigger != null)
        {
            using (writer.WriteBlock("pr:"))
            {
                VcsPullRequestTrigger.Write(writer);
                writer.WriteLine();
            }
        }

        using (writer.WriteBlock("stages:"))
        {
            Stages.ForEach(x => x.Write(writer));
        }
    }
}
