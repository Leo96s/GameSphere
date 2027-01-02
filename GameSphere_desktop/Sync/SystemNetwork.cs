using System.Net;
using System.Net.NetworkInformation;

namespace GameSphere_desktop.Sync;

/// <summary>
/// Whether this PC is on a network. The system counts any adapter that is up, and those of containers, virtual machines and
/// private networks always are.
/// </summary>
public static class SystemNetwork
{
    public static bool IsConnected() => IsConnected(() => NetworkInterface.GetAllNetworkInterfaces().Select(
        adapter => (adapter.OperationalStatus, adapter.NetworkInterfaceType, HasGateway(adapter))));

    /// <returns>Also true when the system cannot tell.</returns>
    public static bool IsConnected(Func<IEnumerable<(OperationalStatus Status, NetworkInterfaceType Type, bool HasGateway)>> adapters)
    {
        try
        {
            var found = adapters().ToList();
            return found.Count == 0 || found.Any(adapter => adapter is
            {
                Status: OperationalStatus.Up or OperationalStatus.Unknown,
                Type: not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel),
                HasGateway: true,
            });
        }
        catch (Exception exception) when (exception is NetworkInformationException or PlatformNotSupportedException
            or IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    private static bool HasGateway(NetworkInterface adapter) => adapter.GetIPProperties().GatewayAddresses
        .Any(gateway => !gateway.Address.Equals(IPAddress.Any) && !gateway.Address.Equals(IPAddress.IPv6Any));
}
