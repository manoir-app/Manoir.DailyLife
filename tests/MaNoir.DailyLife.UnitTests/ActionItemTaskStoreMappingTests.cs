using MaNoir.Core.Contracts.Models.ActionItems;
using MaNoir.DailyLife.Contracts.Models;
using MaNoir.DailyLife.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;

namespace MaNoir.DailyLife.UnitTests;

[TestClass]
public sealed class ActionItemTaskStoreMappingTests
{
    [TestMethod]
    [TestCategory("Unit")]
    public void ToTaskItem_ShouldReadDailyLifeFieldsFromTheActionItem()
    {
        ActionItem item = new ActionItem()
        {
            Id = "t1",
            ListId = "l1",
            Label = "Buy bread",
            Description = "Whole grain",
            Status = ActionItemStatus.Done,
            DueDate = new DateTimeOffset(2026, 12, 10, 0, 0, 0, TimeSpan.Zero),
            ExternalRefs = { new ActionExternalRef() { ServiceId = "azure_devops", ItemId = "42", Url = "https://example.test/42" } },
            Extensions =
            {
                [ActionItemTaskStore.UrgentKey] = "true",
                [ActionItemTaskStore.PositionKey] = "3",
                [ActionItemTaskStore.CompletedAtKey] = "2026-12-09T08:00:00.0000000+00:00"
            }
        };

        TaskItem task = ActionItemTaskStore.ToTaskItem(item);

        Assert.AreEqual("Buy bread", task.Title);
        Assert.AreEqual("Whole grain", task.Notes);
        Assert.AreEqual(TaskStatuses.Completed, task.Status);
        Assert.IsTrue(task.Urgent);
        Assert.AreEqual("2026-12-10", task.DueDate);
        Assert.AreEqual(3, task.Position);
        Assert.AreEqual("42", task.ExternalId);
        Assert.AreEqual("https://example.test/42", task.ExternalUrl);
        Assert.AreEqual(new DateTimeOffset(2026, 12, 9, 8, 0, 0, TimeSpan.Zero), task.CompletedAt);
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void ToTaskItem_ShouldDefaultTodosCreatedByOtherDomains()
    {
        TaskItem task = ActionItemTaskStore.ToTaskItem(new ActionItem() { Id = "t2", ListId = "household", Label = "Take out bins" });

        Assert.AreEqual(TaskStatuses.Open, task.Status);
        Assert.IsFalse(task.Urgent);
        Assert.IsNull(task.DueDate);
        Assert.AreEqual(0, task.Position);
        Assert.IsNull(task.ExternalId);
        Assert.IsNull(task.CompletedAt);
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void DueDate_ShouldRoundTripAsTheSameDay()
    {
        DateTimeOffset? stored = ActionItemTaskStore.ToDueDate("2026-12-10");
        TaskItem task = ActionItemTaskStore.ToTaskItem(new ActionItem() { Label = "x", DueDate = stored });

        Assert.AreEqual("2026-12-10", task.DueDate);
        Assert.IsNull(ActionItemTaskStore.ToDueDate(null));
        Assert.IsNull(ActionItemTaskStore.ToDueDate("not a date"));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void ToTaskList_ShouldMapCategoryAndSource()
    {
        TaskList work = ActionItemTaskStore.ToTaskList(new ActionList()
        {
            Id = "l1",
            Label = "Sprint",
            ListType = TaskCategories.Work,
            ExternalRefs = { new ActionExternalRef() { ServiceId = TaskSources.AzureDevOps } }
        });
        TaskList system = ActionItemTaskStore.ToTaskList(new ActionList() { Id = "household", Label = "Household", ListType = "household", IsSystem = true });

        Assert.AreEqual(TaskCategories.Work, work.Category);
        Assert.AreEqual(TaskSources.AzureDevOps, work.Source);
        Assert.AreEqual(TaskCategories.Personal, system.Category);
        Assert.AreEqual(TaskSources.Local, system.Source);
    }
}
