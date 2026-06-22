// Copyright 2023 Maintainers of NUKE.
// Distributed under the MIT License.
// https://github.com/nuke-build/nuke/blob/master/LICENSE

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using JetBrains.Annotations;
using Nuke.Common.CI.AzurePipelines.Configuration;
using Nuke.Common.Execution;
using Nuke.Common.IO;
using Nuke.Common.Tooling;
using Nuke.Common.Utilities;
using Nuke.Common.Utilities.Collections;
using Nuke.Common.ValueInjection;
using static Nuke.Common.IO.PathConstruction;

namespace Nuke.Common.CI.AzurePipelines;

[PublicAPI]
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
public class AzurePipelinesAttribute : ChainedConfigurationAttributeBase
{
    private readonly string _suffix;
    private readonly AzurePipelinesImage[] _images;

    private bool? _triggerBatch;
    private bool? _pullRequestsAutoCancel;
    private bool? _submodules;
    private bool? _largeFileStorage;
    private int? _fetchDepth;
    private bool? _clean;

    // [Variable]-marked members, threaded from GetConfiguration into per-job variable mappings.
    private AzurePipelinesVariable[] _jobVariables = new AzurePipelinesVariable[0];

    public AzurePipelinesAttribute(
        AzurePipelinesImage image,
        params AzurePipelinesImage[] images)
        : this(suffix: null, image, images)
    {
    }

    public AzurePipelinesAttribute(
        [CanBeNull] string suffix,
        AzurePipelinesImage image,
        params AzurePipelinesImage[] images)
    {
        _suffix = suffix?.Replace(oldChar: ' ', newChar: '_');
        _images = new[] { image }.Concat(images).ToArray();
    }

    public override string IdPostfix => _suffix;

    public override Type HostType => typeof(AzurePipelines);
    public override AbsolutePath ConfigurationFile => ConfigurationDirectory / ConfigurationFileName;
    public override IEnumerable<AbsolutePath> GeneratedFiles => new[] { ConfigurationFile };
    protected virtual AbsolutePath ConfigurationDirectory => Build.RootDirectory;
    private string ConfigurationFileName => _suffix != null ? $"azure-pipelines.{_suffix}.yml" : "azure-pipelines.yml";

    public override IEnumerable<string> RelevantTargetNames => InvokedTargets;

    public string[] InvokedTargets { get; set; } = new string[0];

    // Build parameters (by member name) to surface as Azure Pipelines `parameters:`.
    public string[] PipelineParameters { get; set; } = new string[0];

    // Run via a global/dotnet tool instead of the local build script.
    public string GlobalNukeToolPackage { get; set; }
    public string GlobalNukeToolExe { get; set; }
    public string CmdWorkingDirectory { get; set; }

    // Forward the Azure Pipelines System.AccessToken into the build under this variable name.
    public string ImportSystemAccessTokenAs { get; set; }

    public bool TriggerDisabled { get; set; }

    public bool Submodules
    {
        set => _submodules = value;
        get => throw new NotSupportedException();
    }

    public int FetchDepth
    {
        set => _fetchDepth = value;
        get => throw new NotSupportedException();
    }

    public bool Clean
    {
        set => _clean = value;
        get => throw new NotSupportedException();
    }

    public bool LargeFileStorage
    {
        set => _largeFileStorage = value;
        get => throw new NotSupportedException();
    }

    public bool TriggerBatch
    {
        set => _triggerBatch = value;
        get => throw new NotSupportedException();
    }

    public string[] TriggerBranchesInclude { get; set; } = new string[0];
    public string[] TriggerBranchesExclude { get; set; } = new string[0];
    public string[] TriggerTagsInclude { get; set; } = new string[0];
    public string[] TriggerTagsExclude { get; set; } = new string[0];
    public string[] TriggerPathsInclude { get; set; } = new string[0];
    public string[] TriggerPathsExclude { get; set; } = new string[0];

    public bool PullRequestsDisabled { get; set; }

    public bool? PullRequestsAutoCancel
    {
        set => _pullRequestsAutoCancel = value;
        get => throw new NotSupportedException();
    }

    public string[] PullRequestsBranchesInclude { get; set; } = new string[0];
    public string[] PullRequestsBranchesExclude { get; set; } = new string[0];
    public string[] PullRequestsPathsInclude { get; set; } = new string[0];
    public string[] PullRequestsPathsExclude { get; set; } = new string[0];

    public string[] CacheKeyFiles { get; set; } = { "**/global.json", "**/*.csproj", "**/Directory.Packages.props" };
    public string[] CachePaths { get; set; } = { AzurePipelinesCachePaths.Nuke, AzurePipelinesCachePaths.NuGet };

