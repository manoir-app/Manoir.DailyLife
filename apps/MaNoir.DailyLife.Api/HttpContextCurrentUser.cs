using MaNoir.DailyLife.Tasks;
using Microsoft.AspNetCore.Http;
using System.Security.Claims;

namespace MaNoir.DailyLife.Api;

/// <summary>Reads the Core user id from the validated token of the current request.</summary>
public sealed class HttpContextCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public string UserId
    {
        get
        {
            ClaimsPrincipal user = accessor.HttpContext?.User;
            return user?.FindFirstValue("sub") ?? user?.FindFirstValue(ClaimTypes.NameIdentifier);
        }
    }
}
