using MaNoir.Core.Contracts.Models.ActionItems;
using MaNoir.DailyLife.Connectors;
using MaNoir.DailyLife.Contracts.Models;
using MaNoir.DailyLife.Tasks;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace MaNoir.DailyLife.UnitTests;

[TestClass]
public sealed class ConnectorTests
{
    private sealed class Fixture
    {
        public InMemoryConnectionStore Connections { get; } = new();
        public InMemorySecretStore Secrets { get; } = new();
        public InMemoryExternalTaskStore Store { get; } = new();
        public FakeHomeAssistant HomeAssistant { get; } = new();
        public FakeDevOps DevOps { get; } = new();
        public List<string> Logs { get; } = [];
        public ConnectorService Service { get; }

        public Fixture()
        {
            Service = new ConnectorService(Connections, Secrets, Store, HomeAssistant, DevOps, TestClock.Paris(), Logs.Add);
        }

        public ActionItem[] ItemsOf(string listId) => Store.Items.Values.Where(item => item.ListId == listId).OrderBy(item => item.Label).ToArray();
    }

    private static RemoteTask Remote(string id, string title, bool completed = false, bool urgent = false, DateOnly? due = null)
        => new(id, title, null, completed, urgent, due, null, null, null);

    private static HomeAssistantConfig Shopping(string token = "ha-token") => new()
    {
        Url = "http://ha.local:8123/",
        Token = token,
        Lists = [new ConnectorListConfig() { Id = "todo.shopping", Enabled = true }, new ConnectorListConfig() { Id = "todo.chores", Enabled = false }]
    };

    // --- Home Assistant --------------------------------------------------------------------

    [TestMethod]
    public async Task SaveHomeAssistant_ShouldKeepTheTokenAsASecretAndImportTheEnabledLists()
    {
        Fixture fixture = new();
        fixture.HomeAssistant.Items["todo.shopping"] = [Remote("a", "Bread"), Remote("b", "Milk", completed: true, due: new DateOnly(2026, 12, 9))];

        await fixture.Service.SaveHomeAssistantAsync("michael", Shopping());

        DailyLifeConnection connection = fixture.Connections.Connections["michael|home_assistant"];
        Assert.IsFalse(connection.SettingsJson.Contains("ha-token"));
        Assert.AreEqual("ha-token", fixture.Secrets.Secrets[connection.SecretId]);

        ActionList list = fixture.Store.Lists.Values.Single();
        Assert.AreEqual("Shopping", list.Label);
        Assert.AreEqual(TaskCategories.Groceries, list.ListType);
        Assert.AreEqual("michael", list.OwnerUserId);
        Assert.AreEqual(ActionPrivacyLevel.SharedWithUsers, list.PrivacyLevel);
        Assert.AreEqual(TaskSources.HomeAssistant, ActionItemTaskStore.ToTaskList(list).Source);

        ActionItem[] items = fixture.ItemsOf(list.Id);
        Assert.AreEqual(2, items.Length);
        Assert.AreEqual(ActionItemStatus.Done, items.Single(item => item.Label == "Milk").Status);
        TaskItem milk = ActionItemTaskStore.ToTaskItem(items.Single(item => item.Label == "Milk"));
        Assert.AreEqual("2026-12-09", milk.DueDate);
        Assert.AreEqual("b", milk.ExternalId);
        Assert.IsNotNull(connection.LastSyncAt);
    }

    [TestMethod]
    public async Task SaveHomeAssistant_ShouldKeepTheCurrentTokenWhenNoneIsGivenAndRequireOneTheFirstTime()
    {
        Fixture fixture = new();

        await Assert.ThrowsExactlyAsync<TaskValidationException>(() => fixture.Service.SaveHomeAssistantAsync("michael", Shopping(token: null)));

        await fixture.Service.SaveHomeAssistantAsync("michael", Shopping());
        await fixture.Service.SaveHomeAssistantAsync("michael", Shopping(token: null));

        Assert.AreEqual("ha-token", fixture.Secrets.Secrets.Values.Single());
        Assert.AreEqual(1, fixture.Store.Lists.Count);
    }

