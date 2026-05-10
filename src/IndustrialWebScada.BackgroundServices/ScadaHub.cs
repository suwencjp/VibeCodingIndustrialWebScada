using IndustrialWebScada.Core.Models;
using Microsoft.AspNetCore.SignalR;

namespace IndustrialWebScada.BackgroundServices;

public class ScadaHub : Hub
{
    /// <summary>
    /// 外部客户端订阅指定设备的数据推送
    /// </summary>
    public async Task SubscribeDevice(string deviceId)
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, $"device_{deviceId}");
    }

    /// <summary>
    /// 外部客户端取消订阅
    /// </summary>
    public async Task UnsubscribeDevice(string deviceId)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"device_{deviceId}");
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        await base.OnDisconnectedAsync(exception);
    }
}