using System;

namespace MaNoir.DailyLife.Tasks;

/// <summary>The request cannot be applied (invalid value).</summary>
public sealed class TaskValidationException(string message) : Exception(message);

/// <summary>The list or task does not exist.</summary>
public sealed class TaskNotFoundException(string message) : Exception(message);
