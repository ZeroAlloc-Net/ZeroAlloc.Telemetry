using ZeroAlloc.TestHelpers;

namespace ZeroAlloc.Telemetry.Generated.Tests;

/// <summary>
/// With no listener on the meter, a tagged call allocates nothing: the tag list is only built for
/// an enabled instrument, so the member is not read and the int shard tag is not boxed.
/// </summary>
/// <remarks>
/// In the same collection as <see cref="MetricTagBehaviorTests"/>, so no listener on this meter is
/// attached while the allocation test runs. Allocations are counted on the current thread only,
/// so tests running on other threads do not disturb the count.
/// </remarks>
[Collection(ModelMeterCollection.Name)]
public sealed class MetricTagAllocationTests
{
    [Fact]
    public void TaggedCall_WithNoListener_AllocatesNothing()
    {
        var proxy = new ModelServiceInstrumented(new FakeModelService
        {
            Result = ModelResult.Success(new ModelReply { Model = "gpt-9-2026-09", Tokens = 12, Shard = 3 }),
        });

        // The gate's warmup takes the one-off allocations: JIT, static field initialisation and
        // instrument creation.
        AllocationGate.AssertBudget(0, 1_000, () => proxy.Complete("hi"), "tagged call with no listener");
    }

    /// <summary>
    /// The async variant: <c>Task&lt;ModelReply&gt;</c> with a result tag. The inner task has completed
    /// and is built once, so the call returns it as is.
    /// </summary>
    [Fact]
    public void TaggedAsyncCall_WithNoListener_AllocatesNothing()
    {
        var proxy = new ModelServiceInstrumented(new CompletedModelService());

        AllocationGate.AssertBudget(0, 1_000, () => _ = proxy.PingAsync(CancellationToken.None), "tagged async call with no listener");
    }

    /// <summary>
    /// With a listener the inner task has already completed, so the proxy builds the tag list, records
    /// the duration and returns the inner task: no state machine and no task of its own. The result's
    /// model is a string, which does not box.
    /// </summary>
    [Fact]
    public async Task TaggedAsyncCall_WithAMeterListener_AndACompletedInner_AllocatesNothing()
    {
        using var listener = new EnabledMeterListener(ModelMeterCollection.MeterName);
        var proxy = new ModelServiceInstrumented(new CompletedModelService());

        AllocationGate.AssertBudget(0, 1_000, () => _ = proxy.PingAsync(CancellationToken.None), "tagged async call with a meter listener, completed inner");
        (await proxy.PingAsync(CancellationToken.None).ConfigureAwait(true)).Model.Should().Be("gpt-9-2026-09");
    }

    /// <summary>
    /// The control: the same proxy, once a listener enables its instruments, does build the tags.
    /// Without it, a proxy that never tagged at all would pass the test above.
    /// </summary>
    [Fact]
    public void TaggedCall_WithAListener_BuildsTheTags()
    {
        using var capture = new MetricCapture(ModelMeterCollection.MeterName);
        var proxy = new ModelServiceInstrumented(new FakeModelService
        {
            Result = ModelResult.Success(new ModelReply { Model = "gpt-9-2026-09", Tokens = 12, Shard = 3 }),
        });

        proxy.Complete("hi");

        capture.TagsOf("model.tokens").Should().ContainSingle().Which.Should().ContainKey("model.shard");
    }
}
