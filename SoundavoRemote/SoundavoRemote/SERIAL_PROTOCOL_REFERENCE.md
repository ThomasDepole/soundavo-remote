# Soundavo WS66i / Monoprice 6-Zone / McLelland MAP-800HD Serial Protocol Reference

## Overview

This document provides a comprehensive reference for the serial communication protocol used by compatible 6-zone amplifier models. All three amplifier models (Soundavo WS66i, Monoprice 6-Zone Home Audio Multizone Controller, and McLelland MAP-800HD) use identical command structures and responses.

## Physical Connection

### RS-232 Parameters
- **Baud Rate**: 9600 bps
- **Data Bits**: 8
- **Parity**: None
- **Stop Bits**: 1
- **Flow Control**: None
- **Connector**: DB-9 (9-pin D-Sub)

### Network Connection (WS66i/Compatible Models)
- **Protocol**: TCP/IP over Ethernet
- **Port**: 8080 (default)
- **Connection Type**: Raw TCP socket
- **Encoding**: ASCII
- **Line Termination**: Carriage Return (`\r` or 0x0D)

## Command Structure

### Control Command Format
```
<xxPPuu\r
```

**Components:**
- `<`: Start delimiter (required)
- `xx`: Zone/Controller identifier (2 digits)
- `PP`: Parameter/Command code (2 letters)
- `uu`: Value (2 digits, format varies by command)
- `\r`: Carriage return terminator (0x0D)

### Response Format
```
>xxPPuu\r\n
```

**Components:**
- `>`: Response delimiter
- `xx`: Echo of zone/controller identifier
- `PP`: Echo of parameter code
- `uu`: Current or resulting value
- `\r\n`: CR+LF termination

## Zone/Controller Identifiers

### Single Controller (6 Zones)
| Identifier | Description |
|------------|-------------|
| `10` | All zones on controller 1 |
| `11` | Zone 1 on controller 1 |
| `12` | Zone 2 on controller 1 |
| `13` | Zone 3 on controller 1 |
| `14` | Zone 4 on controller 1 |
| `15` | Zone 5 on controller 1 |
| `16` | Zone 6 on controller 1 |

### Expanded System (up to 18 Zones)
| Identifier | Description |
|------------|-------------|
| `20` | All zones on controller 2 |
| `21-26` | Individual zones 1-6 on controller 2 |
| `30` | All zones on controller 3 |
| `31-36` | Individual zones 1-6 on controller 3 |

## Command Reference

### Power Control (`PR`)

**Turn Zone On:**
```
<1{zone}PR01\r
```

**Turn Zone Off:**
```
<1{zone}PR00\r
```

**Examples:**
- `<11PR01\r` - Turn on Zone 1
- `<13PR00\r` - Turn off Zone 3
- `<10PR01\r` - Turn on all zones

### Volume Control (`VO`)

**Set Volume:**
```
<1{zone}VO{volume}\r
```

**Volume Range:** `00` to `38` (0 to 38 decimal)
- `00` = Minimum volume (muted)
- `19` = Approximately 50% volume
- `38` = Maximum volume

**Examples:**
- `<11VO15\r` - Set Zone 1 volume to 15
- `<12VO00\r` - Mute Zone 2 (volume to 0)
- `<10VO20\r` - Set all zones to volume 20

### Source Selection (`CH`)

**Set Source:**
```
<1{zone}CH{source}\r
```

**Source Range:** `01` to `06` (sources 1-6)

**Examples:**
- `<11CH01\r` - Set Zone 1 to Source 1
- `<14CH03\r` - Set Zone 4 to Source 3
- `<10CH02\r` - Set all zones to Source 2

### Mute Control (`MU`)

**Mute Zone:**
```
<1{zone}MU01\r
```

**Unmute Zone:**
```
<1{zone}MU00\r
```

**Examples:**
- `<11MU01\r` - Mute Zone 1
- `<12MU00\r` - Unmute Zone 2

### Bass Control (`BS`)

**Set Bass:**
```
<1{zone}BS{bass}\r
```

**Bass Range:** `00` to `14`
- `00-06` = Decrease bass (-7 to -1 dB)
- `07` = Flat/neutral (0 dB)
- `08-14` = Increase bass (+1 to +7 dB)

**Examples:**
- `<11BS07\r` - Set Zone 1 bass to flat (neutral)
- `<12BS12\r` - Set Zone 2 bass to +5 dB
- `<13BS03\r` - Set Zone 3 bass to -4 dB

### Treble Control (`TR`)

**Set Treble:**
```
<1{zone}TR{treble}\r
```

**Treble Range:** `00` to `14` (same scale as bass)
- `00-06` = Decrease treble (-7 to -1 dB)
- `07` = Flat/neutral (0 dB)
- `08-14` = Increase treble (+1 to +7 dB)

**Examples:**
- `<11TR07\r` - Set Zone 1 treble to flat
- `<12TR10\r` - Set Zone 2 treble to +3 dB

### Balance Control (`BL`)

