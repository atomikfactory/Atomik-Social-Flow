using System.Reflection;
using System.Text.RegularExpressions;
using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Application.Tests;

public sealed partial class PublishSafetyTests
{
    [GeneratedRegex("publish|post|submit|upload", RegexOptions.IgnoreCase)]
    private static partial Regex ForbiddenNamePattern();

    [Fact]
    public void IMobilePlatformAutomation_Members_NoneNameContainsPublishPostSubmitOrUpload()
    {
        var members = typeof(IMobilePlatformAutomation).GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);

        members.ShouldNotBeEmpty();
        foreach (var member in members)
        {
            ForbiddenNamePattern().IsMatch(member.Name).ShouldBeFalse($"Member '{member.Name}' must not resemble a publish action.");
        }
    }

    [Fact]
    public void ApplicationAssembly_PublicTypesAndMembers_NoneNameContainsPublishPostSubmitOrUpload_ExceptAllowListed()
    {
        // AC-Q-style guard for PrepareBatchWorkflow (docs/plan/09 §5.1/§5.2): unlike the interface-only
        // check above, this scans every public type/member this whole assembly exposes, so a future
        // change here is caught too, not only inside IMobilePlatformAutomation.
        //
        // Allow-list, each with a documented reason:
        // - BatchStatus.AwaitingUserPublish: a *status name* describing that the batch is waiting for
        //   the user to publish by hand on the phone; the batch itself never calls anything resembling
        //   publish/post/submit/upload (PrepareBatchWorkflow never touches IMobilePlatformAutomation
        //   directly — see PrepareBatchWorkflowTests and the class summary).
        var allowList = new HashSet<string>(StringComparer.Ordinal)
        {
            nameof(BatchStatus.AwaitingUserPublish),
        };

        var assembly = typeof(PrepareShortWorkflow).Assembly;
        foreach (var type in assembly.GetTypes().Where(t => t.IsPublic || t.IsNestedPublic))
        {
            if (!allowList.Contains(type.Name))
            {
                ForbiddenNamePattern().IsMatch(type.Name).ShouldBeFalse($"Type '{type.FullName}' must not resemble a publish action.");
            }

            var members = type.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly);
            foreach (var member in members)
            {
                if (allowList.Contains(member.Name))
                {
                    continue;
                }

                ForbiddenNamePattern().IsMatch(member.Name).ShouldBeFalse($"Member '{type.Name}.{member.Name}' must not resemble a publish action.");
            }
        }
    }

    [Fact]
    public void WorkflowStateMachine_OnlyUserMarkedPublishedReachesManualPublish()
    {
        var capabilities = new PlatformCapabilities(
            Platform.YouTube, true, true, true, true, false, true, 100, 5000,
            new VideoConstraints(new[] { "mp4" }, TimeSpan.FromSeconds(180), 2_000_000_000, 240, AspectRatio.FromDimensions(9, 16), true));

        foreach (var from in Enum.GetValues<WorkflowState>())
        {
            foreach (var trigger in Enum.GetValues<WorkflowTrigger>())
            {
                var result = WorkflowStateMachine.Next(from, trigger, capabilities);
                if (result.IsSuccess && result.Value == WorkflowState.ManualPublish)
                {
                    trigger.ShouldBe(WorkflowTrigger.UserMarkedPublished);
                }
            }
        }
    }
}
