using Home.Common.Messages;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MaNoir.DailyLife.Changes;

/// <summary>
/// Reads a message of the <c>actions.item.changed</c> topic and gives it to every handler.
/// A failing handler never stops the others, nor the subscription.
/// </summary>
public sealed class ActionItemChangeDispatcher
{
    private readonly IReadOnlyList<IActionItemChangeHandler> _handlers;
    private readonly Action<string> _log;

    public ActionItemChangeDispatcher(IEnumerable<IActionItemChangeHandler> handlers, Action<string> log = null)
    {
        _handlers = (handlers ?? []).ToList();
        _log = log ?? (_ => { });
    }

    /// <summary>Returns false when the body is not a valid change message.</summary>
    public async Task<bool> DispatchAsync(string messageBody, CancellationToken cancellationToken = default)
    {
        ActionItemChangedMessage message = Parse(messageBody);
        if (message == null)
            return false;

        foreach (IActionItemChangeHandler handler in _handlers)
        {
            try
            {
                await handler.HandleAsync(message, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _log($"{handler.GetType().Name} failed on item {message.ItemId}: {exception.Message}");
            }
        }

        return true;
    }

    public static ActionItemChangedMessage Parse(string messageBody)
    {
        if (string.IsNullOrWhiteSpace(messageBody))
            return null;

        try
        {
            ActionItemChangedMessage message = JsonConvert.DeserializeObject<ActionItemChangedMessage>(messageBody);
            return string.IsNullOrWhiteSpace(message?.ItemId) ? null : message;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