**Set Balance:**
```
<1{zone}BL{balance}\r
```

**Balance Range:** `00` to `20`
- `00-09` = Left bias (L9 to L1)
- `10` = Center (balanced)
- `11-20` = Right bias (R1 to R9)

**Examples:**
- `<11BL10\r` - Set Zone 1 balance to center
- `<12BL05\r` - Set Zone 2 balance to L5 (left bias)
- `<13BL15\r` - Set Zone 3 balance to R5 (right bias)

**Note:** Status replies appear to include balance at positions 17-18. See the status line breakdown below.

## Status Query Commands

### Get All Zone Status
```
?10\r
```

**Response Format:**
```
?10\r
>1100010000110606100101\r\n
>1200010000111012100301\r\n
>1300000000171107100300\r\n
>1400000000260709100301\r\n
>1500000000060910100301\r\n
>1600000000161107100301\r\n
```

**Observed on a real amp (WS66i, December 2026):**
- A full reply takes about 200-240 ms and arrives in small pieces.
- If a client disconnects during a reply, the rest of it is sent to the next connection, ahead of the new reply. The zones can then appear out of order (5, 6, 1, 2, 3, 4), so only read what follows the `?10` echo and sort by zone number.
- Status lines and command echoes can run together. Ignore any line that isn't complete.

**Status Line Format Breakdown:**
Each line represents one zone with a compact numeric format:

```
>1100010000110606100101  <- Zone 1 example
 ^^    ^  ^ ^^  ^^^^  ^ ^
 ||    |  | ||  ||||  | |
 ||    |  | ||  ||||  | +-- Keypad Connected (pos 22): 1=connected, 0=disconnected
 ||    |  | ||  |+++--+--- Selected Source (pos 19-20): 01-06
 ||    |  | ||  |
 ||    |  | |+--+--------- Bass Setting (pos 15-16): 00-14
 ||    |  | +------------- Treble Setting (pos 13-14): 00-14
 ||    |  +--------------- Volume Level (pos 11-12): 00-38
 ||    |
 ||    +------------------ Mute State (pos 8): 1=muted, 0=unmuted
 |+----------------------- Power State (pos 6): 1=on, 0=off
 +------------------------ Zone Number (pos 2): 1-6
```

**Parsing Details:**
- **Zone Number** (pos 2): `1-6` (zone identifier)
- **Power State** (pos 6): `1` = on, `0` = off
- **Mute State** (pos 8): `1` = muted, `0` = unmuted
- **Volume Level** (pos 11-12): `00-38` (amplifier volume scale)
- **Treble Setting** (pos 13-14): `00-14` (subtract 7 for -7 to +7 dB range)
- **Bass Setting** (pos 15-16): `00-14` (subtract 7 for -7 to +7 dB range)
- **Balance Setting** (pos 17-18): `00-20` (subtract 10 for -10 left to +10 right). Inferred from the sample replies, which all read `10` (center); not yet confirmed on hardware.
- **Selected Source** (pos 19-20): `01-06` (source 1-6)
- **Keypad Connected** (pos 22): `1` = connected, `0` = disconnected

### Get Individual Zone Status
```
?1{zone}\r
```

**Example:**
- `?11\r` - Get status for Zone 1 only

## Error Handling

### Common Error Responses
- No response within timeout (500ms) indicates communication failure
- Malformed commands may be ignored without response
- Invalid parameter values typically result in no action

### Network-Specific Considerations
- TCP connections should include timeout handling
- Commands may need small delays (50ms) between transmissions
- The `#` character in responses should be filtered out before parsing

## Implementation Notes

### Volume Conversion
Most user interfaces work with percentages (0-100%), but the amplifier uses raw values (0-38):

```csharp
// Percentage to amplifier volume
int ampVolume = (int)Math.Round((percentage / 100.0) * 38);

// Amplifier volume to percentage  
int percentage = (int)Math.Round((ampVolume / 38.0) * 100);
```

### Audio Adjustment Display
Bass and treble values are typically displayed as dB offsets:

```csharp
// Convert amplifier value to dB display
int displayValue = rawValue - 7;  // Results in -7 to +7 dB range
```

### Zone-to-Controller Mapping
For expanded systems, calculate the correct controller:

```csharp
int controller = (zoneNumber - 1) / 6;      // 0, 1, or 2
int localZone = ((zoneNumber - 1) % 6) + 1; // 1-6 within controller
```

## Testing Commands

### Quick Test Sequence
1. `?10\r` - Get current status
2. `<11PR01\r` - Turn on Zone 1
3. `<11VO15\r` - Set Zone 1 volume to mid-level
4. `<11CH01\r` - Set Zone 1 to Source 1
5. `?11\r` - Verify Zone 1 settings

### Bulk Operations
- `<10PR01\r` - Turn on all zones
- `<10VO10\r` - Set all zones to low volume
- `<10CH01\r` - Set all zones to Source 1

This protocol reference should provide complete documentation for implementing control software for these amplifier models.
