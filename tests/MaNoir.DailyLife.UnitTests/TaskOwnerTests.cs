using MaNoir.DailyLife.Contracts.Models;
using MaNoir.DailyLife.Tasks;
using System.Threading.Tasks;

namespace MaNoir.DailyLife.UnitTests;

[TestClass]
public sealed class TaskOwnerTests
{
    private static async Task<(TasksLogic Logic, TaskList List)> CreateAsync(string userId = "michael")
    {
        TasksLogic logic = new(new InMemoryTaskStore(), TestClock.Paris(), new TestUser(userId));
        return (logic, await logic.CreateListAsync(new CreateTaskListRequest() { Name = "Maison" }));
    }

    [TestMethod]
    public async Task CreateTask_ShouldBelongToTheCallerByDefault()
    {
        (TasksLogic logic, TaskList list) = await CreateAsync();

        TaskView view = await logic.CreateTaskAsync(list.Id, new CreateTaskRequest() { Title = "Bread" });

        Assert.AreEqual("michael", view.Task.OwnerUserId);
        Assert.IsFalse(view.Task.Private);
    }

    [TestMethod]
    public async Task CreateTask_ShouldBelongToTheHouseholdOrToAnotherUserWhenAsked()
    {
        (TasksLogic logic, TaskList list) = await CreateAsync();

        TaskView household = await logic.CreateTaskAsync(list.Id, new CreateTaskRequest() { Title = "Bins", Household = true });
        TaskView assigned = await logic.CreateTaskAsync(list.Id, new CreateTaskRequest() { Title = "Homework", OwnerUserId = " claire " });

        Assert.IsNull(household.Task.OwnerUserId);
        Assert.AreEqual("claire", assigned.Task.OwnerUserId);
    }

    [TestMethod]
    public async Task CreateTask_ShouldKeepPrivateTasksToTheCaller()
    {
        (TasksLogic logic, TaskList list) = await CreateAsync();

        TaskView mine = await logic.CreateTaskAsync(list.Id, new CreateTaskRequest() { Title = "Gift", Private = true });

        Assert.IsTrue(mine.Task.Private);
        Assert.AreEqual("michael", mine.Task.OwnerUserId);
        await Assert.ThrowsAsync<TaskValidationException>(() => logic.CreateTaskAsync(list.Id, new CreateTaskRequest() { Title = "x", Private = true, Household = true }));
        await Assert.ThrowsAsync<TaskValidationException>(() => logic.CreateTaskAsync(list.Id, new CreateTaskRequest() { Title = "x", Private = true, OwnerUserId = "claire" }));

        (TasksLogic anonymous, TaskList anonymousList) = await CreateAsync(null);
        await Assert.ThrowsAsync<TaskValidationException>(() => anonymous.CreateTaskAsync(anonymousList.Id, new CreateTaskRequest() { Title = "x", Private = true }));
    }

    [TestMethod]
    public async Task UpdateTask_ShouldReassignButNeverLeaveAPrivateTaskWithoutOwner()
    {
        (TasksLogic logic, TaskList list) = await CreateAsync();
        TaskView created = await logic.CreateTaskAsync(list.Id, new CreateTaskRequest() { Title = "Gift" });

        string given = (await logic.UpdateTaskAsync(created.Task.Id, new UpdateTaskRequest() { OwnerUserId = "claire" })).Task.OwnerUserId;
        TaskView back = await logic.UpdateTaskAsync(created.Task.Id, new UpdateTaskRequest() { ClearOwner = true });

        Assert.AreEqual("claire", given);
        Assert.IsNull(back.Task.OwnerUserId);
        await Assert.ThrowsAsync<TaskValidationException>(() => logic.UpdateTaskAsync(created.Task.Id, new UpdateTaskRequest() { Private = true }));
    }
}
