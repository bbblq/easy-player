using System.Net.NetworkInformation;
using System.Net.Sockets;
using EasyPlayer.Models;

namespace EasyPlayer.Services;

public sealed class LanNetworkService
{
    private static readonly string[] VirtualKeywords =
    {
        "vethernet", "vmware", "virtualbox", "hyper-v", "wsl",
        "clash", "mihomo", "meta", "sing-box", "tailscale",
        "zerotier", "wireguard", "tap-", "tun", "radmin", "hamachi"
    };

    public int ActivePort { get; set; } = 18080;

    public LanInfoDto GetLanInfo(AppConfig config, bool includePinSecret)
    {
        var candidates = new List<(int score, LanAddressDto dto)>();

        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up)
                    continue;
                if (ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                    continue;

                string label = $"{ni.Name} {ni.Description}".ToLowerInvariant();
                bool looksVirtual = VirtualKeywords.Any(k => label.Contains(k, StringComparison.OrdinalIgnoreCase));

                IPInterfaceProperties props;
                try
                {
                    props = ni.GetIPProperties();
                }
                catch
                {
                    continue;
                }

                bool hasGateway = props.GatewayAddresses.Any(g =>
                    g.Address.AddressFamily == AddressFamily.InterNetwork &&
                    !g.Address.Equals(System.Net.IPAddress.Any));

                foreach (var ua in props.UnicastAddresses)
                {
                    if (ua.Address.AddressFamily != AddressFamily.InterNetwork)
                        continue;

                    string ip = ua.Address.ToString();
                    if (ip.StartsWith("127.", StringComparison.Ordinal) ||
                        ip.StartsWith("169.254.", StringComparison.Ordinal))
                        continue;

                    int score = 0;
                    if (!looksVirtual) score += 100;
                    if (hasGateway) score += 50;
                    if (ni.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211)
                        score += 25;
                    if (ip.StartsWith("192.168.", StringComparison.Ordinal)) score += 15;
                    else if (ip.StartsWith("10.", StringComparison.Ordinal)) score += 10;
                    else if (ip.StartsWith("172.", StringComparison.Ordinal)) score += 8;

                    candidates.Add((score, new LanAddressDto(
                        InterfaceName: ni.Name,
                        Ip: ip,
                        Url: $"http://{ip}:{ActivePort}",
                        IsRecommended: false
                    )));
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Failed to enumerate LAN addresses: {ex.Message}");
        }

        var ordered = candidates
            .OrderByDescending(c => c.score)
            .Select((c, idx) => c.dto with { IsRecommended = idx == 0 })
            .ToList();

        string primaryUrl = ordered.FirstOrDefault()?.Url ?? $"http://127.0.0.1:{ActivePort}";

        return new LanInfoDto(
            Port: ActivePort,
            PrimaryUrl: primaryUrl,
            Urls: ordered,
            PinEnabled: config.PinEnabled,
            PinCode: includePinSecret ? config.PinCode : string.Empty
        );
    }
}