    public string[] ImportVariableGroups { get; set; } = new string[0];
    public string[] ImportSecrets { get; set; } = new string[0];
    public bool EnableAccessToken { get; set; }

    // The build script is invoked through a unix-style `chmod +x ./build.sh; ./build.sh` command
    // (see AzurePipelinesCmdStep), so resolve build.sh rather than the upstream default of build.cmd.
    // Nullable: a global tool (GlobalNukeToolExe/Package) may be used instead of a build script.
    protected override string BuildCmdPath =>
        Build.RootDirectory.GlobFiles("build.sh", "*/build.sh")
            .Select(x => (string) Build.RootDirectory.GetUnixRelativePathTo(x))
            .FirstOrDefault();

    // Allow redirecting the generated YAML to an arbitrary path via the `OutputFile` parameter,
    // falling back to the default ConfigurationFile when unset.
    protected override StreamWriter CreateStream()
    {
        var outputFile = ParameterService.GetParameter<AbsolutePath>("OutputFile");

        if (outputFile != null)
            Directory.CreateDirectory(outputFile.Parent);

        return new StreamWriter(File.Open(outputFile ?? ConfigurationFile, FileMode.Create));
    }

    public override CustomFileWriter CreateWriter(StreamWriter streamWriter)
    {
        return new CustomFileWriter(streamWriter, indentationFactor: 2, commentPrefix: "#");
    }

    public override ConfigurationEntity GetConfiguration(IReadOnlyCollection<ExecutableTarget> relevantTargets)
    {
        (BuildCmdPath ?? GlobalNukeToolExe).NotNull();

        var variables = GetVariables(relevantTargets).ToArray();
        var parameters = GetParameters(relevantTargets).ToArray();
        var parameterVariables = parameters
            .Select(x => new AzurePipelinesVariable { Name = x.Name, DefaultValue = x.Name, IsParameterVariable = true });

        // Threaded into GetJob (via field, preserving the upstream GetStage/GetJob signatures)
        // so dependent jobs can read these as output variables.
        _jobVariables = variables;

        var stages = _images.Select(x => GetStage(x, relevantTargets)).ToArray();

        return new AzurePipelinesConfiguration
               {
                   VariableGroups = ImportVariableGroups,
                   VcsPushTrigger = GetVcsPushTrigger(),
                   VcsPullRequestTrigger = GetVcsPullRequestTrigger(),
                   Stages = stages,
                   Parameters = parameters,
                   Variables = parameterVariables.Union(variables).ToArray(),
                   Resources = GetResources(stages)
               };
    }

    protected virtual IEnumerable<AzurePipelinesVariable> GetVariables(IReadOnlyCollection<ExecutableTarget> relevantTargets)
    {
        return ValueInjectionUtility.GetParameterMembers(Build.GetType(), includeUnlisted: false)
            .Where(x => x.HasCustomAttribute<VariableAttribute>())
            .Select(x => GetVariable(x, required: false));
    }

    protected virtual IEnumerable<AzurePipelinesParameter> GetParameters(IReadOnlyCollection<ExecutableTarget> relevantTargets)
    {
        return ValueInjectionUtility.GetParameterMembers(Build.GetType(), includeUnlisted: false)
            .Except(relevantTargets.SelectMany(x => x.DelegateRequirements
                .Where(y => y is not Expression<Func<bool>>)
                .Select(y => y.GetMemberInfo())))
            .Where(x => !x.HasCustomAttribute<SecretAttribute>() || ImportSecrets.Contains(ParameterService.GetParameterMemberName(x)))
            .Where(x => x.DeclaringType != typeof(NukeBuild) || x.Name == nameof(NukeBuild.Verbosity))
            .Where(x => PipelineParameters.Contains(x.Name))
            .Select(x => GetParameter(x, required: false));
    }

    protected virtual AzurePipelinesVariable GetVariable(MemberInfo member, bool required)
    {
        return new AzurePipelinesVariable
               {
                   Name = ParameterService.GetParameterMemberName(member),
                   DefaultValue = member.GetValue(Build) as string
               };
    }

    protected virtual AzurePipelinesParameter GetParameter(MemberInfo member, bool required)
    {
        var attribute = member.GetCustomAttribute<ParameterAttribute>();
        var valueSet = ParameterService.GetParameterValueSet(member, Build);

        var numericTypes = new HashSet<Type>
                           {
                               typeof(decimal), typeof(short), typeof(long), typeof(int), typeof(float), typeof(double)
                           };

        var memberType = member.GetMemberType();
        string type;
        if (memberType == typeof(string))
            type = "string";
        else if (numericTypes.Contains(memberType))
            type = "number";
        else if (memberType == typeof(bool))
            type = "boolean";
        else
            type = "object";

        return new AzurePipelinesParameter
               {
                   Name = ParameterService.GetParameterMemberName(member),
                   Description = attribute?.Description,
                   Options = valueSet?.ToDictionary(x => x.Text, x => x.Object),
                   Type = type,
                   DefaultValue = member.GetValue(Build) as string
               };
    }