    [TestMethod]
    public async Task SaveHomeAssistant_ShouldRefuseABadTokenUnknownListsAndBadAddresses()
    {
        Fixture fixture = new();
        fixture.HomeAssistant.RefusedToken = "bad";

        await Assert.ThrowsExactlyAsync<ConnectorException>(() => fixture.Service.SaveHomeAssistantAsync("michael", Shopping("bad")));
        Assert.AreEqual(0, fixture.Connections.Connections.Count);

        HomeAssistantConfig unknown = Shopping();
        unknown.Lists = [new ConnectorListConfig() { Id = "todo.nope", Enabled = true }];
        await Assert.ThrowsExactlyAsync<TaskValidationException>(() => fixture.Service.SaveHomeAssistantAsync("michael", unknown));

        HomeAssistantConfig noUrl = Shopping();
        noUrl.Url = "ftp://x";
        await Assert.ThrowsExactlyAsync<TaskValidationException>(() => fixture.Service.SaveHomeAssistantAsync("michael", noUrl));
        await Assert.ThrowsExactlyAsync<TaskValidationException>(() => fixture.Service.SaveHomeAssistantAsync(null, Shopping()));
    }

    [TestMethod]
    public async Task Sync_ShouldAddUpdateAndRemoveTasksButKeepTheLocalUrgencyOfHomeAssistant()
    {
        Fixture fixture = new();
        fixture.HomeAssistant.Items["todo.shopping"] = [Remote("a", "Bread"), Remote("b", "Milk")];
        await fixture.Service.SaveHomeAssistantAsync("michael", Shopping());
        ActionList list = fixture.Store.Lists.Values.Single();
        ActionItem bread = fixture.ItemsOf(list.Id).Single(item => item.Label == "Bread");
        bread.Extensions[ActionItemTaskStore.UrgentKey] = "true";

        fixture.HomeAssistant.Items["todo.shopping"] = [Remote("a", "Whole bread", completed: true), Remote("c", "Eggs")];
        await fixture.Service.SyncAllAsync();

        ActionItem[] items = fixture.ItemsOf(list.Id);
        CollectionAssert.AreEqual(new[] { "Eggs", "Whole bread" }, items.Select(item => item.Label).ToArray());
        ActionItem renamed = items.Single(item => item.Label == "Whole bread");
        Assert.AreEqual(bread.Id, renamed.Id);
        Assert.AreEqual(ActionItemStatus.Done, renamed.Status);
        Assert.AreEqual("true", renamed.Extensions[ActionItemTaskStore.UrgentKey]);
        Assert.AreEqual("1", renamed.Extensions[ActionItemTaskStore.PositionKey]);
        Assert.AreEqual("2", items.Single(item => item.Label == "Eggs").Extensions[ActionItemTaskStore.PositionKey]);
        Assert.IsTrue(renamed.Extensions.ContainsKey(ActionItemTaskStore.CompletedAtKey));
    }

    [TestMethod]
    public async Task Sync_ShouldRecordAFailureOnTheConnectionAndKeepTheTasks()
    {
        Fixture fixture = new();
        fixture.HomeAssistant.Items["todo.shopping"] = [Remote("a", "Bread")];
        await fixture.Service.SaveHomeAssistantAsync("michael", Shopping());

        fixture.HomeAssistant.Failure = new ConnectorException("Home Assistant cannot be reached: down");
        await fixture.Service.SyncAllAsync();

        List<ConnectionStatus> statuses = await fixture.Service.GetStatusesAsync("michael");
        ConnectionStatus status = statuses.Single(item => item.Type == ConnectorTypes.HomeAssistant);
        Assert.IsTrue(status.Connected);
        Assert.AreEqual("Home Assistant cannot be reached: down", status.Error);
        Assert.AreEqual(1, fixture.Store.Items.Count);
        Assert.AreEqual(1, fixture.Logs.Count);

        fixture.HomeAssistant.Failure = null;
        await fixture.Service.SyncAllAsync("michael");
        Assert.IsNull((await fixture.Service.GetStatusesAsync("michael")).Single(item => item.Type == ConnectorTypes.HomeAssistant).Error);
    }

