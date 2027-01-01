# Lume

Control ARGB lighting, adjust fan speeds, and monitor CPU, memory, and drive temperatures on Windows 11 x64. Lume works with selected ASRock, ASUS, Gigabyte, and MSI motherboards without vendor utilities or an OpenRGB installation.

[![Download Lume for Windows 11 x64](https://img.shields.io/badge/Download_Lume-Windows_11_x64-66EBCB?style=for-the-badge)](https://github.com/diogomsouza/lume/releases/latest/download/Lume-Setup-x64.exe)

[All releases](https://github.com/diogomsouza/lume/releases) · [Installer SHA-256](https://github.com/diogomsouza/lume/releases/latest/download/Lume-Setup-x64.exe.sha256) · [Compatibility](#compatibility) · [Installation](#installation-and-updates) · [User guide](#using-lume) · [Troubleshooting](#troubleshooting) · [Development](#development)

> **Check the release tag before downloading.** ASRock, Gigabyte, and MSI support starts with **v2.0.0**. Automatic controller detection across these brands starts with **v2.1.0**. The download button always points to the latest published release.

## Compatibility

Lume checks lighting and fan control independently using the detected controllers and their channels. An unlisted motherboard can qualify. Hover over the motherboard name to see the result after hardware detection.

- **Full control** enables all lighting effects on the confirmed ARGB outputs and all three fan groups supported by Lume.
- **Partial** enables only confirmed functions. For example, Lume may allow two case fans to change speed while leaving the CPU fan under BIOS control. Lighting can also work independently of fan control.
- **Monitoring only** displays available sensor readings without changing lighting or PWM settings. Missing drivers, conflicting services and failed checks have their own status messages.

| Manufacturer | ARGB lighting | Fan profiles | Validation |
| --- | --- | --- | --- |
| ASRock | Polychrome USB `26CE:01A2` | NCT6799D, NCT6796D, NCT6796D-R, NCT6796D-S | Simulation only |
| ASUS | Aura USB with a recognized firmware layout | NCT6701D, NCT6798D, NCT6799D | Hardware test on TUF GAMING B860M-PLUS WIFI only |
| Gigabyte | RGB Fusion IT5702 `048D:5702` | IT8689E | Simulation only |
| MSI | Mystic Light `1462` with a recognized 185-byte layout | NCT6797D | Simulation only |

The tables below show examples. A **—** means the feature has not been demonstrated on that model. A chip match alone cannot confirm the wiring. Lume checks the live configuration on each board and retains stricter checks for known layouts.

<details>
<summary>ASRock · examples</summary>

| Motherboard | ARGB lighting | Fan controller |
| --- | --- | --- |
| B850M Steel Legend WiFi | Polychrome USB | NCT6799D |
| X870E Taichi | Polychrome USB | NCT6799D |
| X870E Taichi Lite | Polychrome USB | NCT6799D |
| X870E Nova WiFi | Polychrome USB | NCT6796D-S |
| X870 Steel Legend WiFi | Polychrome USB | — |
| B650M Pro RS | Polychrome USB | — |
| B650M Pro RS WiFi | Polychrome USB | — |

Lume requires [Polychrome USB](https://github.com/CalcProgrammer1/OpenRGB/blob/a162efbd79b7cf56871ff06a8508844921ed0bf5/Controllers/ASRockPolychromeUSBController/ASRockPolychromeUSBController.cpp) on `26CE:01A2`. Lume detects one or two standard ADDR_LED channels. It enables the third only on known layouts because the same address can control audio lighting. Pixel animation packets also include integrated zones. To preserve those zones, animation requires them to be static or off and the controller's red/green swap to be disabled on active zones. If Lume cannot safely build a pixel frame, only Static, Breathing and Blink remain available. Lume leaves the stored calibration and LED counts unchanged.

</details>

<details>
<summary>ASUS · layouts with additional checks</summary>

| Motherboard | ARGB lighting | Fan controller | CPU_OPT sensor |
| --- | --- | --- | --- |
| TUF GAMING B860M-PLUS WIFI | Aura USB¹ | NCT6701D | Super I/O |
| [TUF GAMING B760M-PLUS WIFI D4](https://dlcdnets.asus.com/pub/ASUS/mb/LGA1700/TUF_GAMING_B760M-PLUS_WIFI_D4/E21295_TUF_GAMING_B760M-PLUS_WIFI_D4_UM_WEB.pdf#page=13) | Aura USB¹ | NCT6798D | Super I/O |
| [ProArt B760-CREATOR D4](https://dlcdnets.asus.com/pub/ASUS/mb/LGA1700/ProArt_B760-CREATOR_D4/E21433_ProArt_B760-CREATOR_D4_UM_WEB.pdf#page=13) | Aura USB¹ | NCT6798D | Super I/O |
| [ROG MAXIMUS XI FORMULA](https://dlcdnets.asus.com/pub/ASUS/mb/LGA1151/ROG_MAXIMUS_XI_FORMULA/E14940_ROG_MAXIMUS_XI_FORMULA_UM_V3_WEB.pdf#page=34) | Aura USB¹ | NCT6798D | Embedded controller |
| [ROG MAXIMUS Z790 DARK HERO](https://dlcdnets.asus.com/pub/ASUS/mb/LGA1700/ROG_MAXIMUS_Z790_DARK_HERO/E22500_ROG_MAXIMUS_Z790_DARK_HERO_EM_WEB.pdf#page=25) | Aura USB¹ | NCT6798D | Embedded controller |
| [ROG STRIX Z790-E GAMING WIFI II](https://dlcdnets.asus.com/pub/ASUS/mb/LGA1700/ROG_STRIX_Z790-E_GAMING_WIFI_II/E22929_ROG_STRIX_Z790-E_GAMING_WIFI_II_EM_V3_WEB.pdf#page=24) | Aura USB¹ | NCT6798D | Embedded controller |

¹ **Aura USB lighting** depends on the controller and firmware. Other ASUS boards can qualify for lighting and fan control independently.

- **Validation** — The TUF GAMING B860M-PLUS WIFI was tested in simulation and on hardware with controller `0B05:19AF`, firmware `AULA3-AR32-0309`, and three outputs supporting up to 120 LEDs each. The other five models were tested only in simulation.
- **Conditional support** — Lume checks for ASUS motherboard IDs `0B05:18F3`, `1939`, `19AF`, `1AA6`, and `1BED` [listed by OpenRGB](https://github.com/CalcProgrammer1/OpenRGB/blob/master/Controllers/AsusAuraUSBController/AsusAuraUSBController/AsusAuraUSBControllerDetect.cpp). The controller must also pass the protocol and channel checks.
- **Protocol** — The device must expose a single compatible HID interface with 65-byte `EC` input and output reports. For `19AF`, the HID usage must be `FF72:00A1`. Supported firmware identifiers follow the format `AULA3-AR32-NNNN`, `AULA3-AR36-NNNN`, or `AULA3-6K75-NNNN`, with four revision digits.
- **Channels** — Lume requires one to three ARGB headers with a confirmed capacity of 1 to 120 LEDs per output. It distinguishes [fixed and addressable channels](https://github.com/CalcProgrammer1/OpenRGB/blob/master/Controllers/AsusAuraUSBController/AsusAuraUSBController/AsusAuraMainboardController.cpp) and maps effect channels separately from direct animation indices. The map must identify each output exactly once. Any fixed channels must precede the ARGB channels, and the mode reading must correspond to an ARGB channel. An ambiguous map blocks lighting commands.

On these six layouts, **Q-Fan control** requires valid readings from the CPU, `CPU_FAN`, `CPU_OPT`, `CHA_FAN1`, and `CHA_FAN2`. Lume checks the [board-specific map](src/Lume.Fans/Ventilation/FanMap.cs) against the [Super I/O channels](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/3d331e3370efb858411f19511373eff65a218701/LibreHardwareMonitorLib/Hardware/Motherboard/SuperIOHardware.cs#L4097) and, where applicable, the [embedded controller](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/3d331e3370efb858411f19511373eff65a218701/LibreHardwareMonitorLib/Hardware/Motherboard/Lpc/EC/EmbeddedController.cs#L193). On other ASUS layouts, Lume leaves CPU speed under BIOS control if the CPU_OPT reading is missing or a separate CPU_OPT output is present. Confirmed case fans can still qualify.

The selected [PWM banks](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/3d331e3370efb858411f19511373eff65a218701/LibreHardwareMonitorLib/Hardware/Motherboard/Lpc/Nct677X.cs#L83) must start in automatic mode (`0x40`) with the expected temperature source (`0x1C`). A different Q-Fan configuration can prevent control even on a listed board. Pumps and additional headers remain untouched.

If `AsusFanControlService` is running, Lume disables its fan controls and leaves the ASUS service unchanged. Keep Q-Fan enabled in the BIOS and restart without that service. Stopping it after sign-in can leave the temperature source changed.

</details>

<details>
<summary>Gigabyte · examples</summary>

| Motherboard | ARGB lighting | Fan controller |
| --- | --- | --- |
| B650 AORUS ELITE | IT5702 · D_LED1 and D_LED2 | IT8689E |
| B650 AORUS ELITE AX | IT5702 · D_LED1 and D_LED2 | IT8689E |
| B650 GAMING X AX | IT5702 · D_LED1 and D_LED2 | IT8689E |
| B650M AORUS ELITE | IT5702 · D_LED1 and D_LED2 | IT8689E |
| B650M AORUS ELITE AX | IT5702 · D_LED1 and D_LED2 | IT8689E |
| B650M AORUS PRO AX | IT5702 · D_LED1 and D_LED2 | IT8689E |
| B650 EAGLE AX | IT5702 · ARGB_V2 headers | IT8689E |
| B650 AORUS ELITE V2 | IT5702 · ARGB_V2 headers | IT8689E |
| B650 AORUS ELITE AX V2 | IT5702 · ARGB_V2 headers | IT8689E |
| B650 AORUS ELITE AX ICE | IT5702 · ARGB_V2 headers | IT8689E |

Lume uses the [IT5702 protocol](https://github.com/CalcProgrammer1/OpenRGB/blob/a162efbd79b7cf56871ff06a8508844921ed0bf5/Controllers/GigabyteRGBFusion2USBController/GigabyteRGBFusion2USBController.cpp) on `048D:5702` and reads both color orders and channel capacities. On the four ARGB_V2 models, `ARGB_V2_1` and `ARGB_V2_3` share one signal. `ARGB_V2_2` uses the other. Windows Dynamic Lighting or another RGB utility can override the output.

</details>

<details>
<summary>MSI · examples</summary>

| Motherboard | ARGB lighting | Fan controller |
| --- | --- | --- |
| MPG X570 GAMING PLUS (MS-7C37) | Mystic Light · 2 single-color zones | NCT6797D |
| MAG B550 TOMAHAWK (MS-7C91) | Mystic Light · 2 pixel channels | — |
| PRO Z690-A WIFI DDR4 (MS-7D25) | Mystic Light · 2 pixel channels | — |
| PRO B660M-A WIFI DDR4 (MS-7D43) | Mystic Light · 2 pixel channels | — |
| MAG B650 TOMAHAWK WIFI (MS-7D75) | Mystic Light · 2 pixel channels | — |
| MAG B760 TOMAHAWK WIFI (MS-7D96) | Mystic Light · 2 pixel channels | — |
| B360M PRO-VDH (MS-7B24) | — | NCT6797D |
| B450-A PRO (MS-7B86) | — | NCT6797D |
| MPG Z390 GAMING EDGE AC (MS-7B17) | — | NCT6797D |

Mystic Light requires USB vendor `1462`, a [recognized one- or two-header USB layout](src/Lume/Lighting/Usb/Mystic.cs) and two consistent reads of the [185-byte settings report](https://github.com/CalcProgrammer1/OpenRGB/blob/a162efbd79b7cf56871ff06a8508844921ed0bf5/Controllers/MSIMotherboardController/MSIMotherboard185Controller/MSIMotherboard185Controller.cpp). When available, the `MS-xxxx` motherboard code must match the USB product ID. Per-LED boards also require a 725-byte pixel report. On [MPG X570 GAMING PLUS](https://download.msi.com/archive/mnu_exe/mb/MPGX570GAMINGPLUS.pdf#page=40), JRAINBOW1 and JRAINBOW2 work independently. Rainbow cycles through the palette and Storm flashes the entire channel. Updates leave the flash-save flag clear.

</details>

### Hardware detection

The title bar shows the motherboard model reported by Windows. Hover over the name for the compatibility level, detected USB controller and outputs. A channel capacity describes the controller or packet layout. It does not count the fans or LEDs connected to the header.

- **Lighting** requires a single compatible USB HID interface. Lume does not control SMBus lighting, 12 V RGB, onboard lighting, RAM lighting, or GPU lighting.
- **Fan profiles** require a supported chip, a verified link between each fan sensor and its PWM output, automatic BIOS control, and fresh readings from the CPU and fans. Keep pumps on their dedicated headers. No specific BIOS version is required. The same checks must pass after a firmware update.
- **Monitoring only** beside fan speed means no fan profile is available. If no physical labels are confirmed, Lume can display up to three numbered RPM readings. `FAN1` through `FAN3` indicate display order only. Zero means the fan reported 0 rpm. A dash means the reading is unavailable.

<details>
<summary>How Lume verifies the hardware</summary>

Lume sends USB HID reports directly. On ASRock, Gigabyte, and MSI, it verifies the motherboard manufacturer, USB identifier, HID reports and controller replies before sending colors. A successful transfer confirms that the commands were sent. Only ASUS Aura provides per-output color verification for **Static**, **Breathing**, and **Blink**. The linked OpenRGB implementations are protocol references. Lume runs independently of OpenRGB, its SDK, and its server.

The fan service compares the [chip and sensor map](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/3d331e3370efb858411f19511373eff65a218701/LibreHardwareMonitorLib/Hardware/Motherboard/SuperIOHardware.cs) with the detected sensors and PWM outputs. On ASRock, Gigabyte, and MSI, it controls only the main CPU fan and the first two SYS_FAN or CHA_FAN outputs. On ASUS, control of the CPU fan also requires a CPU_OPT reading. The [ITE](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/3d331e3370efb858411f19511373eff65a218701/LibreHardwareMonitorLib/Hardware/Motherboard/Lpc/IT87XX.cs) and [Nuvoton](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/3d331e3370efb858411f19511373eff65a218701/LibreHardwareMonitorLib/Hardware/Motherboard/Lpc/Nct677X.cs) controllers use LibreHardwareMonitor and PawnIO. Lume does not write PWM values to other controller families such as NCT6687D.

Before enabling manual control, the [fan service](src/Lume.Fans/Ventilation/IFanDevice.cs) checks that the CPU sensor reports 5–110 °C and that each required fan reports 180–5,000 rpm. For automatically mapped channels, the sensor and control must have a unique matching name and physical index. Pump outputs are excluded. Generic labels such as `Fan #1` alone cannot identify an unmapped header.

</details>

## Installation and updates

Setup requires administrator privileges. It includes .NET, the **LumeFans** service, [LibreHardwareMonitor 0.9.6](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/tree/3d331e3370efb858411f19511373eff65a218701), and the official [PawnIO 2.2.0 installer](https://github.com/namazso/PawnIO.Setup/releases/tag/2.2.0). Setup installs PawnIO only if the driver is missing.

1. Download **Lume-Setup-x64.exe** from the [latest release](https://github.com/diogomsouza/lume/releases/latest). The **Source code** archives are for developers.
2. If Lume is running, right-click its tray icon and choose **Exit**. Run the installer and approve the administrator prompt.
3. Choose whether to create a desktop shortcut and start Lume with Windows. Restart if prompted before using fan control.
4. Open **Lume** from the Start menu. The app runs from `%ProgramFiles%\Lume\Lume.exe` with standard user privileges.

<details>
<summary>Verify the download in PowerShell</summary>

Download `Lume-Setup-x64.exe.sha256` from the same release. Run the following commands in the folder containing both files. If the result is `False`, discard the download and check that both files came from the same release.

```powershell
$expected = (Get-Content -LiteralPath .\Lume-Setup-x64.exe.sha256 -Raw).Split(' ')[0]
(Get-FileHash -LiteralPath .\Lume-Setup-x64.exe -Algorithm SHA256).Hash -eq $expected
```

The SHA-256 checksum verifies file integrity. The Lume installer ships without an Authenticode signature. The official PawnIO package has its own signature.

</details>

<details>
<summary>Driver installation, upgrades, and migration</summary>

The bundled PawnIO installer works offline. Setup preserves any registered driver, even if stopped or disabled. In silent mode, exit code `3010` means a restart is required. If you remove PawnIO later, run the Lume installer again.

**Version 1.4 or later.** Setup keeps your profile and remembers the previous installation options.

**Before version 1.4.** If you still have a per-user installation, choose **Exit** from the tray menu. Back up `data\perfil.json` from the old installation and remove the old version under **Settings → Apps → Installed apps**. Copy the backup to `%LOCALAPPDATA%\Lume\perfil.json` before opening the new version. If a profile already exists there, back it up and compare the settings before replacing it. Portable copies keep their own data.

</details>

## Using Lume

[Lighting](#argb-lighting) · [Fan profiles](#fan-control) · [Temperatures](#temperatures) · [Language](#language)

Click the tray icon near the clock to open Lume. Windows may place it in the hidden icons menu. **X** and **Alt + F4** hide the window while monitoring and animations continue. To stop the app, right-click the tray icon and choose **Exit**.

**Lighting and fan profiles are saved separately for each Windows account.** Use **Apply and save** for lighting. Lume automatically saves a fan profile once the service confirms your selection.

![Lume showing the Storm effect, background and flash colors, fan profiles, and sample fan speeds and temperatures](docs/images/lume.png)

### ARGB lighting

1. Choose **Synced** to edit all outputs together, or **Individual** to select a detected output such as **ARGB 1**. The switch in the upper-right corner turns the selection on or off.
2. Choose an effect, then edit its color or palette. For a single color, click the swatch and use the picker or enter a hex value such as `#00CC88`.
3. Set the speed for animated effects. In **Individual** mode, repeat for each output. Hover over an output to see its effect.
4. Click **Apply and save** once and wait for confirmation. Lume remembers the last effect even when the LEDs are off.

| Effect | Colors | Behavior |
| --- | --- | --- |
| **Static** | 1 | Keeps a steady color. |
| **Breathing** | 1 | Fades in and out. |
| **Blink** | 1 | Switches on and off. |
| **Color cycle** | 1–6 | Fades through the sequence and back to the first color. |
| **Rainbow** | 1–6 | Moves the sequence around the LED ring on pixel-capable outputs. |
| **Storm** | 1–5 pairs | Combines a background with lightning flashes. |

Fans on the same signal always light up together. To identify a group, turn off one output, apply the change, and see which LEDs turn off. If the number of outputs changes, review the assignments and save again to resume automatic restoration of individual profiles.

<details>
<summary>Editing palettes and timing Storm flashes</summary>

Each effect keeps its own palette. A single color in **Color cycle** or **Rainbow** stays solid. Click a swatch to edit it, or **+** to add an entry. Drag a swatch to the green insertion line to reorder it. Press **Esc** or drop it outside the palette to cancel. The three-dot menu also lets you edit, add, move, or remove entries. Keep at least one color or pair.

In **Storm**, the left swatch sets the background and the lightning bolt marks the flash. Click **+** to choose the background first, then the flash. Cancel either step to discard the new pair. Drag either swatch to move the whole pair.

| Setting | Range | Default |
| --- | --- | --- |
| **Time per pair** | 1–3,600 seconds | 20 seconds |
| **Transition** | 0–600 seconds | 2 seconds |

Use **−** and **+** or type whole seconds. Timing applies to all pairs once you add a second pair. Both colors fade to the next pair, looping back to the first. A zero-second transition switches immediately. **Flash rate** controls how often lightning strikes, independently of the pair timing.

When you open an older Storm palette, Lume pairs each flash with the original background. If the palette had only one color, Lume uses a darker shade for the background and the original color for the flash. Click **Apply and save** to keep your changes.

</details>

<details>
<summary>Saved profiles, startup, and background animations</summary>

Lume stores your lighting profile in `%LOCALAPPDATA%\Lume\perfil.json`. The first time you use **Individual**, each output receives a copy of the shared profile. Switching modes preserves both sets of settings. At sign-in, Lume restores the mode selected when you saved. Older profiles open in **Synced** mode and convert to the new format only when you save. Earlier versions cannot read the new format.

Lume restores the saved lighting when you launch it, including when the LEDs are off. With automatic startup enabled, `Lume.exe --login` restores saved settings in the tray. If the account has neither a lighting profile nor a fan preference, Lume exits immediately. The controller may show a rainbow before sign-in. Lume tries to restore direct mode after sleep.

Lume animates **Color cycle**, **Rainbow** and **Storm** in one background process. It also renders **Breathing** and **Blink** on Gigabyte and MSI, and on ASRock when a palette animation shares the controller. Otherwise ASUS and ASRock run the single-color effects in hardware. Pixel effects repeat in blocks of eight LEDs to match Corsair RS120 ARGB fans. Other fans can have different LED layouts.

</details>

### Fan control

Choose a profile below the fan preview. The speed bar shows the main CPU fan and the first two case fans (**CHA1** and **CHA2**, or **SYS1** and **SYS2**). Hover over the bar or click it to see header names and any available **CPU_OPT** reading. In partial mode, Normal, Turbo and Full affect only the confirmed groups.

| Profile | Behavior |
| --- | --- |
| **Normal** | Returns the controlled outputs to automatic BIOS control. |
| **Turbo** | Sets PWM to 75% up to 45 °C, then adds one percentage point per degree of CPU temperature until it reaches 100% at 70 °C. Each update can reduce PWM by at most four percentage points. |
| **Full** | Requests 100% PWM. Actual speed depends on the fan. |
| **Custom** | Click the settings icon next to **Full** to choose a profile for each group. Unavailable groups are marked **Read only**. On supported ASUS boards, CPU_FAN and CPU_OPT share a signal. Both case outputs operate independently. |

Starting with **v2.1.1**, Lume remembers **Turbo**, **Full** and custom combinations in `%LOCALAPPDATA%\Lume\ventoinhas.json`. Choose **Normal** to clear the saved override and return control to the BIOS. Earlier versions kept the selection in memory, so you may need to select it once after upgrading.

Closing the window keeps the active profile running in the tray. **Exit** requests automatic BIOS control and keeps your preference for the next launch. When Lume starts, it checks the motherboard, available fan groups and live service readings before requesting the saved profile. If a controller conflicts, the set of available fan groups changes or sensor checks fail, Lume skips the request. After sleep or a lost connection, Lume waits for you to select a profile or restart the app before requesting manual control again.

> **Use only one fan controller at a time.** Lume detects some competing vendor services. If it cannot confirm a return to automatic control, check the cooling system and restart the PC before using fan profiles again.

<details>
<summary>Fan control safeguards and recovery</summary>

- **Invalid sensor reading or control mode.** A session requires a fresh CPU temperature, valid readings from all required fans and a recognized automatic configuration. Lume checks each change against the controller. A failed reading or interference ends the session and triggers an attempt to restore automatic control.
- **App or service failure.** The app sends a query about once per second. The supervisor ends the session after four seconds without a request. A separate process holds the original values and tries to restore them if it loses the supervisor or goes six seconds without a command. Windows is also configured to restart the service after a failure.
- **Fan control process failure.** If the original settings are lost, the service uses a volatile record of the affected channels, chip and physical output indices. A changed map blocks recovery writes. Recovery records from older versions require an exact match to the original output indices. If the chip is accessible, free of conflicts, and still in the known manual mode, the service tries to set only those channels to 100% and blocks further changes. **Check the cooling system and restart the PC to restore BIOS control.** Simultaneous failures involving processes, the driver, Windows, or the motherboard can prevent recovery. Check the Windows **Application** log for events from `LumeFans`.

</details>

### Temperatures

The bar below the fan speeds shows the CPU temperature (**CPU**, package or [AMD Tctl/Tdie or Tctl](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/3d331e3370efb858411f19511373eff65a218701/LibreHardwareMonitorLib/Hardware/Cpu/Amd17Cpu.cs#L122-L124)), the hottest memory module (**RAM**), and the hottest solid-state drive (**SSD**). Click it to see the current, minimum, and maximum temperatures for each sensor.

- **Overview** lists the CPU temperature, hottest core, average core temperature, memory modules, and drives with temperature sensors, including compatible external hard drives.
- **CPU cores** lists individual cores, grouped by performance and efficiency when available.

Right-click the tray icon and select **Show CPU temperature** to replace the Lume logo with the current reading. Clear the option to restore the logo. Hover over either icon to see the CPU, RAM, and SSD summary. Lume saves this preference in `%LOCALAPPDATA%\Lume\bandeja.json`.

<details>
<summary>Sampling intervals and missing readings</summary>

Minimum and maximum values cover the current session and reset when you exit Lume.

The service runs a separate process that reads CPU and memory temperatures through LibreHardwareMonitor about every two seconds. Windows drive queries run in the background every 15 seconds. If a reading becomes unavailable, Lume displays **—** for the current value and keeps the previous minimum and maximum. If the CPU temperature is unavailable, the tray icon reverts to the Lume logo. The monitor tries to reconnect automatically.

</details>

### Language

Lume starts in your Windows display language. It supports English, Brazilian Portuguese, Spanish, German, Italian, French, Japanese, and Simplified Chinese. If your Windows language is unavailable, Lume uses English.

Click the globe in the title bar to change the language of the app and the tray menu. The change takes effect immediately and keeps any unsaved edits. Lume remembers your choice for your Windows account. Select **Use Windows language** to follow Windows again.

## Troubleshooting

| Symptom | What to check |
| --- | --- |
| Lighting does not change | Read the status message and close competing RGB apps. Hover over the motherboard name to check the detected outputs. |
| Lighting does not return at sign-in | Check `%LOCALAPPDATA%\Lume\ultima-execucao.txt`. Confirm that you saved a profile and enabled automatic startup. |
| Fan profiles are disabled | Check the detected chip and channel names under [Compatibility](#compatibility). Verify the fan connections, BIOS automatic mode, and readings. Restart without competing fan utilities. |
| Fan service is unavailable | Use the installed copy in `%ProgramFiles%\Lume`. Check that `LumeFans` is running and PawnIO is available. The portable build supports lighting only. |
| Temperature readings disappear | The monitor retries automatically. If readings remain unavailable, check the service and the Windows **Application** log for `LumeFans` events. |

<details>
<summary>Run local lighting diagnostics</summary>

Run the following commands from the installation folder.

| Command | Purpose |
| --- | --- |
| `.\Lume.exe --detect` | Write the motherboard, channel map, or detection error to `%LOCALAPPDATA%\Lume\controlador.txt`. |
| `.\Lume.exe --login` | Repeat the sign-in restore. Choose **Exit** from the tray menu first. |

Detection leaves lighting and the saved profile unchanged. During an animation, it reads the summary from the process already controlling the LEDs. The USB response cannot identify the connected fans. ASUS Aura reports the mode of one channel per query.

</details>

### Uninstalling Lume

Choose **Exit** from the tray menu, then go to **Settings → Apps → Installed apps → Lume → Uninstall**. Uninstalling removes the LumeFans service. PawnIO and each user's profile in `%LOCALAPPDATA%\Lume` stay in place.

## Development

[Build the installer](#building-the-installer) · [Publish a release](#publishing-a-release) · [Project structure](#project-structure)

### Building the installer

On Windows x64, install the exact [.NET SDK](https://dotnet.microsoft.com/download/dotnet/11.0) version specified in [global.json](global.json), the [.NET Desktop Runtime 10](https://dotnet.microsoft.com/download/dotnet/10.0) for tests, and [Inno Setup 6.7.3](https://github.com/jrsoftware/issrc/releases/tag/is-6_7_3). Both executables target `net10.0-windows`. The pinned SDK keeps dependency restoration compatible with the `packages.lock.json` files.

From the repository root, run the build script in PowerShell 7 or later.

```powershell
.\scripts\Build-Installer.ps1
```

Use `-Compiler` to specify a different path to `ISCC.exe`. The script restores dependencies in locked mode, runs the tests, and prepares the app and service under `installer\obj`. It writes `Lume-Setup-x64.exe` and `Lume-Setup-x64.exe.sha256` to `dist`. The build leaves existing profiles and shortcuts intact.

On the first build, the script downloads the official PawnIO installer to `installer\obj\pawnio\2.2.0`. Every build verifies the pinned SHA-256 checksum and the Authenticode signature. Setup checks the SHA-256 checksum again before running the package.

To build and open the same setup wizard, run `.\scripts\Install.ps1`. The distributed installer works without the source code.

### Portable build and tests

Run `.\scripts\Build.ps1` to create a portable build that requires .NET Desktop Runtime 10 x64. The script creates `app\Lume.portable`, which directs the app to store its data in the `data` folder next to `app`. The installer omits this marker. Choose **Exit** from the tray menu before switching copies.

To run just the tests, use `dotnet test Lume.slnx -c Release`.

<details>
<summary>Measure animation performance</summary>

Choose **Exit** from the tray menu, build the portable version, and run `.\scripts\Measure.ps1` in PowerShell. The script stops the animation process, runs Color cycle, Rainbow, and Storm at **Fast** for a 3-second warm-up and a 30-second sampling period, then restores the saved profile. The lights will change during the test. The raw reports are `data/medicao-4.json`, `data/medicao-5.json`, and `data/medicao-13.json`.

</details>

### Publishing a release

Pushing a stable tag in the format `vMAJOR.MINOR.PATCH` triggers the [release workflow](.github/workflows/release.yml). GitHub Actions uses the repository's automatic token. Only the release job has write access.

1. Set `Version` in [src/Directory.Build.props](src/Directory.Build.props) and push the commit to GitHub.
2. Create and push the matching tag on the release commit. For version 2.1.1, run the following commands.

   ```powershell
   git tag -a v2.1.1 -m "Lume 2.1.1"
   git push origin v2.1.1
   ```

3. Follow the run on the **Actions** tab. The workflow checks the tag, runs the tests, builds the installer on Windows, and verifies its version and SHA-256 checksum before creating the release. It uploads only the installer and the checksum file as release assets.

Keep both filenames unchanged across releases so the download links continue to work. If you publish from another repository, update the `diogomsouza/lume` links in this README.

### Project structure

| Path | Contents |
| --- | --- |
| `Lume.slnx` | WPF app, Windows service, and test project |
| `src/Directory.Build.props` | Version, build and publish settings, and shared file links for both executables |
| `src/Shared` | Motherboard identification and the fan and temperature protocols shared by both executables |
| `src/Lume/Views`, `Controls`, `Styles`, and `Assets` | Windows, controls, styles, and images |
| `src/Lume/Localization` | Language selection and translated interface strings |
| `src/Lume/Lighting` | Profiles, palettes, animation, USB lighting protocols, and measurements |
| `src/Lume/ServiceClient` | Fan service communication and temperature monitoring |
| `src/Lume/Tray` and `Storage` | System tray integration and settings storage |
| `src/Lume.Fans/Hosting` | Service registration, hosting, connections, and process supervision |
| `src/Lume.Fans/Ventilation` and `Temperatures` | PWM control, session recovery, and sensor readings |
| `tests/Lume.Tests/Lighting` | Profile, animation, and Aura protocol tests that run without a physical controller |
| `installer/Lume.iss` | Inno Setup 6 installer script |
| `installer/PawnIO.iss` | Fan driver detection and installation |
| [`.github/workflows/release.yml`](.github/workflows/release.yml) | GitHub release build and publication |
| `scripts` | Build, installation, and measurement scripts |
| [`licenses`](licenses) | Third-party licenses and notices |

The local folders `app/`, `data/`, `design/`, `dist/`, and `installed/` are excluded from version control.

## License

Lume is distributed under the [MIT License](LICENSE). Copyright © 2027 Diogo Martins de Souza.

Third-party components retain their own licenses. See the notices for [HidSharp](licenses/HidSharp.txt) and [fan control components](licenses/Ventilacao.txt). Lume bundles the official [PawnIO](https://pawnio.eu/) package [unchanged](https://github.com/namazso/PawnIO.Setup/issues/13#issuecomment-7289048746). The installed `licenses` folder also contains the .NET notices.
