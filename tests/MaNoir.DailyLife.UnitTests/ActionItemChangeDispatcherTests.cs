using Home.Common.Messages;
using MaNoir.DailyLife.Changes;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MaNoir.DailyLife.UnitTests;

[TestClass]
public sealed class ActionItemChangeDispatcherTests
{
    private sealed class Recorder : IActionItemChangeHandler
    {
        public List<ActionItemChangedMessage> Received { get; } = [];

        public Task HandleAsync(ActionItemChangedMessage message, CancellationToken cancellationToken = default)
        {
            Received.Add(message);
            return Task.CompletedTask;
        }
    }

    private sealed class Failing : IActionItemChangeHandler
    {
        public Task HandleAsync(ActionItemChangedMessage message, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("boom");
    }

    private static string Body(ActionItemChangeKind kind = ActionItemChangeKind.Updated)
        => JsonConvert.SerializeObject(new ActionItemChangedMessage() { ItemId = "t1", ListId = "household", OwnerUserId = "michael", Kind = kind });

    [TestMethod]
    public async Task Dispatch_ShouldGiveTheChangeToEveryHandlerEvenWhenOneFails()
    {
        Recorder recorder = new();
        List<string> logs = [];
        ActionItemChangeDispatcher dispatcher = new([new Failing(), recorder], logs.Add);

        bool handled = await dispatcher.DispatchAsync(Body(ActionItemChangeKind.Deleted));

        Assert.IsTrue(handled);
        Assert.AreEqual(1, recorder.Received.Count);
        Assert.AreEqual("t1", recorder.Received[0].ItemId);
        Assert.AreEqual(ActionItemChangeKind.Deleted, recorder.Received[0].Kind);
        Assert.AreEqual(1, logs.Count);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("not json")]
    [DataRow("{}")]
    public async Task Dispatch_ShouldIgnoreMessagesThatAreNotChanges(string body)
    {
        Recorder recorder = new();

        bool handled = await new ActionItemChangeDispatcher([recorder]).DispatchAsync(body);

        Assert.IsFalse(handled);
        Assert.AreEqual(0, recorder.Received.Count);
    }
}