    protected virtual AzurePipelineResource[] GetResources(AzurePipelinesStage[] stages)
    {
        return stages
            .SelectMany(x => x.Jobs.SelectMany(job => job.Steps))
            .OfType<AzurePipelinesTemplate>()
            .Select(x => new AzurePipelineResource
                         {
                             Name = x.TemplateName.Split(new[] { "@" }, StringSplitOptions.None).Last(),
                             Repository = x.TemplateName.Split(new[] { "@" }, StringSplitOptions.None).Last()
                         })
            .DistinctBy(resource => resource.Repository)
            .ToArray();
    }

    [CanBeNull]
    protected AzurePipelinesVcsPushTrigger GetVcsPushTrigger()
    {
        if (!TriggerDisabled &&
            _triggerBatch == null &&
            TriggerBranchesInclude.Length == 0 &&
            TriggerBranchesExclude.Length == 0 &&
            TriggerTagsInclude.Length == 0 &&
            TriggerTagsExclude.Length == 0 &&
            TriggerPathsInclude.Length == 0 &&
            TriggerPathsExclude.Length == 0)
            return null;

        return new AzurePipelinesVcsPushTrigger
               {
                   Disabled = TriggerDisabled,
                   Batch = _triggerBatch,
                   BranchesInclude = TriggerBranchesInclude,
                   BranchesExclude = TriggerBranchesExclude,
                   TagsInclude = TriggerTagsInclude,
                   TagsExclude = TriggerTagsExclude,
                   PathsInclude = TriggerPathsInclude,
                   PathsExclude = TriggerPathsExclude,
               };
    }

    [CanBeNull]
    protected AzurePipelinesVcsPushTrigger GetVcsPullRequestTrigger()
    {
        if (!PullRequestsDisabled &&
            _pullRequestsAutoCancel == null &&
            PullRequestsBranchesInclude.Length == 0 &&
            PullRequestsBranchesExclude.Length == 0 &&
            PullRequestsPathsInclude.Length == 0 &&
            PullRequestsPathsExclude.Length == 0)
            return null;

        return new AzurePipelinesVcsPushTrigger
               {
                   Disabled = PullRequestsDisabled,
                   AutoCancel = _pullRequestsAutoCancel,
                   BranchesInclude = PullRequestsBranchesInclude,
                   BranchesExclude = PullRequestsBranchesExclude,
                   TagsInclude = new string[0],
                   TagsExclude = new string[0],
                   PathsInclude = PullRequestsPathsInclude,
                   PathsExclude = PullRequestsPathsExclude,
               };
    }

    protected virtual AzurePipelinesStage GetStage(
        AzurePipelinesImage image,
        IReadOnlyCollection<ExecutableTarget> relevantTargets)
    {
        var lookupTable = new LookupTable<ExecutableTarget, AzurePipelinesJob>();
        var jobs = relevantTargets
            .Select(x => (ExecutableTarget: x, Job: GetJob(x, lookupTable, relevantTargets, image)))
            .ForEachLazy(x => lookupTable.Add(x.ExecutableTarget, x.Job))
            .Select(x => x.Job).ToArray();

        return new AzurePipelinesStage
               {
                   Name = image.GetValue().Replace("-", "_").Replace(".", "_"),
                   DisplayName = image.GetValue(),
                   Image = image,
                   Dependencies = new AzurePipelinesStage[0],
                   Jobs = jobs
               };
    }

    protected virtual AzurePipelinesJob GetJob(
        ExecutableTarget executableTarget,
        LookupTable<ExecutableTarget, AzurePipelinesJob> jobs,
        IReadOnlyCollection<ExecutableTarget> relevantTargets,
        AzurePipelinesImage image)
    {
        var totalPartitions = executableTarget.PartitionSize ?? 0;
        var dependencies = GetTargetDependencies(executableTarget).SelectMany(x => jobs[x]).ToArray();
        return new AzurePipelinesJob
               {
                   Name = executableTarget.Name,
                   DisplayName = executableTarget.Name,
                   Dependencies = dependencies,
                   Parallel = totalPartitions,
                   Steps = GetSteps(executableTarget, relevantTargets, image).ToArray(),
                   Variables = _jobVariables,
               };
    }

