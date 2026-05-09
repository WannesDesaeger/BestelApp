namespace BestelApp.Services;

public sealed class OrderNotificationService
{
    public event Func<Task>? OrdersChanged;

    public async Task NotifyOrdersChangedAsync()
    {
        if (OrdersChanged is null)
        {
            return;
        }

        await OrdersChanged.Invoke();
    }
}