    [TestMethod]
    public async Task GetHomeAssistant_ShouldListTheRemoteListsWithoutTheToken()
    {
        Fixture fixture = new();
        await fixture.Service.SaveHomeAssistantAsync("michael", Shopping());

        HomeAssistantConfig config = await fixture.Service.GetHomeAssistantAsync("michael");

        Assert.IsNull(config.Token);
        Assert.AreEqual("http://ha.local:8123", config.Url);
        Assert.IsTrue(config.Lists.Single(list => list.Id == "todo.shopping").Enabled);
        Assert.IsFalse(config.Lists.Single(list => list.Id == "todo.chores").Enabled);
        Assert.AreEqual(0, (await fixture.Service.GetHomeAssistantAsync("claire")).Lists.Count);
    }

    // --- Azure DevOps ----------------------------------------------------------------------

    private static DevOpsConfig Work(bool shared = true) => new()
    {
        OrganizationUrl = "https://dev.azure.com/acme",
        Pat = "pat",
        Shared = shared,
        Projects = [new DevOpsProjectConfig() { ProjectId = "p1", ProjectName = "ignored" }]
    };

    [TestMethod]
    public async Task SaveDevOps_ShouldFollowProjectsWithDefaultLevelsAndImportWorkItems()
    {
        Fixture fixture = new();
        fixture.DevOps.Items["p1"] = [new RemoteTask("42", "Fix login", null, false, true, null, "https://dev.azure.com/acme/Manoir/_workitems/edit/42", "Bug · Priority 1 · Active", "Bug")];

        await fixture.Service.SaveDevOpsAsync("michael", Work());

        ActionList list = fixture.Store.Lists.Values.Single();
        Assert.AreEqual("Manoir", list.Label);
        Assert.AreEqual(TaskCategories.Work, list.ListType);
        Assert.AreEqual(TaskSources.AzureDevOps, ActionItemTaskStore.ToTaskList(list).Source);
        CollectionAssert.AreEqual(DevOpsLevels.Default.ToArray(), fixture.DevOps.Queries.Last().Levels.ToArray());

        TaskItem task = ActionItemTaskStore.ToTaskItem(fixture.Store.Items.Values.Single());
        Assert.IsTrue(task.Urgent);
        Assert.AreEqual("42", task.ExternalId);
        Assert.AreEqual("Bug", task.ExternalType);
        Assert.AreEqual("Bug · Priority 1 · Active", task.Detail);
        Assert.AreEqual("https://dev.azure.com/acme/Manoir/_workitems/edit/42", task.ExternalUrl);
        Assert.AreEqual("acme", fixture.Connections.Connections.Values.Single().Account);
    }

    [TestMethod]
    public async Task SaveDevOps_ShouldRemoveTheListOfAProjectThatIsNoLongerFollowedAndRespectPrivacy()
    {
        Fixture fixture = new();
        fixture.DevOps.Items["p1"] = [Remote("1", "One")];
        await fixture.Service.SaveDevOpsAsync("michael", Work());

        DevOpsConfig other = Work(shared: false);
        other.Pat = null;
        other.Projects = [new DevOpsProjectConfig() { ProjectId = "p2", ProjectName = "x", Levels = [DevOpsLevels.Epic], Scope = DevOpsScopes.CurrentIteration }];
        fixture.DevOps.Items["p2"] = [Remote("2", "Two")];
        await fixture.Service.SaveDevOpsAsync("michael", other);

        ActionList list = fixture.Store.Lists.Values.Single();
        Assert.AreEqual("Other", list.Label);
        Assert.AreEqual(ActionPrivacyLevel.Private, list.PrivacyLevel);
        Assert.IsTrue(fixture.Store.Items.Values.All(item => item.PrivacyLevel == ActionPrivacyLevel.Private && item.OwnerUserId == "michael"));
        Assert.AreEqual(1, fixture.Store.Items.Count);
        Assert.AreEqual(DevOpsScopes.CurrentIteration, fixture.DevOps.Queries.Last().Scope);
    }

