# SoundavoRemote Application Technical Documentation

## Overview

SoundavoRemote is a .NET MAUI Blazor application designed to control 6-zone amplifier systems via TCP/IP network connectivity. The application was developed to replace the inadequate manufacturer-provided software for compatible amplifier models that share identical serial command protocols.

### Compatible Amplifier Models
- **Soundavo WS66i** (Primary target device)
- **Monoprice 6-Zone Home Audio Multizone Controller and Amplifier**
- **McLelland MAP-800HD**

These amplifiers use the same underlying firmware and command protocol, making them fully interchangeable from a software control perspective.

## Application Architecture

### Technology Stack
- **Framework**: .NET MAUI (Multi-platform App UI)
- **UI Framework**: Blazor Server with MudBlazor components
- **Target Platforms**: Android, iOS, macOS Catalyst, Windows
- **Communication**: TCP/IP over Ethernet to amplifier
- **Storage**: Secure local storage for application state and zone configurations

### Core Components

#### Services Layer

1. **IAmplifierControlService** / **GenericAmplifierControlService**
   - Main amplifier communication interface
   - Handles command queueing and execution
   - Manages TCP connections
   - Provides zone status updates via events

2. **AppContextService**
   - Manages application-wide settings and state
   - Handles zone names and gain adjustments
   - Persists configuration to secure storage

3. **StorageService**
   - Provides persistent storage abstraction
   - Stores zone status and application configuration
   - Uses device secure storage mechanisms

4. **ZoneStatusCache**
   - In-memory cache for current zone states
   - Provides default fallback values
   - Optimizes performance by reducing network queries

#### Models

- **AmpCommand**: Represents individual amplifier commands
- **ZoneStatus**: Contains complete status information for a zone
- **AppContext**: Application-wide configuration settings

#### UI Components

- **ZoneControl**: Individual zone control interface with power, volume, and source selection
- **AllControl**: Controls every zone that is on; also where zones are picked for a listening session or a group
- **SessionControl**: Controls the active listening session, in place of AllControl
- **GroupControl**: Controls the zones of a saved group
- **ZoneGainControl**: Sets a zone's gain (0 to +10 amp steps, added to the set volume and capped at 38)
- **GainWizard**: Sets the gains by ear, then restores what was playing
- **GainBar**: Shows the amp's real volume under a zone's volume slider

## Serial Communication Protocol

### Connection Details

The amplifiers support bidirectional RS-232 communication, but this application connects via TCP/IP ethernet interface:

**Network Connection Parameters:**
- **Protocol**: TCP/IP
- **Default Port**: 8080
- **IP Address**: Configurable (typically on local network)

**Underlying Serial Parameters:**
- **Baud Rate**: 9600 bps
- **Data Bits**: 8
- **Parity**: None
- **Stop Bits**: 1
- **Flow Control**: None

### Command Structure

#### Control Commands (Sent to Amplifier)
```
<xxPPuu\r
```

Where:
- `<`: Command start delimiter
- `xx`: Zone/Controller identifier
  - `10`: All zones on controller 1
  - `11-16`: Individual zones 1-6 on controller 1
  - `20`: All zones on controller 2 (if expanded)
  - `21-26`: Individual zones 1-6 on controller 2
- `PP`: Parameter/Action code
- `uu`: Value (varies by command)
- `\r`: Carriage return (0x0D)

#### Response Structure (From Amplifier)
```
>xxPPuu\r\n
```

Status responses contain multiple lines with detailed zone information.

### Supported Commands

#### Power Control (`PR`)
- **Power On**: `<1{zone}PR01\r`
- **Power Off**: `<1{zone}PR00\r`

#### Volume Control (`VO`)
- **Set Volume**: `<1{zone}VO{volume}\r`
- **Volume Range**: 00-38 (0-38 in decimal)
- **Percentage Conversion**: Volume = (Percent / 100) * 38

#### Source Selection (`CH`)
- **Set Source**: `<1{zone}CH{source}\r`
- **Source Range**: 01-06 (sources 1-6)

#### Mute Control (`MU`)
- **Mute On**: `<1{zone}MU01\r`
- **Mute Off**: `<1{zone}MU00\r`

#### Audio Adjustments

**Bass Control (`BS`)**
- **Set Bass**: `<1{zone}BS{bass}\r`
- **Range**: 00-14 (0-6 decrease, 7 flat, 8-14 increase)

**Treble Control (`TR`)**
- **Set Treble**: `<1{zone}TR{treble}\r`
- **Range**: 00-14 (0-6 decrease, 7 flat, 8-14 increase)

**Balance Control (`BL`)**
- **Set Balance**: `<1{zone}BL{balance}\r`
- **Range**: 00-20 (0-9 left, 10 center, 11-20 right)

#### Status Query
- **Get All Zone Status**: `?10\r`
- **Expected Response**: 6 lines (one per zone) plus header

### Status Response Format

Status responses contain detailed information for each zone in a compact numeric format:

```
>1100010000110606100101  <- Zone 1 example
>1200010000111012100301  <- Zone 2 example
```

