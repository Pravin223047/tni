using System.Threading.Channels;
using TNI.Application.Abstractions.Email;

namespace TNI.API.Infrastructure;

public sealed class AuthenticationEmailDeliveryQueue : IAuthenticationEmailQueue
{
    private readonly Channel<AuthenticationEmailMessage> _channel =
        Channel.CreateBounded<AuthenticationEmailMessage>(new BoundedChannelOptions(500)
        { FullMode = BoundedChannelFullMode.Wait, SingleReader = true, SingleWriter = false });

    public bool TryEnqueue(AuthenticationEmailMessage message) => _channel.Writer.TryWrite(message);
    public IAsyncEnumerable<AuthenticationEmailMessage> ReadAllAsync(CancellationToken token) =>
        _channel.Reader.ReadAllAsync(token);
}
