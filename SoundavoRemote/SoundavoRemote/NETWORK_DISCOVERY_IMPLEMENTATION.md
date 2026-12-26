# Network Discovery Implementation Guide

## Overview

The network discovery feature automatically finds compatible amplifiers on the local network, eliminating the need for manual IP address entry. This implementation provides a professional-grade discovery system with robust error handling and user-friendly interface.

## Architecture

### Core Components

1. **NetworkDiscoveryService** (`Services/NetworkDiscoveryService.cs`)
   - Main service handling network scanning and device detection
   - Implements automatic periodic discovery
   - Provides connection testing and validation
   - Manages discovered device cache

2. **DiscoveredAmplifier** (`Models/DiscoveredAmplifier.cs`)
   - Data model representing discovered amplifier devices
   - Contains device metadata, connection info, and status

3. **ChangeAmpConnection** (`Pages/ChangeAmpConnection.razor`)
   - Enhanced connection setup page with discovery UI
   - Supports both automatic discovery and manual connection
   - Real-time scanning feedback and device selection

4. **ConnectionStatus** (`Components/ConnectionStatus.razor`)
   - Status indicator showing current connection state
   - Provides quick reconnection functionality

## Discovery Algorithm

### Network Scanning Process

1. **Network Range Detection**
   - Automatically detects local network interfaces
   - Identifies private network ranges (192.168.x.x, 10.x.x.x, 172.x.x.x)
   - Generates IP ranges to scan

2. **Parallel Scanning**
   - Concurrent ping tests to identify active hosts
   - Limited concurrency (20 simultaneous connections) to avoid network overload
   - TCP connection attempts on port 8080 for responsive hosts

3. **Amplifier Validation**
   - Sends amplifier status query (`?10\r`) to validate device type
   - Parses response to confirm it's a compatible 6-zone amplifier
   - Extracts zone count, model information, and current status

4. **Device Characterization**
   - Determines device model based on response patterns
   - Measures response time for connection quality assessment
   - Generates user-friendly device names and descriptions

### Auto-Discovery Features

- **Background Scanning**: Periodic discovery every 30 seconds
- **Device Caching**: Maintains list of known devices with online/offline status
- **Event System**: Notifies UI components when devices are discovered
- **Connection Validation**: Tests connections before saving to prevent invalid configurations

## User Interface

### Discovery Section
- **Real-time scanning feedback** with progress indicators
- **Device cards** showing amplifier details:
  - Device name and model
  - IP address and connection status
  - Response time and last seen timestamp
  - Visual selection indicators
- **Refresh button** for manual discovery initiation

### Manual Connection Section
- **IP address input** with validation
- **Port configuration** (defaults to 8080)
- **Connection testing** before saving
- **Status feedback** with success/error messages

### Connection Status Component
- **Visual indicator** showing connection state
- **Quick reconnection** functionality
- **Setup button** for easy access to connection configuration

## Technical Implementation Details

### Network Discovery Service

```csharp
public interface INetworkDiscoveryService
{
    Task<List<DiscoveredAmplifier>> DiscoverAmplifiersAsync(CancellationToken cancellationToken = default);
    Task<DiscoveredAmplifier?> TestConnectionAsync(string ipAddress, int port = 8080);
    Task StartAutoDiscovery();
    Task StopAutoDiscovery();
    event EventHandler<List<DiscoveredAmplifier>> AmplifiersDiscovered;
    List<DiscoveredAmplifier> KnownAmplifiers { get; }
}
```

### Discovery Process Flow

1. **GetLocalNetworkRanges()** - Identifies network subnets to scan
2. **ScanNetworkRangeAsync()** - Scans IP ranges in parallel
3. **ScanSingleIpAsync()** - Tests individual IP addresses
4. **TestConnectionAsync()** - Validates amplifier connections
5. **ParseAmplifierStatus()** - Extracts device information from responses

### Performance Optimizations

- **Ping Pre-filtering**: Quick ping tests before TCP connections
- **Concurrency Limiting**: Semaphore controls parallel connection attempts
- **Timeout Management**: Reasonable timeouts prevent hanging operations
- **Response Caching**: Maintains discovered device list for quick access

### Error Handling

- **Network Exceptions**: Graceful handling of network failures
- **Connection Timeouts**: Prevents application blocking
- **Invalid Responses**: Validates amplifier protocol compliance
- **UI Error Display**: User-friendly error messages and recovery options

## Usage Guide

### For Users

1. **Automatic Discovery**
   - Navigate to connection setup
   - Wait for automatic network scan
   - Select discovered amplifier from list
   - Click "Connect & Save"

2. **Manual Connection**
   - Enter IP address in manual section
   - Click "Test Connection" to verify
   - Click "Connect & Save" if test succeeds

3. **Connection Management**
   - Monitor connection status on home screen
   - Use "Reconnect" button for network issues
   - Access connection settings anytime

### For Developers

1. **Service Registration**
   ```csharp
   builder.Services.AddSingleton<INetworkDiscoveryService, NetworkDiscoveryService>();
   ```

2. **Discovery Integration**
   ```csharp
   @inject INetworkDiscoveryService Discovery
   
   // Start discovery
   await Discovery.StartAutoDiscovery();
   
   // Manual scan
   var devices = await Discovery.DiscoverAmplifiersAsync();
   
   // Test specific connection
   var amplifier = await Discovery.TestConnectionAsync("192.168.1.100");
   ```

3. **Event Handling**
   ```csharp
   Discovery.AmplifiersDiscovered += OnAmplifiersDiscovered;
   ```

## Security Considerations

- **Local Network Only**: Scanning limited to private network ranges
- **No Credentials**: No sensitive information transmitted during discovery
- **Timeout Protection**: Prevents resource exhaustion attacks
- **Input Validation**: All user inputs validated before network operations

## Future Enhancements

### Planned Features
1. **mDNS/Bonjour Discovery**: More sophisticated device discovery protocols
2. **Device Naming**: Allow custom names for discovered amplifiers
3. **Multiple Controller Support**: Enhanced scanning for 12-18 zone systems
4. **Connection History**: Track and prioritize previously connected devices
5. **Network Diagnostics**: Built-in tools for troubleshooting connection issues

### Potential Improvements
1. **Discovery Caching**: Persistent storage of discovered devices
2. **Network Topology Detection**: Smarter subnet identification
3. **Performance Monitoring**: Track discovery speed and success rates
4. **Advanced Filtering**: Filter by device characteristics or capabilities

## Troubleshooting

### Common Issues

1. **No Devices Found**
   - Ensure amplifier is powered on and connected to network
   - Check that device and amplifier are on same network subnet
   - Verify amplifier's network configuration
   - Try manual connection with known IP address

2. **Discovery Takes Long Time**
   - Large network subnets increase scan time
   - Network congestion can slow discovery
   - Consider using manual connection for faster setup

3. **Connection Test Fails**
   - Verify IP address is correct
   - Ensure port 8080 is accessible
   - Check for firewall blocking connections
   - Confirm amplifier supports network control

### Debug Information

Enable debug output to monitor discovery process:
```csharp
Debug.WriteLine($"Scanning network ranges: {string.Join(", ", networkRanges)}");
Debug.WriteLine($"Successfully discovered amplifier at {ipAddress}:{port}");
```

This implementation provides a robust, user-friendly network discovery system that significantly improves the application's ease of use while maintaining professional-grade reliability and performance.
