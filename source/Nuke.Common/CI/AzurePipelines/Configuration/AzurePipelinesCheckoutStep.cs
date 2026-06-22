// Copyright 2023 Maintainers of NUKE.
// Distributed under the MIT License.
// https://github.com/nuke-build/nuke/blob/master/LICENSE

using JetBrains.Annotations;
using Nuke.Common.Utilities;

namespace Nuke.Common.CI.AzurePipelines.Configuration;

[PublicAPI]
public enum AzurePipelinesCheckoutType
{
    Self,
    None
}

// Explicit checkout step supporting `checkout: self` / `checkout: none`.
// Distinct from the upstream AzurePipelineCheckoutStep (singular), which always emits `checkout: self`
// with lfs/submodules/fetchDepth/clean options.
[PublicAPI]
public class AzurePipelinesCheckoutStep : AzurePipelinesStep
{
    public AzurePipelinesCheckoutType CheckoutType { get; }
    public bool Submodules { get; }

    public AzurePipelinesCheckoutStep(AzurePipelinesCheckoutType checkoutType, bool submodules = false)
    {
        CheckoutType = checkoutType;
        Submodules = submodules;
    }

    public override void Write(CustomFileWriter writer)
    {
        using (writer.WriteBlock($"- checkout: {CheckoutType.ToString().ToLower()}"))
        {
            if (Submodules)
            {
                writer.WriteLine("submodules: true");
            }
        }
    }
}