    protected virtual IEnumerable<AzurePipelinesStep> GetSteps(
        ExecutableTarget executableTarget,
        IReadOnlyCollection<ExecutableTarget> relevantTargets,
        AzurePipelinesImage image)
    {
        if (_submodules.HasValue || _largeFileStorage.HasValue || _fetchDepth.HasValue || _clean.HasValue)
        {
            yield return new AzurePipelineCheckoutStep
                         {
                             InclueSubmodules = _submodules,
                             IncludeLargeFileStorage = _largeFileStorage,
                             FetchDepth = _fetchDepth,
                             Clean = _clean
                         };
        }

        if (CacheKeyFiles.Any())
        {
            foreach (var cachePath in CachePaths.NotNull())
            {
                yield return new AzurePipelinesCacheStep
                             {
                                 Image = image,
                                 KeyFiles = CacheKeyFiles,
                                 Path = cachePath
                             };
            }
        }

        string GetArtifactPath(AbsolutePath path)
            => Build.RootDirectory.Contains(path)
                ? Build.RootDirectory.GetUnixRelativePathTo(path)
                : path;

        var publishedArtifacts = executableTarget.ArtifactProducts
            .Select(x => (AbsolutePath) x)
            .Select(x => x.DescendantsAndSelf(y => y.Parent).FirstOrDefault(y => !y.ToString().ContainsOrdinalIgnoreCase("*")))
            .Distinct()
            .Select(GetArtifactPath).ToArray();

        // var artifactDependencies = (
        //     from artifactDependency in ArtifactExtensions.ArtifactDependencies[executableTarget.Definition]
        //     let dependency = executableTarget.ExecutionDependencies.Single(x => x.Factory == artifactDependency.Item1)
        //     let rules = (artifactDependency.Item2.Any()
        //             ? artifactDependency.Item2
        //             : ArtifactExtensions.ArtifactProducts[dependency.Definition])
        //         .Select(GetArtifactRule).ToArray()
        //     select new TeamCityArtifactDependency
        //            {
        //                BuildType = buildTypes[dependency].Single(x => x.Partition == null),
        //                ArtifactRules = rules
        //            }).ToArray<TeamCityDependency>();

        // Download artifacts produced by dependency jobs.
        foreach (var rule in executableTarget.ArtifactDependencies.SelectMany(rules => rules))
        {
            yield return new AzurePipelinesDownloadStep
                         {
                             ArtifactName = new DirectoryInfo(rule).Name,
                             DownloadPath = "./"
                         };
        }

        // Custom steps registered via ITargetDefinition.AzurePipelineSteps(...) before the build invocation.
        if (AzurePipelinesTargetDefinitionExtensions.PreSteps.TryGetValue(executableTarget.Name, out var preSteps))
        {
            foreach (var preStep in preSteps)
                yield return preStep;
        }

        var chainLinkTargets = GetInvokedTargets(executableTarget, relevantTargets).ToArray();
        yield return new AzurePipelinesCmdStep
                     {
                         BuildCmdPath = BuildCmdPath,
                         PartitionSize = executableTarget.PartitionSize,
                         InvokedTargets = chainLinkTargets.Select(x => x.Name).ToArray(),
                         Imports = GetImports().ToDictionary(x => x.Key, x => x.Value),
                         WorkingDirectory = CmdWorkingDirectory,
                         GlobalNukeToolPackage = GlobalNukeToolPackage,
                         GlobalNukeToolExe = GlobalNukeToolExe
                     };

        // Custom steps registered via ITargetDefinition.AzurePipelineSteps(...) after the build invocation.
        if (AzurePipelinesTargetDefinitionExtensions.PostSteps.TryGetValue(executableTarget.Name, out var postSteps))
        {
            foreach (var postStep in postSteps)
                yield return postStep;
        }

        foreach (var publishedArtifact in publishedArtifacts)
        {
            var artifactName = publishedArtifact.Split('/').Last();
            yield return new AzurePipelinesPublishStep
                         {
                             ArtifactName = artifactName,
                             PathToPublish = publishedArtifact
                         };
        }
    }

    protected virtual IEnumerable<(string Key, string Value)> GetImports()
    {
        static string GetSecretValue(string secret) => $"$({secret})";

        yield return ("NUKE_TELEMETRY_OPTOUT", "true");

        if (EnableAccessToken)
            yield return ("SYSTEM_ACCESSTOKEN", GetSecretValue("System.AccessToken"));

        if (ImportSystemAccessTokenAs != null)
            yield return (ImportSystemAccessTokenAs, GetSecretValue("System.AccessToken"));

        foreach (var secret in ImportSecrets)
            yield return (secret, GetSecretValue(secret));
    }

    protected virtual string GetArtifact(string artifact)
    {
        if (Build.RootDirectory.Contains(artifact))
            artifact = GetRelativePath(Build.RootDirectory, artifact);

        return HasPathRoot(artifact)
            ? artifact
            : (UnixRelativePath) artifact;
    }
}
