using MaNoir.DailyLife.Contracts.Models;
using MaNoir.DailyLife.Tasks;
using System;
using System.Linq;

namespace MaNoir.DailyLife.UnitTests;

[TestClass]
public sealed class TaskOrderingTests
{
    private static readonly DateOnly Today = new DateOnly(2026, 12, 7);

    private static TaskItem Task(string id, string due = null, bool urgent = false, string status = TaskStatuses.Open) => new TaskItem()
    {
        Id = id,
        Title = id,
        DueDate = due,
        Urgent = urgent,
        Status = status
    };

    [TestMethod]
    public void BucketOf_ShouldPutUrgentBeforeOverdueBeforeTheRest()
    {
        Assert.AreEqual(TaskBuckets.Urgent, TaskOrdering.BucketOf(Task("a", "2026-12-01", urgent: true), Today));
        Assert.AreEqual(TaskBuckets.Overdue, TaskOrdering.BucketOf(Task("b", "2026-12-06"), Today));
        Assert.AreEqual(TaskBuckets.Todo, TaskOrdering.BucketOf(Task("c", "2026-12-07"), Today));
        Assert.AreEqual(TaskBuckets.Todo, TaskOrdering.BucketOf(Task("d"), Today));
        Assert.AreEqual(TaskBuckets.Done, TaskOrdering.BucketOf(Task("e", "2026-12-01", status: TaskStatuses.Completed), Today));
    }

    [TestMethod]
    public void IsOverdue_ShouldIgnoreCompletedTasksAndInvalidDates()
    {
        Assert.IsFalse(TaskOrdering.IsOverdue(Task("a", "2026-12-01", status: TaskStatuses.Completed), Today));
        Assert.IsFalse(TaskOrdering.IsOverdue(Task("b", "not a date"), Today));
    }

    [TestMethod]
    public void Sort_ShouldOrderUrgentThenOverdueThenTheRestByNearestDueDate()
    {
        TaskItem[] tasks =
        [
            Task("later", "2026-12-20"),
            Task("none"),
            Task("overdue-old", "2026-11-01"),
            Task("urgent-far", "2026-12-30", urgent: true),
            Task("soon", "2026-12-08"),
            Task("overdue-recent", "2026-12-05"),
            Task("urgent-near", "2026-12-08", urgent: true),
        ];

        string[] ids = TaskOrdering.Sort(tasks, Today).Select(task => task.Id).ToArray();

        CollectionAssert.AreEqual(
            new[] { "urgent-near", "urgent-far", "overdue-old", "overdue-recent", "soon", "later", "none" },
            ids);
    }

    [TestMethod]
    public void CountsOf_ShouldCountOnlyOpenTasks()
    {
        TaskItem[] tasks =
        [
            Task("a", "2026-12-01"),
            Task("b", urgent: true),
            Task("c", "2026-12-01", urgent: true),
            Task("d", status: TaskStatuses.Completed),
        ];

        TaskCounts counts = TaskOrdering.CountsOf(tasks, Today);

        Assert.AreEqual(3, counts.Open);
        Assert.AreEqual(2, counts.Urgent);
        Assert.AreEqual(2, counts.Overdue);
    }
}
