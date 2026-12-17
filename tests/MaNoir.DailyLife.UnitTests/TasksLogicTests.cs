using MaNoir.DailyLife.Contracts.Models;
using MaNoir.DailyLife.Tasks;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace MaNoir.DailyLife.UnitTests;

[TestClass]
public sealed class TasksLogicTests
{
    // 23:30 UTC on December 6 is already December 7 at UTC+1.
    private static TasksLogic Create(out InMemoryTaskStore store)
    {
        TimeZoneInfo paris = TimeZoneInfo.CreateCustomTimeZone("Test/Paris", TimeSpan.FromHours(1), "Test/Paris", "Test/Paris");
        store = new InMemoryTaskStore();
        return new TasksLogic(store, new FixedTimeProvider(new DateTimeOffset(2026, 12, 6, 23, 30, 0, TimeSpan.Zero), paris));
    }

    [TestMethod]
    public async Task CreateList_ShouldDefaultToPersonalAndRejectUnknownCategories()
    {
        TasksLogic logic = Create(out _);

        TaskList list = await logic.CreateListAsync(new CreateTaskListRequest() { Name = "  Maison " });

        Assert.AreEqual("Maison", list.Name);
        Assert.AreEqual(TaskCategories.Personal, list.Category);
        await Assert.ThrowsAsync<TaskValidationException>(() => logic.CreateListAsync(new CreateTaskListRequest() { Name = "x", Category = "nope" }));
        await Assert.ThrowsAsync<TaskValidationException>(() => logic.CreateListAsync(new CreateTaskListRequest() { Name = " " }));
    }

    [TestMethod]
    public async Task Overview_ShouldUseTheLocalDateToDecideWhatIsOverdue()
    {
        TasksLogic logic = Create(out _);
        TaskList list = await logic.CreateListAsync(new CreateTaskListRequest() { Name = "Travail", Category = TaskCategories.Work });
        await logic.CreateTaskAsync(list.Id, new CreateTaskRequest() { Title = "Hier", DueDate = "2026-12-06" });
        await logic.CreateTaskAsync(list.Id, new CreateTaskRequest() { Title = "Aujourd'hui", DueDate = "2026-12-07" });
        await logic.CreateTaskAsync(list.Id, new CreateTaskRequest() { Title = "Urgent", Urgent = true });

        TasksOverview overview = await logic.GetOverviewAsync();

        Assert.AreEqual("2026-12-07", overview.Today);
        CollectionAssert.AreEqual(new[] { "Urgent", "Hier", "Aujourd'hui" }, overview.Tasks.Select(view => view.Task.Title).ToArray());
        Assert.AreEqual(3, overview.Counts.Open);
        Assert.AreEqual(1, overview.Counts.Overdue);
    }

    [TestMethod]
    public async Task UpdateTask_ShouldCompleteAndReopenAndClearTheDueDate()
    {
        TasksLogic logic = Create(out _);
        TaskList list = await logic.CreateListAsync(new CreateTaskListRequest() { Name = "Courses", Category = TaskCategories.Groceries });
        TaskView created = await logic.CreateTaskAsync(list.Id, new CreateTaskRequest() { Title = "Lait", DueDate = "2026-12-01" });
        Assert.IsTrue(created.Overdue);

        TaskView done = await logic.UpdateTaskAsync(created.Task.Id, new UpdateTaskRequest() { Completed = true });
        Assert.AreEqual(TaskBuckets.Done, done.Bucket);
        Assert.IsNotNull(done.Task.CompletedAt);

        TaskView reopened = await logic.UpdateTaskAsync(created.Task.Id, new UpdateTaskRequest() { Completed = false, ClearDueDate = true });
        Assert.AreEqual(TaskBuckets.Todo, reopened.Bucket);
        Assert.IsNull(reopened.Task.CompletedAt);
        Assert.IsNull(reopened.Task.DueDate);
    }

    [TestMethod]
    public async Task GetTasks_ShouldFilterByCategoryStatusAndSearch()
    {
        TasksLogic logic = Create(out _);
        TaskList groceries = await logic.CreateListAsync(new CreateTaskListRequest() { Name = "Courses", Category = TaskCategories.Groceries });
        TaskList work = await logic.CreateListAsync(new CreateTaskListRequest() { Name = "Travail", Category = TaskCategories.Work });
        TaskView milk = await logic.CreateTaskAsync(groceries.Id, new CreateTaskRequest() { Title = "Lait" });
        await logic.CreateTaskAsync(work.Id, new CreateTaskRequest() { Title = "Rapport", Notes = "pour le lait ?" });
        await logic.UpdateTaskAsync(milk.Task.Id, new UpdateTaskRequest() { Completed = true });

        Assert.AreEqual(1, (await logic.GetTasksAsync(category: TaskCategories.Work, status: "all")).Count);
        Assert.AreEqual(1, (await logic.GetTasksAsync(status: TaskStatuses.Completed)).Count);
        Assert.AreEqual(2, (await logic.GetTasksAsync(status: "all", search: "LAIT")).Count);
    }

    [TestMethod]
    public async Task DeleteList_ShouldDeleteItsTasks()
    {
        TasksLogic logic = Create(out InMemoryTaskStore store);
        TaskList list = await logic.CreateListAsync(new CreateTaskListRequest() { Name = "Temp" });
        await logic.CreateTaskAsync(list.Id, new CreateTaskRequest() { Title = "x" });

        await logic.DeleteListAsync(list.Id);

        Assert.AreEqual(0, (await store.GetTasksAsync()).Count);
        await Assert.ThrowsAsync<TaskNotFoundException>(() => logic.DeleteListAsync(list.Id));
    }

    [TestMethod]
    public async Task CreateTask_ShouldRejectABadDueDateAndAnUnknownList()
    {
        TasksLogic logic = Create(out _);
        TaskList list = await logic.CreateListAsync(new CreateTaskListRequest() { Name = "L" });

        await Assert.ThrowsAsync<TaskValidationException>(() => logic.CreateTaskAsync(list.Id, new CreateTaskRequest() { Title = "x", DueDate = "07/12/2026" }));
        await Assert.ThrowsAsync<TaskNotFoundException>(() => logic.CreateTaskAsync("missing", new CreateTaskRequest() { Title = "x" }));
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow, TimeZoneInfo localTimeZone) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;

        public override TimeZoneInfo LocalTimeZone => localTimeZone;
    }
}
