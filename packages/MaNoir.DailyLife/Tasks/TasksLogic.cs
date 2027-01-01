using MaNoir.DailyLife.Connectors;
using MaNoir.DailyLife.Contracts.Models;
using MaNoir.DailyLife.Scheduling;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MaNoir.DailyLife.Tasks;

/// <summary>The lists and tasks of the household: creation, update, and the views the screens need.</summary>
public sealed class TasksLogic
{
    public const int MaxTitleLength = 300;
    public const int MaxNameLength = 120;

    private readonly ITaskStore _store;
    private readonly TimeProvider _timeProvider;

    private readonly ICurrentUser _currentUser;
    private readonly ITaskSourceSync _sync;

    public TasksLogic(ITaskStore store, ICurrentUser currentUser = null, ITaskSourceSync sync = null)
        : this(store, TimeProvider.System, currentUser, sync)
    {
    }

    public TasksLogic(ITaskStore store, TimeProvider timeProvider, ICurrentUser currentUser = null, ITaskSourceSync sync = null)
    {
        _sync = sync;
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _currentUser = currentUser ?? AnonymousUser.Instance;
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    private DateTimeOffset Now => _timeProvider.GetUtcNow();

    /// <summary>Today in the local time zone of the installation.</summary>
    private DateOnly Today => DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime);

    // --- Lists ---------------------------------------------------------------------------