**Actual Response Format Breakdown:**
```
>1100010000110606100101
 ^^    ^  ^ ^^  ^^^^  ^ ^
 ||    |  | ||  ||||  | |
 ||    |  | ||  ||||  | +-- Keypad Connected (pos 22): 1=connected, 0=disconnected
 ||    |  | ||  |+++--+--- Selected Source (pos 19-20): 01-06
 ||    |  | ||  |
 ||    |  | |+--+--------- Bass (pos 15-16): 00-14 (subtract 7 for -7 to +7 dB)
 ||    |  | +------------- Treble (pos 13-14): 00-14 (subtract 7 for -7 to +7 dB) 
 ||    |  +--------------- Volume (pos 11-12): 00-38
 ||    |
 ||    +------------------ Mute State (pos 8): 1=muted, 0=unmuted
 |+----------------------- Power State (pos 6): 1=on, 0=off
 +------------------------ Zone Number (pos 2): 1-6
```

**Parsing Logic** (from ZoneStatus constructor):
- **Zone Number**: Position 2, length 1 (1-6)
- **Power State**: Position 6, length 1 (`1` = on, `0` = off)
- **Mute State**: Position 8, length 1 (`1` = muted, `0` = unmuted)
- **Volume Level**: Position 11-12, length 2 (00-38)
- **Treble Setting**: Position 13-14, length 2 (00-14, subtract 7 for -7 to +7 dB display)
- **Bass Setting**: Position 15-16, length 2 (00-14, subtract 7 for -7 to +7 dB display)
- **Selected Source**: Position 19-20, length 2 (01-06)
- **Keypad Connected**: Position 22, length 1 (`1` = connected, `0` = not connected)

## Application Flow

### Initialization Sequence

1. **App Launch**: `Index.razor` loads and waits for `AppContextService` initialization
2. **Connection Check**: If no amplifier IP is configured, redirects to connection setup
3. **Network Connection**: Establishes TCP connection to amplifier on port 8080
4. **Status Retrieval**: Queries amplifier for current zone states using `?10` command
5. **UI Update**: Updates all zone controls with current amplifier status

### Command Processing Flow

1. **User Interaction**: User adjusts a control (power, volume, source)
2. **Immediate UI Update**: UI updates instantly for responsive feel
3. **Command Queuing**: Command is added to `QueuedCommands` list
4. **Duplicate Removal**: Previous commands for same zone/action are removed
5. **Background Execution**: Commands execute on background thread to prevent UI blocking
6. **Network Transmission**: Commands sent via TCP to amplifier
7. **Status Update**: Zone status cache and persistent storage updated

### Multi-Zone Controller Support

The application supports expansion up to 18 zones using multiple amplifier units:

```csharp
private int GetControllerByZone(int zone)
{
    return (zone - 1) / 6;  // Controller 0, 1, or 2
}

private int GetZoneForController(int zone)
{
    return ((zone - 1) % 6) + 1;  // Zone 1-6 within controller
}
```

## Key Implementation Details

### Thread Safety
- Command processing uses locks to prevent concurrent access
- Background threads handle network communication
- UI updates occur on main thread via events

### Error Handling
- TCP connection failures are caught and handled gracefully
- Socket timeouts prevent application hanging
- Status cache provides fallback data when network is unavailable

### Performance Optimizations
- Commands are queued and deduplicated to prevent spam
- Status updates use events to minimize unnecessary UI refreshes
- Volume changes are rate-limited to prevent overwhelming the amplifier

### Volume Conversion
```csharp
// Convert percentage (0-100) to amplifier volume (0-38)
public static int PercentToVolume(int percent)
{
    var vol = ((double)percent / 100) * 38;
    return (int)Math.Round(vol, 0);
}

// Convert amplifier volume (0-38) to percentage (0-100)
public static int VolumeToPercent(int volume)
{
    var percent = ((double)volume / 38) * 100;
    return (int)Math.Round(percent, 0);
}
```

## Future Development Considerations

### Protocol Extensions
- **Preset Management**: Store and recall zone configurations
- **Scheduling**: Time-based zone control
- **Scene Control**: Coordinated multi-zone settings
- **Expansion Support**: Better handling of 12-18 zone systems

### Networking Improvements
- **Discovery Protocol**: Automatic amplifier detection on network
- **Connection Pooling**: More efficient TCP connection management
- **Retry Logic**: Automatic reconnection on network failures

### User Experience
- **Real-time Feedback**: Visual indication of successful command execution
- **Batch Operations**: Apply settings to multiple zones simultaneously
- **Customization**: User-defined zone names and source labels

### Integration Possibilities
- **Home Assistant**: MQTT or REST API integration
- **Voice Control**: Amazon Alexa or Google Assistant support
- **Mobile Widgets**: Quick access controls on device home screens

## Security Considerations

- **Network Access**: Ensure amplifier is on secure local network
- **Command Validation**: All inputs are validated before transmission
- **Secure Storage**: Configuration data stored using platform secure storage APIs

## Troubleshooting

### Common Issues
1. **Connection Failures**: Check IP address and ensure amplifier is powered on
2. **Command Timeouts**: Verify network stability and amplifier responsiveness
3. **Status Sync Issues**: Force refresh by restarting application connection

### Debug Information
- Enable debug output to console for command tracing
- Monitor network traffic to verify command transmission
- Check amplifier manual for additional diagnostic commands

## Conclusion

This application provides a modern, responsive interface for controlling compatible 6-zone amplifiers. The underlying serial protocol is well-documented and stable, providing a solid foundation for future enhancements and integrations.