    [TestMethod]
    public async Task SaveDevOps_ShouldRefuseUnknownProjectsLevelsAndScopes()
    {
        Fixture fixture = new();
        DevOpsConfig unknownProject = Work();
        unknownProject.Projects = [new DevOpsProjectConfig() { ProjectId = "nope", ProjectName = "Nope" }];
        DevOpsConfig unknownLevel = Work();
        unknownLevel.Projects[0].Levels = ["saga"];
        DevOpsConfig unknownScope = Work();
        unknownScope.Projects[0].Scope = "forever";

        await Assert.ThrowsExactlyAsync<TaskValidationException>(() => fixture.Service.SaveDevOpsAsync("michael", unknownProject));
        await Assert.ThrowsExactlyAsync<TaskValidationException>(() => fixture.Service.SaveDevOpsAsync("michael", unknownLevel));
        await Assert.ThrowsExactlyAsync<TaskValidationException>(() => fixture.Service.SaveDevOpsAsync("michael", unknownScope));
    }

    [TestMethod]
    public async Task GetDevOpsProjects_ShouldFilterByNameAndNeedASavedConnection()
    {
        Fixture fixture = new();
        await Assert.ThrowsExactlyAsync<TaskValidationException>(() => fixture.Service.GetDevOpsProjectsAsync("michael"));

        await fixture.Service.SaveDevOpsAsync("michael", Work());
        List<DevOpsProject> found = await fixture.Service.GetDevOpsProjectsAsync("michael", "mano");

        Assert.AreEqual("Manoir", found.Single().Name);
        Assert.AreEqual("Sprint 46 · until 14 November", found.Single().CurrentIteration);
    }

    [TestMethod]
    public void BuildWiql_ShouldFollowTheLevelsScopeAndFilter()
    {
        string wiql = AzureDevOpsClient.BuildWiql(new DevOpsQuery("p1", [DevOpsLevels.Bug, DevOpsLevels.Task], DevOpsScopes.CurrentIteration, DevOpsFilters.AssignedToMeOpen, true, null));

        StringAssert.Contains(wiql, "'Bug', 'Task'");
        StringAssert.Contains(wiql, "[System.AssignedTo] = @Me");
        StringAssert.Contains(wiql, "[System.IterationPath] = @CurrentIteration");
        StringAssert.Contains(wiql, "NOT IN ('Closed'");

        string all = AzureDevOpsClient.BuildWiql(new DevOpsQuery("p1", [DevOpsLevels.UserStory], DevOpsScopes.All, DevOpsFilters.AllOpen, true, null));
        Assert.IsFalse(all.Contains("@Me"));
        Assert.IsFalse(all.Contains("@CurrentIteration"));
        StringAssert.Contains(all, "'User Story', 'Product Backlog Item'");
    }

    // --- Disconnection and state -----------------------------------------------------------