    public async Task<List<TaskListSummary>> GetListsAsync(string category = null, CancellationToken cancellationToken = default)
    {
        DateOnly today = Today;
        List<TaskList> lists = await _store.GetListsAsync(cancellationToken);
        List<TaskItem> tasks = await _store.GetTasksAsync(null, cancellationToken);

        return lists
            .Where(list => string.IsNullOrEmpty(category) || list.Category == category)
            .OrderBy(list => list.Position)
            .ThenBy(list => list.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(list => new TaskListSummary()
            {
                List = list,
                Counts = TaskOrdering.CountsOf(tasks.Where(task => task.ListId == list.Id), today)
            })
            .ToList();
    }

    public async Task<TaskList> CreateListAsync(CreateTaskListRequest request, CancellationToken cancellationToken = default)
    {
        string name = CleanName(request?.Name);
        string category = string.IsNullOrWhiteSpace(request.Category) ? TaskCategories.Personal : CleanCategory(request.Category);

        List<TaskList> existing = await _store.GetListsAsync(cancellationToken);
        TaskList list = new TaskList()
        {
            Id = NewId(),
            Name = name,
            Category = category,
            Source = TaskSources.Local,
            Position = existing.Count == 0 ? 0 : existing.Max(item => item.Position) + 1,
            CreatedAt = Now,
            UpdatedAt = Now
        };

        await _store.SaveListAsync(list, cancellationToken);
        return list;
    }

    public async Task<TaskList> UpdateListAsync(string listId, UpdateTaskListRequest request, CancellationToken cancellationToken = default)
    {
        TaskList list = await RequireListAsync(listId, cancellationToken);
        if (request?.Name != null) list.Name = CleanName(request.Name);
        if (request?.Category != null) list.Category = CleanCategory(request.Category);

        list.UpdatedAt = Now;
        await _store.SaveListAsync(list, cancellationToken);
        return list;
    }

    public async Task DeleteListAsync(string listId, CancellationToken cancellationToken = default)
    {
        if (!await _store.DeleteListAsync(listId, cancellationToken))
            throw new TaskNotFoundException("The list does not exist.");
    }

    // --- Tasks ---------------------------------------------------------------------------

    /// <summary>The tasks in display order, with the group each one is shown in.</summary>
    public async Task<List<TaskView>> GetTasksAsync(
        string listId = null,
        string category = null,
        string status = null,
        string search = null,
        CancellationToken cancellationToken = default)
    {
        DateOnly today = Today;
        Dictionary<string, TaskList> lists = (await _store.GetListsAsync(cancellationToken)).ToDictionary(list => list.Id);
        IEnumerable<TaskItem> tasks = await _store.GetTasksAsync(listId, cancellationToken);

        tasks = tasks.Where(task => lists.ContainsKey(task.ListId));
        if (!string.IsNullOrEmpty(category))
            tasks = tasks.Where(task => lists[task.ListId].Category == category);
        if (status != null && status != "all")
            tasks = tasks.Where(task => task.Status == status);
        if (!string.IsNullOrWhiteSpace(search))
            tasks = tasks.Where(task => task.Title.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                || (task.Notes?.Contains(search, StringComparison.CurrentCultureIgnoreCase) ?? false));

        return TaskOrdering.Sort(tasks, today)
            .Select(task => ToView(task, lists[task.ListId], today))
            .ToList();
    }

    /// <summary>What the "Today" home shows: every open task, urgent first, then overdue, then the rest.</summary>
    public async Task<TasksOverview> GetOverviewAsync(CancellationToken cancellationToken = default)
    {
        DateOnly today = Today;
        List<TaskView> open = await GetTasksAsync(status: TaskStatuses.Open, cancellationToken: cancellationToken);

        return new TasksOverview()
        {
            Today = today.ToString(TaskOrdering.DateFormat, System.Globalization.CultureInfo.InvariantCulture),
            Counts = TaskOrdering.CountsOf(open.Select(view => view.Task), today),
            Tasks = open
        };
    }

    public async Task<TaskView> CreateTaskAsync(string listId, CreateTaskRequest request, CancellationToken cancellationToken = default)
    {
        TaskList list = await RequireListAsync(listId, cancellationToken);
        string title = CleanTitle(request?.Title);
        string dueDate = CleanDueDate(request.DueDate);

        if (list.Source != TaskSources.Local)
            return await CreateSynchronisedTaskAsync(list, request, title, dueDate, cancellationToken);

        string ownerUserId = ResolveOwner(request);
        List<RecurrenceRule> recurrence = ScheduleValidation.CleanRecurrence(request.Recurrence);
        List<ReminderRule> reminders = ScheduleValidation.CleanReminders(request.Reminders);
        RequireDueDateForSchedule(dueDate, recurrence, reminders);
        List<TaskItem> siblings = await _store.GetTasksAsync(listId, cancellationToken);
        TaskItem task = new TaskItem()
        {
            OwnerUserId = ownerUserId,
            Private = request.Private,
            Recurrence = recurrence,
            Reminders = reminders,
            Id = NewId(),
            ListId = listId,
            Title = title,
            Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
            Urgent = request.Urgent,
            DueDate = dueDate,
            Position = siblings.Count == 0 ? 0 : siblings.Max(item => item.Position) + 1,
            CreatedAt = Now,
            UpdatedAt = Now
        };

        await _store.SaveTaskAsync(task, cancellationToken);
        return ToView(task, list, Today);
    }

    /// <summary>A task of a synchronised list is created in its source, which then gives it back. Only Home Assistant accepts it.</summary>
    private async Task<TaskView> CreateSynchronisedTaskAsync(TaskList list, CreateTaskRequest request, string title, string dueDate, CancellationToken cancellationToken)
    {
        if (_sync == null)
            throw new TaskValidationException("This list is synchronised with another service and cannot receive tasks here.");

        string notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim();
        TaskItem created = await _sync.PushCreateAsync(list, title, notes, ParseDay(dueDate), cancellationToken);
        if (request.Urgent && !created.Urgent)
        {
            created.Urgent = true;
            await _store.SaveTaskAsync(created, cancellationToken);
        }

        return ToView(created, list, Today);
    }

    private static DateOnly? ParseDay(string date) => TaskOrdering.TryParseDate(date, out DateOnly day) ? day : null;

    public async Task<TaskView> UpdateTaskAsync(string taskId, UpdateTaskRequest request, CancellationToken cancellationToken = default)
    {
        TaskItem task = await _store.GetTaskAsync(taskId, cancellationToken) ?? throw new TaskNotFoundException("The task does not exist.");
        TaskList list = await RequireListAsync(task.ListId, cancellationToken);
        ArgumentNullException.ThrowIfNull(request);
        bool wasCompleted = task.Status == TaskStatuses.Completed;

        if (request.Title != null) task.Title = CleanTitle(request.Title);
        if (request.Notes != null) task.Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim();
        if (request.Recurrence != null) task.Recurrence = ScheduleValidation.CleanRecurrence(request.Recurrence);
        if (request.Reminders != null) task.Reminders = ScheduleValidation.CleanReminders(request.Reminders);
        if (request.Urgent.HasValue) task.Urgent = request.Urgent.Value;
        if (request.ClearDueDate) task.DueDate = null;
        else if (request.DueDate != null) task.DueDate = CleanDueDate(request.DueDate);

        if (request.ClearOwner) task.OwnerUserId = null;
        else if (!string.IsNullOrWhiteSpace(request.OwnerUserId)) task.OwnerUserId = request.OwnerUserId.Trim();
        if (request.Private.HasValue) task.Private = request.Private.Value;
        if (task.Private && string.IsNullOrWhiteSpace(task.OwnerUserId))
            throw new TaskValidationException("A private task needs an owner.");
        RequireDueDateForSchedule(task.DueDate, task.Recurrence, task.Reminders);

        if (request.Completed.HasValue)
        {
            bool completed = request.Completed.Value;
            if (completed && task.Status != TaskStatuses.Completed)
            {
                task.Status = TaskStatuses.Completed;
                task.CompletedAt = Now;
            }
            else if (!completed && task.Status == TaskStatuses.Completed)
            {
                task.Status = TaskStatuses.Open;
                task.CompletedAt = null;
            }
        }

        // What is not kept in the source (urgency, order, recurrence...) stays in DailyLife. The rest goes to the source first.
        if (list.Source != TaskSources.Local)
        {
            bool? completed = request.Completed.HasValue && request.Completed.Value != wasCompleted ? request.Completed : null;
            bool dueSet = request.ClearDueDate || request.DueDate != null;
            if (completed.HasValue || request.Title != null || request.Notes != null || dueSet)
            {
                if (_sync == null)
                    throw new TaskValidationException("This list is synchronised with another service and cannot be changed here.");

                await _sync.PushUpdateAsync(list, task,
                    new TaskChange(completed, request.Title != null ? task.Title : null, request.Notes != null, task.Notes, dueSet, ParseDay(task.DueDate)), cancellationToken);
            }
        }

        task.UpdatedAt = Now;
        await _store.SaveTaskAsync(task, cancellationToken);
        return ToView(task, list, Today);
    }

    public async Task DeleteTaskAsync(string taskId, CancellationToken cancellationToken = default)
    {
        TaskItem existing = await _store.GetTaskAsync(taskId, cancellationToken);
        TaskList list = existing == null ? null : await _store.GetListAsync(existing.ListId, cancellationToken);
        if (list != null && list.Source != TaskSources.Local)
        {
            if (_sync == null)
                throw new TaskValidationException("This list is synchronised with another service and cannot be changed here.");

            await _sync.PushDeleteAsync(list, existing, cancellationToken);
        }

        if (!await _store.DeleteTaskAsync(taskId, cancellationToken))
            throw new TaskNotFoundException("The task does not exist.");
    }

    private static void RequireDueDateForSchedule(string dueDate, List<RecurrenceRule> recurrence, List<ReminderRule> reminders)
    {
        if (dueDate == null && (recurrence.Count > 0 || reminders.Count > 0))
            throw new TaskValidationException("A task with a recurrence or a reminder needs a due date.");
    }

    /// <summary>The caller owns what they create, unless it is for the household. A private task is always the caller's own.</summary>
    private string ResolveOwner(CreateTaskRequest request)
    {
        if (request.Household && request.Private)
            throw new TaskValidationException("A private task cannot belong to the household.");

        string owner = request.Household ? null
            : string.IsNullOrWhiteSpace(request.OwnerUserId) ? _currentUser.UserId : request.OwnerUserId.Trim();

        if (request.Private)
        {
            if (string.IsNullOrWhiteSpace(_currentUser.UserId))
                throw new TaskValidationException("A private task needs a signed-in user.");
            if (!string.Equals(owner, _currentUser.UserId, StringComparison.OrdinalIgnoreCase))
                throw new TaskValidationException("A private task can only belong to the caller.");
        }

        return string.IsNullOrWhiteSpace(owner) ? null : owner;
    }

    // --- Helpers -------------------------------------------------------------------------

    private async Task<TaskList> RequireListAsync(string listId, CancellationToken cancellationToken)
    {
        return await _store.GetListAsync(listId, cancellationToken) ?? throw new TaskNotFoundException("The list does not exist.");
    }

    private static TaskView ToView(TaskItem task, TaskList list, DateOnly today)
    {
        return new TaskView()
        {
            Task = task,
            ListName = list.Name,
            Category = list.Category,
            Source = list.Source,
            Bucket = TaskOrdering.BucketOf(task, today),
            Overdue = TaskOrdering.IsOverdue(task, today)
        };
    }

    private static string NewId() => Guid.NewGuid().ToString("N");

    private static string CleanName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new TaskValidationException("The name is required.");
        string trimmed = name.Trim();
        if (trimmed.Length > MaxNameLength) throw new TaskValidationException("The name is too long.");
        return trimmed;
    }

    private static string CleanTitle(string title)
    {
        if (string.IsNullOrWhiteSpace(title)) throw new TaskValidationException("The title is required.");
        string trimmed = title.Trim();
        if (trimmed.Length > MaxTitleLength) throw new TaskValidationException("The title is too long.");
        return trimmed;
    }

    private static string CleanCategory(string category)
    {
        if (!TaskCategories.All.Contains(category)) throw new TaskValidationException("Unknown category: " + category + ".");
        return category;
    }

    private static string CleanDueDate(string dueDate)
    {
        if (string.IsNullOrWhiteSpace(dueDate)) return null;
        if (!TaskOrdering.TryParseDate(dueDate, out DateOnly date)) throw new TaskValidationException("The due date must be yyyy-MM-dd.");
        return date.ToString(TaskOrdering.DateFormat, System.Globalization.CultureInfo.InvariantCulture);
    }
}
