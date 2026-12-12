using System;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace EasyConAlert
{
    public static class NetUtil
    {
        /// <summary>
        /// 取本机局域网 IPv4：优先 192.168 / 10 / 172.16-31 段，带网关的网卡加分；
        /// 跳过 169.254.x（自动私有）、198.18.x/198.19.x（Clash 等 VPN 虚拟网卡）与回环；
        /// VPN/虚拟机网卡降权。找不到返回 null。
        /// </summary>
        public static string GetLanIp()
        {
            string best = null;
            int bestScore = int.MinValue;
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback || ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;

                    string desc = ((ni.Description ?? "") + " " + (ni.Name ?? "")).ToLowerInvariant();
                    bool isVirtual = false;
                    foreach (var w in new[] { "vpn", "virtual", "tap-", "tap ", "tun", "wintun", "wireguard", "clash", "mihomo", "meta", "hyper-v", "vmware", "virtualbox", "vethernet", "zerotier", "tailscale", "loopback", "pseudo" })
                        if (desc.Contains(w)) { isVirtual = true; break; }

                    IPInterfaceProperties props;
                    try { props = ni.GetIPProperties(); } catch { continue; }
                    bool hasGateway = false;
                    foreach (var g in props.GatewayAddresses)
                        if (g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)) { hasGateway = true; break; }

                    foreach (var ua in props.UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        byte[] b = ua.Address.GetAddressBytes();
                        if (b[0] == 127) continue;
                        if (b[0] == 169 && b[1] == 254) continue;
                        if (b[0] == 198 && (b[1] == 18 || b[1] == 19)) continue;

                        int score = 0;
                        if (b[0] == 192 && b[1] == 168) score += 30;
                        else if (b[0] == 10) score += 20;
                        else if (b[0] == 172 && b[1] >= 16 && b[1] <= 31) score += 20;
                        else score -= 10;
                        if (hasGateway) score += 15;
                        if (isVirtual) score -= 25;
                        if (ni.NetworkInterfaceType == NetworkInterfaceType.Ethernet || ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) score += 5;

                        if (score > bestScore) { bestScore = score; best = ua.Address.ToString(); }
                    }
                }
            }
            catch { }
            return best;
        }

        public static string LanUrl(int port)
        {
            string ip = GetLanIp();
            return ip == null ? null : "http://" + ip + ":" + port + "/alert";
        }

        public static string LocalUrl(int port) { return "http://127.0.0.1:" + port + "/alert"; }
    }
}