    [TestMethod]
    public async Task Disconnect_ShouldRemoveTheSettingsTheSecretAndTheImportedLists()
    {
        Fixture fixture = new();
        fixture.HomeAssistant.Items["todo.shopping"] = [Remote("a", "Bread")];
        await fixture.Service.SaveHomeAssistantAsync("michael", Shopping());

        await fixture.Service.DisconnectAsync("michael", ConnectorTypes.HomeAssistant);

        Assert.AreEqual(0, fixture.Connections.Connections.Count);
        Assert.AreEqual(0, fixture.Secrets.Secrets.Count);
        Assert.AreEqual(0, fixture.Store.Lists.Count);
        Assert.AreEqual(0, fixture.Store.Items.Count);
        await Assert.ThrowsExactlyAsync<TaskNotFoundException>(() => fixture.Service.DisconnectAsync("michael", ConnectorTypes.HomeAssistant));
        await Assert.ThrowsExactlyAsync<TaskNotFoundException>(() => fixture.Service.DisconnectAsync("michael", ConnectorTypes.MicrosoftToDo));
    }

    [TestMethod]
    public async Task GetStatuses_ShouldListEverySourceWithTheUnavailableOnesComingSoon()
    {
        Fixture fixture = new();
        await fixture.Service.SaveHomeAssistantAsync("michael", Shopping());

        List<ConnectionStatus> statuses = await fixture.Service.GetStatusesAsync("michael");

        CollectionAssert.AreEqual(new[] { "home_assistant", "azure_devops", "mstodo", "planner" }, statuses.Select(status => status.Type).ToArray());
        Assert.AreEqual("1 list synchronised", statuses[0].Summary);
        Assert.AreEqual("ha.local", statuses[0].Account);
        Assert.AreEqual("Not connected", statuses[1].Summary);
        Assert.AreEqual("Coming soon", statuses[2].Summary);
        Assert.IsFalse((await fixture.Service.GetStatusesAsync("claire")).Any(status => status.Connected));
    }

    // --- Changes carried back --------------------------------------------------------------

    private static async Task<(Fixture Fixture, TaskList List, TaskItem Task)> SyncedAsync(bool devOps = false)
    {
        Fixture fixture = new();
        if (devOps)
        {
            fixture.DevOps.Items["p1"] = [new RemoteTask("42", "Fix login", null, false, false, null, null, null, "Bug")];
            await fixture.Service.SaveDevOpsAsync("michael", Work());
        }
        else
        {
            fixture.HomeAssistant.Items["todo.shopping"] = [Remote("a", "Bread")];
            await fixture.Service.SaveHomeAssistantAsync("michael", Shopping());
        }

        ActionList list = fixture.Store.Lists.Values.Single();
        return (fixture, ActionItemTaskStore.ToTaskList(list), ActionItemTaskStore.ToTaskItem(fixture.Store.Items.Values.Single()));
    }

    [TestMethod]
    public async Task PushUpdate_ShouldSendTheChangesToHomeAssistant()
    {
        (Fixture fixture, TaskList list, TaskItem task) = await SyncedAsync();

        await fixture.Service.PushUpdateAsync(list, task, new TaskChange(true, "Rye bread", true, null, true, new DateOnly(2026, 12, 10)));

        Assert.AreEqual("update todo.shopping a completed=True rename=Rye bread notes= due=2026-12-10", fixture.HomeAssistant.Calls.Last());
    }

    [TestMethod]
    public async Task PushUpdate_ShouldOnlyChangeTheStateOfAnAzureDevOpsTask()
    {
        (Fixture fixture, TaskList list, TaskItem task) = await SyncedAsync(devOps: true);

        await Assert.ThrowsExactlyAsync<TaskValidationException>(() => fixture.Service.PushUpdateAsync(list, task, new TaskChange(null, "New title", false, null, false, null)));
        await fixture.Service.PushUpdateAsync(list, task, new TaskChange(true, null, false, null, false, null));

        Assert.AreEqual("completed p1 Bug 42 True", fixture.DevOps.Calls.Single());
    }

