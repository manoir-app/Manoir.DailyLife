namespace MaNoir.DailyLife.Tasks;

/// <summary>The Core user on whose behalf the current request runs.</summary>
public interface ICurrentUser
{
    /// <summary>The Core user id, or null when the caller is anonymous or there is no request.</summary>
    string UserId { get; }
}

/// <summary>No user: only what is not private is visible.</summary>
public sealed class AnonymousUser : ICurrentUser
{
    public static readonly AnonymousUser Instance = new();

    public string UserId => null;
}
