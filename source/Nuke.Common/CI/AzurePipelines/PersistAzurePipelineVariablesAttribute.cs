// Copyright 2023 Maintainers of NUKE.
// Distributed under the MIT License.
// https://github.com/nuke-build/nuke/blob/master/LICENSE

using System.Linq;
using JetBrains.Annotations;
using Nuke.Common.Execution;
using Nuke.Common.Utilities;
using Nuke.Common.ValueInjection;

namespace Nuke.Common.CI.AzurePipelines;

[PublicAPI]
public class PersistAzurePipelineVariablesAttribute : BuildExtensionAttributeBase, IOnTargetSucceeded, IOnTargetFailed
{
    public void OnTargetSucceeded(ExecutableTarget target)
    {
        SetOutputVariables();
    }

    public void OnTargetFailed(ExecutableTarget target)
    {
        SetOutputVariables();
    }

    private void SetOutputVariables()
    {
        var variables = ValueInjectionUtility.GetParameterMembers(Build.GetType(), includeUnlisted: false)
            .Where(x => x.HasCustomAttribute<VariableAttribute>());

        foreach (var variable in variables)
        {
            AzurePipelines.Instance?.SetVariable(variable.Name, variable.GetValue(Build) as string, isOutput: true);
        }
    }
}