    [TestMethod]
    public async Task PushCreate_ShouldCreateInHomeAssistantAndReturnTheImportedTask()
    {
        (Fixture fixture, TaskList list, _) = await SyncedAsync();

        TaskItem created = await fixture.Service.PushCreateAsync(list, "Eggs", null, new DateOnly(2026, 12, 11));

        Assert.AreEqual("Eggs", created.Title);
        Assert.AreEqual("2026-12-11", created.DueDate);
        Assert.IsNotNull(created.ExternalId);
        Assert.AreEqual(2, fixture.Store.Items.Count);
        Assert.AreEqual("add todo.shopping Eggs 2026-12-11", fixture.HomeAssistant.Calls.Last());
    }

    [TestMethod]
    public async Task PushCreateAndDelete_ShouldBeRefusedForAzureDevOpsAndWorkForHomeAssistant()
    {
        (Fixture devOps, TaskList devOpsList, TaskItem workItem) = await SyncedAsync(devOps: true);
        await Assert.ThrowsExactlyAsync<TaskValidationException>(() => devOps.Service.PushCreateAsync(devOpsList, "x", null, null));
        await Assert.ThrowsExactlyAsync<TaskValidationException>(() => devOps.Service.PushDeleteAsync(devOpsList, workItem));

        (Fixture home, TaskList list, TaskItem task) = await SyncedAsync();
        await home.Service.PushDeleteAsync(list, task);
        Assert.AreEqual("remove todo.shopping a", home.HomeAssistant.Calls.Last());
    }

    [TestMethod]
    public async Task Push_ShouldFailWhenTheSourceIsNoLongerConnected()
    {
        (Fixture fixture, TaskList list, TaskItem task) = await SyncedAsync();
        fixture.Connections.Connections.Clear();

        await Assert.ThrowsExactlyAsync<TaskValidationException>(() => fixture.Service.PushUpdateAsync(list, task, new TaskChange(true, null, false, null, false, null)));
    }

    // --- In the tasks logic ----------------------------------------------------------------

    [TestMethod]
    public async Task TasksLogic_ShouldPushChangesOfSynchronisedListsBeforeSavingThem()
    {
        (Fixture fixture, TaskList list, TaskItem task) = await SyncedAsync();
        InMemoryTaskStore store = new();
        list.Source = TaskSources.HomeAssistant;
        await store.SaveListAsync(list);
        await store.SaveTaskAsync(task);
        TasksLogic logic = new(store, TestClock.Paris(), new TestUser("michael"), fixture.Service);

        await logic.UpdateTaskAsync(task.Id, new UpdateTaskRequest() { Urgent = true });
        Assert.AreEqual(0, fixture.HomeAssistant.Calls.Count(call => call.StartsWith("update")), "urgency stays in DailyLife");

        await logic.UpdateTaskAsync(task.Id, new UpdateTaskRequest() { Completed = true });
        Assert.AreEqual(1, fixture.HomeAssistant.Calls.Count(call => call.StartsWith("update")));
        Assert.AreEqual(TaskStatuses.Completed, (await store.GetTaskAsync(task.Id)).Status);

        await logic.UpdateTaskAsync(task.Id, new UpdateTaskRequest() { Completed = true });
        Assert.AreEqual(1, fixture.HomeAssistant.Calls.Count(call => call.StartsWith("update")), "no change of state, nothing to send");

        await logic.DeleteTaskAsync(task.Id);
        Assert.AreEqual("remove todo.shopping a", fixture.HomeAssistant.Calls.Last());
    }

    [TestMethod]
    public async Task TasksLogic_ShouldNotChangeASynchronisedListWithoutASource()
    {
        InMemoryTaskStore store = new();
        TaskList list = new() { Id = "l", Name = "Work", Category = TaskCategories.Work, Source = TaskSources.AzureDevOps };
        await store.SaveListAsync(list);
        TasksLogic logic = new(store, TestClock.Paris(), new TestUser("michael"));

        await Assert.ThrowsExactlyAsync<TaskValidationException>(() => logic.CreateTaskAsync("l", new CreateTaskRequest() { Title = "x" }));
    }
}
