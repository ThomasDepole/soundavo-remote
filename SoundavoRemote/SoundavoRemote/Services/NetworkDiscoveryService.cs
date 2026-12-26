using SoundavoRemote.Models;
using SoundavoRemote.Utils;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SoundavoRemote.Services
{
    public interface INetworkDiscoveryService
    {
        Task<List<DiscoveredAmplifier>> DiscoverAmplifiersAsync(CancellationToken cancellationToken = default);
        Task<DiscoveredAmplifier?> TestConnectionAsync(string ipAddress, int port = 8080);
        Task StartAutoDiscovery();
        Task StopAutoDiscovery();
        event EventHandler<List<DiscoveredAmplifier>> AmplifiersDiscovered;
        List<DiscoveredAmplifier> KnownAmplifiers { get; }
    }

    public class NetworkDiscoveryService : INetworkDiscoveryService
    {
        private readonly object _lock = new object();
        private Timer? _discoveryTimer;
        private readonly List<DiscoveredAmplifier> _knownAmplifiers = new List<DiscoveredAmplifier>();
        private bool _isDiscovering = false;

        public event EventHandler<List<DiscoveredAmplifier>> AmplifiersDiscovered;

        public List<DiscoveredAmplifier> KnownAmplifiers
        {
            get
            {
                lock (_lock)
                {
                    return _knownAmplifiers.ToList();
                }
            }
        }

        public async Task<List<DiscoveredAmplifier>> DiscoverAmplifiersAsync(CancellationToken cancellationToken = default)
        {
            if (_isDiscovering)
            {
                return KnownAmplifiers.Where(a => a.IsOnline).ToList();
            }

            _isDiscovering = true;
            var discoveredAmplifiers = new List<DiscoveredAmplifier>();

            try
            {
                Debug.WriteLine("Starting network discovery...");
                
                // Get local network ranges to scan
                var networkRanges = GetLocalNetworkRanges();
                
                foreach (var networkRange in networkRanges)
                {
                    if (cancellationToken.IsCancellationRequested)
                        break;

                    var rangeAmplifiers = await ScanNetworkRangeAsync(networkRange, cancellationToken);
                    discoveredAmplifiers.AddRange(rangeAmplifiers);
                }

                // Update known amplifiers list
                lock (_lock)
                {
                    // Mark existing amplifiers as offline first
                    foreach (var knownAmp in _knownAmplifiers)
                    {
                        knownAmp.IsOnline = false;
                    }

                    // Update or add discovered amplifiers
                    foreach (var discoveredAmp in discoveredAmplifiers)
                    {
                        var existing = _knownAmplifiers.FirstOrDefault(a => a.IpAddress == discoveredAmp.IpAddress);
                        if (existing != null)
                        {
                            existing.IsOnline = true;
                            existing.LastSeen = DateTime.Now;
                            existing.ResponseTime = discoveredAmp.ResponseTime;
                            existing.ZoneStatuses = discoveredAmp.ZoneStatuses;
                        }
                        else
                        {
                            _knownAmplifiers.Add(discoveredAmp);
                        }
                    }
                }

                Debug.WriteLine($"Network discovery completed. Found {discoveredAmplifiers.Count} amplifiers.");
                
                // Fire event with current state
                AmplifiersDiscovered?.Invoke(this, KnownAmplifiers);
                
                return discoveredAmplifiers;
            }
            finally
            {
                _isDiscovering = false;
            }
        }

        public async Task<DiscoveredAmplifier?> TestConnectionAsync(string ipAddress, int port = 8080)
        {
            try
            {
                Debug.WriteLine($"Testing connection to {ipAddress}:{port}");
                var stopwatch = Stopwatch.StartNew();
                
                using var connection = new TcpPortConnection(ipAddress, port);
                connection.OpenConnection();
                
                if (!connection.IsConnected)
                {
                    Debug.WriteLine($"Failed to connect to {ipAddress}:{port}");
                    return null;
                }

                // Try to get status to verify it's an amplifier
                var response = connection.WriteData("?10", 6);
                stopwatch.Stop();
                
                if (string.IsNullOrEmpty(response))
                {
                    Debug.WriteLine($"No response from {ipAddress}:{port}");
                    return null;
                }

                // Parse response to verify it's a valid amplifier
                var zones = ParseAmplifierStatus(response);
                if (zones.Count == 0)
                {
                    Debug.WriteLine($"Invalid amplifier response from {ipAddress}:{port}");
                    return null;
                }

                var amplifier = new DiscoveredAmplifier
                {
                    IpAddress = ipAddress,
                    Port = port,
                    ZoneCount = zones.Count,
                    LastSeen = DateTime.Now,
                    IsOnline = true,
                    ResponseTime = stopwatch.Elapsed,
                    ZoneStatuses = zones,
                    DeviceName = DetermineDeviceName(zones),
                    Model = DetermineModel(response)
                };

                Debug.WriteLine($"Successfully discovered amplifier at {ipAddress}:{port} ({amplifier.ZoneCount} zones)");
                return amplifier;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error testing connection to {ipAddress}:{port}: {ex.Message}");
                return null;
            }
        }

        public async Task StartAutoDiscovery()
        {
            Debug.WriteLine("Starting auto discovery");
            
            // Initial discovery
            _ = Task.Run(async () => await DiscoverAmplifiersAsync());
            
            // Set up periodic discovery (every 30 seconds)
            _discoveryTimer = new Timer(async _ => 
            {
                try
                {
                    await DiscoverAmplifiersAsync();
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"Auto discovery error: {ex.Message}");
                }
            }, null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));
        }

        public async Task StopAutoDiscovery()
        {
            Debug.WriteLine("Stopping auto discovery");
            _discoveryTimer?.Dispose();
            _discoveryTimer = null;
        }

        private List<string> GetLocalNetworkRanges()
        {
            var networkRanges = new List<string>();

            try
            {
                var networkInterfaces = NetworkInterface.GetAllNetworkInterfaces()
                    .Where(ni => ni.OperationalStatus == OperationalStatus.Up && 
                                ni.NetworkInterfaceType != NetworkInterfaceType.Loopback);

                foreach (var ni in networkInterfaces)
                {
                    var ipProperties = ni.GetIPProperties();
                    foreach (var unicast in ipProperties.UnicastAddresses)
                    {
                        if (unicast.Address.AddressFamily == AddressFamily.InterNetwork)
                        {
                            var ip = unicast.Address.ToString();
                            var mask = unicast.IPv4Mask;
                            
                            // Only scan common private network ranges
                            if (IsPrivateNetwork(ip))
                            {
                                var networkBase = GetNetworkAddress(ip, mask?.ToString() ?? "255.255.255.0");
                                if (!networkRanges.Contains(networkBase))
                                {
                                    networkRanges.Add(networkBase);
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error getting network ranges: {ex.Message}");
                // Fallback to common ranges
                networkRanges.AddRange(new[] { "192.168.1", "192.168.0", "10.0.0" });
            }

            Debug.WriteLine($"Scanning network ranges: {string.Join(", ", networkRanges)}");
            return networkRanges;
        }

        private bool IsPrivateNetwork(string ip)
        {
            return ip.StartsWith("192.168.") || 
                   ip.StartsWith("10.") || 
                   ip.StartsWith("172.");
        }

        private string GetNetworkAddress(string ip, string mask)
        {
            var ipParts = ip.Split('.');
            var maskParts = mask.Split('.');
            
            // Simple subnet calculation for /24 networks
            if (maskParts[2] == "255")
            {
                return $"{ipParts[0]}.{ipParts[1]}.{ipParts[2]}";
            }
            else
            {
                return $"{ipParts[0]}.{ipParts[1]}.0";
            }
        }

        private async Task<List<DiscoveredAmplifier>> ScanNetworkRangeAsync(string networkBase, CancellationToken cancellationToken)
        {
            var amplifiers = new List<DiscoveredAmplifier>();
            var tasks = new List<Task<DiscoveredAmplifier?>>();

                    // Scan IPs in parallel (higher concurrency since we're using short timeouts)
        var semaphore = new SemaphoreSlim(50); // Increased from 20 to 50
            
            for (int i = 1; i <= 254; i++)
            {
                if (cancellationToken.IsCancellationRequested)
                    break;

                var ip = $"{networkBase}.{i}";
                var task = ScanSingleIpAsync(ip, semaphore, cancellationToken);
                tasks.Add(task);
            }

            var results = await Task.WhenAll(tasks);
            amplifiers.AddRange(results.Where(r => r != null)!);

            return amplifiers;
        }

        private async Task<DiscoveredAmplifier?> ScanSingleIpAsync(string ip, SemaphoreSlim semaphore, CancellationToken cancellationToken)
        {
            await semaphore.WaitAsync(cancellationToken);
            
            try
            {
                // Quick ping test first to avoid lengthy TCP timeouts
                using var ping = new Ping();
                var pingReply = await ping.SendPingAsync(ip, 200); // Reduced from 1000ms to 200ms
                
                if (pingReply.Status != IPStatus.Success)
                {
                    return null;
                }

                // Test amplifier connection
                return await TestConnectionAsync(ip, 8080);
            }
            catch
            {
                return null;
            }
            finally
            {
                semaphore.Release();
            }
        }

        private List<ZoneStatus> ParseAmplifierStatus(string response)
        {
            try
            {
                var lines = response.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
                var zones = new List<ZoneStatus>();

                // Parse zone status lines - they start with > followed by zone info
                foreach (var line in lines)
                {
                    if (line.Length > 22 && line.StartsWith(">1") && char.IsDigit(line[2]))
                    {
                        try
                        {
                            Debug.WriteLine($"Parsing zone status line: {line}");
                            var zone = new ZoneStatus(line);
                            zones.Add(zone);
                            Debug.WriteLine($"Successfully parsed zone {zone.ZoneNumber}: Power={zone.PowerOn}, Volume={zone.Volume}, Source={zone.SelectedSource}");
                        }
                        catch (Exception ex)
                        {
                            Debug.WriteLine($"Error parsing zone status line '{line}': {ex.Message}");
                        }
                    }
                }

                Debug.WriteLine($"ParseAmplifierStatus: Found {zones.Count} zones from response with {lines.Length} lines");
                return zones;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error parsing amplifier status: {ex.Message}");
                return new List<ZoneStatus>();
            }
        }

        private string DetermineDeviceName(List<ZoneStatus> zones)
        {
            // Try to create a meaningful name based on active zones
            var activeZones = zones.Count(z => z.PowerOn);
            if (activeZones > 0)
            {
                return $"6-Zone Amplifier ({activeZones} zones active)";
            }
            return "6-Zone Amplifier";
        }

        private string DetermineModel(string response)
        {
            // Try to determine model from response patterns
            // This is speculative - actual model detection would need more specific response patterns
            if (response.Contains("WS66"))
            {
                return "Soundavo WS66i";
            }
            else if (response.Contains("MAP800"))
            {
                return "McLelland MAP-800HD";
            }
            else if (response.Length > 100) // Longer responses might indicate different models
            {
                return "Monoprice 6-Zone";
            }
            
            return "Compatible 6-Zone Amplifier";
        }
    }
}
